using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateOrderClientResearchMatchesBranchContactDataOnlyWhenAuthorized()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var contacts = new ClientDirectory(db, admin, audit);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var name = "Cliente fictício " + suffix;
        var primaryEmail = suffix + "@principal.example";
        var contactEmail = suffix + "@manutencao.example";
        const string cpf = "529.982.247-25";
        var client = await company.AddClientAsync(new(name, cpf, "", "", primaryEmail, ClimateProfile: new(SecurityClientTypes.Individual, "+55 (31) 98923-7104")), ct);
        await contacts.SaveContactAsync(null, new(client, "Contato de manutenção", null, contactEmail, "(31) 3341-7925", null), ct);
        var excluded = await company.AddClientAsync(new("Cliente inativo " + suffix, null, "", "", suffix + "@inativo.example"), ct);
        await company.SetClimateClientStatusesAsync(new(false, [new(excluded, 1)]), ct);

        foreach (var term in new[] { name, cpf, primaryEmail, contactEmail, "+55 31 989237104", "3341-7925" })
        {
            var result = await company.SearchClimateOrderClientsAsync(term, 1, ct);
            Assert.Contains(result.Rows, row => row.LocalId == client && row.Document == "52998224725");
        }
        Assert.DoesNotContain((await company.SearchClimateOrderClientsAsync(suffix, 1, ct)).Rows, row => row.LocalId == excluded);
        Assert.Empty((await company.SearchClimateOrderClientsAsync("%", 1, ct)).Rows);
        var auditRows = await db.Audit.AsNoTracking()
            .Where(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId && row.Action == "clima.ordem_cliente_buscar").ToArrayAsync(ct);
        Assert.NotEmpty(auditRows);
        Assert.All(auditRows, row => Assert.Null(row.Detail));

        var membership = await db.Memberships.SingleAsync(row => row.BranchId == admin.BranchId && row.AccountId == technician.User.Id, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Clients).ToArray();
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var withoutClientData = new CompanyService(db, technician, new(db, technician));
        var allowedByName = Assert.Single((await withoutClientData.SearchClimateOrderClientsAsync(name, 1, ct)).Rows);
        Assert.Equal(client, allowedByName.LocalId);
        Assert.Null(allowedByName.Document);
        foreach (var term in new[] { cpf, primaryEmail, contactEmail, "989237104", "33417925" })
            Assert.DoesNotContain((await withoutClientData.SearchClimateOrderClientsAsync(term, 1, ct)).Rows, row => row.LocalId == client);

        var other = admin.Units.First(row => row.Administrator && row.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var otherCompany = new CompanyService(db, outside, new(db, outside));
        foreach (var term in new[] { name, cpf, contactEmail, "33417925" })
            Assert.DoesNotContain((await otherCompany.SearchClimateOrderClientsAsync(term, 1, ct)).Rows, row => row.LocalId == client);
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateOrderCatalogRegistrationPreservesTheDraftAndHandlesReplayAndConflicts()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var drafts = new ClimateOrderDrafts(db, admin, audit);
        var services = new ClimateServiceCatalog(db, admin, audit, product);
        var stock = new ClimateInventory(db, admin, audit, product);
        var registration = new ClimateOrderCatalogRegistration(db, admin, drafts, services, stock);
        var (work, intake, _, _) = ConfigureClimateOrderIntake(db, admin, product);

        var date = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(3);
        var opening = new ClimateIntakeForm
        {
            Operation = Guid.NewGuid(), Category = "Corretiva", Problem = "Verificar carga",
            Place = fixture.Place, Equipment = fixture.Assets[0], Notes = "Instruções originais", ItemsSubmitted = true,
            Items = [new() { Kind = ClimateOpeningItems.Manual, Description = "Serviço combinado", Quantity = "1" }]
        };
        var draft = new ClimateOrderDraftData("Rascunho " + fixture.Unique, fixture.Client, admin.User.Id, date.ToString("yyyy-MM-dd"),
            null, null, opening);
        await drafts.SaveAsync(draft, ct);
        var service = new ClimateServiceCatalogInput(Guid.NewGuid(), 0, "Reteste " + fixture.Unique, "Visita", 123.45m, true);
        var savedService = await registration.RegisterServiceAsync(opening.Operation, new(1, service), ct);
        Assert.Equal(savedService, await registration.RegisterServiceAsync(opening.Operation, new(1, service), ct));
        var saved = await drafts.ReadAsync(opening.Operation, ct);
        Assert.Equal(2, saved.Opening.DraftVersion);
        Assert.Equal("Instruções originais", saved.Opening.Notes);
        Assert.Equal("123.45", Assert.Single(saved.Opening.Items, item => item.Reference == savedService).UnitPrice);
        Assert.Contains(saved.Opening.Items, item => item.Description == "Serviço combinado");

        var part = new ClimatePartInput(Guid.NewGuid(), "Sensor fictício " + fixture.Unique, "Estante", "un", null, fixture.Client, null, 29.90m);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => registration.RegisterProductAsync(opening.Operation, new(1, part), ct));
        Assert.False(await db.ClimateParts.AnyAsync(row => row.Id == part.Operation, ct));
        await Assert.ThrowsAsync<InvalidData>(() => registration.RegisterProductAsync(opening.Operation, new(2, part with { Client = Guid.NewGuid() }), ct));
        Assert.False(await db.ClimateParts.AnyAsync(row => row.Id == part.Operation, ct));
        var savedPart = await registration.RegisterProductAsync(opening.Operation, new(2, part), ct);
        Assert.Equal(savedPart, await registration.RegisterProductAsync(opening.Operation, new(2, part), ct));
        var completed = await drafts.ReadAsync(opening.Operation, ct);
        Assert.Equal(3, completed.Opening.DraftVersion);
        Assert.Equal(3, completed.Opening.Items.Count);
        Assert.Null(Assert.Single(completed.Opening.Items, item => item.Reference == savedPart).UnitPrice);
        Assert.Equal(0, (await stock.GetAsync(savedPart, ct)).Balance);
        Assert.False(await db.ClimateOrderOpenings.AnyAsync(row => row.OperationId == opening.Operation, ct));

        var input = new ClimateOrderIntakeInput(opening.Operation, completed.Title!, fixture.Client, admin.User.Id, date, fixture.Place,
            null, fixture.Assets[0], null, completed.Opening.Fields, DraftVersion: completed.Opening.DraftVersion);
        var order = await intake.CreateAsync(input, ct);
        var planned = (await work.GetAsync(order, false, ct)).ClimateOpening!.Items!;
        Assert.Equal(3, planned.Count);
        Assert.Contains(planned, item => item.Reference == savedService && item.UnitPrice == 123.45m);
        Assert.Contains(planned, item => item.Reference == savedPart && item.Quantity == 1);
        await Assert.ThrowsAsync<MissingRecord>(() => drafts.ReadAsync(opening.Operation, ct));
        await transaction.RollbackAsync(ct);
    }
}
