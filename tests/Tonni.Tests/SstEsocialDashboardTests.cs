using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task EsocialDashboardCountsCurrentRevisionsWithinProjectEstablishmentAndAuthorizedBranch()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var protection = new EphemeralDataProtectionProvider();
        SstEsocialEvents Service(Access user) => new(db, user, new(db, user), product, new(db, user), new(null), protection, null);
        await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).DashboardAsync(new(), 1, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).DashboardChoicesAsync(ct));
        var admin = await TestWithClinicalGrant(db, ordinary);
        var dashboard = Service(admin);
        var audit = new AccessService(db, admin);
        var companies = new CompanyService(db, admin, audit);
        var structure = new SstStructure(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var from = SstEsocialProfiles.Today.AddDays(-2);
        var through = from.AddDays(1);
        var employer = await companies.AddClientAsync(new("Empregador fictício " + stamp, null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento A " + stamp, Responsible = "Responsável fictício" }, ct);
        var otherSite = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento B " + stamp, Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Setor de teste" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = "Trabalhador fictício", Code = stamp, Employment = "Próprio" }, ct);
        var otherRole = await structure.SaveAsync(SstStructure.Roles, null,
            new() { Parent = otherSite, Name = "Função fictícia B", Sector = "Setor de teste" }, ct);
        var otherWorker = await structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = otherSite, Role = otherRole, Name = "Outro trabalhador fictício", Code = stamp + "B", Employment = "Próprio" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = site, Name = "Grupo fictício", Environment = "Ambiente fictício", Roles = [role], Workers = [worker] }, ct);

        var project = new SstProject { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = employer, EstablishmentId = site,
            OperationId = Guid.NewGuid(), Number = 57620, Name = "Projeto fictício " + stamp, StartsOn = from, EndsOn = through,
            Status = SstRelationships.Current };
        var sources = new SstEsocialSources(db, admin);
        var medical = await CheckMedicalSourceAsync(db, admin, product, sources, employer, site, worker, stamp, from, ct);
        var professional = await db.SstProfessionals.SingleAsync(row => row.Number == 58601 && row.BranchId == admin.BranchId, ct);
        var report = new SstTechnicalReport { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = employer,
            EstablishmentId = site, GroupId = group, WorkerId = worker, ProfessionalId = professional.Id, CreatorId = admin.User.Id, OperationId = Guid.NewGuid(),
            ReferenceDay = from, Kind = SstTechnicalReports.Ppp, Title = "Relatório fictício", Published = 1 };
        SstAccident Accident(Guid establishment, ushort number) => new()
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, EstablishmentId = establishment, WorkerId = establishment == site ? worker : otherWorker,
            InvestigatorId = admin.User.Id, OperationId = Guid.NewGuid(), Number = number, Occurred = ClimateAgenda.At(from, new(10, 0)),
            Status = SstAccidents.Closed
        };
        var accident = Accident(site, 57620);
        var otherAccident = Accident(otherSite, 57621);
        var olderAccident = Accident(site, 57622);
        var absence = new SstCertificate
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, RecorderId = admin.User.Id, OperationId = Guid.NewGuid(),
            WorkerId = worker, EstablishmentId = site, AccidentId = accident.Id, Number = 57620, StartsOn = from, EndsOn = through,
            Status = SstCertificates.Registered, CountsAsAbsence = true
        };
        db.AddRange(project, accident, otherAccident, olderAccident, absence, report);
        await db.SaveChangesAsync(ct);

        SstEsocialEvent Register(string kind, Guid source, DateTimeOffset created, string status, int current = 1, Guid? order = null)
        {
            var record = new SstEsocialEvent
            {
                CompanyId = admin.CompanyId, BranchId = admin.BranchId, EmployerId = employer, CreatorId = admin.User.Id,
                OperationId = Guid.NewGuid(), Kind = kind, SourceId = source, OrderId = order, Environment = IntegrationCatalog.Testing,
                Reference = "Evento fictício " + stamp, Created = created, CurrentRevision = current
            };
            db.Add(record);
            for (var index = 1; index <= current; index++)
                db.Add(new SstEsocialEventRevision
                {
                    CompanyId = admin.CompanyId, BranchId = admin.BranchId, EventId = record.Id, ReviewerId = admin.User.Id,
                    Number = index, Status = index == current ? status : SstEsocialEvents.Draft, Updated = created
                });
            return record;
        }
        var cat = Register(SstEsocialSources.Accident, accident.Id, ClimateAgenda.At(from, TimeOnly.MinValue), SstEsocialEvents.Rejected, 2);
        var aso = Register(SstEsocialSources.Medical, medical.Evidence, ClimateAgenda.At(through, new(23, 59)), SstEsocialEvents.Accepted, order: medical.Order);
        var away = Register(SstEsocialSources.Absence, absence.Id, ClimateAgenda.At(through, new(9, 0)), SstEsocialEvents.Pending);
        var exposure = Register(SstEsocialSources.Exposure, report.Id, ClimateAgenda.At(from, new(11, 0)), SstEsocialEvents.Validated);
        var outsideSite = Register(SstEsocialSources.Accident, otherAccident.Id, ClimateAgenda.At(from, new(9, 0)), SstEsocialEvents.Accepted);
        Register(SstEsocialSources.Accident, olderAccident.Id, ClimateAgenda.At(from.AddDays(-1), new(23, 59)), SstEsocialEvents.Draft);
        await db.SaveChangesAsync(ct);

        var input = new SstEsocialDashboardFilter(Project: project.Id, Search: stamp, From: from.AddDays(-2), Through: through);
        var options = await dashboard.DashboardChoicesAsync(ct);
        Assert.Contains(options.Projects, row => row.Id == project.Id && row.Establishment == site);
        var result = await dashboard.DashboardAsync(input, 1, false, ct);
        Assert.Equal(new[] { aso.Id, away.Id, exposure.Id, cat.Id }, result.Rows.Select(row => row.Id));
        Assert.Equal(4, result.Counts.Sum(row => row.Count));
        Assert.Equal(new SstEsocialDashboardCount(SstEsocialSources.Accident, SstEsocialEvents.Rejected, 1),
            Assert.Single(result.Counts, row => row.Kind == SstEsocialSources.Accident));
        var export = await dashboard.DashboardAsync(input, 1, true, ct);
        Assert.Equal(result.Counts, export.Counts);
        Assert.Empty(export.Rows);
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "sst.esocial_painel_exportar" && row.EntityId == admin.BranchId, ct));
        Assert.Empty((await dashboard.DashboardAsync(input with { Establishment = otherSite }, 1, false, ct)).Rows);
        Assert.Equal(outsideSite.Id, Assert.Single((await dashboard.DashboardAsync(input with { Project = null, Establishment = otherSite }, 1, false, ct)).Rows).Id);
        Assert.Equal(cat.Id, Assert.Single((await dashboard.DashboardAsync(input with { Search = RecordCode.Format(cat.SequenceNumber, SstEsocialEvents.Prefix) }, 1, false, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => dashboard.DashboardAsync(input with { From = through.AddDays(1) }, 1, false, ct));

        var membership = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Reports).ToArray();
        await db.SaveChangesAsync(ct);
        var clinicalOnly = Service(await SignIn(db, "admin", admin.CompanyId, admin.BranchId));
        Assert.DoesNotContain((await clinicalOnly.DashboardAsync(input, 1, false, ct)).Rows, row => row.Id == exposure.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => clinicalOnly.DashboardAsync(input, 1, true, ct));

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outside = await TestWithClinicalGrant(db, await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        var other = Service(outside);
        Assert.DoesNotContain((await other.DashboardChoicesAsync(ct)).Projects, row => row.Id == project.Id);
        await Assert.ThrowsAsync<MissingRecord>(() => other.DashboardAsync(input, 1, false, ct));
        Assert.Empty((await other.DashboardAsync(input with { Project = null }, 1, false, ct)).Rows);
        await transaction.RollbackAsync(ct);
    }
}
