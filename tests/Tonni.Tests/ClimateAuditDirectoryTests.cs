using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateAuditUsesTheSameScopedFiltersForPageAndExport()
    {
        await using var db = Open("climatizacao");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var company = access.CompanyId;
        var matrix = access.BranchId;
        var sibling = access.Units.First(unit => unit.CompanyId == company && unit.BranchId != matrix && unit.Active && unit.Administrator).BranchId;
        var marker = Guid.NewGuid().ToString("N");
        var clients = new CompanyService(db, access, new(db, access));
        var directory = AuditDirectory(db, access);
        var first = new ClientInput("Cliente auditado " + marker, null, "Endereço independente", "Pessoa fictícia", "laboratorio@example.invalid");
        var client = await clients.AddClientAsync(first, ct);
        var card = await clients.ClientAsync(client, ct);
        await clients.EditClientAsync(client, first with { Name = "Cliente atualizado " + marker, Address = "Endereço reservado" },
            card.Version, card.CompanyVersion, ct);
        var changes = await db.Audit.SingleAsync(row => row.CompanyId == company && row.BranchId == matrix && row.Action == "cliente.editar" && row.EntityId == card.Id, ct);
        Assert.Equal("Endereço · Nome", changes.Detail);
        Assert.DoesNotContain("reservado", changes.Detail);

        var other = new Client { CompanyId = company, Name = "Cliente da filial " + marker };
        var foreign = new ClientUnit { CompanyId = company, BranchId = sibling, ClientId = other.Id };
        var day = new DateOnly(2026, 1, 12);
        var boundary = new DateTimeOffset(2026, 1, 12, 3, 0, 0, TimeSpan.Zero);
        var work = new WorkService(db, access, new(db, access), Products.Find("climatizacao")!);
        var order = await work.CreateAsync(new NewWork("Ordem auditada", client, access.User.Id, ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(1)), ct);
        var summer = new DateOnly(2018, 1, 12);
        var summerBoundary = new DateTimeOffset(2018, 1, 12, 2, 0, 0, TimeSpan.Zero);
        db.AddRange(other, foreign);
        db.Audit.AddRange(Enumerable.Range(0, 12).Select(index => Event("ordem.editar", order, matrix, boundary.AddMinutes(index), $"Evento {index:00}")));
        db.Audit.AddRange(
            Event("ordem.editar", order, matrix, boundary.AddDays(1), "Dia seguinte"),
            Event("ordem.editar", order, matrix, boundary.AddMinutes(-1), "Dia anterior"),
            Event("cliente.editar", card.Id, matrix, boundary, "Ficha encontrada pelo vínculo da filial"),
            Event("cliente.editar", other.Id, sibling, boundary, "Outra filial"),
            Event("cliente.editar", other.Id, matrix, boundary, "Referência sem vínculo na unidade"),
            Event("ordem.editar", order, matrix, summerBoundary, "Primeiro minuto com horário de verão"),
            Event("ordem.editar", order, matrix, summerBoundary.AddMinutes(-1), "Dia local anterior"));
        await db.SaveChangesAsync(ct);

        var filter = new ClimateAuditFilter(day, day, "ordens", "ok", client, 1, 10);
        var page = await directory.ReadAsync(filter, false, ct);
        Assert.Equal(12, page.Total);
        Assert.Equal(10, page.Rows.Count);
        Assert.Equal("Evento 11", page.Rows[0].Detail);
        Assert.All(page.Rows, row =>
        {
            Assert.Equal("Ordem auditada", row.Item);
            Assert.Equal("Cliente atualizado " + marker, row.ClientName);
            Assert.Equal(client, row.Client);
        });
        var next = await directory.ReadAsync(filter with { Page = 2 }, false, ct);
        Assert.Equal(new[] { "Evento 01", "Evento 00" }, next.Rows.Select(row => row.Detail));
        var exported = await directory.ReadAsync(filter with { Page = 2 }, true, ct);
        Assert.Equal(page.Rows.Concat(next.Rows), exported.Rows);
        var summerPage = await directory.ReadAsync(filter with { Start = summer, End = summer }, false, ct);
        Assert.Equal("Primeiro minuto com horário de verão", Assert.Single(summerPage.Rows).Detail);
        var people = await directory.ReadAsync(filter with { Kind = "clientes" }, false, ct);
        Assert.Equal("Ficha encontrada pelo vínculo da filial", Assert.Single(people.Rows).Detail);
        Assert.Contains(await directory.ClientsAsync(ct), choice => choice.LocalId == client);
        Assert.DoesNotContain(await directory.ClientsAsync(ct), choice => choice.LocalId == foreign.Id);
        await Assert.ThrowsAsync<MissingRecord>(() => directory.ReadAsync(filter with { Client = foreign.Id }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => directory.ReadAsync(filter with { Size = 30 }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => directory.ReadAsync(filter with { Kind = "desconhecido" }, false, ct));

        var grant = await db.Memberships.SingleAsync(member => member.CompanyId == company && member.BranchId == sibling
            && member.AccountId == access.User.Id, ct);
        grant.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var limited = await SignIn(db, "admin", company, sibling);
        var siblingDirectory = AuditDirectory(db, limited);
        Assert.Empty(await siblingDirectory.ClientsAsync(ct));
        var restrictedView = await siblingDirectory.ReadAsync(filter with { Client = null, Kind = "clientes" }, false, ct);
        var restrictedEvent = Assert.Single(restrictedView.Rows, row => row.Detail == "Outra filial");
        Assert.Null(restrictedEvent.Client);
        Assert.Null(restrictedEvent.ClientName);
        await Assert.ThrowsAsync<AccessDenied>(() => siblingDirectory.ReadAsync(filter with { Client = foreign.Id }, false, ct));

        var field = await SignIn(db, "tecnico");
        var fieldDirectory = AuditDirectory(db, field);
        await Assert.ThrowsAsync<AccessDenied>(() => fieldDirectory.ReadAsync(filter, false, ct));
        await transaction.RollbackAsync(ct);

        Audit Event(string action, Guid item, Guid branch, DateTimeOffset time, string detail) =>
            new() { CompanyId = company, BranchId = branch, EntityId = item, ActorId = access.User.Id,
                Action = action, Created = time, Result = "ok", Detail = detail };
    }

    [SolarCompanyExportFact]
    public async Task ClimateAuditDelegationScopesEventsAndExportsToTheCurrentMembership()
    {
        const string productSlug = "climatizacao";
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find(productSlug)!);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var owner = (await SignIn(db, "admin")).User.Id;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var company = new Company { Name = "Auditoria fictícia" };
        var other = new Company { Name = "Auditoria independente" };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        var outside = new Branch { CompanyId = other.Id, Name = "Outra matriz fictícia", Headquarters = true };
        var techPermissions = new[] { Permission.Clients, Permission.Operations };
        var delegated = Link(matrix, technician, Roles.Technician, techPermissions);
        var branchOwner = Link(branch, owner, Roles.Administrator, [.. Permission.Standard, ClimatePermissions.AuditDenied]);
        db.AddRange(company, other, matrix, branch, outside, delegated, branchOwner,
            Link(matrix, owner, Roles.Administrator, Permission.Standard),
            Link(branch, technician, Roles.Technician, [.. techPermissions, ClimatePermissions.AuditRead]),
            Link(outside, owner, Roles.Administrator, Permission.Standard));
        await db.SaveChangesAsync(ct);

        var administrator = await SignIn(db, "admin", company.Id, matrix.Id);
        var logger = new AccessService(db, administrator);
        var companies = new CompanyService(db, administrator, logger);
        var work = new WorkService(db, administrator, logger, Products.Find(productSlug)!);
        var client = await companies.AddClientAsync(new("Cliente fictício", null, "", "", ""), ct);
        var due = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(1);
        var assigned = await work.CreateAsync(new("Ordem atribuída", client, technician, due), ct);
        var reassigned = await work.CreateAsync(new("Ordem de outro responsável", client, owner, due), ct);
        var day = new DateOnly(2041, 3, 12);
        var time = ClimateAgenda.StartOfLocalDay(day);
        db.Audit.AddRange(
            Entry(matrix, technician, assigned, 1, "Informação livre reservada"),
            Entry(matrix, technician, reassigned, 2, "Título de ordem que mudou de responsável"),
            Entry(matrix, owner, assigned, 3, "Evento do administrador"),
            Entry(branch, technician, Guid.Empty, 4, "Evento próprio da outra filial"));
        await db.SaveChangesAsync(ct);

        var filter = new ClimateAuditFilter(day, day, "ordens", "permitido");
        var initial = MakeAudit(await SignIn(db, "tecnico", company.Id, matrix.Id));
        await Assert.ThrowsAsync<AccessDenied>(() => initial.ReadAsync(filter, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => initial.ClientsAsync(ct));
        delegated.Permissions = [.. techPermissions, ClimatePermissions.AuditRead];
        await db.SaveChangesAsync(ct);

        var actor = await SignIn(db, "tecnico", company.Id, matrix.Id);
        var directory = MakeAudit(actor);
        var visible = await directory.ReadAsync(filter, false, ct);
        Assert.Equal(2, visible.Total);
        Assert.All(visible.Rows, row =>
        {
            Assert.Equal(actor.User.Name, row.Actor);
            Assert.Null(row.Detail);
        });
        Assert.Null(visible.Rows[0].Item);
        Assert.Null(visible.Rows[0].Client);
        Assert.Equal("Ordem atribuída", visible.Rows[1].Item);
        Assert.Equal(client, visible.Rows[1].Client);
        Assert.Equal(visible.Rows, (await directory.ReadAsync(filter, true, ct)).Rows);
        Assert.Equal(visible.Rows[1], Assert.Single((await directory.ReadAsync(filter with { Client = client }, false, ct)).Rows));
        var recorded = await db.Audit.Where(row => row.CompanyId == company.Id && row.BranchId == matrix.Id
            && row.ActorId == technician && row.Action.StartsWith("auditoria.")).ToListAsync(ct);
        Assert.Equal(2, recorded.Count(row => row.Action == "auditoria.consultar"));
        Assert.Single(recorded, row => row.Action == "auditoria.exportar");

        var sibling = MakeAudit(await SignIn(db, "tecnico", company.Id, branch.Id));
        Assert.Single((await sibling.ReadAsync(filter, true, ct)).Rows);
        var denied = MakeAudit(await SignIn(db, "admin", company.Id, branch.Id));
        await Assert.ThrowsAsync<AccessDenied>(() => denied.ReadAsync(filter, true, ct));
        var outsideDirectory = MakeAudit(await SignIn(db, "admin", other.Id, outside.Id));
        Assert.Empty((await outsideDirectory.ReadAsync(filter, false, ct)).Rows);
        var full = MakeAudit(await SignIn(db, "admin", company.Id, matrix.Id));
        Assert.Equal(3, (await full.ReadAsync(filter, false, ct)).Total);

        delegated.Permissions = techPermissions;
        await db.SaveChangesAsync(ct);
        var revoked = MakeAudit(await SignIn(db, "tecnico", company.Id, matrix.Id));
        await Assert.ThrowsAsync<AccessDenied>(() => revoked.ReadAsync(filter, true, ct));
        await tx.RollbackAsync(ct);

        static Membership Link(Branch unit, Guid account, string role, string[] permissions) =>
            new() { CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = account, Role = role, Permissions = permissions };

        Audit Entry(Branch unit, Guid actorId, Guid entityId, int minute, string detail) =>
            new() { CompanyId = unit.CompanyId, BranchId = unit.Id, EntityId = entityId, ActorId = actorId,
                Action = "ordem.editar", Created = time.AddMinutes(minute), Result = "permitido", Detail = detail };

        ClimateAuditDirectory MakeAudit(Access user) => AuditDirectory(db, user);
    }

    private static ClimateAuditDirectory AuditDirectory(TonniDb db, Access access)
    {
        var logger = new AccessService(db, access);
        return new(db, access, new(db, access, logger), new(db, access, logger, Products.Find("climatizacao")!), logger);
    }
}