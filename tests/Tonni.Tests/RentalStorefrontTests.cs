using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalStorefrontPublishesOnlyTheConfirmedPresentationAndRevokesItsBanner()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var companyAdmin = await SignIn(db, "admin");
        var marker = "Vitrine fictícia " + Guid.NewGuid().ToString("N")[..8];
        var companyAudit = new AccessService(db, companyAdmin);
        var branch = await new CompanyService(db, companyAdmin, companyAudit).AddBranchAsync(marker, "Belo Horizonte", ct);
        var admin = await SignIn(db, "admin", companyAdmin.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var service = Service(admin, audit);
        var visitor = new Access();
        var publicSite = Service(visitor, new(db, visitor));
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jFQ0AAAAASUVORK5CYII=");
        var input = new RentalStorefrontInput(marker, "Atendimento na região", "#265a84", "#ffa950", true, "Equipamento de exemplo", true,
            "Locação de equipamentos para a região.", "(31) 90000-0000", "@equipe.de.teste", "https://facebook.com/empresa.de.teste");
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveSiteAsync(input with { Primary = "red" }, null, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveSiteAsync(input with { Instagram = "https://instagram.com.example.invalid/perfil" }, null, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveSiteAsync(input with { Facebook = "https://facebook.com/profile.php?id=1&id=2" }, null, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveSiteAsync(input, new("nao-e-foto.png", new MemoryStream(new byte[80]), 80), false, ct));
        await service.SaveSiteAsync(input, new("sinal.png", new MemoryStream(bytes), bytes.Length), false, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveSiteAsync(input, null, false, ct));
        var profile = await service.SiteAsync(ct);
        var key = profile.Publication.Key!.Value;
        Assert.Equal(1, profile.Version);
        Assert.Equal(0, profile.PublishedVersion);
        Assert.Equal("#265A84", profile.Draft.Primary);
        Assert.Equal("https://wa.me/5531900000000", profile.Draft.WhatsAppLink);
        Assert.Equal("https://www.instagram.com/equipe.de.teste/", profile.Draft.InstagramLink);
        Assert.Equal("https://www.facebook.com/empresa.de.teste", profile.Draft.FacebookLink);
        Assert.Equal(bytes, (await service.SiteBannerAsync(null, ct)).Bytes);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSite.PublicSiteAsync(key, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SetPublishedAsync(profile.Publication.Version, true, ct, profile.Version));

        var catalog = new CatalogService(db, admin, audit, product);
        var asset = await catalog.CreateAsync(new("PAT-VIT-" + Guid.NewGuid().ToString("N")[..8], "Betoneira fictícia", "Ficha interna", null, null), ct);
        await service.SaveAsync(null, new(Guid.NewGuid(), asset, true, "Obra", "Equipamento disponível para orçamento", null), ct);
        await service.SetPublishedAsync(profile.Publication.Version, true, ct, profile.Version);
        var live = await publicSite.PublicCatalogAsync(key, null, 1, ct);
        Assert.Single(live.Items);
        Assert.Equal(marker, live.Presentation!.Headline);
        Assert.True(live.Presentation.ShowAbout);
        Assert.True(live.Presentation.HasBanner);
        var banner = await publicSite.SiteBannerAsync(key, ct);
        Assert.Equal("image/png", banner.ContentType);
        Assert.Equal(bytes, banner.Bytes);

        var fresh = await service.SiteAsync(ct);
        await service.SaveSiteAsync(input with { Headline = "Apresentação revisada", ShowBanner = false, ShowAbout = false,
            Facebook = "https://facebook.com/profile.php?id=1234&tracking=ignored", Version = fresh.Version }, null, true, ct);
        var revised = await service.SiteAsync(ct);
        Assert.Equal(fresh.Publication.Version, revised.Publication.Version);
        Assert.Equal(2, revised.Version);
        Assert.Equal(1, revised.PublishedVersion);
        Assert.Equal("https://www.facebook.com/profile.php?id=1234", revised.Draft.FacebookLink);
        Assert.Equal("Apresentação revisada", (await service.PreviewCatalogAsync(null, 1, ct)).Presentation!.Headline);
        Assert.Equal(marker, (await publicSite.PublicSiteAsync(key, ct)).Headline);
        Assert.Equal(bytes, (await publicSite.SiteBannerAsync(key, ct)).Bytes);
        await Assert.ThrowsAsync<MissingRecord>(() => service.SiteBannerAsync(null, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SetPublishedAsync(revised.Publication.Version, true, ct, fresh.Version));
        await service.SetPublishedAsync(revised.Publication.Version, true, ct, revised.Version);
        var published = await publicSite.PublicSiteAsync(key, ct);
        Assert.Equal("Apresentação revisada", published.Headline);
        Assert.False(published.ShowAbout);
        Assert.Empty(published.About);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSite.SiteBannerAsync(key, ct));
        var status = await service.SiteAsync(ct);
        Assert.Equal(status.Version, status.PublishedVersion);
        await service.SetPublishedAsync(status.Publication.Version, false, ct, status.Version);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSite.PublicSiteAsync(key, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => publicSite.SiteBannerAsync(key, ct));

        var other = await SignIn(db, "admin", companyAdmin.CompanyId, companyAdmin.BranchId);
        Assert.NotEqual(key, (await Service(other, new(db, other)).SiteAsync(ct)).Publication.Key);

        RentalPublicCatalog Service(Access access, AccessService log)
        {
            var work = new WorkService(db, access, log, product);
            var company = new CompanyService(db, access, log);
            var pricing = new RentalPricing(db, access, log, product);
            return new(db, access, log, product, pricing, new(db, access, log, work, company, pricing), new FileVerification(null, 0, false));
        }
    }
}
