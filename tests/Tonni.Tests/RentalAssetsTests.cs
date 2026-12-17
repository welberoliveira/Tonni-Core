using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalAcervoCopiesPrivatePhotoAcrossNewUnitsAndPreservesOldCatalogIdentity()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var catalog = new CatalogService(db, admin, audit, product);
        var verifier = new FileVerification(null, 0, false);
        var assets = new RentalAssets(db, admin, audit, product, catalog, verifier);
        var stamp = "QA-ACERVO-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var category = "Categoria fictícia " + stamp;
        var input = new RentalAssetInput(stamp + "-A", "Gerador fictício", category, "Revisão anotada.", 2, AdditionalCodes: stamp + "-B");
        var legacy = await catalog.CreateAsync(new(stamp + "-LEGADO", "Equipamento legado", "Descrição anterior", null, null), ct);
        Assert.Equal("", (await assets.GetAsync(legacy, ct)).Category);
        Assert.Equal(RentalAssets.Available, (await assets.GetAsync(legacy, ct)).Situation);
        Assert.Equal("Descrição anterior", (await assets.DetailAsync(legacy, ct)).Asset.Item.Detail);
        Assert.Throws<MissingRecord>(() => new RentalAssets(db, admin, audit, Products.Find("extintores")!, catalog, verifier).Require());

        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(null, input with { AdditionalCodes = input.Code.ToLowerInvariant() }, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(null, input with { Quantity = 3 }, null, ct));
        await using var invalid = new MemoryStream(new byte[24]);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(null, input, new("malformada.png", invalid, invalid.Length), ct));
        Assert.Empty(await assets.ListAsync(stamp, category, null, false, 0, 20, ct));

        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aR1kAAAAASUVORK5CYII=");
        await using var upload = new MemoryStream(png);
        var ids = await assets.SaveAsync(null, input, new("equipamento.png", upload, upload.Length), ct);
        Assert.Equal(2, ids.Length);
        Assert.Equal(ids, (await assets.ListAsync(stamp, category, RentalAssets.Available, false, 0, 20, ct)).Select(row => row.Item.Id));
        var available = new RentalAvailability(db, admin, product);
        Assert.Equal(2, (await available.ReadAsync(new(null, category, null, null), ct)).Available);
        Assert.Equal(png, (await assets.PhotoAsync(ids[0], ct)).Content);
        Assert.Equal("image/png", (await assets.PhotoAsync(ids[1], ct)).MediaType);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(null, input with { AdditionalCodes = stamp + "-C" }, null, ct));
        Assert.Empty(await assets.ListAsync(stamp + "-C", null, null, false, 0, 20, ct));

        var update = input with { Quantity = 1, AdditionalCodes = null, Version = 1, Notes = "Revisão atualizada.", RemovePhoto = true };
        await assets.SaveAsync(ids[0], update, null, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(ids[0], update, null, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => assets.PhotoAsync(ids[0], ct));
        Assert.Equal(png, (await assets.PhotoAsync(ids[1], ct)).Content);
        Assert.Contains((await assets.DetailAsync(ids[0], ct)).History, entry => entry.Action == "Ficha atualizada");

        var work = new WorkService(db, admin, audit, product, verifier);
        var shop = new RentalMaintenanceService(db, admin, audit, work, product);
        var today = RentalAvailability.Today;
        var maintenance = await shop.SaveAsync(null, new(Guid.NewGuid(), ids[0], null, "Revisão fictícia", today, today.AddDays(2), admin.User.Id, ""), ct);
        Assert.Equal(RentalAssets.Maintained, (await assets.GetAsync(ids[0], ct)).Situation);
        Assert.Equal(1, (await available.ReadAsync(new(null, category, null, null), ct)).Available);
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SetActiveAsync(ids[0], false, 2, ct));
        await shop.ChangeAsync(maintenance, 1, "liberar", "Conferência concluída", ct);
        Assert.Equal(RentalAssets.Available, (await assets.GetAsync(ids[0], ct)).Situation);
        Assert.Contains((await assets.DetailAsync(ids[0], ct)).History, entry => entry.Maintenance == maintenance && entry.Action == "Manutenção concluída");
        await catalog.SetActiveAsync(ids[0], false, 2, ct);
        Assert.Single(await assets.ListAsync(null, category, null, true, 0, 20, ct));
        Assert.Equal(RentalAssets.Archived, (await assets.GetAsync(ids[0], ct)).Situation);
        await catalog.SetActiveAsync(ids[0], true, 3, ct);

        var branch = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var otherAudit = new AccessService(db, outside);
        var other = new RentalAssets(db, outside, otherAudit, product, new(db, outside, otherAudit, product), verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => other.DetailAsync(ids[1], ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.PhotoAsync(ids[1], ct));
        Assert.Empty(await other.ListAsync(stamp, null, null, false, 0, 20, ct));
        await transaction.RollbackAsync(ct);
    }
}
