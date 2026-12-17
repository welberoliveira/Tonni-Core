using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterSupplierDirectoryFindsTheNewFieldsAndKeepsHistoricPurchasesWithinTheirBranch()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var buying = Purchasing(admin, audit);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var firstName = "Fornecedor fictício " + tag;
        var area = "Requalificação " + tag;
        var original = new WaterSupplierInput(firstName, "4831000000", TaxId: "12.abc.345/01de-35", WhatsApp: "(31) 99999-0123", BusinessArea: area);
        var supplier = await buying.SaveSupplierAsync(null, original, ct);
        var read = await buying.SupplierAsync(supplier, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", read.Code);
        Assert.Equal(("12ABC34501DE35", "+5531999990123", area), (read.TaxId, read.WhatsApp, read.BusinessArea));
        Assert.Equal("12.ABC.345/01DE-35", BrazilianTaxDocument.Format(read.TaxId));
        foreach (var term in new[] { read.Code.ToLowerInvariant(), "12.ABC.345/01de-35", "12abc34501de35", "(31) 99999-0123", area, original.Phone! })
        {
            var found = await buying.ListSuppliersAsync(term, false, 1, ct);
            Assert.Equal(supplier, Assert.Single(found.Items).Id);
            Assert.Equal(1, found.Total);
        }

        await Assert.ThrowsAsync<InvalidData>(() => buying.SaveSupplierAsync(supplier, original with { Version = read.Version, TaxId = "12.ABC.345/01DE-36" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => buying.SaveSupplierAsync(supplier, original with { Version = read.Version, WhatsApp = "(31) inválido" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => buying.SaveSupplierAsync(supplier, original with { Version = read.Version, TaxId = "000.000.000-00" }, ct));
        var cpf = await buying.SaveSupplierAsync(null, new("Fornecedor CPF " + tag, null, TaxId: "123.456.789-09"), ct);
        Assert.Equal("12345678909", (await buying.SupplierAsync(cpf, ct)).TaxId);
        var cnpj = await buying.SaveSupplierAsync(null, new("Fornecedor CNPJ " + tag, null, TaxId: "11.222.333/0001-81"), ct);
        Assert.Equal("11222333000181", (await buying.SupplierAsync(cnpj, ct)).TaxId);

        var item = await new CatalogService(db, admin, audit, product).CreateAsync(new(tag, "Item fictício " + tag, null, 4, 20m), ct);
        var purchase = await buying.SavePurchaseAsync(null, new(Guid.NewGuid(), supplier, item, 1, "14", WaterPricing.Today), ct);
        var renamed = firstName + " atualizado";
        await buying.SaveSupplierAsync(supplier, new(renamed, original.Phone, read.Version), ct);
        var updated = await buying.SupplierAsync(supplier, ct);
        Assert.Equal((read.Code, read.TaxId, read.WhatsApp, area), (updated.Code, updated.TaxId, updated.WhatsApp, updated.BusinessArea));
        var before = (await buying.PurchaseAsync(purchase, ct)).Purchase;
        Assert.Equal((supplier, firstName), (before.SupplierId, before.SupplierName));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => buying.SaveSupplierAsync(supplier, new(firstName, null, read.Version), ct));
        await Assert.ThrowsAsync<InvalidData>(() => buying.SetSupplierActiveAsync(supplier, false, updated.Version, ct));
        var receive = new WaterReceiptInput(Guid.NewGuid(), before.Version, WaterPricing.Today);
        var preview = await buying.PreviewReceiptAsync(purchase, receive, ct);
        await buying.ReceiveAsync(purchase, receive with { Confirmation = preview.Signature }, ct);
        await buying.SetSupplierActiveAsync(supplier, false, updated.Version, ct);
        Assert.Empty((await buying.ListSuppliersAsync(read.Code, false, 1, ct)).Items);
        Assert.Equal(supplier, Assert.Single((await buying.ListSuppliersAsync(read.Code, true, 1, ct)).Items).Id);
        Assert.DoesNotContain(await buying.ActiveSuppliersAsync(ct), option => option.Id == supplier);
        await buying.SetSupplierActiveAsync(supplier, true, updated.Version + 1, ct);
        await buying.SaveSupplierAsync(supplier, new(renamed, original.Phone, updated.Version + 2, "", "", ""), ct);
        var cleared = await buying.SupplierAsync(supplier, ct);
        Assert.Equal(read.Code, cleared.Code);
        Assert.Null(cleared.TaxId);
        Assert.Null(cleared.WhatsApp);
        Assert.Null(cleared.BusinessArea);
        Assert.Equal(firstName, (await buying.PurchaseAsync(purchase, ct)).Purchase.SupplierName);
        Assert.Contains(await buying.ActiveSuppliersAsync(ct), option => option.Id == supplier && option.Name == renamed);
        Assert.True(await db.Audit.AsNoTracking().AnyAsync(entry => entry.ActorId == admin.User.Id && entry.EntityId == supplier
            && entry.Action == "agua.fornecedor_consultar" && entry.Detail == null, ct));

        var other = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Active && row.Administrator);
        var otherAdmin = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outside = Purchasing(otherAdmin, new(db, otherAdmin));
        Assert.Equal(0, (await outside.ListSuppliersAsync(read.Code, false, 1, ct)).Total);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.SupplierAsync(supplier, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.SaveSupplierAsync(supplier, new(renamed, "", cleared.Version), ct));
        var technician = await SignIn(db, "tecnico");
        var denied = Purchasing(technician, new(db, technician));
        await Assert.ThrowsAsync<AccessDenied>(() => denied.ListSuppliersAsync(null, false, 1, ct));

        await transaction.RollbackAsync(ct);

        WaterPurchasing Purchasing(Access actor, AccessService author) => new(db, actor, author, new(db, actor, author, product));
    }
}
