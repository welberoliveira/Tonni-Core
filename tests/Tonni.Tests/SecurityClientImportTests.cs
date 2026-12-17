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
    public async Task SecurityClientImportRevalidatesAndKeepsClientDetailsScopedToEachBranch()
    {
        await using var db = Open("seguranca");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var protection = new EphemeralDataProtectionProvider();
        var matrix = await SignIn(db, "admin");
        var company = new CompanyService(db, matrix, new(db, matrix));
        var branch = await company.AddBranchAsync("Filial fictícia de importação de clientes", "Contagem", ct);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var toLink = "Cliente a vincular " + stamp;
        var toKeep = "Cliente a manter " + stamp;
        var toCreate = "Cliente novo " + stamp;
        var sourceId = await company.AddClientAsync(new(toLink, null, "Endereço da matriz", "Contato da matriz", ""), ct);
        var original = await company.ClientAsync(sourceId, ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var local = new CompanyService(db, admin, new(db, admin));
        var imports = SecurityClientImporter(db, admin, protection);
        Assert.Equal(DirectoryCsvImports.Clients, Assert.Single(imports.Options()).Key);
        Assert.Throws<AccessDenied>(() => imports.Require(DirectoryCsvImports.Equipment));

        var keptClient = await local.AddClientAsync(new(toKeep, null, "Endereço registrado", "Contato registrado", ""), ct);
        async Task<DirectoryImportPreview> Preview(string csv) =>
            await RentalCsvPreviewAsync(imports, DirectoryCsvImports.Clients, csv, ct);
        var duplicate = await Preview("Nome;Endereço;Documento\nPrimeiro;Teste A;000.000.000-00\nSegundo;Teste B;00000000000");
        Assert.Equal(2, duplicate.Errors);
        Assert.Null(duplicate.Token);
        var invalid = await Preview("Nome;Endereço;E-mail\nEndereço inválido;;email-inválido");
        Assert.Equal(2, Assert.Single(invalid.Rows).Line);
        Assert.Null(invalid.Token);

        var csv = $"Nome;Endereço;Contato;E-mail\r\n{toLink};Rua da filial;Recepção;filial@example.invalid\r\n"
            + $"{toKeep};Outro endereço;Outro contato;\r\n{toCreate};Rua fictícia;Equipe;\r\n";
        var draft = await Preview(csv);
        Assert.Equal((1, 1, 1, 0), (draft.Created, draft.Linked, draft.Kept, draft.Errors));
        Assert.Empty(await local.ClientsAsync(toCreate, 0, 10, ct));
        Assert.Empty((await imports.ListAsync(null, 1, ct)).Items);

        var existing = await local.ClientAsync(keptClient, ct);
        await local.EditClientAsync(keptClient, new(toKeep, null, existing.Address, "Contato alterado antes da confirmação", ""),
            existing.Version, existing.CompanyVersion, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => imports.ConfirmAsync(draft.Token, ct));
        Assert.Empty(await local.ClientsAsync(toCreate, 0, 10, ct));

        var preview = await Preview(csv);
        var batch = await imports.ConfirmAsync(preview.Token, ct);
        Assert.Matches("^IM[0-9]{3}$", batch.Code);
        Assert.Equal(batch.Id, (await imports.ConfirmAsync(preview.Token, ct)).Id);
        var linked = await local.ClientAsync(batch.Rows![0].Record, ct);
        Assert.Equal(original.Id, linked.Id);
        Assert.NotEqual(original.LocalId, linked.LocalId);
        Assert.Equal("Rua da filial", linked.Address);
        Assert.Equal("Endereço da matriz", await db.ClientUnits.Where(row => row.Id == sourceId).Select(row => row.Address).SingleAsync(ct));
        Assert.Equal(keptClient, batch.Rows[1].Record);
        Assert.Equal("Contato alterado antes da confirmação", (await local.ClientAsync(keptClient, ct)).Contact);
        Assert.Equal(toCreate, (await local.ClientAsync(batch.Rows[2].Record, ct)).Name);
        Assert.Equal(batch.Rows, (await imports.ReadAsync(batch.Id, ct)).Rows);

        var workbook = Workbook(["Nome", "Endereço", "Documento", "Contato"],
            ["Cliente XLSX " + stamp, "Rua fictícia da planilha", "01000000000", "Equipe fictícia"]);
        await using var stream = new MemoryStream(workbook);
        var excel = await imports.PreviewAsync(DirectoryCsvImports.Clients, new("clientes.xlsx", stream, stream.Length), ct);
        Assert.Equal(1, excel.Created);
        var excelBatch = await imports.ConfirmAsync(excel.Token, ct);
        Assert.Equal("01000000000", (await local.ClientAsync(Assert.Single(excelBatch.Rows!).Record, ct)).Document);

        var matrixAccess = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var other = SecurityClientImporter(db, matrixAccess, protection);
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReadAsync(batch.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.ConfirmAsync(preview.Token, ct));
        await transaction.RollbackAsync(ct);
    }

    private static DirectoryCsvImports SecurityClientImporter(TonniDb db, Access access, IDataProtectionProvider protection)
    {
        var product = Products.Find("seguranca")!;
        var audit = new AccessService(db, access);
        return new(db, access, audit, product,
            new(db, access, audit, product, new(db, access, audit, product), new(null, 0, false)),
            new(db, access, audit), new(db, access, audit, product), protection);
    }
}
