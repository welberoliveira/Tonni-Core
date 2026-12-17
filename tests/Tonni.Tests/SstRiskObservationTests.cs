using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RiskObservationsPreserveScopeAndReconcileEveryDashboardCountWithTheDirectoryAndExport()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var seededTechnician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.AccountId == seededTechnician.User.Id && row.BranchId == admin.BranchId, ct);
        if (membership is null)
        {
            membership = new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = seededTechnician.User.Id };
            db.Memberships.Add(membership);
        }
        membership.Role = Roles.Technician;
        membership.Active = true;
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var prevention = new SstPrevention(db, admin, audit, product, new ArchiveTestStore(), new(null, 0, false));
        var reports = new SstRiskObservations(db, admin, audit, structure);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador " + suffix, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Estabelecimento " + suffix, Responsible = "Responsável fictício" }, ct);
        var otherSite = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Outro estabelecimento " + suffix, Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new()
            { Parent = site, Name = "Operador", Sector = "Área de teste" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Name = "Pessoa fictícia", Code = suffix, Employment = "Próprio" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = site, Name = "Grupo fictício", Environment = "Área de teste", Roles = [role], Workers = [worker] }, ct);
        var risk = await prevention.SaveAsync(SstPrevention.Risks, null, new()
            { Source = group, Name = "Queda de objeto", Category = "Acidente" }, ct);
        var day = SstTrainings.Today;
        Assert.Equal(day.AddDays(-59), SstRiskObservations.Period(null, day).From);
        var filter = new SstRiskObservationFilter(Site: site, From: day, Through: day);
        var input = new SstRiskObservationInput
        {
            Operation = Guid.NewGuid(), Site = site, Worker = worker, Risk = risk, Day = day,
            Type = "Quase acidente", Title = "Informe fictício " + suffix, Description = "Condição observada de teste", Measure = "Área sinalizada"
        };

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var own = Service(technician);
        await Assert.ThrowsAsync<InvalidData>(() => own.SaveAsync(null, input with { Site = otherSite, Worker = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => own.SaveAsync(null, input with { Site = otherSite, Risk = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => own.SaveAsync(null, input with { Day = day.AddYears(1) }, ct));
        var id = await own.SaveAsync(null, input, ct);
        Assert.Equal(id, await own.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => own.SaveAsync(null, input with { Title = "Outro título" }, ct));
        var initial = await own.ReadAsync(id, ct);
        Assert.Matches("^IF[0-9]{3,}$", initial.Code);
        Assert.Equal("Queda de objeto", initial.Risk);
        Assert.Equal("Pessoa fictícia", initial.Worker);

        var edit = initial.Input(Guid.NewGuid()) with { Measure = "Isolamento da área confirmado" };
        await own.SaveAsync(id, edit, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => own.SaveAsync(id, edit, ct));
        await Assert.ThrowsAsync<InvalidData>(() => own.SaveAsync(id, edit with { Version = 2, Site = otherSite, Worker = null, Risk = null }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => own.SetActiveAsync(id, false, 2, ct));
        var inconsistent = await Assert.ThrowsAsync<MySqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE sst_informe_risco SET establishment_id = {otherSite} WHERE id = {id}", ct));
        Assert.Equal(1452, inconsistent.Number);

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var anonymous = input with { Risk = null, Worker = null, Type = "Condição de risco" };
        for (var index = 0; index < SstRiskObservations.PageSize; index++)
            await reports.SaveAsync(null, anonymous with { Operation = Guid.NewGuid(), Title = $"Condição fictícia {index}" }, ct);
        var outsidePeriod = await reports.SaveAsync(null, anonymous with { Operation = Guid.NewGuid(), Day = day.AddDays(-1) }, ct);
        var outsideSite = await reports.SaveAsync(null, anonymous with { Operation = Guid.NewGuid(), Site = otherSite }, ct);
        var board = await reports.DashboardAsync(filter, ct);
        var first = await reports.ListAsync(filter, 1, ct);
        var second = await reports.ListAsync(filter, 2, ct);
        var export = await reports.ExportAsync(filter, ct);
        Assert.True(first.HasNext);
        Assert.False(second.HasNext);
        Assert.Equal(26, board.Total);
        Assert.Equal(export.Select(row => row.Record.Id), first.Rows.Concat(second.Rows).Select(row => row.Record.Id));
        Assert.DoesNotContain(export, row => row.Record.Id == outsidePeriod || row.Record.Id == outsideSite);
        Assert.Equal(board.Total, board.Types.Sum(row => row.Count));
        Assert.Equal(board.Total, board.Workers.Sum(row => row.Count));
        Assert.Equal(board.Total, board.Risks.Sum(row => row.Count));
        Assert.Equal(id, Assert.Single((await reports.ListAsync(filter with { Risk = risk, Worker = worker, Type = "Quase acidente" }, 1, ct)).Rows).Record.Id);
        Assert.Equal(25, (await reports.DashboardAsync(filter with { NoRisk = true, NoWorker = true }, ct)).Total);
        Assert.Equal(id, Assert.Single((await reports.ListAsync(filter with { Search = initial.Code }, 1, ct)).Rows).Record.Id);
        await Assert.ThrowsAsync<InvalidData>(() => reports.DashboardAsync(filter with { From = day.AddDays(1) }, ct));

        await reports.SetActiveAsync(id, false, 2, ct);
        Assert.Equal(25, (await reports.DashboardAsync(filter, ct)).Total);
        Assert.Equal(id, Assert.Single(await reports.ExportAsync(filter with { Archived = true }, ct)).Record.Id);
        await reports.SetActiveAsync(id, true, 3, ct);

        var techReports = Service(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId));
        Assert.Equal(1, (await techReports.DashboardAsync(filter, ct)).Total);
        Assert.Equal(id, Assert.Single(await techReports.ExportAsync(filter, ct)).Record.Id);
        await Assert.ThrowsAsync<MissingRecord>(() => techReports.ReadAsync(outsideSite, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var noReports = Service(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId));
        Assert.Equal(id, Assert.Single((await noReports.ListAsync(filter, 1, ct)).Rows).Record.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => noReports.ExportAsync(filter, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => noReports.DashboardAsync(filter, ct));
        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Can(Permission.Reports));
        var outside = Service(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        Assert.Equal(0, (await outside.DashboardAsync(filter, ct)).Total);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(id, ct));
        await transaction.RollbackAsync(ct);

        SstRiskObservations Service(Access actor)
        {
            var trace = new AccessService(db, actor);
            return new(db, actor, trace, new(db, actor, trace, product));
        }
    }
}
