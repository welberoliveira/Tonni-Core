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
    public async Task ExtinguisherValiditySummaryMatchesTheFullFilteredListAndKeepsExportAggregated()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var unit = admin.Unit;
        var other = admin.Units.First(item => item.CompanyId == unit.CompanyId && item.BranchId != unit.BranchId && item.Administrator);
        var stamp = "QA-VD-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var reference = new DateOnly(2030, 6, 10);
        await SeedAsync(admin, reference);
        var report = Validity(admin);
        var filter = new ValidityFilter(unit.BranchId, stamp, reference, 10, "todos");
        var page = await report.ReadAsync(filter, 2, 1, false, ct);
        var summary = await report.SummaryAsync(filter, ct);
        Assert.Single(page.Rows);
        Assert.Equal(new(1, 2, 1, 1), summary.Totals);
        Assert.Equal(page.Totals, summary.Totals);
        Assert.Equal(page.Total, summary.Totals.Total);
        Assert.Equal(reference.AddDays(10), summary.WindowEnd);
        Assert.True(summary.HasSearch);
        Assert.Equal((unit.Branch, unit.Company), (summary.BranchName, summary.CompanyName));

        var today = await report.SummaryAsync(filter with { Days = 0 }, ct);
        Assert.Equal(new(1, 1, 2, 1), today.Totals);
        var overdue = await report.SummaryAsync(filter with { Status = "vencidos" }, ct);
        Assert.Equal(new(1, 0, 0, 0), overdue.Totals);
        var selected = filter with { From = reference, To = reference.AddDays(10) };
        Assert.Equal(new(0, 2, 0, 0), (await report.SummaryAsync(selected, ct)).Totals);
        Assert.Equal(new(0, 0, 0, 0), (await report.SummaryAsync(filter with { Search = stamp + "-AUSENTE" }, ct)).Totals);
        await Assert.ThrowsAsync<InvalidData>(() => report.SummaryAsync(filter with { From = reference, To = reference.AddDays(-1) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => report.SummaryPdfAsync(filter with { Reference = DateOnly.MaxValue, Days = 1 }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => report.SummaryPdfAsync(filter with { Branch = Guid.NewGuid() }, ct));

        var pdf = Encoding.Latin1.GetString(await report.SummaryPdfAsync(selected, ct));
        Assert.StartsWith("%PDF-", pdf);
        Assert.Contains("Resumo de validades de extintores", pdf);
        Assert.Contains("Total de extintores: 2", pdf);
        Assert.Contains("A vencer no intervalo: 2", pdf);
        Assert.Contains("Busca por equipamento ou cliente aplicada", pdf);
        Assert.DoesNotContain(stamp, pdf);
        Assert.DoesNotContain("Local protegido fictício", pdf);
        Assert.True(await db.Audit.AnyAsync(row => row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId
            && row.ActorId == admin.User.Id && row.Action == "oficina.validade_resumo_exportar", ct));

        var sibling = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        Assert.Equal(new(0, 0, 0, 0), (await Validity(sibling).SummaryAsync(filter with { Branch = other.BranchId }, ct)).Totals);
        technician = await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId);
        var limited = Validity(technician);
        Assert.Equal(new(0, 0, 0, 0), (await limited.SummaryAsync(filter, ct)).Totals);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.SummaryPdfAsync(filter with { Branch = other.BranchId }, ct));
        await tx.RollbackAsync(ct);

        ExtinguisherValidity Validity(Access actor) => new(db, actor, new(db, actor), product);
        async Task SeedAsync(Access actor, DateOnly date)
        {
            var audit = new AccessService(db, actor);
            var client = await new CompanyService(db, actor, audit).AddClientAsync(new(stamp + " Cliente reservado", null, "Rua fictícia", "", ""), ct);
            var assets = new ExtinguisherAssets(db, actor, audit, new(db, actor, audit, product), product);
            DateOnly?[] deadlines = [date.AddDays(-1), date, date.AddDays(10), date.AddDays(11), null];
            for (var index = 0; index < deadlines.Length; index++)
                await assets.SaveAsync(null, new($"{stamp}-{index + 1}", client, "Local protegido fictício", "Pó ABC", "6 kg",
                    "Fabricante fictício", deadlines[index], null, null), ct);
        }
    }
}
