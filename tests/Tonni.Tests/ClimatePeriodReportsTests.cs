using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimatePeriodReportsFreezeReviewedPdfAndEnforceBranchAssignmentAndFinance()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var tech = await SignIn(db, "tecnico");
        var membership = await db.Memberships.SingleAsync(row => row.AccountId == tech.User.Id && row.BranchId == tech.BranchId, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Finance)
            .Append(Permission.Reports).Distinct(StringComparer.Ordinal).ToArray();
        await db.SaveChangesAsync(ct);
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var reports = new ClimatePeriodReports(db, admin, audit, product, work, company);
        var token = Guid.NewGuid().ToString("N")[..8];
        var start = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(-5);
        var end = start.AddDays(1);
        var client = await company.AddClientAsync(new("Cliente relatório " + token, null, "", "", ""), ct);
        var otherClient = await company.AddClientAsync(new("Outro cliente " + token, null, "", "", ""), ct);
        var first = await CompleteAsync(client, tech.User.Id, start, "Primeira manutenção");
        var second = await CompleteAsync(client, admin.User.Id, end, "Segunda manutenção");
        var early = await CompleteAsync(client, admin.User.Id, start.AddDays(-1), "Fora do período");
        var boundary = await CompleteAsync(client, admin.User.Id, end.AddDays(1), "Após o limite");
        var other = await CompleteAsync(otherClient, admin.User.Id, end, "Cliente diferente");
        var open = await work.CreateAsync(new("Ainda aberta", client, tech.User.Id, end), ct);
        var options = await reports.CandidatesAsync(client, start, end, ct);
        Assert.Equal(new[] { first, second }, options.Rows.Select(row => row.Id));
        Assert.False(options.More);
        Assert.DoesNotContain(options.Rows, row => row.Id == early || row.Id == open || row.Id == other || row.Id == boundary);

        var draft = new ClimatePeriodReportInput(Guid.NewGuid(), client, start, end, "Consolidação " + token,
            [first, second], [ClimateReportLayout.Identification, ClimateReportLayout.Tasks, ClimateReportLayout.Value]);
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(null, draft with { Orders = [first, other] }, ct));
        var id = await reports.SaveAsync(null, draft, ct);
        Assert.Equal(id, await reports.SaveAsync(null, draft, ct));
        var issued = await reports.ReadAsync(id, ct);
        Assert.Equal("Rascunho", issued.Report.Status);
        Assert.Equal(2, issued.Report.OrderCount);
        Assert.Single((await reports.ListAsync(token, false, 1, 30, ct)).Rows);
        var earlier = await reports.PreviewAsync(id, ct);
        var changed = await db.Orders.SingleAsync(row => row.Id == second, ct);
        changed.Title = "Serviço revisado";
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reports.IssueAsync(id, new(earlier.Version, earlier.Digest), ct));

        var preview = await reports.PreviewAsync(id, ct);
        var printable = Encoding.Latin1.GetString(preview.Content);
        Assert.Contains("Primeira manutenção", printable);
        Assert.Contains("Serviço revisado", printable);
        Assert.Contains("225,00", printable);
        Assert.DoesNotContain("Fora do período", printable);
        Assert.DoesNotContain("Cliente diferente", printable);
        await reports.IssueAsync(id, new(preview.Version, preview.Digest), ct);
        await reports.IssueAsync(id, new(preview.Version, preview.Digest), ct);
        changed.Title = "Mudança posterior";
        await db.SaveChangesAsync(ct);
        Assert.Equal(preview.Content, (await reports.DownloadAsync(id, ct)).Content);
        var current = (await reports.ReadAsync(id, ct)).Report;
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(id, draft with { Version = current.Version }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reports.ArchiveAsync(new([new(id, current.Version - 1)], true), ct));
        await reports.ArchiveAsync(new([new(id, current.Version)], true), ct);
        var archive = Assert.Single((await reports.ListAsync(token, true, 1, 30, ct)).Rows);
        Assert.Equal(preview.Content, (await reports.DownloadAsync(id, ct)).Content);
        await reports.ArchiveAsync(new([new(id, archive.Version)], false), ct);

        var another = admin.Units.First(unit => unit.BranchId != admin.BranchId && ClimatePeriodReports.CanRead(unit));
        var branch = await SignIn(db, "admin", another.CompanyId, another.BranchId);
        var branchAudit = new AccessService(db, branch);
        var elsewhere = new ClimatePeriodReports(db, branch, branchAudit, product, new(db, branch, branchAudit, product), new(db, branch, branchAudit));
        await Assert.ThrowsAsync<MissingRecord>(() => elsewhere.DownloadAsync(id, ct));

        var actor = await SignIn(db, "tecnico", tech.CompanyId, tech.BranchId);
        var techAudit = new AccessService(db, actor);
        var own = new ClimatePeriodReports(db, actor, techAudit, product, new(db, actor, techAudit, product), new(db, actor, techAudit));
        Assert.Equal(first, Assert.Single((await own.CandidatesAsync(client, start, end, ct)).Rows).Id);
        await Assert.ThrowsAsync<MissingRecord>(() => own.ReadAsync(id, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => own.SaveAsync(null, draft with { Operation = Guid.NewGuid(), Orders = [first] }, ct));
        var ownId = await own.SaveAsync(null, draft with { Operation = Guid.NewGuid(), Orders = [first], Sections = [ClimateReportLayout.Tasks] }, ct);
        Assert.Equal(first, Assert.Single((await own.ReadAsync(ownId, ct)).Orders).Id);
        Assert.DoesNotContain("Valor do serviço", Encoding.Latin1.GetString((await own.PreviewAsync(ownId, ct)).Content));
        await transaction.RollbackAsync(ct);

        async Task<Guid> CompleteAsync(Guid clientId, Guid assigned, DateOnly day, string title)
        {
            var key = await work.CreateAsync(new(title, clientId, assigned, day), ct);
            var record = await db.Orders.SingleAsync(row => row.Id == key, ct);
            record.Closed = ClimateAgenda.StartOfLocalDay(day);
            record.Step = product.Stages.Length;
            record.Amount = 225m;
            db.WorkEvents.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = key, ActorId = admin.User.Id,
                OperationId = Guid.NewGuid(), Stage = "historico", ResultVersion = record.Version, ResultStep = record.Step,
                ResultCompleted = true, Created = record.Closed.Value, Values = "{\"conclusao\":\"Manutenção concluída.\"}" });
            await db.SaveChangesAsync(ct);
            return key;
        }
    }
}
