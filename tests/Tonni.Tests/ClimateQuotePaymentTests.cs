using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;
using ZXing;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateQuotePaymentProtectsPixAndRevokesSharedCopiesWhenTheKeyChanges()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var protection = new EphemeralDataProtectionProvider();
        var settings = new ClimateQuotePayments(db, admin, audit, product, protection);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var commercial = new ClimateCommercial(db, admin, audit, product, work, new(db, admin, audit, work, product), company, settings);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var portal = new ClimatePortal(db, admin, audit, product, company, documents, commercial, settings);
        var baseline = await settings.SettingsAsync(ct);
        const string key = "pagamentos@example.invalid";
        var input = new ClimatePaymentSettingsInput(baseline.Version, "EMAIL", key, "Empresa Fictícia", "Belo Horizonte", false, null);
        await settings.SaveAsync(input, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settings.SaveAsync(input, ct));
        var saved = await settings.SettingsAsync(ct);
        Assert.Equal("E-mail · ••••alid", saved.MaskedKey);
        Assert.DoesNotContain(key, System.Text.Json.JsonSerializer.Serialize(saved));
        var protectedKey = await db.ClimateQuotePayments.AsNoTracking()
            .Where(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId).Select(row => row.ProtectedKey).SingleAsync(ct);
        Assert.NotNull(protectedKey);
        Assert.DoesNotContain(key, protectedKey);

        var expiry = ClimatePortal.Today.AddDays(3);
        var quote = await commercial.SaveQuoteAsync(null, new(Guid.NewGuid(), fixture.Client, null, fixture.Assets[0],
            "Orçamento Pix " + fixture.Unique, null, [new("Serviço", "Limpeza", 1, 100)], 10, 5, expiry, "Pix",
            null, null, null, ClimateCommercial.WorkOrderDestination, null, null, false), ct);
        Assert.Null((await commercial.QuoteAsync(quote, ct)).Payment);
        await commercial.DecideAsync(quote, new(1, ClimateCommercial.Presented, null), ct);
        var pix = Assert.IsType<ClimatePixOption>((await commercial.QuoteAsync(quote, ct)).Payment!.Pix);
        Assert.Equal(95m, pix.Amount);
        Assert.Contains("br.gov.bcb.pix", pix.Payload);
        Assert.Contains(key, pix.Payload);
        Assert.Contains("540595.00", pix.Payload);
        var appearance = new AppearanceService(db, admin, audit, product, new FileVerification(null, 0, false));
        var identity = new ClimateCompanyIdentity(db, admin, audit, company, appearance);
        var branding = (await identity.ReadAsync(ct)).Brand;
        using var logo = new SKBitmap(64, 32);
        logo.Erase(SKColors.DarkBlue);
        using var image = logo.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(image.ToArray());
        await identity.SaveBrandAsync(branding with { Name = "Marca fictícia para o Pix", Contact = "teste@example.invalid" },
            new Upload("marca.png", stream, stream.Length), false, ct);
        var quotePdf = (await commercial.QuotePdfAsync(quote, ct)).Content;
        Assert.Contains("/Marca Do", Encoding.Latin1.GetString(quotePdf));
        Assert.Equal(pix.Payload, ReadQuoteQr(quotePdf));
        var link = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null,
            new(Guid.NewGuid(), fixture.Client, fixture.Place, ClimatePortal.QuoteOrigin, quote, expiry), ct));
        Assert.Equal(pix.Payload, (await portal.AccessAsync(link.Secret, ct)).Payment!.Pix!.Payload);
        Assert.Equal(pix.Payload, ReadQuoteQr((await portal.DownloadAsync(link.Secret, ct)).Content));

        await settings.SaveAsync(input with { Version = saved.Version, Key = null, ShowCard = true, Rates = [0m] }, ct);
        Assert.Equal(pix.Payload, (await portal.AccessAsync(link.Secret, ct)).Payment!.Pix!.Payload);
        var updated = await settings.SettingsAsync(ct);
        await settings.SaveAsync(input with { Version = updated.Version, Key = "novo@example.invalid" }, ct);
        Assert.Contains((await settings.SettingsAsync(ct)).History, row => row.Action == "Chave substituída" && row.Actor == admin.User.Name);
        Assert.Equal(ClimatePortal.Revoked, (await portal.ReadAsync(link.Id, ct)).Status);
        Assert.Null((await commercial.QuoteAsync(quote, ct)).Payment!.Pix);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.AccessAsync(link.Secret, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(link.Secret, ct));

        var recorded = await commercial.QuoteAsync(quote, ct);
        await commercial.DecideAsync(quote, new(recorded.Record.Version, ClimateCommercial.Draft, "Revisar o pagamento"), ct);
        var revised = await commercial.QuoteAsync(quote, ct);
        await commercial.DecideAsync(quote, new(revised.Record.Version, ClimateCommercial.Presented, null), ct);
        var nextPix = Assert.IsType<ClimatePixOption>((await commercial.QuoteAsync(quote, ct)).Payment!.Pix);
        Assert.Contains("novo@example.invalid", nextPix.Payload);
        Assert.NotEqual(pix.Revision, nextPix.Revision);
        Assert.NotEqual(pix.Payload, nextPix.Payload);
        var technician = await SignIn(db, "tecnico");
        var restricted = new ClimateQuotePayments(db, technician, new(db, technician), product, protection);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SettingsAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveAsync(input, ct));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateQuotePaymentPreservesInstallmentsAcrossSettingsChangesAndKeepsBranchesSeparate()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var protection = new EphemeralDataProtectionProvider();
        var settings = new ClimateQuotePayments(db, admin, audit, product, protection);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var commercial = new ClimateCommercial(db, admin, audit, product, work, new(db, admin, audit, work, product), company, settings);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var portal = new ClimatePortal(db, admin, audit, product, company, documents, commercial, settings);
        var alternate = await db.Memberships.AsNoTracking()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.BranchId != admin.BranchId && row.Active, ct);
        var branch = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var otherSettings = new ClimateQuotePayments(db, branch, new(db, branch), product, protection);
        var before = await otherSettings.SettingsAsync(ct);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var baseline = await settings.SettingsAsync(ct);
        var input = new ClimatePaymentSettingsInput(baseline.Version, null, null, null, null, true, [0m, 2.50m, 0m]);
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(input with { Rates = [0m, 100.01m] }, ct));
        await settings.SaveAsync(input, ct);
        await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var after = await otherSettings.SettingsAsync(ct);
        Assert.Equal(before.Version, after.Version);
        Assert.Equal(before.Rates.ToArray(), after.Rates.ToArray());
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        var expiry = ClimatePortal.Today.AddDays(3);
        var quote = await commercial.SaveQuoteAsync(null, new(Guid.NewGuid(), fixture.Client, null, fixture.Assets[0],
            "Orçamento Cartão " + fixture.Unique, null, [new("Serviço", "Limpeza", 1, 100.01m)], 0, 0, expiry, "Cartão",
            null, null, null, ClimateCommercial.WorkOrderDestination, null, null, false), ct);
        await commercial.DecideAsync(quote, new(1, ClimateCommercial.Presented, null), ct);
        var snapshot = (await commercial.QuoteAsync(quote, ct)).Payment!;
        Assert.Null(snapshot.Pix);
        Assert.Equal(3, snapshot.Card.Count);
        Assert.Equal(102.51m, snapshot.Card[1].Total);
        var thirds = snapshot.Card[2];
        Assert.Equal(2, thirds.HigherParts);
        Assert.Equal(33.33m, thirds.Part);
        Assert.Equal(thirds.Total, thirds.HigherParts * thirds.HigherPart + (thirds.Count - thirds.HigherParts) * thirds.Part);
        var link = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null,
            new(Guid.NewGuid(), fixture.Client, fixture.Place, ClimatePortal.QuoteOrigin, quote, expiry), ct));
        var saved = await settings.SettingsAsync(ct);
        await settings.SaveAsync(input with { Version = saved.Version, Rates = [15m] }, ct);
        Assert.Equal(snapshot.Card.ToArray(), (await portal.AccessAsync(link.Secret, ct)).Payment!.Card.ToArray());
        var pdf = Encoding.Latin1.GetString((await portal.DownloadAsync(link.Secret, ct)).Content);
        Assert.Contains("Opções de parcelamento no cartão", pdf);
        Assert.Contains("33,34", pdf);
        var presented = await commercial.QuoteAsync(quote, ct);
        await commercial.DecideAsync(quote, new(presented.Record.Version, ClimateCommercial.Draft, "Ajustar condições"), ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.AccessAsync(link.Secret, ct));
        await transaction.RollbackAsync(ct);
    }

    private static string ReadQuoteQr(byte[] pdf)
    {
        var filter = "/DCTDecode"u8;
        var index = pdf.AsSpan().IndexOf(filter);
        Assert.True(index >= 0, "O PDF deve incluir o QR Pix como imagem.");
        var image = "stream\n"u8;
        var start = pdf.AsSpan(index).IndexOf(image);
        Assert.True(start >= 0);
        start += index + image.Length;
        var jpeg = pdf.AsSpan(start);
        var end = jpeg.IndexOf(new byte[] { 0xff, 0xd9 });
        Assert.True(end > 0);
        using var bitmap = SKBitmap.Decode(jpeg[..(end + 2)].ToArray());
        Assert.NotNull(bitmap);
        var pixels = bitmap.Pixels.Select(pixel => pixel.Red).ToArray();
        var reader = new BarcodeReaderGeneric();
        reader.Options.PossibleFormats = [BarcodeFormat.QR_CODE];
        // O JPEG é a imagem isolada do QR, já alinhada e com margem branca.
        reader.Options.PureBarcode = true;
        var qr = reader.Decode(pixels, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.Gray8);
        return Assert.IsType<Result>(qr).Text;
    }
}
