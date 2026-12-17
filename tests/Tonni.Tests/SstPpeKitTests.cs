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
    public async Task SstPpeKitsConfirmAllComponentsOnceAndPreserveTheirHistory()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var ppe = new SstPpe(db, structure, admin, audit);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var today = SstPpe.Today;
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + marker, null, "Rua fictícia, 1", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new() { Parent = site, Role = role, Name = "Trabalhador fictício",
            Code = marker, Employment = SstStructure.DirectEmployment }, ct);
        var first = await ppe.SaveLotAsync(null, new("Luvas de teste " + marker, "12345", "A-" + marker, today.AddMonths(2)), ct);
        var second = await ppe.SaveLotAsync(null, new("Óculos de teste " + marker, "54321", "B-" + marker, today.AddMonths(2)), ct);
        var third = await ppe.SaveLotAsync(null, new("Botas de teste " + marker, "54320", "C-" + marker, today.AddMonths(2)), ct);
        await ppe.MoveStockAsync(first, new(8, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        await ppe.MoveStockAsync(second, new(1, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var form = new SstPpeKitInput("Kit fictício " + marker, [new(first, 3), new(second, 2)]);
        await Assert.ThrowsAsync<InvalidData>(() => ppe.SaveKitAsync(null, form with { Items = [new(first, 1), new(first, 4)] }, ct));
        var kit = await ppe.SaveKitAsync(null, form, ct);
        var summary = await ppe.KitAsync(kit, ct);
        Assert.Contains((await ppe.KitsAsync(RecordCode.Format(summary.Record.Number, SstPpe.KitPrefix), false, 1, ct)), row => row.Id == kit);
        Assert.False(summary.Items.Single(row => row.Lot == second).Available);

        var input = new SstPpeKitIssueInput(Guid.NewGuid(), 1, worker, today, "Pessoa fictícia");
        await Assert.ThrowsAsync<InvalidData>(() => ppe.IssueKitAsync(kit, input, ct));
        Assert.Equal(8, (await ppe.LotAsync(first, ct)).Record.Balance);
        Assert.Equal(1, (await ppe.LotAsync(second, ct)).Record.Balance);
        Assert.Empty(await ppe.KitIssuesAsync(kit, 1, ct));
        Assert.Empty(await db.SstPpeDeliveries.AsNoTracking().Where(row => row.WorkerId == worker).ToArrayAsync(ct));
        await ppe.MoveStockAsync(second, new(4, "Entrada complementar fictícia", 2, Guid.NewGuid()), ct);
        var delivered = await ppe.IssueKitAsync(kit, input, ct);
        Assert.Equal(delivered, await ppe.IssueKitAsync(kit, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ppe.IssueKitAsync(kit, input with { Receiver = "Outra pessoa" }, ct));
        Assert.Equal(5, (await ppe.LotAsync(first, ct)).Record.Balance);
        Assert.Equal(3, (await ppe.LotAsync(second, ct)).Record.Balance);
        var history = Assert.Single(await ppe.KitIssuesAsync(kit, 1, ct));
        Assert.Equal("Trabalhador fictício", history.Worker);
        var detail = await ppe.KitIssueAsync(delivered, ct);
        Assert.Equal(2, detail.Deliveries.Count);
        Assert.All(detail.Deliveries, row => Assert.Equal((SstPpe.InUse, worker, site, (Guid?)delivered), (row.Status, row.WorkerId, row.EstablishmentId, row.KitIssueId)));
        var pdf = Encoding.Latin1.GetString((await ppe.KitReceiptAsync(delivered, ct)).Content);
        Assert.StartsWith("%PDF", pdf);
        Assert.Contains("Luvas de teste", pdf);
        Assert.Contains("Óculos de teste", pdf);

        await ppe.SaveKitAsync(kit, form with { Name = "Kit revisado " + marker, Items = [new(third, 1)], Version = 1 }, ct);
        Assert.Equal(third, Assert.Single((await ppe.KitAsync(kit, ct)).Items).Lot);
        Assert.Equal(form.Name, (await ppe.KitIssueAsync(delivered, ct)).Receipt.KitName);
        Assert.Equal(delivered, await ppe.IssueKitAsync(kit, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ppe.IssueKitAsync(kit, input with { Operation = Guid.NewGuid() }, ct));
        await ppe.SetKitActiveAsync(kit, 2, false, ct);
        Assert.Contains(await ppe.KitsAsync(null, true, 1, ct), row => row.Id == kit);
        await ppe.SetKitActiveAsync(kit, 3, true, ct);
        var original = detail.Deliveries.Single(row => row.LotId == first);
        await ppe.CloseAsync(original.Id, new(original.Version, "Devolução fictícia", true), ct);
        Assert.Equal(8, (await ppe.LotAsync(first, ct)).Record.Balance);
        Assert.Equal(SstPpe.Returned, (await ppe.KitIssueAsync(delivered, ct)).Deliveries.Single(row => row.Id == original.Id).Status);

        var another = await db.Branches.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId)
            .Select(row => row.Id).FirstAsync(ct);
        var elsewhere = await SignIn(db, "admin", admin.CompanyId, another);
        var otherAudit = new AccessService(db, elsewhere);
        var otherPpe = new SstPpe(db, new(db, elsewhere, otherAudit, product), elsewhere, otherAudit);
        await Assert.ThrowsAsync<MissingRecord>(() => otherPpe.KitIssueAsync(delivered, ct));
        await Assert.ThrowsAsync<InvalidData>(() => otherPpe.SaveKitAsync(null, form, ct));
        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var techPpe = new SstPpe(db, new(db, tech, techAudit, product), tech, techAudit);
        await Assert.ThrowsAsync<AccessDenied>(() => techPpe.SaveKitAsync(null, form, ct));
        await tx.RollbackAsync(ct);
    }
}
