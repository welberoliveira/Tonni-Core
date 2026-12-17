using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateRecordedVisitSignaturePreservesTheConfirmedImageThroughMaintenanceReport()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var otherUnit = admin.Units.First(item => item.BranchId != admin.BranchId && item.Can(Permission.Operations));
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var verification = new FileVerification(null, 0, requireScanner: false);
        var visits = new ClimateVisitRegistration(db, admin, audit, product, work, verification);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + suffix, null, "Rua fictícia", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local da visita", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + suffix, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + suffix,
            Serial = "Série " + suffix }, ct);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(-3);
        var input = new RecordedVisitInput(Guid.NewGuid(), client, equipment, day, new(10, 15), "Corretiva", technician.User.Id, null,
            "Limpeza e revisão fictícias", "Produto de teste", "Filtro fictício", "Observação inicial", "22");
        var png = SignatureImage();
        var drawing = PngData(png);
        var blank = PngData(SignatureImage(blank: true));
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, input, [], ct, blank));
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, input, [], ct, "data:image/png;base64,não-é-base64"));
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, input, [new("imagem.png", png, Signature: true)], ct, drawing));
        var eightPhotos = Enumerable.Range(1, 8).Select(index => new RecordedVisitFile($"foto-{index}.png", png)).ToArray();
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, input, eightPhotos, ct, drawing));
        Assert.False(await db.ClimateRecordedVisits.AnyAsync(row => row.Id == input.Operation, ct));

        var order = await visits.SaveAsync(null, input, [new("foto.png", png)], ct, drawing);
        Assert.Equal(order, await visits.SaveAsync(null, input, [new("foto.png", png)], ct, drawing));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => visits.SaveAsync(null, input, [new("foto.png", png)], ct));
        var saved = await visits.DetailAsync(order, ct);
        var signature = Assert.Single(saved.Files, file => file.Signature);
        var downloaded = await visits.FileAsync(order, signature.Id, ct);
        Assert.Equal("assinatura-da-visita.png", downloaded.Name);
        Assert.Equal("image/png", downloaded.MediaType);
        Assert.True(downloaded.Signature);
        Assert.Equal(png, downloaded.Content);
        Assert.Single(await db.Audit.Where(row => row.EntityId == signature.Id && row.Action == "clima.visita_realizada_assinar").ToArrayAsync(ct));

        var edit = input with { Version = saved.Visit.Version, Note = "Observação corrigida" };
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(order, edit, [], ct, drawing));
        await visits.SaveAsync(order, edit, [], ct);
        Assert.Equal(signature.Id, Assert.Single((await visits.DetailAsync(order, ct)).Files, file => file.Signature).Id);
        var unsigned = input with { Operation = Guid.NewGuid(), Technician = admin.User.Id };
        var otherOrder = await visits.SaveAsync(null, unsigned, [], ct);
        Assert.Empty((await visits.DetailAsync(otherOrder, ct)).Files);
        await visits.SaveAsync(otherOrder, unsigned with { Version = 1 }, [new("assinatura-anterior.webp", SignatureImage(format: SKEncodedImageFormat.Webp), true)], ct);
        Assert.Equal("assinatura-anterior.webp", Assert.Single((await visits.DetailAsync(otherOrder, ct)).Files).Name);

        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var fieldAudit = new AccessService(db, technician);
        var fieldWork = new WorkService(db, technician, fieldAudit, product);
        var fieldVisits = new ClimateVisitRegistration(db, technician, fieldAudit, product, fieldWork, verification);
        Assert.Equal(png, (await fieldVisits.FileAsync(order, signature.Id, ct)).Content);
        await Assert.ThrowsAsync<MissingRecord>(() => fieldVisits.DetailAsync(otherOrder, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => fieldVisits.FileAsync(otherOrder, signature.Id, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        foreach (var stage in product.Stages.TakeWhile(item => item.Key != "recebimentos"))
        {
            var current = await work.GetAsync(order, false, ct);
            Assert.Equal(stage.Key, current.Next?.Key);
            Dictionary<string, string?> values = stage.Key switch
            {
                "contratos" => new() { ["contrato"] = "Visita avulsa", ["frequencia"] = "0" },
                "pmoc" => new() { ["responsavel"] = "Equipe fictícia", ["atividade"] = "Revisão e limpeza", ["revisao"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                _ => []
            };
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage.Key, values), false, ct);
        }
        Assert.False((await visits.DetailAsync(order, ct)).MayEdit);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => visits.SaveAsync(order, edit with { Version = saved.Visit.Version + 1 }, [], ct, drawing));
        var overview = await documents.ReadAsync(order, "historico", ct);
        var available = Assert.Single(overview.Options);
        Assert.True(available.CanIssue);
        var command = new StageDocumentInput("relatorio-manutencao", available.Source!.Value);
        var preview = Encoding.Latin1.GetString(await documents.PreviewAsync(order, command, ct));
        Assert.Contains("/Figura Do", preview);
        Assert.Contains("Assinatura da visita", preview);
        Assert.Contains("Prévia", preview);
        var issued = await documents.IssueAsync(order, command, ct);
        var pdf = await documents.DownloadAsync(order, issued.Id, ct);
        var text = Encoding.Latin1.GetString(pdf.Content);
        Assert.Contains("/Figura Do", text);
        Assert.Contains("/Subtype /Image", text);
        Assert.Contains($"Assinatura da visita · {overview.Number}", text);
        Assert.True((await documents.IssueAsync(order, command, ct)).Repeated);
        Assert.Equal(pdf.Content, (await documents.DownloadAsync(order, issued.Id, ct)).Content);

        var outside = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideWork = new WorkService(db, outside, outsideAudit, product);
        var outsideVisits = new ClimateVisitRegistration(db, outside, outsideAudit, product, outsideWork, verification);
        var outsideDocuments = new StageDocuments(db, outsideWork, new(db, outside, outsideAudit, product), outside, outsideAudit, product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideVisits.FileAsync(order, signature.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideDocuments.DownloadAsync(order, issued.Id, ct));
        await transaction.RollbackAsync(ct);

        static string PngData(byte[] bytes) => "data:image/png;base64," + Convert.ToBase64String(bytes);
        static byte[] SignatureImage(bool blank = false, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
        {
            using var bitmap = new SKBitmap(520, 130);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            using var pen = new SKPaint { Color = SKColors.MidnightBlue, StrokeWidth = 3, IsAntialias = true };
            if (!blank)
            {
                canvas.DrawLine(12, 98, 85, 24, pen);
                canvas.DrawLine(85, 24, 130, 101, pen);
                canvas.DrawLine(130, 101, 288, 42, pen);
            }
            using var image = bitmap.Encode(format, 90);
            return image.ToArray();
        }
    }
}
