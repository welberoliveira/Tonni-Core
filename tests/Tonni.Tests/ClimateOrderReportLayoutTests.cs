using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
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
    public async Task ClimateOrderReportReordersSectionsAndPreparesOnlyTheCapturedTestRevision()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var verification = new FileVerification(null, 0, false);
        var identity = new ClimateCompanyIdentity(db, admin, audit, company, new(db, admin, audit, product, verification));
        var protection = new EphemeralDataProtectionProvider();
        var delivery = new ClimateReportDelivery(db, admin, audit, protection, new(true));
        var work = new WorkService(db, admin, audit, product, verification, climateReportDelivery: delivery);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var initial = await identity.ReadOrderReportAsync(ct);
        const string footer = "Rodapé da revisão de teste";
        var sections = initial.Sections!.OrderBy(section => section.Key == ClimateReportLayout.Temperatures ? 0 : 1)
            .Select(section => section.Key switch
            {
                ClimateReportLayout.Identification => section with { Enabled = false },
                ClimateReportLayout.Value => section with { Enabled = true },
                _ => section
            }).ToArray();
        var settings = initial with { Sections = sections, Footer = footer, Automatic = true };
        await Assert.ThrowsAsync<InvalidData>(() => identity.SaveOrderReportAsync(settings with { Sections = [sections[0], .. sections[..^1]] }, ct));
        var example = Encoding.Latin1.GetString(await identity.PreviewOrderReportAsync(settings, ct));
        Assert.Contains("Prévia com dados fictícios", example);
        Assert.DoesNotContain("Mercado Exemplo", example);
        Assert.Contains(footer, example);
        await identity.SaveOrderReportAsync(settings, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => identity.SaveOrderReportAsync(settings, ct));
        var saved = await identity.ReadOrderReportAsync(ct);
        Assert.Equal(ClimateReportLayout.Temperatures, saved.Sections![0].Key);

        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Cliente privado " + stamp, null, "Rua fictícia", "", "relatorio@example.invalid"), ct);
        var assets = new ClimateAssets(db, admin, audit, product);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Unidade fictícia", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala fictícia", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + stamp, Manufacturer = "Marca fictícia",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + stamp,
            Serial = "Série " + stamp, Capacity = 12000 }, ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var iso = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var order = await work.CreateAsync(new("Ordem de relatório " + stamp, client, technician.User.Id, today, equipment), ct);
        using var bitmap = new SKBitmap(80, 50);
        bitmap.Erase(SKColors.White);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = SKColors.Navy }) canvas.DrawRect(18, 15, 43, 18, paint);
        using var picture = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var image = "data:image/png;base64," + Convert.ToBase64String(picture.ToArray());
        var before = await db.Jobs.CountAsync(row => row.Kind == ClimateReportDelivery.JobKind, ct);
        WorkAction? final = null;
        foreach (var (stage, values) in new (string Stage, Dictionary<string, string?> Values)[]
        {
            ("locais", []), ("equipamentos", []), ("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" }),
            ("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Limpeza", ["revisao"] = iso }),
            ("agenda", new() { ["visita"] = iso, ["janela"] = "Manhã" }),
            ("ordens", new() { ["servico"] = "Limpeza e revisão", ["temperatura"] = "21.5" }),
            ("historico", new() { ["conclusao"] = "Concluída" }), ("recebimentos", new() { ["valor"] = "240.00", ["vencimento"] = iso })
        })
        {
            var state = await work.GetAsync(order, false, ct);
            var proof = stage == "ordens" ? image : null;
            final = new WorkAction(Guid.NewGuid(), state.Order.Version, stage, values, proof, proof);
            await work.AdvanceAsync(order, final, false, ct);
        }
        Assert.True((await work.AdvanceAsync(order, final!, false, ct)).Repeated);
        Assert.Equal(before + 1, await db.Jobs.CountAsync(row => row.Kind == ClimateReportDelivery.JobKind, ct));
        var job = await db.Jobs.Where(row => row.Kind == ClimateReportDelivery.JobKind).OrderByDescending(row => row.Available).FirstAsync(ct);
        Assert.DoesNotContain("relatorio@example.invalid", job.Payload);

        await identity.SaveOrderReportAsync(saved with { Footer = "Rodapé da próxima configuração",
            Sections = sections.Select(section => section.Key == ClimateReportLayout.Value ? section with { Enabled = false } : section).ToArray() }, ct);
        var disabled = new ClimateReportDelivery(db, admin, audit, protection, new(false));
        Assert.Null(await disabled.PrepareTestAsync(job, documents, ct));
        var issued = Assert.IsType<Guid>(await delivery.PrepareTestAsync(job, documents, ct));
        var document = await db.IssuedStageDocuments.AsNoTracking().SingleAsync(row => row.Id == issued, ct);
        var pdf = Encoding.Latin1.GetString(document.Content);
        Assert.Contains(footer, pdf);
        Assert.DoesNotContain("Rodapé da próxima configuração", pdf);
        Assert.DoesNotContain("Cliente privado", pdf);
        Assert.Contains("21,5 °C", pdf);
        Assert.Contains("240,00", pdf);
        Assert.Contains("Foto do atendimento", pdf);
        Assert.Contains("Assinatura da visita", pdf);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(pdf, @"/Evidencia\d+ Do").Count);
        Assert.True(pdf.IndexOf("Temperaturas do equipamento", StringComparison.Ordinal) < pdf.IndexOf("Tarefas e fotos por visita", StringComparison.Ordinal));
        Assert.Equal(document.Content, (await documents.DownloadAsync(order, issued, ct)).Content);
        Assert.Contains(await db.Audit.AsNoTracking().Where(row => row.EntityId == order).ToArrayAsync(ct),
            row => row.Action == "clima.relatorio_os_preparado_teste");

        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var techWork = new WorkService(db, tech, techAudit, product);
        var restricted = new StageDocuments(db, techWork, new(db, tech, techAudit, product), tech, techAudit, product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.DownloadAsync(order, issued, ct));
        await transaction.RollbackAsync(ct);
    }
}
