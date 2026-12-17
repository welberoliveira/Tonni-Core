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
    public async Task EstablishmentDirectoryFiltersRecipientsAndTheLatestVisibleInspection()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.AccountId == technician.User.Id && row.BranchId == admin.BranchId, ct);
        if (membership is null)
        {
            membership = new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = technician.User.Id };
            db.Memberships.Add(membership);
        }
        membership.Active = true;
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);

        var product = Products.Find("sst")!;
        var trace = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, trace, product);
        var prevention = new SstPrevention(db, admin, trace, product, new ArchiveTestStore(), new(null, 0, false));
        var inspections = new SstInspections(db, structure, prevention, admin, trace, new ArchiveTestStore(), new(null, 0, false));
        var tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var employer = await new CompanyService(db, admin, trace).AddClientAsync(new("Empregador de teste " + tag, null,
            "Rua fictícia", "", "principal@tonni.test"), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
        {
            Parent = employer, Name = "Unidade principal " + tag, Responsible = "Coordenação de SST", TaxId = tag + "000101",
            InspectionReportEmails = "Relatorio@tonni.test; RELATORIO@tonni.test\r\nArquivo@tonni.test"
        }, ct);
        var noInspection = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Unidade sem inspeção " + tag, Responsible = "Coordenação de SST" }, ct);
        for (var index = 1; index <= 4; index++)
            await structure.SaveAsync(SstStructure.Establishments, null,
                new() { Parent = employer, Name = $"Unidade de teste {index} {tag}", Responsible = "Outro responsável" }, ct);

        var day = SstTrainings.Today;
        var visible = await Inspect(technician.User.Id, day.AddDays(-3), true);
        var recent = await Inspect(admin.User.Id, day.AddDays(-1), true);
        var archived = await Inspect(admin.User.Id, day, true);
        await inspections.SetActiveAsync(archived, false, 1, ct);
        await Inspect(admin.User.Id, day, false);
        var filter = new SstEstablishmentFilter(null, employer, null, null, tag, null, false, "-ultima-inspecao", 1, 5);
        var page = await structure.EstablishmentPageAsync(filter, ct);
        Assert.Equal((1, 5, 6, 2), (page.First, page.Last, page.Total, page.Pages));
        var first = page.Items[0];
        Assert.Equal((site, (Guid?)recent, (DateOnly?)day.AddDays(-1)), (first.Id, first.LastInspectionId, first.LastInspectionDay));
        Assert.Equal("relatorio@tonni.test; arquivo@tonni.test", first.Form.InspectionReportEmails);
        var detail = await structure.GetAsync(SstStructure.Establishments, site, ct);
        Assert.Equal(recent, detail.LastInspectionId);
        var filtered = await structure.EstablishmentPageAsync(filter with { Name = "principal", Responsible = "Coordenação",
            Registration = $"{tag[..2]}.{tag[2..5]}.{tag[5..]}/0001-01" }, ct);
        Assert.Equal(site, Assert.Single(filtered.Items).Id);
        Assert.Null(Assert.Single((await structure.EstablishmentPageAsync(filter with { Name = "sem inspeção" }, ct)).Items).LastInspectionId);
        Assert.DoesNotContain(filtered.Items, row => row.Id == noInspection);
        await Assert.ThrowsAsync<InvalidData>(() => structure.EstablishmentPageAsync(filter with { Registration = "%" }, ct));

        await Assert.ThrowsAsync<InvalidData>(() => structure.SaveAsync(SstStructure.Establishments, site,
            detail.Form with { InspectionReportEmails = "Endereço <arq@tonni.test>" }, ct));
        await structure.SaveAsync(SstStructure.Establishments, site, detail.Form with { InspectionReportEmails = null }, ct);
        var stillConfigured = await structure.GetAsync(SstStructure.Establishments, site, ct);
        Assert.Equal(detail.Form.InspectionReportEmails, stillConfigured.Form.InspectionReportEmails);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => structure.SaveAsync(SstStructure.Establishments, site, detail.Form, ct));

        var scoped = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        Assert.Equal(visible, (await Structure(scoped).GetAsync(SstStructure.Establishments, site, ct)).LastInspectionId);
        Assert.Equal(visible, Assert.Single((await Structure(scoped).EstablishmentPageAsync(filter with { Name = "principal" }, ct)).Items).LastInspectionId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await structure.SaveAsync(SstStructure.Establishments, site, stillConfigured.Form with { InspectionReportEmails = "" }, ct);
        Assert.Null((await structure.GetAsync(SstStructure.Establishments, site, ct)).Form.InspectionReportEmails);
        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var outside = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        Assert.Empty((await Structure(outside).EstablishmentPageAsync(filter, ct)).Items);
        await Assert.ThrowsAsync<MissingRecord>(() => Structure(outside).GetAsync(SstStructure.Establishments, site, ct));
        await transaction.RollbackAsync(ct);

        SstStructure Structure(Access user) => new(db, user, new(db, user), product);
        Task<Guid> Inspect(Guid owner, DateOnly date, bool complete) => inspections.SaveAsync(null, new()
        {
            Establishment = site, Kind = "Visual", Responsible = owner, Day = date, Location = "Inspeção fictícia", Complete = complete
        }, null, ct);
    }
}
