using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateQuoteStyleIsCompanyScopedAndFreezesThroughPresentationAndSharing()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var brand = new AppearanceService(db, admin, audit, product, new FileVerification(null, 0, false));
        var settings = new ClimateCompanyIdentity(db, admin, audit, company, brand);
        var work = new WorkService(db, admin, audit, product);
        var commercial = new ClimateCommercial(db, admin, audit, product, work, new(db, admin, audit, work, product), company);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var portal = new ClimatePortal(db, admin, audit, product, company, documents, commercial);
        var client = await company.AddClientAsync(new("Cliente fictício " + Guid.NewGuid().ToString("N")[..8], null, "Rua fictícia", "", ""), ct);
        var assets = new ClimateAssets(db, admin, audit, product);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Unidade de testes", Address = "Rua fictícia, 1" }, ct);
        var due = ClimatePortal.Today.AddDays(2);
        const string color = "#245B9B";
        var companyBrand = (await settings.ReadAsync(ct)).Brand;
        await settings.SaveBrandAsync(companyBrand with { Color = color }, null, false, ct);
        var companyData = (await settings.ReadAsync(ct)).Data;
        await settings.SaveDataAsync(companyData with { Provider = new(Street: "Rua Prestadora Fictícia", City: "Contagem", State: "MG") }, ct);

        var config = await settings.ReadQuoteStyleAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveQuoteStyleAsync(config with { Style = "inválido" }, ct));
        await settings.SaveQuoteStyleAsync(config with { Style = ClimateQuotePresentation.Strong }, ct);
        var dark = await settings.ReadQuoteStyleAsync(ct);
        Assert.Equal(ClimateQuotePresentation.Strong, dark.Style);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settings.SaveQuoteStyleAsync(new(ClimateQuotePresentation.Institutional, dark.Version - 1), ct));

        var quote = await commercial.SaveQuoteAsync(null, new(Guid.NewGuid(), client, null, null, "Orçamento fictício", "Revisão preventiva",
            [new("Serviço", "Limpeza", 1, 100)], 0, 0, due, "Boleto", null, "Nota reservada", null,
            ClimateCommercial.WorkOrderDestination, null, null, false, PlaceId: place), ct);
        var darkLook = new ClimateQuotePresentation(ClimateQuotePresentation.Strong, color);
        var lightLook = new ClimateQuotePresentation(ClimateQuotePresentation.Institutional, color);
        Assert.True(darkLook.Background.LightInk);
        Assert.False(lightLook.Background.LightInk);
        CheckHeader((await commercial.QuotePdfAsync(quote, ct)).Content, darkLook.Background);
        await commercial.DecideAsync(quote, new(1, ClimateCommercial.Presented, null), ct);

        var input = new ClimatePortalInput(Guid.NewGuid(), client, place, ClimatePortal.QuoteOrigin, quote, due);
        var link = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null, input, ct));
        var publicFile = await portal.DownloadAsync(link.Secret, ct);
        var presented = (await portal.AccessAsync(link.Secret, ct)).Presentation!;
        Assert.Equal(darkLook, presented with { ProviderIdentification = null });
        Assert.Contains(presented.ProviderIdentification!, text => text.Contains("Rua Prestadora Fictícia"));
        CheckHeader(publicFile.Content, darkLook.Background);
        Assert.Contains("Rua Prestadora Fictícia", Encoding.Latin1.GetString(publicFile.Content));

        await settings.SaveQuoteStyleAsync(new(ClimateQuotePresentation.Institutional, dark.Version), ct);
        var currentData = (await settings.ReadAsync(ct)).Data;
        await settings.SaveDataAsync(currentData with { Provider = currentData.Provider! with { Street = "Rua Atualizada Fictícia" } }, ct);
        Assert.Equal(presented.ProviderIdentification, (await portal.AccessAsync(link.Secret, ct)).Presentation?.ProviderIdentification);
        Assert.Equal(publicFile.Content, (await portal.DownloadAsync(link.Secret, ct)).Content);
        var quotePdf = (await commercial.QuotePdfAsync(quote, ct)).Content;
        CheckHeader(quotePdf, darkLook.Background);
        Assert.Contains("Rua Prestadora Fictícia", Encoding.Latin1.GetString(quotePdf));
        Assert.DoesNotContain("Rua Atualizada Fictícia", Encoding.Latin1.GetString(quotePdf));

        await commercial.DecideAsync(quote, new(2, ClimateCommercial.Draft, null), ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.AccessAsync(link.Secret, ct));
        CheckHeader((await commercial.QuotePdfAsync(quote, ct)).Content, lightLook.Background);
        await commercial.DecideAsync(quote, new(3, ClimateCommercial.Presented, null), ct);
        var nextLink = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var nextPresentation = (await portal.AccessAsync(nextLink.Secret, ct)).Presentation!;
        Assert.Equal(lightLook, nextPresentation with { ProviderIdentification = null });
        Assert.Contains(nextPresentation.ProviderIdentification!, text => text.Contains("Rua Atualizada Fictícia"));
        var nextPdf = (await portal.DownloadAsync(nextLink.Secret, ct)).Content;
        CheckHeader(nextPdf, lightLook.Background);
        Assert.Contains("Rua Atualizada Fictícia", Encoding.Latin1.GetString(nextPdf));
        Assert.Contains(await db.Audit.AsNoTracking().Where(row => row.EntityId == admin.CompanyId).ToArrayAsync(ct),
            row => row.Action == "clima.orcamento_estilo_configurar");

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianAudit = new AccessService(db, technician);
        var restricted = new ClimateCompanyIdentity(db, technician, technicianAudit, new(db, technician, technicianAudit),
            new(db, technician, technicianAudit, product, new FileVerification(null, 0, false)));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveQuoteStyleAsync(new(ClimateQuotePresentation.Strong, dark.Version), ct));
        await transaction.RollbackAsync(ct);

        static void CheckHeader(byte[] pdf, ReportColor background)
        {
            var content = Encoding.Latin1.GetString(pdf);
            var rgb = FormattableString.Invariant($"{background.Red / 255d:0.####} {background.Green / 255d:0.####} {background.Blue / 255d:0.####}");
            Assert.Contains($"{rgb} rg 39 757 517 57 re f", content);
            Assert.Contains("Orçamento de climatização", content);
            Assert.DoesNotContain("Nota reservada", content);
        }
    }
}
