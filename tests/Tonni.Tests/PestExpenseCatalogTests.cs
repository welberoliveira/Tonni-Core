using System.Data;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PestExpenseCatalogKeepsSupplierAndCategorySnapshotsAndFiltersTheSameInstallments()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        using var storage = new S3ObjectStore("http://127.0.0.1:1", "teste", "teste", "teste");
        var verifier = new FileVerification(null, 0, false);
        var catalog = new PestExpenseCatalog(db, admin, audit, product);
        var expenses = new PestExpenses(db, admin, audit, product, storage, verifier);
        const string suppliers = PestExpenseCatalog.Suppliers;
        const string categories = PestExpenseCatalog.Categories;
        var now = WorkshopPayables.Today;
        var tag = Guid.NewGuid().ToString("N")[..10];
        var supplierInput = new PestExpenseReferenceInput(Guid.NewGuid(), 0, "Fornecedor fictício " + tag, Phone: "(31) 0000-0000", Email: "fornecedor@example.invalid");
        var categoryInput = new PestExpenseReferenceInput(Guid.NewGuid(), 0, "Insumos fictícios " + tag);
        var supplier = await catalog.SaveAsync(suppliers, null, supplierInput, ct);
        var category = await catalog.SaveAsync(categories, null, categoryInput, ct);
        Assert.Equal(supplier, await catalog.SaveAsync(suppliers, null, supplierInput, ct));
        Assert.Equal(category, await catalog.SaveAsync(categories, null, categoryInput, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.SaveAsync(categories, null, categoryInput with { Name = "Outro nome" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(categories, null, categoryInput with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal(supplier, Assert.Single((await catalog.ListAsync(suppliers, tag, false, 1, ct)).Rows).Id);
        Assert.Equal(category, Assert.Single((await catalog.ListAsync(categories, tag, false, 1, ct)).Rows).Id);
        var install = db.Database.GenerateCreateScript();
        Assert.Contains("dedetizacao_manejo_despesa_fornecedor_fk", install);
        Assert.Contains("dedetizacao_manejo_despesa_categoria_fk", install);

        var legacy = new PestExpenseInput(Guid.NewGuid(), "Conta a pagar", "Favorecido antigo", "Despesa de teste " + tag, null,
            now, now, 30m, null, null);
        var legacyId = await expenses.SaveAsync(null, legacy, null, ct);
        var currentInput = legacy with { Operation = Guid.NewGuid(), Payee = null, SupplierId = supplier, CategoryId = category,
            Amount = 70m, Parts = [new(now, 30m), new(now.AddDays(4), 40m)] };
        var id = await expenses.SaveAsync(null, currentInput, null, ct);
        var initial = (await expenses.DetailAsync(id, ct)).Row;
        Assert.Equal((supplier, category, supplierInput.Name, categoryInput.Name), (initial.SupplierId!.Value, initial.CategoryId!.Value, initial.Payee, initial.CategoryName));
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SaveAsync(null, currentInput with { Operation = Guid.NewGuid(), Kind = PestExpenses.Commission }, null, ct));

        await catalog.SaveAsync(suppliers, supplier, supplierInput with { Version = 1, Name = "Fornecedor renomeado " + tag }, ct);
        await catalog.SaveAsync(categories, category, categoryInput with { Version = 1, Name = "Categoria renomeada " + tag }, ct);
        await catalog.SetActiveAsync(suppliers, supplier, 2, false, ct);
        await catalog.SetActiveAsync(categories, category, 2, false, ct);
        Assert.DoesNotContain(await catalog.OptionsAsync(suppliers, false, null, ct), row => row.Id == supplier);
        Assert.DoesNotContain(await catalog.OptionsAsync(categories, false, null, ct), row => row.Id == category);
        Assert.Contains(await catalog.OptionsAsync(categories, false, category, ct), row => row.Id == category && !row.Active);
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SaveAsync(null, currentInput with { Operation = Guid.NewGuid() }, null, ct));

        var edit = currentInput with { Operation = Guid.NewGuid(), Version = initial.Version, SupplierId = null, CategoryId = null,
            Description = "Despesa revisada " + tag };
        await expenses.SaveAsync(id, edit, null, ct);
        var historic = (await expenses.DetailAsync(id, ct)).Row;
        Assert.Equal((initial.SupplierId, initial.CategoryId, initial.Payee, initial.CategoryName),
            (historic.SupplierId, historic.CategoryId, historic.Payee, historic.CategoryName));
        var onlyLinked = new PestExpenseFilter(tag, null, null, now, now.AddDays(5), null, null, supplier, category);
        var listed = await expenses.ListAsync(onlyLinked, 1, false, ct);
        var exported = await expenses.ListAsync(onlyLinked, 1, true, ct);
        Assert.Equal((70m, 0m, 70m), (listed.Amount, listed.Paid, listed.Balance));
        Assert.Equal(listed.Rows.ToArray(), exported.Rows.ToArray());
        Assert.Equal(new[] { 1, 2 }, listed.Rows.Select(row => row.PartNumber).ToArray());
        Assert.All(listed.Rows, row => Assert.Equal(categoryInput.Name, row.CategoryName));
        var unlinked = await expenses.ListAsync(onlyLinked with { CategoryId = Guid.Empty, SupplierId = Guid.Empty }, 1, false, ct);
        Assert.Equal(legacyId, Assert.Single(unlinked.Rows).Id);

        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.SetActiveAsync(categories, category, 2, true, ct));
        await catalog.SetActiveAsync(categories, category, 3, true, ct);
        await catalog.SetActiveAsync(suppliers, supplier, 3, true, ct);
        var newId = await expenses.SaveAsync(null, currentInput with { Operation = Guid.NewGuid() }, null, ct);
        Assert.Equal("Categoria renomeada " + tag, (await expenses.DetailAsync(newId, ct)).Row.CategoryName);
        await expenses.SaveAsync(newId, currentInput with { Version = 1, SupplierId = Guid.Empty, CategoryId = Guid.Empty,
            Payee = "Favorecido avulso" }, null, ct);
        var detached = (await expenses.DetailAsync(newId, ct)).Row;
        Assert.Equal((null, null, "Favorecido avulso"), (detached.SupplierId, detached.CategoryId, detached.Payee));

        var other = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Active);
        var outsider = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsideAudit = new AccessService(db, outsider);
        var outsideCatalog = new PestExpenseCatalog(db, outsider, outsideAudit, product);
        var outsideExpenses = new PestExpenses(db, outsider, outsideAudit, product, storage, verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideCatalog.ReadAsync(suppliers, supplier, ct));
        Assert.Empty((await outsideExpenses.ListAsync(onlyLinked, 1, true, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => outsideExpenses.SaveAsync(null, currentInput with { Operation = Guid.NewGuid() }, null, ct));
        var outsideCategory = await outsideCatalog.SaveAsync(categories, null, categoryInput with { Operation = Guid.NewGuid() }, ct);
        var foreignKey = await Assert.ThrowsAsync<MySqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dedetizacao_manejo_despesa SET category_id={outsideCategory} WHERE id={id}", ct));
        Assert.Equal(1452, foreignKey.Number);

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var restricted = new PestExpenseCatalog(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveAsync(suppliers, null, supplierInput, ct));
        await transaction.RollbackAsync(ct);
    }
}
