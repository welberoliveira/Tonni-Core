using System.IO.Compression;
using System.Text;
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
    public async Task ClimateImportPreservesBranchLinksAndRechecksTheReviewedPlan()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var assets = new ClimateAssets(db, admin, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var reader = new ClimateMediaReader(null, "", null, new(null, 0, false));
        var service = new ClimateAssetImports(db, assets, new(db, admin, audit), admin, audit, protection, reader);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customer = "Cliente fictício " + suffix;
        var code = "QA" + suffix.ToUpperInvariant();
        var manufacturer = "Fabricante " + suffix;
        var first = $"""
            Cliente: {customer}
            Local: Unidade de demonstração
            Endereço: Rua fictícia, 100
            Ambiente: Sala técnica
            Uso: Escritório
            Área m²: 18,5
            Ocupação: 4
            Fabricante: {manufacturer}
            Modelo: Modelo Alfa
            Tipo: Split
            Capacidade: 12.000 BTU/h
            Refrigerante: R32
            Código: {code}1
            Série: EQ01
            """;
        var second = first.Replace(code + "1", code + "2").Replace("EQ01", "EQ02");
        var preview = await service.PreviewAsync(new(), ClimateAssetImports.Text, "Levantamento de demonstração", first + "\n\n" + second, null, false, ct);
        Assert.Equal(0, preview.Errors);
        Assert.Equal(2, preview.Lines.Length);
        Assert.All(preview.Lines, row => Assert.Contains("Cadastrar equipamento", row.Action));
        Assert.False(await db.Catalog.AnyAsync(row => row.Code == code + "1", ct));
        var duplicate = await service.PreviewAsync(new(), ClimateAssetImports.Text, null, first + "\n\n" + first, null, false, ct);
        Assert.Null(duplicate.Token);
        Assert.Equal(2, duplicate.Errors);
        var receipt = await service.ConfirmAsync(preview.Token, ct);
        var resent = await service.ConfirmAsync(preview.Token, ct);
        Assert.Equal(receipt.Id, resent.Id);
        Assert.Equal(receipt.Created, resent.Created);
        Assert.Equal(6, receipt.CreatedRecords);
        Assert.Equal(2, receipt.Results!.Length);
        Assert.Equal(receipt.Results[0].Place, receipt.Results[1].Place);
        Assert.Equal(receipt.Results[0].Room, receipt.Results[1].Room);
        Assert.Equal(receipt.Results[0].Model, receipt.Results[1].Model);
        var snapshot = await assets.SnapshotAsync(receipt.Results[0].Equipment!.Value, ct);
        Assert.Equal(12000, snapshot.Capacity);
        Assert.Equal(18.5m, snapshot.Area);
        Assert.Equal(customer, snapshot.Client);
        Assert.Equal("Rua fictícia, 100", snapshot.Address);
        Assert.Equal(receipt.Id, (await service.ReadAsync(receipt.Id, ct)).Id);

        var active = new ClimateImportContext(Client: snapshot.ClientUnitId, Place: snapshot.PlaceId, Room: snapshot.RoomId);
        var workbook = Workbook(["Fabricante", "Modelo", "Código", "Série", "Data de instalação"],
            [manufacturer, "Modelo Alfa", code + "3", "000012", "45000"]);
        using var xlsx = new MemoryStream(workbook);
        var spreadsheet = await service.PreviewAsync(active, ClimateAssetImports.Sheet, null, null, new("validacao.xlsx", xlsx, workbook.Length), false, ct);
        Assert.Equal(0, spreadsheet.Errors);
        var currentRoom = await assets.GetAsync("ambientes", snapshot.RoomId, ct);
        await assets.SaveAsync("ambientes", snapshot.RoomId, currentRoom.Form with { Notes = "Dados revisados após a prévia" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ConfirmAsync(spreadsheet.Token, ct));
        var fixedSheet = await service.PreviewAsync(active, ClimateAssetImports.Sheet, "Planilha corrigida", spreadsheet.ReviewText, null, true, ct);
        Assert.Equal(0, fixedSheet.Errors);
        var fromWorkbook = await service.ConfirmAsync(fixedSheet.Token, ct);
        Assert.Equal(1, fromWorkbook.CreatedRecords);
        var asset = await assets.SnapshotAsync(Assert.Single(fromWorkbook.Results!).Equipment!.Value, ct);
        Assert.Equal("000012", asset.Serial);
        Assert.Equal(new DateOnly(1899, 12, 30).AddDays(45000), asset.InstalledOn);
        Assert.Equal("Dados revisados após a prévia", asset.PmocNotes);

        var legacy = new CatalogItem { CompanyId = admin.CompanyId, BranchId = admin.BranchId, Code = code + "4",
            Name = "Equipamento anterior de demonstração", Detail = "Histórico já existente" };
        db.Catalog.Add(legacy);
        await db.SaveChangesAsync(ct);
        var csv = Encoding.UTF8.GetBytes("Fabricante;Modelo;Código;Série\r\n" + manufacturer + ";Modelo Alfa;" + code + "4;EQ04\r\n");
        using var csvStream = new MemoryStream(csv);
        var link = await service.PreviewAsync(active, ClimateAssetImports.Sheet, null, null, new("cadastro.csv", csvStream, csv.Length), false, ct);
        Assert.Contains("Vincular equipamento", Assert.Single(link.Lines).Action);
        var linked = await service.ConfirmAsync(link.Token, ct);
        Assert.Equal(legacy.Id, Assert.Single(linked.Results!).Equipment);
        Assert.Equal("Histórico já existente", (await assets.GetAsync("equipamentos", legacy.Id, ct)).Form.Notes);
        Assert.Equal(1, linked.LinkedRecords);

        var customKind = "Câmara modular " + suffix;
        var type = await assets.SaveAsync(ClimateAssets.EquipmentTypes, null, new() { Name = customKind }, ct);
        var customText = first.Replace("Modelo Alfa", "Modelo de tipo novo")
            .Replace("Tipo: Split", "Tipo: " + customKind).Replace(code + "1", code + "5").Replace("EQ01", "EQ05");
        var customPlan = await service.PreviewAsync(active, ClimateAssetImports.Text, null, customText, null, false, ct);
        Assert.Equal(0, customPlan.Errors);
        await assets.SetActiveAsync(ClimateAssets.EquipmentTypes, type, false, 1, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ConfirmAsync(customPlan.Token, ct));
        await assets.SetActiveAsync(ClimateAssets.EquipmentTypes, type, true, 2, ct);
        var restored = await service.PreviewAsync(active, ClimateAssetImports.Text, null, customText, null, false, ct);
        var custom = Assert.Single((await service.ConfirmAsync(restored.Token, ct)).Results!);
        Assert.Equal(type, (await assets.GetAsync("modelos-equipamentos", custom.Model!.Value, ct)).Form.EquipmentTypeId);

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Can(Permission.Operations));
        var outsideAccess = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var outsideAudit = new AccessService(db, outsideAccess);
        var outside = new ClimateAssetImports(db, new(db, outsideAccess, outsideAudit, product), new(db, outsideAccess, outsideAudit),
            outsideAccess, outsideAudit, protection, reader);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ConfirmAsync(preview.Token, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(receipt.Id, ct));
        await Assert.ThrowsAsync<InvalidData>(() => outside.PreviewAsync(active, ClimateAssetImports.Text, null, first, null, false, ct));
        await tx.RollbackAsync(ct);
    }

    private static byte[] Workbook(string[] headers, string[] values)
    {
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace doc = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace packages = "http://schemas.openxmlformats.org/package/2006/relationships";
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true))
        {
            void Write(string path, XElement value)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(value.ToString(SaveOptions.DisableFormatting));
            }
            XElement Row(int index, string[] cells) => new(main + "row", new XAttribute("r", index), cells.Select((value, column) =>
                index == 2 && column == 4
                    ? new XElement(main + "c", new XElement(main + "v", value))
                    : new XElement(main + "c", new XAttribute("t", "inlineStr"), new XElement(main + "is", new XElement(main + "t", value)))));
            Write("xl/workbook.xml", new(main + "workbook", new XElement(main + "sheets", new XElement(main + "sheet", new XAttribute(doc + "id", "rId1")))));
            Write("xl/_rels/workbook.xml.rels", new(packages + "Relationships", new XElement(packages + "Relationship",
                new XAttribute("Id", "rId1"), new XAttribute("Type", doc.NamespaceName + "/worksheet"), new XAttribute("Target", "worksheets/sheet1.xml"))));
            Write("xl/worksheets/sheet1.xml", new(main + "worksheet", new XElement(main + "sheetData", Row(1, headers), Row(2, values))));
        }
        return data.ToArray();
    }
}
