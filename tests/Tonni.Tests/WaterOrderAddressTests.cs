using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterOrderAddressUsesTheCurrentOrderClientAndASelectableAddressInItsBranch()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var company = new CompanyService(db, access, audit);
        var directory = new ClientDirectory(db, access, audit);
        var today = WaterPricing.Today;
        var code = "QA-END-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var employer = await company.AddClientAsync(new(code, null, "Sede fictícia", "Contato fictício", ""), ct);
        var otherClient = await company.AddClientAsync(new(code + " outro cliente", null, "Outra sede fictícia", "Outro contato fictício", ""), ct);
        var item = await new CatalogService(db, access, audit, product).CreateAsync(new(code, "Galão fictício", null, 5, 20m), ct);
        var order = await work.CreateAsync(new(code, employer, access.User.Id, today), ct);
        await Assert.ThrowsAsync<AccessDenied>(() => work.WaterAddressClientAsync(order, false, ct));
        await work.AdvanceAsync(order, new(Guid.NewGuid(), 1, "produtos", new()
        {
            ["produto"] = code, ["preco"] = "0", ["disponivel"] = "0"
        }), false, ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.WaterAddressClientAsync(order, false, ct));
        await new WaterPricing(db, access, audit, product).SaveAsync(null, new(item, "Centro", today, "18", "25", "20", "5"), ct);
        Assert.Equal(employer, await work.WaterAddressClientAsync(order, true, ct));
        Assert.Empty((await work.WaterOrderContextAsync(order, ct)).Addresses);
        var address = new AddressInput(employer, "Entrega fictícia", null, "Rua fictícia", "11", "Centro", "Belo Horizonte", "MG");
        var saved = await directory.SaveAddressAsync(null, address, ct);
        var unrelated = await directory.SaveAddressAsync(null, address with { ClientId = otherClient }, ct);
        Assert.Equal(saved, Assert.Single((await work.WaterOrderContextAsync(order, ct)).Addresses).Id);
        var fields = new Dictionary<string, string?>
        {
            ["quantidade"] = "2", ["endereco_pedido"] = unrelated.ToString("D"), ["modalidade"] = WaterOrderFields.Exchange,
            ["canal"] = WaterOrderFields.Channels[0], ["pagamento_previsto"] = WaterOrderFields.Payments[0]
        };
        await Assert.ThrowsAsync<InvalidData>(() => work.PreviewWaterOrderAsync(order, 2, fields, ct));
        fields["endereco_pedido"] = saved.ToString("D");
        Assert.Equal(41m, (await work.PreviewWaterOrderAsync(order, 2, fields, ct)).Amounts.Total);
        var otherBranch = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.Active && unit.BranchId != access.BranchId);
        var outside = await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId);
        var otherWork = new WorkService(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherWork.WaterAddressClientAsync(order, false, ct));
    }
}
