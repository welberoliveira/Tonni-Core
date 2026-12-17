using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopInventoryFiltersLotsAndPreservesTheBrandRecordedInTheConfirmedCount()
    {
        const string brand = "Marca fictícia Alfa";
        const string otherBrand = "Marca fictícia Beta";
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de contagem por marca", "Contagem", ct);
        var actor = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, actor);
        var stock = new WorkshopInventory(db, actor, audit, product);
        var inventory = new WorkshopCounting(db, actor, audit, stock);
        var alphaData = Material("ALFA-P", "Peça", 10, "  " + brand + " ");
        var alpha = await stock.SaveAsync(null, alphaData, ct);
        var beta = await stock.SaveAsync(null, Material("BETA-P", "Peça", 5, otherBrand), ct);
        await stock.SaveAsync(null, Material("ALFA-C", "Consumível", 8, brand), ct);
        var legacy = await stock.SaveAsync(null, Material("ANTERIOR", "Peça", 4, null), ct);
        var archived = await stock.SaveAsync(null, Material("INATIVO", "Peça", 0, "Marca arquivada"), ct);
        await stock.SetActiveAsync(archived, false, 1, ct);
        await Assert.ThrowsAsync<InvalidData>(() => stock.SaveAsync(null, Material("INV", "Peça", 0, new string('B', 101)), ct));

        Assert.Null((await stock.GetAsync(legacy, ct)).Brand);
        Assert.Equal(new[] { brand, otherBrand }, await stock.BrandsAsync(false, ct));
        Assert.Equal("Marca arquivada", Assert.Single(await stock.BrandsAsync(true, ct)));
        Assert.Equal(alpha, Assert.Single(await stock.ListAsync(null, "Peça", false, 1, 25, ct, brand)).Id);
        Assert.Equal(2, (await stock.ListAsync(null, null, false, 1, 25, ct, brand)).Count);
        Assert.Equal("ALFA-P", await inventory.CandidateCodeAsync(alpha, "Peça", brand, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.CandidateCodeAsync(beta, "Peça", brand, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.CandidateCodeAsync(archived, null, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.PreviewAsync([new("BETA-P", 6)], ct, "Peça", brand));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.PreviewAsync([new("ALFA-C", 8)], ct, "Peça", brand));
        Assert.Null(Assert.Single(await inventory.PreviewAsync([new("ANTERIOR", 4)], ct)).Brand);

        var preview = Assert.Single(await inventory.PreviewAsync([new("ALFA-P", 12)], ct, "Peça", brand));
        Assert.Equal((10m, 2m, brand), (preview.Expected, preview.Difference, preview.Brand));
        var request = new WorkshopCountInput(Guid.NewGuid(), "Conferência fictícia", [new(preview.Code, preview.Counted, preview.Version)], "Peça", brand);
        await Assert.ThrowsAsync<InvalidData>(() => inventory.CommitAsync(request with { Brand = otherBrand }, ct));
        var update = alphaData with { OpeningBalance = null, Version = preview.Version, Brand = null };
        await stock.SaveAsync(alpha, update, ct);
        Assert.Equal(brand, (await stock.GetAsync(alpha, ct)).Brand);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.CommitAsync(request, ct));
        var fresh = Assert.Single(await inventory.PreviewAsync([new("ALFA-P", 12)], ct, "Peça", brand));
        var reviewed = request with { Items = [new(fresh.Code, fresh.Counted, fresh.Version)] };
        var confirmed = await inventory.CommitAsync(reviewed, ct);
        Assert.False(confirmed.Repeated);
        Assert.True((await inventory.CommitAsync(reviewed, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.CommitAsync(reviewed with { Brand = null }, ct));
        Assert.Equal(12m, (await stock.GetAsync(alpha, ct)).Balance);
        Assert.Equal(5m, (await stock.GetAsync(beta, ct)).Balance);
        var adjusted = Assert.Single(await stock.HistoryAsync(alpha, 1, 25, ct), row => row.InventoryId == confirmed.Id);
        Assert.Equal(2m, adjusted.Quantity);

        var after = await stock.GetAsync(alpha, ct);
        await stock.SaveAsync(alpha, update with { Version = after.Version, Brand = "" }, ct);
        Assert.Null((await stock.GetAsync(alpha, ct)).Brand);
        Assert.Empty(await stock.ListAsync(null, "Peça", false, 1, 25, ct, brand));
        var snapshot = await inventory.GetAsync(confirmed.Id, ct);
        Assert.Equal(("Peça", brand, 1), (snapshot.Header.Category, snapshot.Header.Brand, snapshot.Header.Adjusted));
        Assert.Equal(brand, Assert.Single(snapshot.Lines).Brand);

        var outside = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideStock = new WorkshopInventory(db, outside, outsideAudit, product);
        var outsideInventory = new WorkshopCounting(db, outside, outsideAudit, outsideStock);
        await Assert.ThrowsAsync<InvalidData>(() => outsideInventory.CandidateCodeAsync(alpha, "Peça", brand, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideInventory.GetAsync(confirmed.Id, ct));

        static WorkshopMaterialInput Material(string code, string category, decimal quantity, string? label) =>
            new(code, "Material fictício " + code, category, "LOTE-" + code, "un", "Estante de teste", null, quantity, Brand: label);
    }
}
