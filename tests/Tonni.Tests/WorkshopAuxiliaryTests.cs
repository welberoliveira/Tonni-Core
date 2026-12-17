using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopAuxiliaryCatalogFeedsStockCounterAndExpensesWhilePreservingHistory()
    {
        var product = Products.Find("extintores")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var admin = await SignIn(db, "admin");
        var branch = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var audit = new AccessService(db, admin);
        var catalog = new WorkshopAuxiliaries(db, admin, audit);
        var inventory = new WorkshopInventory(db, admin, audit, product);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var payables = new WorkshopPayables(db, admin, audit, product);
        var expenses = new WorkshopExpenses(db, admin, audit, product, payables);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var brand = "Marca QA " + stamp;
        var type = "Tipo QA " + stamp;
        var method = "Voucher QA " + stamp;
        var expense = "Categoria QA " + stamp;
        var brandInput = new WorkshopAuxiliaryInput(Guid.NewGuid(), 0, brand);
        var brandId = await catalog.SaveAsync(WorkshopAuxiliaries.Brands, null, brandInput, ct);
        Assert.Equal(brandId, await catalog.SaveAsync(WorkshopAuxiliaries.Brands, null, brandInput, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.SaveAsync(WorkshopAuxiliaries.ProductTypes, null, brandInput, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(WorkshopAuxiliaries.Brands, null, brandInput with
            { Operation = Guid.NewGuid(), Name = brand.ToUpperInvariant() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(WorkshopAuxiliaries.SaleMethods, null, new(Guid.NewGuid(), 0, "pix"), ct));
        var typeId = await Add(WorkshopAuxiliaries.ProductTypes, type);
        var methodId = await Add(WorkshopAuxiliaries.SaleMethods, method);
        var categoryId = await Add(WorkshopAuxiliaries.ExpenseCategories, expense);
        var registered = await catalog.ReadAsync(WorkshopAuxiliaries.Brands, brandId, ct);
        Assert.Matches("^AX[0-9]{3}$", registered.Code);
        Assert.Equal(brandId, Assert.Single((await catalog.BrowseAsync(WorkshopAuxiliaries.Brands, registered.Code, false, 1, ct)).Rows).Id);

        var lot = new WorkshopMaterialInput("QA-" + stamp, "Material fictício", "Peça", "Lote de teste", "un.", "Oficina", null,
            2m, Brand: brand, ProductType: type);
        var material = await inventory.SaveAsync(null, lot, ct);
        var savedLot = await inventory.GetAsync(material, ct);
        Assert.Equal((brand, type), (savedLot.Brand, savedLot.ProductType));
        Assert.Contains(brand, await inventory.BrandOptionsAsync(ct));
        Assert.Contains(type, await inventory.ProductTypeOptionsAsync(ct));
        Assert.Contains(method, await counter.MethodOptionsAsync(ct));
        var sale = new WorkshopCounterInput(Guid.NewGuid(), null, null, method, null, [new(null, "Serviço fictício", "1", "18")]);
        Assert.Equal(method, (await counter.PreviewAsync(null, sale, ct)).Method);
        var draft = await counter.SaveAsync(null, sale, ct);
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor " + stamp), ct);
        var day = WorkshopPayables.Today;
        var payable = new PayableInput(supplier, null, "Despesa fictícia", null, day, [new(day, 20m)], ExpenseCategory: expense);
        var title = await payables.SaveAsync(null, payable, ct);
        Assert.Equal(expense, (await payables.GetAsync(title, ct)).Header.ExpenseCategory);
        var recurring = new WorkshopExpensePlanInput(Guid.NewGuid(), 0, supplier, "Recorrência fictícia", expense, null, 30m, 1, day, day, false);
        var plan = await expenses.SaveAsync(null, recurring, ct);
        Assert.Contains(expense, await expenses.CategoriesAsync(ct, choices: true));

        await catalog.SaveAsync(WorkshopAuxiliaries.ProductTypes, typeId, new(Guid.Empty, 1, type + " revisado"), ct);
        Assert.Equal(type, (await inventory.GetAsync(material, ct)).ProductType);
        await catalog.SetActiveAsync(WorkshopAuxiliaries.ProductTypes, typeId, false, 2, ct);
        await catalog.SetActiveAsync(WorkshopAuxiliaries.Brands, brandId, false, 1, ct);
        await catalog.SetActiveAsync(WorkshopAuxiliaries.SaleMethods, methodId, false, 1, ct);
        await catalog.SetActiveAsync(WorkshopAuxiliaries.ExpenseCategories, categoryId, false, 1, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.SetActiveAsync(WorkshopAuxiliaries.Brands, brandId, true, 1, ct));
        Assert.DoesNotContain(brand, await inventory.BrandOptionsAsync(ct));
        Assert.DoesNotContain(method, await counter.MethodOptionsAsync(ct));
        Assert.DoesNotContain(expense, await expenses.CategoriesAsync(ct, choices: true));
        Assert.Contains(expense, await expenses.CategoriesAsync(ct));

        await inventory.SaveAsync(material, lot with { OpeningBalance = null, Version = 1, Name = "Lote fictício revisado" }, ct);
        Assert.Equal((brand, type), ((await inventory.GetAsync(material, ct)).Brand, (await inventory.GetAsync(material, ct)).ProductType));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.SaveAsync(null, lot with { Code = "QB-" + stamp, ProductType = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.SaveAsync(null, lot with { Code = "QC-" + stamp, Brand = null, ProductType = type }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => counter.SaveAsync(null, sale with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal(draft, await counter.SaveAsync(null, sale, ct));
        await counter.PostAsync(draft, 1, ct);
        Assert.Equal(method, (await counter.DetailAsync(draft, ct)).Sale.Method);
        await Assert.ThrowsAsync<InvalidData>(() => payables.SaveAsync(null, payable, ct));
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SaveAsync(null, recurring with { Operation = Guid.NewGuid() }, ct));
        var generated = await expenses.GenerateAsync(plan, 1, day, ct);
        Assert.Equal(expense, (await payables.GetAsync(generated, ct)).Header.ExpenseCategory);
        await catalog.SetActiveAsync(WorkshopAuxiliaries.Brands, brandId, true, 2, ct);
        Assert.Contains(brand, await inventory.BrandOptionsAsync(ct));

        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var limited = new WorkshopAuxiliaries(db, tech, new(db, tech));
        Assert.Throws<AccessDenied>(() => limited.Available());
        var sibling = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var outside = new WorkshopAuxiliaries(db, sibling, new(db, sibling));
        Assert.Empty((await outside.BrowseAsync(WorkshopAuxiliaries.Brands, stamp, false, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(WorkshopAuxiliaries.Brands, brandId, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Add(string group, string name) => catalog.SaveAsync(group, null, new(Guid.NewGuid(), 0, name), ct);
    }

    [Fact]
    public async Task WorkshopSellerDirectoryReusesEmployeeIdentityAndSeparatesTheBranchRoster()
    {
        var product = Products.Find("extintores")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var admin = await SignIn(db, "admin");
        var other = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var staff = Staff(admin);
        var text = "Equipe QA " + Guid.NewGuid().ToString("N")[..8];
        var seller = new WorkshopEmployeeInput(Guid.NewGuid(), 0, text + " Alfa", "Vendas", City: "Nova Lima",
            Address: "Rua de teste", Phone: "3133330100", Seller: true);
        var id = await staff.SaveAsync(null, seller, ct);
        var second = await staff.SaveAsync(null, seller with { Operation = Guid.NewGuid(), Name = text + " Beta", City = "Belo Horizonte" }, ct);
        var technician = await staff.SaveAsync(null, seller with { Operation = Guid.NewGuid(), Name = text + " Técnico", Technician = true, Seller = false }, ct);
        Assert.Equal(new[] { second, id }, (await staff.BrowseAsync(text, null, null, false, 1, ct, true, "cidade")).Rows.Select(row => row.Id));
        Assert.Equal(technician, Assert.Single((await staff.BrowseAsync(text, null, null, true, 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<MissingRecord>(() => staff.ReadAsync(technician, ct, true));
        await staff.SaveAsync(id, seller with { Version = 1, Seller = null, Active = false }, ct);
        Assert.True((await staff.ReadAsync(id, ct, true)).Seller);
        Assert.Equal(id, Assert.Single((await staff.BrowseAsync(text, null, "inativos", false, 1, ct, true)).Rows).Id);
        await staff.SaveAsync(id, seller with { Version = 2, Seller = false, Active = true }, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => staff.ReadAsync(id, ct, true));
        Assert.Equal(3, (await staff.BrowseAsync(text, null, null, false, 1, ct)).Rows.Count);
        var outside = Staff(await SignIn(db, "admin", other.CompanyId, other.BranchId));
        Assert.Empty((await outside.BrowseAsync(text, null, null, false, 1, ct, true)).Rows);
        var tech = Staff(await SignIn(db, "tecnico"));
        await Assert.ThrowsAsync<AccessDenied>(() => tech.BrowseAsync(text, null, null, false, 1, ct, true));
        await transaction.RollbackAsync(ct);

        WorkshopEmployees Staff(Access actor) => new(db, actor, new(db, actor), new EphemeralDataProtectionProvider(), product);
    }
}
