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
    public async Task SstCompanyDashboardReconcilesSourcesByEmployerAndRestrictsClinicalDetails()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, ordinary);
        var audit = new AccessService(db, admin);
        var keys = new EphemeralDataProtectionProvider();
        var structure = new SstStructure(db, admin, audit, product, keys);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var companies = new CompanyService(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var groupName = "Grupo fictício " + stamp;
        var first = await Origin("A", groupName);
        var affiliate = await Origin("B", groupName);
        var excluded = await Origin("C", "Outro grupo " + stamp);
        var monday = new DateOnly(2025, 5, 5);
        var sunday = monday.AddDays(6);
        var morning = new DateTimeOffset(monday.ToDateTime(new TimeOnly(10, 0)), TimeSpan.FromHours(-3)).ToUniversalTime();
        var pendingDay = monday.AddDays(-1);
        var (_, certificates, accidents) = Services(admin);
        var schedules = new SstWorkSchedules(db, admin, audit, structure);
        await schedules.SaveAsync(null, new(Guid.NewGuid(), first.Worker, monday, sunday, [1, 2, 3, 4, 5], ""), ct);
        await schedules.SaveAsync(null, new(Guid.NewGuid(), affiliate.Worker, monday, sunday, [1, 2, 3, 4, 5], ""), ct);
        await schedules.SaveAsync(null, new(Guid.NewGuid(), excluded.Worker, monday, sunday, [1, 2, 3, 4, 5], ""), ct);
        await Leave(first.Worker, monday, monday.AddDays(1), "M54");
        await Leave(first.Worker, monday.AddDays(1), monday.AddDays(2), "Z01");
        await Leave(affiliate.Worker, monday, monday, "Z00");
        await Leave(excluded.Worker, monday, monday.AddDays(1), "S00");

        var primaryAccident = await Accident(first.Site, first.Worker, morning);
        var acceptedCat = await Cat(first.Employer, primaryAccident, IntegrationCatalog.Production, morning);
        db.SstEsocialEventRevisions.Add(new()
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, EventId = acceptedCat, ReviewerId = admin.User.Id,
            Reviewer = "Revisor fictício", Number = 2, Status = SstEsocialEvents.Accepted, Receipt = "REC-RET",
            Updated = morning.AddDays(1)
        });
        db.SstEsocialEventRevisions.Add(new()
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, EventId = acceptedCat, ReviewerId = admin.User.Id,
            Reviewer = "Revisor fictício", Number = 3, Status = SstEsocialEvents.Draft, Updated = morning.AddDays(2)
        });
        (await db.SstEsocialEvents.SingleAsync(row => row.Id == acceptedCat, ct)).CurrentRevision = 3;
        await Cat(first.Employer, primaryAccident, IntegrationCatalog.Testing, morning);
        var otherAccident = await Accident(affiliate.Site, affiliate.Worker, morning.AddHours(1));
        await Cat(affiliate.Employer, otherAccident, IntegrationCatalog.Production, morning, withReceipt: false);
        var excludedAccident = await Accident(excluded.Site, excluded.Worker, morning);
        await Cat(excluded.Employer, excludedAccident, IntegrationCatalog.Production, morning);
        var previousAccident = await Accident(first.Site, first.Worker, morning.AddDays(-2));
        await Cat(first.Employer, previousAccident, IntegrationCatalog.Production,
            new DateTimeOffset(pendingDay.ToDateTime(new TimeOnly(23, 59)), TimeSpan.FromHours(-3)).ToUniversalTime());
        await db.SaveChangesAsync(ct);

        var (dashboard, _, _) = Services(admin);
        var query = new SstCompanyDashboardFilter(groupName, null, null, "datas", monday, sunday);
        var result = await dashboard.ReadAsync(query, ct);
        Assert.Equal((2, 2, 2), (result.Establishments, result.CurrentWorkers, result.Investigations.Sum(row => row.Count)));
        var clinical = Assert.IsType<SstCompanyHealth>(result.Health);
        Assert.Equal((3, 4, 1), (clinical.Absences.Certificates, clinical.Absences.CalendarDays, clinical.AcceptedCats));
        Assert.Equal((10, 4, 40m), (clinical.Absences.WorkDays!.PlannedDays, clinical.Absences.WorkDays.AbsenceDays, clinical.Absences.WorkDays.Rate));
        Assert.Equal(acceptedCat, Assert.Single(clinical.Cats).Id);
        Assert.Equal(morning, Assert.Single(clinical.Cats).FirstAcceptance);
        Assert.DoesNotContain(clinical.Absences.Codes, item => item.Label == "S00");
        Assert.Equal(2, clinical.Absences.Ranking.Count);
        var exact = query with { Employer = first.Employer, Establishment = first.Site };
        var selected = await dashboard.ReadAsync(exact, ct);
        Assert.Equal((1, 1, 2, 3, 1), (selected.Establishments, selected.CurrentWorkers, selected.Health!.Absences.Certificates,
            selected.Health.Absences.CalendarDays, selected.Health.AcceptedCats));
        var pages = await dashboard.ReadAsync(exact with { CatPage = 2 }, ct);
        Assert.Empty(pages.Health!.Cats);
        Assert.Equal(1, pages.Health.AcceptedCats);
        var exposure = Exposure(admin);
        Assert.Null(result.AccidentRates.Frequency);
        Assert.Equal((2, 0), (result.AccidentRates.Establishments, result.AccidentRates.CoveredEstablishments));
        var early = Hours(first.Site, monday, monday.AddDays(2), "2000,00", 2, 1);
        var late = Hours(first.Site, monday.AddDays(3), sunday, "6000", 2, 2);
        var ledger = await exposure.SaveAsync(null, early, ct);
        Assert.Equal(ledger, await exposure.SaveAsync(null, early, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => exposure.SaveAsync(null, early with { Hours = "100" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => exposure.SaveAsync(null, Hours(first.Site, monday.AddDays(2), sunday, "5", 0, 0), ct));
        await Assert.ThrowsAsync<InvalidData>(() => exposure.SaveAsync(null, late with { Hours = "1,234" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => exposure.SaveAsync(null, late with { LostDays = null }, ct));
        await exposure.SaveAsync(null, late, ct);
        var incomplete = (await dashboard.ReadAsync(query, ct)).AccidentRates;
        Assert.Null(incomplete.Frequency);
        Assert.Equal(1, incomplete.CoveredEstablishments);
        var other = Hours(affiliate.Site, monday, sunday, "2000", 0, 0);
        var otherLedger = await exposure.SaveAsync(null, other, ct);
        await exposure.SaveAsync(null, Hours(excluded.Site, monday, sunday, "99999", 666, 666), ct);
        var total = (await dashboard.ReadAsync(query, ct)).AccidentRates;
        Assert.Equal((2, 0, 0, 10000m, 200m), (total.OccupationalCases, total.CommutingCases, total.UnclassifiedCases, total.Hours, total.Frequency));
        Assert.Equal((4L, 3L, 700m), (total.Severity!.LostDays, total.Severity.DebitedDays, total.Severity.Rate));
        var one = (await dashboard.ReadAsync(exact, ct)).AccidentRates;
        Assert.Equal((8000m, 125m, 875m), (one.Hours, one.Frequency, one.Severity!.Rate));
        Assert.Equal(2, one.Selected!.Records.Count);
        Assert.Null((await dashboard.ReadAsync(exact with { From = monday.AddDays(1) }, ct)).AccidentRates.Frequency);

        await Accident(first.Site, first.Worker, morning.AddHours(2), "Trajeto");
        var unclassifiedId = await Accident(first.Site, first.Worker, morning.AddHours(3), null);
        var unclassified = (await dashboard.ReadAsync(exact, ct)).AccidentRates;
        Assert.Equal((1, 1, 1), (unclassified.OccupationalCases, unclassified.CommutingCases, unclassified.UnclassifiedCases));
        Assert.Null(unclassified.Frequency);
        Assert.Null(unclassified.Severity!.Rate);
        var unknown = await db.SstAccidents.SingleAsync(row => row.Id == unclassifiedId, ct);
        await accidents.SaveAsync(unclassifiedId, new(first.Site, first.Worker, null, admin.User.Id,
            unknown.Occurred, unknown.Description, null, unknown.Status, unknown.Version, AccidentType: "Trajeto"), null, ct);

        var corrected = other with { Operation = Guid.NewGuid(), Version = otherLedger.Version, Hours = "0", LostDays = null, DebitedDays = null };
        var revision = await exposure.SaveAsync(otherLedger.Id, corrected, ct);
        var zero = (await dashboard.ReadAsync(query, ct)).AccidentRates;
        Assert.Equal(1, zero.CasesWithoutHours);
        Assert.Null(zero.Frequency);
        Assert.Equal(1, zero.Severity!.MissingSitePeriods);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => exposure.SaveAsync(otherLedger.Id, corrected with { Operation = Guid.NewGuid() }, ct));
        var archived = await exposure.SaveAsync(otherLedger.Id, corrected with { Operation = Guid.NewGuid(), Version = revision.Version, Archived = true }, ct);
        Assert.True((await exposure.ReadAsync(otherLedger.Id, ct)).Current.Archived);
        Assert.Equal(1, (await dashboard.ReadAsync(query, ct)).AccidentRates.CoveredEstablishments);
        await exposure.SaveAsync(otherLedger.Id, other with { Operation = Guid.NewGuid(), Version = archived.Version }, ct);
        Assert.Equal(4, (await exposure.ReadAsync(otherLedger.Id, ct)).History.Count);

        var crossed = await dashboard.ReadAsync(exact with { Establishment = affiliate.Site }, ct);
        Assert.Equal(0, crossed.CurrentWorkers);
        Assert.Empty(crossed.Health!.Cats);
        Assert.Equal(0, crossed.Health.Absences.Certificates);

        var noClinical = await Services(ordinary).Dashboard.ReadAsync(exact, ct);
        Assert.Equal(1, noClinical.CurrentWorkers);
        Assert.Null(noClinical.Health);
        Assert.Equal(125m, noClinical.AccidentRates.Frequency);
        Assert.Null(noClinical.AccidentRates.Severity);
        var operational = Exposure(ordinary);
        Assert.Null((await operational.ReadAsync(ledger.Id, ct)).Current.LostDays);
        await Assert.ThrowsAsync<AccessDenied>(() => operational.SaveAsync(null, early, ct));
        await operational.SaveAsync(ledger.Id, early with
        {
            Operation = Guid.NewGuid(), Version = ledger.Version, Hours = "2500", LostDays = null, DebitedDays = null
        }, ct);
        Assert.Equal(2, (await exposure.ReadAsync(ledger.Id, ct)).Current.LostDays);
        var json = JsonSerializer.Serialize(noClinical);
        Assert.DoesNotContain("Health", json);
        Assert.DoesNotContain("M54", json);

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var outside = await TestWithClinicalGrant(db, await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        var forbidden = await Services(outside).Dashboard.ReadAsync(exact, ct);
        Assert.Equal((0, 0, 0), (forbidden.CurrentWorkers, forbidden.Health!.Absences.Certificates, forbidden.Health.AcceptedCats));
        Assert.DoesNotContain(await Services(outside).Dashboard.SitesAsync(ct), site => site.Id == first.Site);
        await Assert.ThrowsAsync<MissingRecord>(() => Exposure(outside).ReadAsync(ledger.Id, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => Exposure(outside).SaveAsync(ledger.Id, early, ct));
        var noReports = await db.Memberships.SingleAsync(row => row.BranchId == admin.BranchId && row.AccountId == admin.User.Id, ct);
        noReports.Permissions = [Permission.Operations, Permission.Clinical];
        await db.SaveChangesAsync(ct);
        var restricted = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => Services(restricted).Dashboard.ReadAsync(exact, ct));
        await Assert.ThrowsAsync<InvalidData>(() => dashboard.ReadAsync(exact with { From = monday.AddYears(-3) }, ct));
        var longRange = await dashboard.ReadAsync(query with { Period = "vinte-quatro" }, ct);
        Assert.InRange(longRange.Through.DayNumber - longRange.From.DayNumber + 1, 730, 731);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == admin.BranchId && row.Action == "sst.painel_empregador", ct));
        await transaction.RollbackAsync(ct);

        (SstCompanyDashboard Dashboard, SstCertificates Certificates, SstAccidents Accidents) Services(Access actor)
        {
            var log = new AccessService(db, actor);
            var directory = new SstStructure(db, actor, log, product, keys);
            var prevention = new SstPrevention(db, actor, log, product, storage, verifier);
            var inspections = new SstInspections(db, directory, prevention, actor, log, storage, verifier);
            var agenda = new SstAgenda(db, directory, prevention, inspections, actor, log);
            var medical = new SstEncounters(db, actor, log, directory, new(db, actor, log, product), storage, verifier, keys);
            var certificates = new SstCertificates(db, actor, log, directory, medical, storage, verifier);
            var accidents = new SstAccidents(db, directory, prevention, actor, log, storage, verifier);
            return (new(db, actor, log, agenda, certificates, accidents, new(db, actor, log, agenda),
                new(db, actor, log, directory, agenda, keys), new(db, actor, log, agenda)), certificates, accidents);
        }

        async Task<(Guid Employer, Guid Site, Guid Worker)> Origin(string label, string group)
        {
            var employer = await companies.AddClientAsync(new("Empregador " + stamp + " " + label, null, "Rua fictícia", "", "", group), ct);
            var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
                { Parent = employer, Name = "Local " + label, Responsible = "Responsável fictício" }, ct);
            var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operador", Sector = "Setor " + label }, ct);
            var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
                { Parent = site, Role = role, Name = "Pessoa fictícia " + label, Code = stamp + label, Employment = "Próprio" }, ct);
            return (employer, site, worker);
        }

        Task<Guid> Leave(Guid worker, DateOnly start, DateOnly end, string cid) => certificates.SaveAsync(null,
            new(worker, null, "Atestado de afastamento", start, end, start, "Médico fictício", true, cid, null,
                Operation: Guid.NewGuid(), ConfirmRegistration: true), null, ct);

        Task<Guid> Accident(Guid site, Guid worker, DateTimeOffset day, string? type = "Típico") => accidents.SaveAsync(null,
            new(site, worker, null, admin.User.Id, day, "Ocorrência fictícia", null, SstAccidents.Open,
                Operation: Guid.NewGuid(), AccidentType: type), null, ct);

        SstExposureInput Hours(Guid site, DateOnly from, DateOnly to, string hours, int? lost, int? debited) =>
            new(Guid.NewGuid(), admin.CompanyId, admin.BranchId, site, from, to, hours, "Apuração fictícia " + stamp, lost, debited);

        SstExposureRecords Exposure(Access actor)
        {
            var log = new AccessService(db, actor);
            var directory = new SstStructure(db, actor, log, product, keys);
            var prevention = new SstPrevention(db, actor, log, product, storage, verifier);
            var inspections = new SstInspections(db, directory, prevention, actor, log, storage, verifier);
            return new(db, actor, log, new(db, directory, prevention, inspections, actor, log));
        }

        async Task<Guid> Cat(Guid employer, Guid accident, string environment, DateTimeOffset day, bool withReceipt = true)
        {
            var record = new SstEsocialEvent { CompanyId = admin.CompanyId, BranchId = admin.BranchId, EmployerId = employer, SourceId = accident,
                CreatorId = admin.User.Id, OperationId = Guid.NewGuid(), Kind = SstEsocialSources.Accident, Environment = environment,
                Created = day.AddDays(-1) };
            db.SstEsocialEvents.Add(record);
            db.SstEsocialEventRevisions.Add(new()
            {
                CompanyId = admin.CompanyId, BranchId = admin.BranchId, EventId = record.Id, ReviewerId = admin.User.Id,
                Reviewer = "Revisor fictício", Status = SstEsocialEvents.Accepted, Receipt = withReceipt ? "REC-FICTICIO" : "", Updated = day
            });
            await db.SaveChangesAsync(ct);
            return record.Id;
        }
    }
}
