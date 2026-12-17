using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkPermitFollowsAssignedReviewAndPreservesIssuedRevisions()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var adminAudit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, adminAudit, product);
        var clock = new PermitClock { Utc = new(2026, 11, 24, 15, 0, 0, TimeSpan.Zero) };
        var service = new SstWorkPermits(db, admin, adminAudit, structure, clock);
        var prevention = new SstPrevention(db, admin, adminAudit, product, new ArchiveTestStore(), new(null, 0, false));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, adminAudit).AddClientAsync(new("Empregador PT " + stamp, null, "Local fictício", "", ""), ct);
        var siteForm = new SstStructureInput { Parent = employer, Name = "Estabelecimento PT " + stamp, Responsible = "Pessoa fictícia" };
        var site = await structure.SaveAsync(SstStructure.Establishments, null, siteForm, ct);
        var otherSite = await structure.SaveAsync(SstStructure.Establishments, null, siteForm with { Name = "Outra instalação PT " + stamp }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operação", Sector = "Setor" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new() { Parent = site, Name = "Equipe A", Environment = "Demonstração", Roles = [role] }, ct);
        var riskForm = new SstPreventionInput { Source = group, Name = "Risco fictício " + stamp, Category = "Físico",
            Exposure = "Exposição de demonstração", Control = "Revisão dos controles", Operation = Guid.NewGuid() };
        var risk = await prevention.SaveAsync(SstPrevention.Risks, null, riskForm, ct);
        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.AccountId == technician.User.Id && row.BranchId == admin.BranchId, ct);
        if (membership is null)
        {
            membership = new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = technician.User.Id };
            db.Memberships.Add(membership);
        }
        membership.Active = true;
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        var tech = (await service.OptionsAsync(null, null, ct)).Staff.Single(row => row.Id == technician.User.Id && !row.Administrator);
        var activeTime = SstWorkPermits.LocalTime(clock.Utc);
        var catalog = new SstCriticalActivityInput(Guid.NewGuid(), 0, "Manutenção fictícia " + stamp, "Manutenção",
            "Controles iniciais", "Procedimento fictício");
        var activity = await service.SaveActivityAsync(null, catalog, ct);
        Assert.Equal(activity, await service.SaveActivityAsync(null, catalog, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveActivityAsync(null, catalog with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal(activity, Assert.Single((await service.ActivityListAsync(stamp, "Manutenção", false, 1, ct)).Rows).Id);
        var form = new SstPermitInput { Operation = Guid.NewGuid(), Activity = activity, Establishment = site, Risk = risk, Location = "Local fictício",
            Responsible = tech.Id, Reviewer = admin.User.Id, Team = "Equipe fictícia", Analysis = "AR fictícia", Controls = "Controles conferidos",
            Starts = activeTime.AddMinutes(10), Expires = activeTime.AddHours(1), ShiftEnds = activeTime.AddHours(2) };
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, form with { Reviewer = tech.Id }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, form with { Establishment = otherSite }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, form with { Expires = form.ShiftEnds.Value.AddMinutes(1) }, ct));
        var id = await service.SaveAsync(null, form, ct);
        Assert.Equal(id, await service.SaveAsync(null, form, ct));
        var privateId = await service.SaveAsync(null, form with { Operation = Guid.NewGuid(), Responsible = admin.User.Id, Risk = null }, ct);
        var record = await service.DetailAsync(id, ct);
        Assert.Equal(SstWorkPermits.Draft, record.Status);
        Assert.Equal((ushort?)record.Permit.Number, RecordCode.Parse(SstWorkPermits.Code(record.Permit), "PT"));
        AssertPdf(await service.DocumentAsync(id, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ActAsync(id, SstWorkPermits.Approve, Action(record), ct));
        var submit = Action(record);
        await service.ActAsync(id, SstWorkPermits.Submit, submit, ct);
        await service.ActAsync(id, SstWorkPermits.Submit, submit, ct);
        await Assert.ThrowsAsync<InvalidData>(() => service.SetActivityAsync(activity, 1, false, ct));
        record = await service.DetailAsync(id, ct);
        var assigned = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        Assert.Equal(assigned.User.Id, tech.Id);
        var assignedAudit = new AccessService(db, assigned);
        var assignedService = new SstWorkPermits(db, assigned, assignedAudit, new(db, assigned, assignedAudit, product), clock);
        await Assert.ThrowsAsync<MissingRecord>(() => assignedService.DetailAsync(privateId, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => assignedService.ActAsync(id, SstWorkPermits.Approve, Action(record), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => assignedService.SaveActivityAsync(null, catalog, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var riskRow = await db.SstRisks.SingleAsync(row => row.Id == risk, ct);
        await prevention.SaveAsync(SstPrevention.Risks, risk, riskForm with { Control = "Controles revisados", Version = riskRow.Version }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => service.ActAsync(id, SstWorkPermits.Approve, Action(record), ct));
        await service.ActAsync(id, SstWorkPermits.Return, Action(record, "Conferir a versão atual do inventário"), ct);
        var returned = await service.DetailAsync(id, ct);
        Assert.Equal(SstWorkPermits.Returned, returned.Status);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(id, returned.Form with { Operation = Guid.NewGuid(), Version = record.Permit.Version - 1 }, ct));
        var edit = returned.Form with { Operation = Guid.NewGuid(), Controls = "Controles revisados na análise fictícia" };
        await service.SaveAsync(id, edit, ct);
        await service.SaveAsync(id, edit, ct);
        await service.ActAsync(id, SstWorkPermits.Submit, Action(await service.DetailAsync(id, ct)), ct);
        await service.ActAsync(id, SstWorkPermits.Approve, Action(await service.DetailAsync(id, ct)), ct);
        record = await service.DetailAsync(id, ct);
        Assert.Equal(SstWorkPermits.Scheduled, record.Status);
        var approval = Assert.Single(record.Events, row => row.HasDocument);
        var original = await service.DocumentAsync(id, approval.Id, ct);
        AssertPdf(original);
        Assert.Contains("Controles revisados na an", Encoding.Latin1.GetString(original.Content));
        await Assert.ThrowsAsync<AccessDenied>(() => service.ActAsync(id, SstWorkPermits.Close, Action(record, "Ainda programada"), ct));
        clock.Utc = clock.Utc.AddMinutes(20);
        Assert.Equal(SstWorkPermits.Approved, (await service.DetailAsync(id, ct)).Status);
        var renewal = Action(record, "Equipe e controles conferidos") with { Expires = form.ShiftEnds.Value.AddMinutes(15) };
        await Assert.ThrowsAsync<InvalidData>(() => service.ActAsync(id, SstWorkPermits.Renew, renewal, ct));
        await service.ActAsync(id, SstWorkPermits.Renew, renewal with { Expires = form.ShiftEnds }, ct);
        record = await service.DetailAsync(id, ct);
        Assert.Equal(form.ShiftEnds, record.Form.Expires);
        var renewed = Assert.Single(record.Events, row => row.Action == SstWorkPermits.Renew);
        AssertPdf(await service.DocumentAsync(id, renewed.Id, ct));
        Assert.Equal(original.Content, (await service.DocumentAsync(id, approval.Id, ct)).Content);
        clock.Utc = clock.Utc.AddHours(3);
        var filter = new SstPermitFilter(SstWorkPermits.Code(record.Permit), site, SstWorkPermits.Expired, "historico");
        Assert.Equal(id, Assert.Single((await service.ListAsync(filter, 1, ct)).Rows).Id);
        Assert.Contains(SstWorkPermits.Expired, Encoding.UTF8.GetString((await service.CsvAsync(filter, ct)).Content));
        await Assert.ThrowsAsync<InvalidData>(() => service.ActAsync(id, SstWorkPermits.Renew, Action(record, "Tentativa após vencimento"), ct));
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await assignedService.ActAsync(id, SstWorkPermits.Close, Action(record, "Local entregue após conclusão"), ct);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        record = await service.DetailAsync(id, ct);
        Assert.Equal(SstWorkPermits.Closed, record.Status);
        AssertPdf(await service.DocumentAsync(id, Assert.Single(record.Events, row => row.Action == SstWorkPermits.Close).Id, ct));
        await service.ActAsync(id, SstWorkPermits.Archive, Action(record), ct);
        var archived = await service.DetailAsync(id, ct);
        Assert.Equal(SstWorkPermits.Archived, archived.Status);
        await service.ActAsync(id, SstWorkPermits.Restore, Action(archived), ct);
        await service.SetActivityAsync(activity, 1, false, ct);
        await service.SetActivityAsync(activity, 2, true, ct);
        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var scopedAudit = new AccessService(db, other);
        var scoped = new SstWorkPermits(db, other, scopedAudit, new(db, other, scopedAudit, product), clock);
        await Assert.ThrowsAsync<MissingRecord>(() => scoped.DetailAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => scoped.DocumentAsync(id, approval.Id, ct));
        Assert.Empty((await scoped.ActivityListAsync(stamp, null, false, 1, ct)).Rows);
        await transaction.RollbackAsync(ct);
    }

    private static SstPermitAction Action(SstPermitDetail detail, string? note = null) => new(Guid.NewGuid(), detail.Form.Version, true, note);
    private sealed class PermitClock : TimeProvider
    {
        public DateTimeOffset Utc { get; set; }
        public override DateTimeOffset GetUtcNow() => Utc;
    }
}
