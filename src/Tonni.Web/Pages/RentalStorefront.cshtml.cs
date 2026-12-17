using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalStorefrontModel(RentalPublicCatalog catalog, ProductSession session) : RecordForm
{
    public sealed class Fields
    {
        public string? Headline { get; set; }
        public string? Intro { get; set; }
        public string? Primary { get; set; }
        public string? Accent { get; set; }
        public bool ShowBanner { get; set; }
        public string? BannerAlt { get; set; }
        public bool ShowAbout { get; set; }
        public string? About { get; set; }
        public string? WhatsApp { get; set; }
        public string? Instagram { get; set; }
        public string? Facebook { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public IFormFile? Banner { get; set; }
    [BindProperty] public bool RemoveBanner { get; set; }
    public RentalStorefrontView Site { get; private set; } = null!;
    public bool HasDraftChanges => Site.Version != Site.PublishedVersion;
    public string Base => $"{Request.PathBase}{RentalPublicCatalog.SitePath}";
    public string Catalog => $"{Request.PathBase}{RentalPublicCatalog.Path}";
    public string? PublicAddress => Site.Publication is { Active: true, Key: Guid key } ? new Uri(
        new Uri(session.PublicOrigin ?? $"{Request.Scheme}://{Request.Host}"), $"{Request.PathBase}{RentalPublicCatalog.StorefrontPath}/{key:D}").AbsoluteUri : null;

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(reset: true, ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da página.");
            await using var buffer = Banner?.OpenReadStream();
            var file = Banner is null ? null : new Upload(Banner.FileName, buffer!, Banner.Length);
            await catalog.SaveSiteAsync(new(Input.Headline, Input.Intro, Input.Primary, Input.Accent, Input.ShowBanner, Input.BannerAlt,
                Input.ShowAbout, Input.About, Input.WhatsApp, Input.Instagram, Input.Facebook, Input.Version), file, RemoveBanner, ct);
            TempData["RegistroSalvo"] = "Rascunho salvo. Confira a prévia antes de publicar.";
            return LocalRedirect(Base);
        }
        catch (InvalidData error) { await LoadAsync(reset: false, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(reset: false, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostPublicarAsync(int version, int storefrontVersion, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão da página.");
            await catalog.SetPublishedAsync(version, active, ct, storefrontVersion);
            TempData["RegistroSalvo"] = active ? "Site publicado." : "Site retirado do ar.";
            return LocalRedirect(Base);
        }
        catch (InvalidData error) { await LoadAsync(reset: true, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(reset: true, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(bool reset, CancellationToken ct)
    {
        Site = await catalog.SiteAsync(ct);
        if (!reset) return;
        var draft = Site.Draft;
        Input = new()
        {
            Headline = draft.Headline, Intro = draft.Intro, Primary = draft.Primary, Accent = draft.Accent, ShowBanner = draft.ShowBanner,
            BannerAlt = draft.BannerAlt, ShowAbout = draft.ShowAbout, About = draft.About, WhatsApp = draft.WhatsApp,
            Instagram = draft.Instagram, Facebook = draft.Facebook, Version = Site.Version
        };
    }
}
