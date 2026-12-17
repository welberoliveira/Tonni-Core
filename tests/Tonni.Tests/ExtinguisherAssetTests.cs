using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExtinguisherAssetFollowsTheClientThroughIntakeHistoryAndValidity()
    {
        var product = Products.Find("extintores")!;
        using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var catalog = new CatalogService(db, admin, audit, product);
        var assets = new ExtinguisherAssets(db, admin, audit, catalog, product);
        var company = new CompanyService(db, admin, audit);
        var validity = new ExtinguisherValidity(db, admin, audit, product);
        var work = new WorkService(db, admin, audit, product);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var stamp = "QA-EXT-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var client = await company.AddClientAsync(new(stamp + " Cliente fictício", null, "Rua fictícia", "", ""), ct);
        var stranger = await company.AddClientAsync(new(stamp + " Segundo cliente", null, "Rua fictícia", "", ""), ct);
        var legacy = await catalog.CreateAsync(new(stamp, "Extintor fictício anterior", "Sala técnica", null, null), ct);
        var original = await assets.FindAsync(legacy, ct);
        Assert.Null(original.Client);
        Assert.Null(original.FireClass);
        Assert.Null(original.SealNumber);
        var input = new ExtinguisherAssetInput(stamp, client, "Corredor térreo", "Pó ABC", "6 kg", "Fabricante fictício", today.AddDays(4),
            "QR-" + stamp, "Ficha técnica fictícia.", 1, "A, B e C", "LAC-" + stamp);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(legacy, input with { SealNumber = "LAC\n200" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(legacy, input with { FireClass = new string('a', 61) }, ct));
        Assert.Equal(legacy, await assets.SaveAsync(legacy, input, ct));
        Assert.Equal("Pó ABC · 6 kg", (await catalog.GetAsync(legacy, ct)).Name);
        Assert.Equal(legacy, Assert.Single(await assets.ListAsync(input.QrReference, client, "Pó ABC", false, 1, 25, ct)).Id);
        Assert.Equal(legacy, Assert.Single(await assets.ListAsync(input.SealNumber, client, "Pó ABC", false, 1, 25, ct)).Id);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(null, input with { Serial = stamp + "-B" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(legacy, input, ct));
        var range = new ValidityFilter(null, stamp, today, 30, "todos", Alert: legacy);
        var baseline = await validity.ReadAsync(range, 1, 25, false, ct);
        Assert.Equal(today.AddDays(4), Assert.Single(baseline.Rows).NextReview);
        Assert.Null(baseline.Alert!.OrderId);
        Assert.Equal(1, baseline.Metrics.WithinSeven);
        var query = new WorkshopQueries(product, admin, validity, new(db, admin, audit, product), work);
        var found = await query.RunAsync(new("Quais extintores vencem?", Search: stamp), ct);
        Assert.Equal($"/cadastros?id={legacy:D}", Assert.Single(Assert.Single(found.Sections).Rows).Path);
        var inspectionsOnly = await query.RunAsync(new("Quais extintores foram inspecionados?", Search: stamp), ct);
        Assert.Empty(Assert.Single(inspectionsOnly.Sections).Rows);

        var incorrect = await work.CreateAsync(new(stamp + " Ordem de outro cliente", stranger, null, today), ct);
        var order = await work.CreateAsync(new(stamp + " Ordem de recebimento", client, null, today), ct);
        var receipt = new Dictionary<string, string?> { ["ponto"] = input.Site!, ["data"] = Iso(today), ["origem"] = "Balcão",
            ["responsavel_entrada"] = "Recepção fictícia", ["equipamentos"] = stamp };
        await Assert.ThrowsAsync<InvalidData>(() => Advance(incorrect, "recebimentos", receipt));
        await Assert.ThrowsAsync<InvalidData>(() => Advance(order, "recebimentos", new() { ["extintor"] = stamp, ["ponto"] = input.Site, ["data"] = Iso(today) }));
        await Advance(order, "recebimentos", receipt);
        Assert.True((await assets.FindAsync(legacy, ct)).InWorkshop);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(legacy, input with { ClientUnitId = stranger, Version = 2 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SetActiveAsync(legacy, false, 2, ct));
        await Advance(order, "lotes", []);
        var date = today.AddDays(15);
        await Advance(order, "inspecoes", new()
        {
            [$"inspecao_{legacy:N}_lacre"] = "Sim", [$"inspecao_{legacy:N}_visual"] = "Adequada",
            [$"inspecao_{legacy:N}_manometro"] = "Não se aplica", [$"inspecao_{legacy:N}_resultado"] = "Aprovado",
            [$"inspecao_{legacy:N}_revisao"] = Iso(date)
        });
        var detail = await assets.DetailsAsync(legacy, ct);
        Assert.Equal(date, detail.Asset.NextReview);
        Assert.Equal(today.AddDays(4), detail.Asset.InitialReview);
        Assert.Equal("A, B e C", detail.Asset.FireClass);
        Assert.Equal(input.SealNumber, detail.Asset.SealNumber);
        Assert.Equal(order, Assert.Single(detail.Visits).OrderId);
        Assert.Equal("Aprovado", detail.Visits[0].Inspection);
        var inspected = await validity.ReadAsync(range, 1, 25, false, ct);
        Assert.Equal(order, Assert.Single(inspected.Rows).OrderId);
        Assert.Equal(date, inspected.Alert!.NextReview);
        Assert.NotNull(inspected.Alert.InspectionEventId);
        Assert.Equal(0, inspected.Metrics.WithinSeven);

        await assets.SaveAsync(legacy, input with { Version = detail.Asset.Version, FireClass = null, SealNumber = null }, ct);
        var preserved = await assets.FindAsync(legacy, ct);
        Assert.Equal(input.FireClass, preserved.FireClass);
        Assert.Equal(input.SealNumber, preserved.SealNumber);
        await assets.SaveAsync(legacy, input with { Version = preserved.Version, SealNumber = "" }, ct);
        Assert.Null((await assets.FindAsync(legacy, ct)).SealNumber);
        Assert.Equal("Aprovado", Assert.Single((await assets.DetailsAsync(legacy, ct)).Visits).Inspection);

        var branch = admin.Units.First(row => row.Active && row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var other = new ExtinguisherAssets(db, outside, outsideAudit, new(db, outside, outsideAudit, product), product);
        Assert.Empty(await other.ListAsync(stamp, null, null, false, 1, 25, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.DetailsAsync(legacy, ct));
        await Assert.ThrowsAsync<InvalidData>(() => other.SaveAsync(null, input, ct));
        await tx.RollbackAsync(ct);

        async Task<WorkResult> Advance(Guid orderId, string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(orderId, false, ct);
            return await work.AdvanceAsync(orderId, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
        static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
