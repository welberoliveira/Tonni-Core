using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstPpeOtherMaterialsFlowFromPurchasingToTheScopedSheetAndKeepTheDeliveryClassification()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var today = SstPpe.Today;
        var tag = Guid.NewGuid().ToString("N")[..8];
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var service = new SstPpe(db, structure, admin, audit);
        var protection = new EphemeralDataProtectionProvider();
        var signatures = new SstPpeSignatures(db, admin, audit, new(db, admin, audit, protection, product), protection, product);
        var sheets = new SstPpeSheets(service, new(db, admin, audit, structure, new ArchiveTestStore(), new(null, 0, false)), signatures);
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + tag, null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Local fictício " + tag, Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = "Trabalhador fictício", Code = tag, Employment = SstStructure.DirectEmployment }, ct);
        var shirtInput = new SstPpeLotInput("Camiseta de uniforme " + tag, null, "U-" + tag, null);
        var gloveInput = new SstPpeLotInput("Luva de proteção " + tag, "12345", "L-" + tag, null);
        var accessories = new SstPpeLotInput("Acessório classificado " + tag, "", "A-" + tag, null, IsPpe: true);

        await Assert.ThrowsAsync<InvalidData>(() => service.SaveLotAsync(null, gloveInput with { IsPpe = false }, ct));
        var shirt = await service.SaveLotAsync(null, shirtInput, ct);
        var glove = await service.SaveLotAsync(null, gloveInput, ct);
        var chosenPpe = await service.SaveLotAsync(null, accessories, ct);
        Assert.False((await service.LotAsync(shirt, ct)).Record.IsPpe);
        Assert.True((await service.LotAsync(glove, ct)).Record.IsPpe);
        Assert.True((await service.LotAsync(chosenPpe, ct)).Record.IsPpe);
        Assert.Equal(shirt, Assert.Single(await service.LotsAsync(tag, false, 1, ct, SstPpe.OtherMaterials)).Id);
        Assert.Equal(2, (await service.LotsAsync(tag, false, 1, ct, SstPpe.PpeMaterials)).Count);

        var purchase = await service.SavePurchaseAsync(null, new(Guid.NewGuid(), 0, "Fornecedor fictício", tag, today, null, null,
            [new(shirtInput.Name, null, 5, 16m)]), ct);
        var item = Assert.Single((await service.PurchaseAsync(purchase, ct)).Items);
        Assert.Equal("", item.Approval);
        var deliveryOfPurchase = await service.ReceivePurchaseAsync(purchase, new(Guid.NewGuid(), 1, today, "NF fictícia", [new(item.Id, shirt, 5)]), ct);
        Assert.Contains("Sem CA", Encoding.Latin1.GetString((await service.PurchaseReceiptPdfAsync(purchase, deliveryOfPurchase, ct)).Content));
        await service.MoveStockAsync(glove, new(5, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        await service.MoveStockAsync(chosenPpe, new(5, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var given = new SstPpeDeliveryInput(worker, shirt, 1, today, null, true, "Trabalhador fictício");
        var otherDelivery = await service.SaveDeliveryAsync(null, given, ct);
        var ppeDelivery = await service.SaveDeliveryAsync(null, given with { Lot = glove }, ct);
        var chosenDelivery = await service.SaveDeliveryAsync(null, given with { Lot = chosenPpe }, ct);
        await service.SaveDeliveryAsync(null, given with { Confirm = false }, ct);

        var all = new SstPpeSheet(site, [worker], false, default, today, today);
        var other = all with { Material = SstPpe.OtherMaterials };
        var onlyPpe = all with { Material = SstPpe.PpeMaterials };
        Assert.Equal(3, (await sheets.PreviewAsync(all, false, ct)).Deliveries.Count);
        Assert.Equal(otherDelivery, Assert.Single((await sheets.PreviewAsync(other, false, ct)).Deliveries).Id);
        Assert.Equal(new[] { ppeDelivery, chosenDelivery }.Order(),
            (await sheets.PreviewAsync(onlyPpe, false, ct)).Deliveries.Select(row => row.Id).Order());
        var text = Encoding.Latin1.GetString((await sheets.PdfAsync(other, false, ct)).Content);
        Assert.Contains("Camiseta de uniforme", text);
        Assert.Contains("Outro material", text);
        Assert.DoesNotContain("Luva de proteção", text);
        await Assert.ThrowsAsync<InvalidData>(() => sheets.PdfAsync(all with { Material = "inválido" }, false, ct));

        var savedLot = (await service.LotAsync(shirt, ct)).Record;
        await service.SaveLotAsync(shirt, shirtInput with { Version = savedLot.Version, IsPpe = true }, ct);
        Assert.Empty(await service.LotsAsync(tag, false, 1, ct, SstPpe.OtherMaterials));
        var revisedDelivery = await service.SaveDeliveryAsync(null, given, ct);
        Assert.Equal(otherDelivery, Assert.Single((await sheets.PreviewAsync(other, false, ct)).Deliveries).Id);
        Assert.Contains((await sheets.PreviewAsync(onlyPpe, false, ct)).Deliveries, row => row.Id == revisedDelivery);
        Assert.Equal(3, (await service.LotAsync(shirt, ct)).Record.Balance);

        await tx.RollbackAsync(ct);
    }
}
