using System.Data;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstGroupWorkbookCreatesScopedGroupsAndRisksAfterAValidPreview()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var product = Products.Find("sst")!;
        var structure = new SstStructure(db, admin, audit, product);
        var prevention = new SstPrevention(db, admin, audit, product, new ArchiveTestStore(), new(null, 0, false));
        var protection = new EphemeralDataProtectionProvider();
        var imports = new SstGroupImports(db, structure, prevention, admin, audit, protection);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + tag, null, "Endereço fictício", "", ""), ct);
        var first = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = client, Name = "Primeiro estabelecimento", Responsible = "Responsável fictício" }, ct);
        var second = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = client, Name = "Segundo estabelecimento", Responsible = "Responsável fictício" }, ct);
        var role = new SstStructureInput { Parent = first, Sector = "Operação", Name = "Operador" };
        var firstRole = await structure.SaveAsync(SstStructure.Roles, null, role, ct);
        var group = "Grupo fictício " + tag;

        byte[] MakeWorkbook(string certificate = "00123", bool formula = false) => GroupWorkbook(
            [
                [[group, "Operação", "Operador"]],
                [[group, "Sala técnica"], [group, "Área complementar"]],
                [[group, "Ruído", "Físico", "A-12", "Exposição fictícia", "1", "2", "EPI", "Protetor", certificate],
                 [group, "Ruído", "Físico", "A-12", "Exposição fictícia", "1", "2", "EPC", "Barreira", ""]]
            ], formula);
        async Task<SstGroupImportPreview> Preview(byte[] content)
        {
            using var stream = new MemoryStream(content);
            return await imports.PreviewAsync([first, second], new("ghe.xlsx", stream, content.Length), ct);
        }

        var missing = await Preview(MakeWorkbook());
        Assert.Null(missing.Token);
        Assert.Contains(missing.Lines, row => row.Item == "Segundo estabelecimento" && row.Error is not null && row.Error.Contains("função"));
        await structure.SaveAsync(SstStructure.Roles, null, role with { Parent = second }, ct);
        var invalid = await Preview(MakeWorkbook("inválido"));
        Assert.Null(invalid.Token);
        Assert.Contains(invalid.Lines, row => row.Error?.Contains("CA numérico") == true);
        var invalidFormula = await Preview(MakeWorkbook(formula: true));
        Assert.Null(invalidFormula.Token);
        Assert.Contains(invalidFormula.Lines, row => row.Error?.Contains("fórmulas") == true);
        var open = await Preview(MakeWorkbook());
        Assert.NotNull(open.Token);
        Assert.Equal(2, open.Risks);
        Assert.False(await db.SstGroups.AnyAsync(row => row.Name == group, ct));
        var savedRole = await structure.GetAsync(SstStructure.Roles, firstRole, ct);
        await structure.SaveAsync(SstStructure.Roles, firstRole, savedRole.Form with { Notes = "Revisada desde a prévia" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => imports.ConfirmAsync(open.Token, ct));
        Assert.False(await db.SstGroups.AnyAsync(row => row.Name == group, ct));
        open = await Preview(MakeWorkbook());
        var receipt = await imports.ConfirmAsync(open.Token, ct);
        Assert.Matches("^IG[0-9]{3}$", receipt.Code);
        Assert.Equal(2, receipt.Items.Count);
        Assert.Equal(receipt.Id, (await imports.ConfirmAsync(open.Token, ct)).Id);
        Assert.Equal(receipt.Id, (await imports.ReadAsync(receipt.Id, ct)).Id);
        Assert.Contains(await imports.ListAsync(1, ct), item => item.Id == receipt.Id);
        Assert.Equal(2, await db.SstGroups.CountAsync(row => row.Name == group, ct));
        foreach (var entry in receipt.Items)
        {
            var savedGroup = await structure.GetAsync(SstStructure.Groups, entry.Id, ct);
            Assert.Equal("Sala técnica", savedGroup.Form.Environment);
            Assert.Equal("Área complementar", savedGroup.Form.AdditionalEnvironments);
            Assert.Single(savedGroup.Form.Roles!);
            var risk = await db.SstRisks.SingleAsync(row => row.GroupId == entry.Id, ct);
            Assert.Equal("Referência A-12 · Exposição fictícia", risk.Exposure);
            Assert.Equal("EPI · CA 00123 · Protetor\nEPC · Barreira", risk.Control);
        }
        var duplicate = await Preview(MakeWorkbook());
        Assert.Null(duplicate.Token);
        Assert.Contains(duplicate.Lines, row => row.Error?.Contains("Já existe um GHE") == true);
        await tx.RollbackAsync(ct);
    }

    private static byte[] GroupWorkbook(string[][][] data, bool formula)
    {
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace document = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace package = "http://schemas.openxmlformats.org/package/2006/relationships";
        var tabs = SstGroupSheet.Tabs.Select((tab, index) => (Tab: tab, Number: index + 1)).ToArray();
        using var result = new MemoryStream();
        using (var zip = new ZipArchive(result, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Write(string path, XElement xml)
            {
                using var target = zip.CreateEntry(path).Open();
                xml.Save(target);
            }
            Write("xl/workbook.xml", new(main + "workbook", new XElement(main + "sheets",
                tabs.Select(tab => new XElement(main + "sheet", new XAttribute("name", tab.Tab.Name), new XAttribute(document + "id", $"rId{tab.Number}"))))));
            Write("xl/_rels/workbook.xml.rels", new(package + "Relationships", tabs.Select(tab => new XElement(package + "Relationship",
                new XAttribute("Id", $"rId{tab.Number}"), new XAttribute("Type", document.NamespaceName + "/worksheet"),
                new XAttribute("Target", $"worksheets/sheet{tab.Number}.xml")))));
            foreach (var (tab, number) in tabs)
            {
                var rows = data[number - 1].Prepend(tab.Columns.ToArray()).Select((line, index) => new XElement(main + "row",
                    new XAttribute("r", index + 1), line.Select((value, column) => formula && number == 3 && index == 1 && column == 5
                        ? new XElement(main + "c", new XElement(main + "f", "2-1"))
                        : new XElement(main + "c", new XAttribute("t", "inlineStr"), new XElement(main + "is", new XElement(main + "t", value))))));
                Write($"xl/worksheets/sheet{number}.xml", new(main + "worksheet", new XElement(main + "sheetData", rows)));
            }
        }
        return result.ToArray();
    }
}
