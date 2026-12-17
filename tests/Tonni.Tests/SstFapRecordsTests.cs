using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstFapKeepsOneReviewedValuePerEstablishmentAndYearWithScopedHistory()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        var installScript = db.Database.GenerateCreateScript();
        Assert.Contains("CREATE TABLE `sst_fap_revisao`", installScript);
        Assert.Contains("sst_fap_estabelecimento_fk", installScript);
        Assert.Contains("sst_fap_vigencia_revisao_uk", installScript);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var log = new AccessService(db, admin);
        var directory = new SstStructure(db, admin, log, product);
        var company = new CompanyService(db, admin, log);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await company.AddClientAsync(new("Empregador fictício " + stamp, null, "Rua fictícia", "", "",
            "Grupo " + stamp), ct);
        var site = await NewSite("Oficina");
        var alternate = await NewSite("Depósito");
        var (fap, dashboard) = Services(admin);
        var today = SstEsocialProfiles.Today;
        var annual = new SstFapInput(Guid.NewGuid(), admin.CompanyId, admin.BranchId, site, today.Year,
            "0,5000", today, "Extrato fictício inicial", Blocked: true);

        foreach (var invalid in new[] { "0,4999", "2.0001", "1,00000", "1e0", "1.00,00" })
            await Assert.ThrowsAsync<InvalidData>(() => fap.SaveAsync(null, null, annual with { Factor = invalid }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => fap.SaveAsync(null, null, annual with { Year = 2009 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => fap.SaveAsync(null, null, annual with { ConsultedOn = today.AddDays(1) }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fap.SaveAsync(null, null, annual with { Branch = Guid.NewGuid() }, ct));

        var added = await fap.SaveAsync(null, null, annual, ct);
        Assert.Equal((site, today.Year, 1), added);
        Assert.Equal(added, await fap.SaveAsync(null, null, annual, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fap.SaveAsync(null, null, annual with { Factor = "0,5100" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fap.SaveAsync(null, null, annual with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => fap.SaveAsync(site, today.Year, annual with { Establishment = alternate }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => fap.SaveAsync(site, today.Year, annual with { Year = today.Year + 1 }, ct));

        var correction = annual with { Operation = Guid.NewGuid(), Version = 1, Factor = "2.0000", Blocked = false, SuspendedEffect = true,
            Reference = "Extrato fictício revisto" };
        var amended = await fap.SaveAsync(site, today.Year, correction, ct);
        Assert.Equal(2, amended.Version);
        Assert.Equal(amended, await fap.SaveAsync(site, today.Year, correction, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fap.SaveAsync(site, today.Year, correction with { Operation = Guid.NewGuid() }, ct));
        var priorYear = await fap.SaveAsync(null, null, annual with { Operation = Guid.NewGuid(), Year = today.Year - 1, Factor = "1,2100" }, ct);
        await fap.SaveAsync(null, null, annual with { Operation = Guid.NewGuid(), Establishment = alternate, Factor = "1,4500" }, ct);

        var recorded = await fap.ReadAsync(site, today.Year, ct);
        Assert.Equal(new[] { 2, 1 }, recorded.History.Select(row => row.Version));
        Assert.Equal(new[] { 2.0000m, 0.5000m }, recorded.History.Select(row => row.Factor));
        Assert.True(recorded.History.Last().Blocked);
        Assert.True(recorded.Current.SuspendedEffect);
        Assert.Equal(admin.User.Name, recorded.Current.Author);
        var filter = new SstCompanyDashboardFilter("Grupo " + stamp, employer, site, "datas",
            new DateOnly(today.Year - 1, 12, 20), today);
        var panel = await dashboard.ReadAsync(filter, ct);
        Assert.Equal(new[] { 2.0000m, 1.2100m }, panel.Fap!.Records.Select(row => row.Factor));
        Assert.Equal(priorYear.Year, panel.Fap.Records[1].Year);
        Assert.False((await dashboard.ReadAsync(filter with { Establishment = null }, ct)).Fap!.HasEstablishment);

        var archive = new SstFapStatusInput(Guid.NewGuid(), admin.CompanyId, admin.BranchId, 2, true);
        await fap.ChangeStatusAsync(site, today.Year, archive, ct);
        await fap.ChangeStatusAsync(site, today.Year, archive, ct);
        Assert.DoesNotContain((await dashboard.ReadAsync(filter, ct)).Fap!.Records, row => row.Year == today.Year);
        Assert.Empty((await fap.ListAsync(site, today.Year, false, 1, ct)).Rows);
        Assert.Equal(3, Assert.Single((await fap.ListAsync(site, today.Year, true, 1, ct)).Rows).Version);
        await Assert.ThrowsAsync<InvalidData>(() => fap.SaveAsync(site, today.Year, correction with { Operation = Guid.NewGuid(), Version = 3 }, ct));
        await fap.ChangeStatusAsync(site, today.Year, archive with { Operation = Guid.NewGuid(), Version = 3, Archived = false }, ct);
        Assert.Equal(4, (await fap.ReadAsync(site, today.Year, ct)).Current.Version);
        Assert.Equal(2.0000m, (await dashboard.ReadAsync(filter, ct)).Fap!.Records.First().Factor);

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var siblingAccess = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var elsewhere = Services(siblingAccess);
        await Assert.ThrowsAsync<MissingRecord>(() => elsewhere.Fap.ReadAsync(site, today.Year, ct));
        Assert.False((await elsewhere.Dashboard.ReadAsync(filter, ct)).Fap!.HasEstablishment);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => elsewhere.Fap.SaveAsync(site, today.Year, correction, ct));

        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        member.Permissions = member.Permissions.Where(value => value != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<AccessDenied>(() => fap.SaveAsync(site, today.Year,
            correction with { Operation = Guid.NewGuid(), Version = 4 }, ct));
        var restricted = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var noFinance = Services(restricted);
        await Assert.ThrowsAsync<AccessDenied>(() => noFinance.Fap.ReadAsync(site, today.Year, ct));
        Assert.Null((await noFinance.Dashboard.ReadAsync(filter, ct)).Fap);
        Assert.DoesNotContain("Fap", JsonSerializer.Serialize(await noFinance.Dashboard.ReadAsync(filter, ct)));
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "sst.fap_corrigir" && row.BranchId == admin.BranchId, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> NewSite(string name) => directory.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = name, Responsible = "Responsável fictício" }, ct);

        (SstFapRecords Fap, SstCompanyDashboard Dashboard) Services(Access actor)
        {
            var audit = new AccessService(db, actor);
            var sites = new SstStructure(db, actor, audit, product);
            var storage = new ArchiveTestStore();
            var verifier = new FileVerification(null, 0, false);
            var keys = new EphemeralDataProtectionProvider();
            var prevention = new SstPrevention(db, actor, audit, product, storage, verifier);
            var inspections = new SstInspections(db, sites, prevention, actor, audit, storage, verifier);
            var agenda = new SstAgenda(db, sites, prevention, inspections, actor, audit);
            var certificates = new SstCertificates(db, actor, audit, sites,
                new(db, actor, audit, sites, new(db, actor, audit, product), storage, verifier, keys), storage, verifier);
            var accidents = new SstAccidents(db, sites, prevention, actor, audit, storage, verifier);
            var registry = new SstFapRecords(db, actor, audit, agenda);
            return (registry, new(db, actor, audit, agenda, certificates, accidents, registry,
                new(db, actor, audit, sites, agenda, keys), new(db, actor, audit, agenda)));
        }
    }
}
