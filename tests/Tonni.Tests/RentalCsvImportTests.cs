using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalCsvImportPreviewsEquipmentAndRejectsAChangedOrInvalidBatch()
    {
        await using var db = Open("locacao");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de importação", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var protection = new EphemeralDataProtectionProvider();
        var (service, assets, _, _) = RentalImporter(db, admin, protection);
        var category = "Grupo do lote fictício";
        var sample = $"Nome;Categoria;Patrimônio;Observações\r\nSerra fictícia;{category};0007;\"Manual; conferido\"\r\nFuradeira fictícia;{category};0008;\r\n";
        async Task<DirectoryImportPreview> Preview(string text) => await RentalCsvPreviewAsync(service, DirectoryCsvImports.Equipment, text, ct);

        var duplicate = await Preview($"Patrimônio;Nome;Categoria\r\nabc;Equipamento A;{category}\r\nABC;Equipamento B;{category}\r\n");
        Assert.Equal(2, duplicate.Errors);
        Assert.Null(duplicate.Token);
        var incomplete = await Preview($"Patrimônio;Nome;Categoria\r\n01;Equipamento A;{category}\r\n02;Equipamento B;\r\n");
        Assert.Equal(3, Assert.Single(incomplete.Rows, row => row.Error is not null).Line);
        Assert.Null(incomplete.Token);
        await Assert.ThrowsAsync<InvalidData>(() => Preview("Patrimônio;Nome;Categoria;Coluna a ignorar\n1;Ativo;Grupo;X"));
        var preview = await Preview(sample);
        Assert.Equal(2, preview.Created);
        Assert.Empty(await assets.ListAsync(null, category, null, false, 0, 20, ct));
        var existing = Assert.Single(await assets.SaveAsync(null, new("0007", "Equipamento de origem", category, "Registro original", 1), null, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ConfirmAsync(preview.Token, ct));
        Assert.Single(await assets.ListAsync(null, category, null, false, 0, 20, ct));

        var valid = await Preview(sample);
        Assert.Equal((1, 1), (valid.Created, valid.Kept));
        var receipt = await service.ConfirmAsync(valid.Token, ct);
        Assert.Equal(receipt.Id, (await service.ConfirmAsync(valid.Token, ct)).Id);
        Assert.Matches("^IM[0-9]{3}$", receipt.Code);
        Assert.Equal(existing, receipt.Rows![0].Record);
        Assert.Equal("Registro original", (await assets.GetAsync(existing, ct)).Item.Detail);
        Assert.Equal("0008", (await assets.GetAsync(receipt.Rows[1].Record, ct)).Item.Code);
        Assert.Single((await service.ListAsync(null, 1, ct)).Items);
        Assert.Equal(receipt.Rows, (await service.ReadAsync(receipt.Id, ct)).Rows);

        var directory = new RentalAssetCategories(db, admin, new(db, admin), Products.Find("locacao")!);
        var group = await db.RentalAssetCategories.AsNoTracking().SingleAsync(row => row.BranchId == branch && row.Name == category, ct);
        await directory.SetActiveAsync(group.Id, group.Version, false, ct);
        var archived = await Preview($"Patrimônio;Nome;Categoria\r\n0009;Equipamento novo;{category}\r\n");
        Assert.Null(archived.Token);
        Assert.Contains("arquivada", Assert.Single(archived.Rows).Error);

        var outside = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var (other, _, _, _) = RentalImporter(db, outside, protection);
        await Assert.ThrowsAsync<MissingRecord>(() => other.ConfirmAsync(valid.Token, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReadAsync(receipt.Id, ct));
        var technician = await SignIn(db, "tecnico");
        var (restricted, _, _, _) = RentalImporter(db, technician, protection);
        Assert.Throws<AccessDenied>(() => restricted.Options());
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task RentalCsvImportLinksExistingCustomersAndKeepsSupplierAndContactDetails()
    {
        await using var db = Open("locacao");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var company = new CompanyService(db, matrix, new(db, matrix));
        var branch = await company.AddBranchAsync("Filial fictícia de contatos", "Contagem", ct);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var companyName = "Cliente fictício " + tag;
        var original = await company.AddClientAsync(new(companyName, null, "Endereço da matriz", "Contato anterior", ""), ct);
        var companyClient = await db.ClientUnits.Where(row => row.Id == original).Select(row => row.ClientId).SingleAsync(ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var (imports, _, local, suppliers) = RentalImporter(db, admin, new EphemeralDataProtectionProvider());
        var customers = $"Nome;Endereço;Contato;E-mail\r\n{companyName};Rua da filial;Recepção;local@example.invalid\r\n";
        var clients = await RentalCsvPreviewAsync(imports, DirectoryCsvImports.Clients, customers, ct);
        Assert.Equal(1, clients.Linked);
        var clientBatch = await imports.ConfirmAsync(clients.Token, ct);
        var id = Assert.Single(clientBatch.Rows!).Record;
        Assert.NotEqual(original, id);
        Assert.Equal(companyClient, await db.ClientUnits.Where(row => row.Id == id).Select(row => row.ClientId).SingleAsync(ct));
        Assert.Equal("Rua da filial", (await local.ClientAsync(id, ct)).Address);
        var repeat = await RentalCsvPreviewAsync(imports, DirectoryCsvImports.Clients, customers.Replace("Rua da filial", "Endereço sem efeito"), ct);
        Assert.Equal(1, repeat.Kept);
        Assert.Equal(id, Assert.Single((await imports.ConfirmAsync(repeat.Token, ct)).Rows!).Record);
        Assert.Equal("Rua da filial", (await local.ClientAsync(id, ct)).Address);

        var name = "Fornecedor fictício " + tag;
        var vendor = $"Nome;Telefone;E-mail;Observações\r\n{name};(31) 3000-0000;fornecedor@example.invalid;\"Aceita peças; conferir na entrega\"\r\n";
        Assert.Null((await RentalCsvPreviewAsync(imports, DirectoryCsvImports.Suppliers, vendor.Replace("3000-0000", "inválido"), ct)).Token);
        var valid = await RentalCsvPreviewAsync(imports, DirectoryCsvImports.Suppliers, vendor, ct);
        var supplierBatch = await imports.ConfirmAsync(valid.Token, ct);
        var supplier = await suppliers.GetAsync(Assert.Single(supplierBatch.Rows!).Record, ct);
        Assert.Equal((name, "Aceita peças; conferir na entrega"), (supplier.Name, supplier.Note));
        Assert.Equal(1, (await RentalCsvPreviewAsync(imports, DirectoryCsvImports.Suppliers, vendor, ct)).Kept);
        Assert.Single((await imports.ListAsync(DirectoryCsvImports.Suppliers, 1, ct)).Items);
        Assert.Equal("Endereço da matriz", await db.ClientUnits.Where(row => row.Id == original).Select(row => row.Address).SingleAsync(ct));
        await transaction.RollbackAsync(ct);
    }

    private static (DirectoryCsvImports Service, RentalAssets Assets, CompanyService Company, WorkshopSuppliers Suppliers) RentalImporter(
        TonniDb db, Access access, IDataProtectionProvider protection)
    {
        var product = Products.Find("locacao")!;
        var audit = new AccessService(db, access);
        var company = new CompanyService(db, access, audit);
        var suppliers = new WorkshopSuppliers(db, access, audit, product);
        var assets = new RentalAssets(db, access, audit, product, new(db, access, audit, product), new(null, 0, false));
        return (new(db, access, audit, product, assets, company, suppliers, protection), assets, company, suppliers);
    }

    private static async Task<DirectoryImportPreview> RentalCsvPreviewAsync(DirectoryCsvImports imports, string kind, string text, CancellationToken ct)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return await imports.PreviewAsync(kind, new("ficticio.csv", stream, stream.Length), ct);
    }
}
