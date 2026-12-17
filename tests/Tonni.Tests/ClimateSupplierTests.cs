using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateSuppliersReconcileSettlementsAndRetainFinancialHistory()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var suppliers = new ClimateSuppliers(db, admin, audit, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var cash = new ClimateCashAccounts(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var name = "Fornecedor fictício " + stamp;
        var edited = "Fornecedor atualizado " + stamp;
        var document = string.Concat(Guid.NewGuid().ToByteArray().Take(11).Select(value => (char)('0' + value % 10)));
        var data = new ClimateSupplierInput(Guid.NewGuid(), 0, name, document, "(31) 3333-5555");
        var supplier = await suppliers.SaveAsync(null, data, ct);
        var alternateSupplier = await suppliers.SaveAsync(null, new(Guid.NewGuid(), 0, "Fornecedor alternativo " + stamp), ct);
        Assert.Equal(supplier, await suppliers.SaveAsync(null, data, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => suppliers.SaveAsync(null, data with { Name = edited }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => suppliers.SaveAsync(null, data with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => suppliers.SaveAsync(null, data with { Operation = Guid.NewGuid(), TaxId = null, Phone = "Inválido" }, ct));
        var byName = await suppliers.DirectoryAsync(stamp, ClimateSuppliers.All, 2, 10, ct);
        Assert.Equal(2, byName.Total);
        Assert.Equal(2, byName.Active);
        Assert.Equal(1, byName.Page);
        Assert.Equal(supplier, Assert.Single((await suppliers.DirectoryAsync(document, null, 1, 30, ct)).Rows).Id);
        Assert.Contains((await suppliers.DirectoryAsync("3333-5555", ClimateSuppliers.Active, 1, 100, ct)).Rows, row => row.Id == supplier);

        var outsideUnit = admin.Units.First(unit => unit.Administrator && unit.BranchId != admin.BranchId);
        var outsideAccess = await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId);
        var outside = new ClimateSuppliers(db, outsideAccess, new(db, outsideAccess), product);
        var foreign = await outside.SaveAsync(null, data with { Operation = Guid.NewGuid() }, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(supplier, ct));
        var denied = new ClimateSuppliers(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.DirectoryAsync(null, null, 1, 30, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => denied.SaveAsync(null, data, ct));

        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var start = new DateOnly(today.Year - 1, 1, 15);
        var expense = new ClimateBillInput(Guid.NewGuid(), null, null, null, ClimateBilling.Expense, "Despesa fictícia " + stamp,
            today, 100m, SupplierId: supplier);
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, expense with { SupplierId = foreign }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, expense with { SupplierId = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, expense with { Kind = ClimateBilling.Income }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, expense with { OrderId = Guid.NewGuid() }, ct));
        var bill = await billing.SaveAsync(null, expense, ct);
        Assert.Equal(bill, await billing.SaveAsync(null, expense, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.SaveAsync(null, expense with { SupplierId = alternateSupplier }, ct));
        var invoice = (await billing.GetAsync(bill, ct)).Bill;
        Assert.Null(invoice.ClientId);
        Assert.Equal(name, invoice.SupplierName);
        Assert.Equal(100m, (await suppliers.ReadAsync(supplier, ct)).Pending);
        Assert.Equal(0m, (await suppliers.ReadAsync(alternateSupplier, ct)).TotalPaid);

        var account = await cash.SaveAsync(null, new(Guid.NewGuid(), 0, "Caixa fornecedor " + stamp, "Caixa físico", null, 0m), ct);
        var first = await billing.PayAsync(bill, new(Guid.NewGuid(), 1, today, 30m, "Pix", null, account), ct);
        var second = await billing.PayAsync(bill, new(Guid.NewGuid(), 2, today, 20m, "Pix", null, account), ct);
        Assert.NotEqual(first, second);
        Assert.Equal(50m, (await suppliers.ReadAsync(supplier, ct)).TotalPaid);
        await billing.ReverseAsync(bill, second, Guid.NewGuid(), 3, "Estorno de teste", ct);
        var afterReverse = await suppliers.ReadAsync(supplier, ct);
        Assert.Equal(30m, afterReverse.TotalPaid);
        Assert.Equal(70m, afterReverse.Pending);
        Assert.Equal(-30m, (await cash.StatementAsync(account, new(null, null), false, ct)).Closing);

        var recurrence = new ClimateRecurrenceInput(Guid.NewGuid(), null, ClimateBilling.Expense, "Despesa recorrente " + stamp, null,
            35m, "Mês", 15, start, start.AddMonths(2), true, SupplierId: supplier);
        var plan = await billing.SaveRecurrenceAsync(null, recurrence, ct);
        await suppliers.SaveAsync(supplier, data with { Name = edited, Version = 1 }, ct);
        var fresh = await billing.SaveAsync(null, expense with { Operation = Guid.NewGuid(), Amount = 25m }, ct);
        Assert.Equal(edited, (await billing.GetAsync(fresh, ct)).Bill.SupplierName);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => suppliers.SetActiveAsync([new(supplier, 2), new(alternateSupplier, 99)], false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => suppliers.SetActiveAsync([new(supplier, 2), new(foreign, 1)], false, ct));
        Assert.True((await suppliers.ReadAsync(supplier, ct)).Active);
        Assert.True((await suppliers.ReadAsync(alternateSupplier, ct)).Active);
        await suppliers.SetActiveAsync([new(supplier, 2), new(alternateSupplier, 1)], false, ct);
        var inactive = await suppliers.DirectoryAsync(stamp, ClimateSuppliers.Inactive, 1, 30, ct);
        Assert.Equal(2, inactive.Inactive);
        Assert.DoesNotContain(await suppliers.EntryChoicesAsync(null, ct), option => option.Id == supplier);
        Assert.Contains(await suppliers.EntryChoicesAsync(supplier, ct), option => option.Id == supplier && !option.Active);
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, expense with { Operation = Guid.NewGuid() }, ct));
        await billing.SaveAsync(fresh, expense with { Version = 1, SupplierId = null, Amount = 27m }, ct);
        await billing.PayAsync(bill, new(Guid.NewGuid(), 4, today, 10m, "Pix", null, account), ct);

        var activePlan = (await billing.RecurrenceAsync(plan, ct)).Plan;
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == activePlan.JobId, ct);
        var automatic = Assert.IsType<Guid>(await billing.ProcessRecurrenceAsync(job, ct));
        var generated = (await billing.GetAsync(automatic, ct)).Bill;
        Assert.Equal(supplier, generated.SupplierId);
        Assert.Equal(name, generated.SupplierName);
        Assert.True(generated.Automatic);
        await billing.CancelAsync(fresh, 2, true, "Despesa de teste cancelada", ct);

        var final = await suppliers.ReadAsync(supplier, ct);
        Assert.Equal(40m, final.TotalPaid);
        Assert.Equal(95m, final.Pending);
        Assert.Equal(3, final.Expenses);
        var filtered = await billing.DirectoryAsync(new(Supplier: supplier), ct);
        var exported = await billing.ReadListAsync(new(Supplier: supplier), true, ct);
        Assert.Equal(3, filtered.Total);
        Assert.Equal(filtered.Rows.Select(row => row.Id), exported.Select(row => row.Id));
        Assert.Equal(name, exported.Single(row => row.Id == bill).SupplierName);
        Assert.Equal(edited, exported.Single(row => row.Id == fresh).SupplierName);
        await suppliers.SetActiveAsync([new(supplier, 3), new(alternateSupplier, 2)], true, ct);
        Assert.Contains(await suppliers.EntryChoicesAsync(null, ct), option => option.Id == supplier && option.Active);
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == supplier && row.ActorId == admin.User.Id
            && row.Action == "clima.fornecedor_arquivar", ct));

        await transaction.RollbackAsync(ct);
    }
}
