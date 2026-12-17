using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstProjectProductionFreezesTheCompetenceAndLinksOneReceivableAndOnePrivateReport()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var companies = new CompanyService(db, access, audit);
        var structure = new SstStructure(db, access, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var archive = new SstArchive(db, access, audit, structure, storage, verifier);
        var relationships = new SstRelationships(db, structure, access, audit, storage, verifier);
        var production = new SstProjectProduction(db, access, audit, archive);
        var receivables = new WorkshopReceivables(db, access, audit, product);
        var today = SstTrainings.Today;
        var period = SstProjectProduction.PeriodStart(today);
        var label = "Produção fictícia " + Guid.NewGuid().ToString("N")[..8];
        var employer = await companies.AddClientAsync(new(label, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
        { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Pessoa fictícia" }, ct);
        var anotherSite = await structure.SaveAsync(SstStructure.Establishments, null, new()
        { Parent = employer, Name = "Outro estabelecimento fictício", Responsible = "Outra pessoa fictícia" }, ct);
        var input = new SstProjectInput(employer, site, null, label, "Inspeções fictícias", "Pessoa fictícia", period, today.AddDays(60), 450m,
            Operation: Guid.NewGuid());
        var project = await relationships.SaveProjectAsync(null, input, null, ct);
        await Assert.ThrowsAsync<InvalidData>(() => production.PreviewAsync(project, new(Guid.NewGuid(), 1, period), ct));
        await relationships.ChangeProjectAsync(project, new(1, SstRelationships.Current, null), ct);
        var billing = new SstProjectBillingInput(Guid.NewGuid(), today.AddDays(10), 450m);
        await Assert.ThrowsAsync<InvalidData>(() => production.IssueAsync(project, period, billing, ct));
        var draft = new SstProjectProductionInput(Guid.NewGuid(), 2, period);
        var stale = await production.PreviewAsync(project, draft, ct);
        Assert.Equal(0, stale.Snapshot.Inspections);
        async Task AddInspection(Guid location)
        {
            var sequence = await db.SstInspections.Where(row => row.BranchId == access.BranchId).MaxAsync(row => (int?)row.Number, ct) ?? 0;
            db.SstInspections.Add(new SstInspection
            {
                CompanyId = access.CompanyId, BranchId = access.BranchId, EstablishmentId = location, OperationId = Guid.NewGuid(),
                ResponsibleId = access.User.Id, Responsible = "Pessoa fictícia", Number = (ushort)(sequence + 1),
                Kind = "Inspeção fictícia", Location = "Operação de teste", Day = today, Completed = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(ct);
        }
        await AddInspection(site);
        await AddInspection(anotherSite);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => production.RecordAsync(project, new(draft, stale.Fingerprint), ct));
        var preview = await production.PreviewAsync(project, draft, ct);
        Assert.Equal(1, preview.Snapshot.Inspections);
        var close = new SstProjectProductionConfirmation(draft, preview.Fingerprint);
        var competence = await production.RecordAsync(project, close, ct);
        Assert.Equal(competence, await production.RecordAsync(project, close, ct));
        await relationships.SaveProjectAsync(project, input with { Version = 2, MonthlyFee = 500m }, null, ct);
        await AddInspection(site);
        Assert.Equal(1, (await production.ReadAsync(project, period, ct)).Production?.Inspections);
        Assert.Equal(450m, (await production.ReadAsync(project, period, ct)).MonthlyFee);
        await Assert.ThrowsAsync<InvalidData>(() => production.IssueAsync(project, period, billing with { ExpectedAmount = 500m }, ct));
        var title = await production.IssueAsync(project, period, billing, ct);
        Assert.Equal(title, await production.IssueAsync(project, period, billing, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => production.IssueAsync(project, period, billing with { Operation = Guid.NewGuid() }, ct));
        var savedTitle = await receivables.GetAsync(title, ct);
        Assert.Equal(project, savedTitle.Header.SstMonth!.Project);
        Assert.Equal(period, savedTitle.Header.SstMonth.Period);
        Assert.Single(savedTitle.Parts);
        await Assert.ThrowsAsync<InvalidData>(() => receivables.SetScheduleAsync(title, new(1, [new(today.AddDays(9), 450m)]), ct));
        var payment = await receivables.ReceiveAsync(title, new(Guid.NewGuid(), 1, today, 150m, "Pix", label), ct);
        var summary = await production.ListAsync(period, label, false, true, 1, ct);
        Assert.Equal(0, summary.Pending);
        Assert.Equal(300m, summary.Balance);
        Assert.Equal(title, Assert.Single(summary.Rows).Bill!.Id);
        Assert.Equal(150m, Assert.Single(await companies.ReportAsync(today, today, null, false, false, ct)).NetReceipts);

        var published = await production.PublishAsync(project, period, ct);
        Assert.Equal(published, await production.PublishAsync(project, period, ct));
        var document = await archive.DetailAsync(published, ct);
        Assert.False(document.CanEdit);
        Assert.Equal(project, document.Production?.Project);
        var pdf = await archive.FileAsync(published, 1, false, ct);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Bytes));
        Assert.DoesNotContain("450,00", Encoding.Latin1.GetString(pdf.Bytes));
        Assert.NotEmpty((await receivables.ReceiptAsync(title, payment.Id, ct)).Content);

        var membership = await db.Memberships.SingleAsync(row => row.AccountId == access.User.Id && row.BranchId == access.BranchId, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        var operations = await SignIn(db, "admin", access.CompanyId, access.BranchId);
        var operationsAudit = new AccessService(db, operations);
        var operationsArchive = new SstArchive(db, operations, operationsAudit, new(db, operations, operationsAudit, product), storage, verifier);
        var limited = new SstProjectProduction(db, operations, operationsAudit, operationsArchive);
        var limitedView = await limited.ReadAsync(project, period, ct);
        Assert.NotNull(limitedView.Production);
        Assert.Null(limitedView.MonthlyFee);
        Assert.Null(limitedView.Bill);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.ListAsync(period, label, false, true, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => new WorkshopReceivables(db, operations, operationsAudit, product).GetAsync(title, ct));

        var otherBranch = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.Active && unit.BranchId != access.BranchId);
        var other = await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherArchive = new SstArchive(db, other, otherAudit, new(db, other, otherAudit, product), storage, verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => new SstProjectProduction(db, other, otherAudit, otherArchive).ReadAsync(project, period, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherArchive.FileAsync(published, 1, false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => new WorkshopReceivables(db, other, otherAudit, product).GetAsync(title, ct));
    }
}
