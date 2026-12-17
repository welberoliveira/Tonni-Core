using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalStorefrontInput(string? Headline, string? Intro, string? Primary, string? Accent, bool ShowBanner,
    string? BannerAlt, bool ShowAbout, string? About, string? WhatsApp, string? Instagram, string? Facebook, int Version = 0);

public sealed record RentalStorefrontPresentation(string Headline, string Intro, string Primary, string Accent, bool ShowBanner,
    string BannerAlt, bool ShowAbout, string About, string? WhatsApp, string? Instagram, string? Facebook, bool HasBanner = false)
{
    public string PrimaryLink => AppearanceService.ContrastColor(Primary);
    public string PrimaryText => TextColor(Primary);
    public string AccentText => TextColor(Accent);
    public string? WhatsAppLink => WhatsApp is null ? null : $"https://wa.me/{WhatsApp}";
    public string? InstagramLink => Instagram is null ? null : $"https://www.instagram.com/{Instagram}/";
    public string? FacebookLink => Facebook is null ? null : $"https://www.facebook.com/{Facebook}";
    private static string TextColor(string color) => AppearanceService.ContrastColor(color) == color ? "#FFFFFF" : "#000000";
}

public sealed record RentalStorefrontView(RentalPublicationView Publication, RentalStorefrontPresentation Draft, int Version, int PublishedVersion);
public sealed record RentalStorefrontImage(byte[] Bytes, string ContentType);

public sealed partial class RentalPublicCatalog
{
    public const string SitePath = "/meu-site";
    public const string DefaultIntro = "Escolha o equipamento e informe as datas para consultar o período e solicitar um orçamento.";

    private IQueryable<RentalStorefront> Storefronts => db.RentalStorefronts.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public async Task<RentalStorefrontView> SiteAsync(CancellationToken ct)
    {
        Require();
        var publication = await Publications.AsNoTracking().SingleOrDefaultAsync(ct);
        if (publication is null) return new(new(null, false, 0), DefaultPresentation(), 0, 0);
        var row = await Storefronts.AsNoTracking().Where(item => item.Id == publication.Id).Select(item => new
        { item.Draft, item.Version, item.PublishedVersion, HasBanner = item.DraftBanner != null }).SingleOrDefaultAsync(ct);
        return new(new(publication.Id, publication.Active, publication.Version), Presentation(row?.Draft, row?.HasBanner ?? false),
            row?.Version ?? 0, row?.PublishedVersion ?? 0);
    }

    public async Task SaveSiteAsync(RentalStorefrontInput input, Upload? upload, bool removeBanner, CancellationToken ct)
    {
        Require();
        if (removeBanner && upload is not null) throw new InvalidData("Escolha entre enviar uma foto e remover a atual.");
        var about = CompanyService.Text(input.About, "Sobre a empresa", 1200, false);
        if (input.ShowAbout && about.Length == 0) throw new InvalidData("Preencha Sobre a empresa para exibir essa página.");
        var headline = CompanyService.Text(input.Headline, "Frase principal", 80, false);
        var intro = CompanyService.Text(input.Intro, "Texto de apoio", 120, false);
        var alt = CompanyService.Text(input.BannerAlt, "Descrição da foto", 120, false);
        var draft = new RentalStorefrontPresentation(headline.Length == 0 ? Title : headline, intro.Length == 0 ? DefaultIntro : intro,
            SiteColor(input.Primary, product.Color), SiteColor(input.Accent, product.Accent), input.ShowBanner, alt,
            input.ShowAbout, about, SitePhone(input.WhatsApp), Social(input.Instagram, "instagram.com", "Instagram"),
            Social(input.Facebook, "facebook.com", "Facebook"));
        var image = upload is null ? null : await RentalAssets.ReadPhotoAsync(upload,
            verifier ?? throw new InvalidData("A verificação de imagens precisa estar configurada."), ct);

        await LockAsync(ct);
        var publication = await Publications.SingleOrDefaultAsync(ct);
        var row = publication is null ? null : await Storefronts.SingleOrDefaultAsync(item => item.Id == publication.Id, ct);
        if (input.Version != (row?.Version ?? 0)) throw new ConcurrentEdit();
        if (publication is null)
        {
            publication = new() { CompanyId = Company, BranchId = Branch };
            db.RentalPublications.Add(publication);
        }
        if (row is null)
        {
            row = new() { Id = publication.Id, CompanyId = Company, BranchId = Branch };
            db.RentalStorefronts.Add(row);
        }
        else row.Version++;
        row.Draft = JsonSerializer.Serialize(draft);
        if (image is not null || removeBanner)
        {
            row.DraftBanner = image?.Content;
            row.DraftBannerType = image?.MediaType;
        }
        audit.Log(row.Id, "locacao.catalogo_apresentacao_salvar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<RentalStorefrontPresentation> PublicSiteAsync(Guid key, CancellationToken ct)
    {
        var publication = await PublicContextAsync(key, ct);
        return await StorefrontPresentationAsync(publication.Id, draft: false, ct);
    }

    public async Task<RentalStorefrontImage> SiteBannerAsync(Guid? key, CancellationToken ct)
    {
        IQueryable<RentalStorefront> source;
        if (key is Guid publishedKey)
        {
            var publication = await PublicContextAsync(publishedKey, ct);
            source = db.RentalStorefronts.AsNoTracking().Where(row => row.Id == publication.Id && row.CompanyId == publication.CompanyId
                && row.BranchId == publication.BranchId);
        }
        else
        {
            Require();
            source = Storefronts.AsNoTracking();
        }
        var draft = !key.HasValue;
        var row = await source.Select(item => new
        {
            Settings = draft ? item.Draft : item.Published,
            Bytes = draft ? item.DraftBanner : item.PublicBanner,
            Type = draft ? item.DraftBannerType : item.PublicBannerType
        }).SingleOrDefaultAsync(ct);
        if (row?.Bytes is not { Length: > 0 } bytes || row.Type is not ("image/png" or "image/jpeg" or "image/webp")
            || !Presentation(row.Settings, true).ShowBanner) throw new MissingRecord();
        return new(bytes, row.Type);
    }

    private async Task<RentalStorefrontPresentation> StorefrontPresentationAsync(Guid publication, bool draft, CancellationToken ct)
    {
        var row = await db.RentalStorefronts.AsNoTracking().Where(item => item.Id == publication).Select(item => new
        {
            Settings = draft ? item.Draft : item.Published, HasBanner = draft ? item.DraftBanner != null : item.PublicBanner != null
        }).SingleOrDefaultAsync(ct);
        var presentation = Presentation(row?.Settings, row?.HasBanner ?? false);
        return !draft && !presentation.ShowAbout ? presentation with { About = "" } : presentation;
    }

    private RentalStorefrontPresentation DefaultPresentation() => new(Title, DefaultIntro, product.Color, product.Accent,
        false, "", false, "", null, null, null);

    private RentalStorefrontPresentation Presentation(string? json, bool hasBanner) =>
        (json is null ? DefaultPresentation() : JsonSerializer.Deserialize<RentalStorefrontPresentation>(json) ?? DefaultPresentation())
        with { HasBanner = hasBanner };

    private static string SiteColor(string? color, string fallback)
    {
        var value = CompanyService.Text(color, "Cor do site", 7, false);
        if (value.Length == 0) return fallback;
        if (value.Length != 7 || value[0] != '#' || !value[1..].All(Uri.IsHexDigit))
            throw new InvalidData("Informe as cores no formato #RRGGBB.");
        return value.ToUpperInvariant();
    }

    private static string? SitePhone(string? input)
    {
        var value = CompanyService.Text(input, "WhatsApp", 30, false);
        if (value.Length == 0) return null;
        if (value.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('+' or '(' or ')' or '-' or ' ')))
            throw new InvalidData("Informe um número de WhatsApp válido com DDD.");
        return ClientDirectory.WhatsAppPhone(value) ?? throw new InvalidData("Informe um número de WhatsApp válido com DDD.");
    }

    private static string? Social(string? input, string host, string label)
    {
        var value = CompanyService.Text(input, label, 160, false);
        if (value.Length == 0) return null;
        var query = "";
        if (Uri.TryCreate(value, UriKind.Absolute, out var url))
        {
            if (url.Scheme != Uri.UriSchemeHttps || (url.Host != host && url.Host != "www." + host) || !url.IsDefaultPort
                || url.UserInfo.Length != 0 || url.Fragment.Length != 0)
                throw new InvalidData($"Use o nome do perfil ou um endereço HTTPS de {host}.");
            value = url.AbsolutePath.Trim('/');
            query = url.Query;
        }
        else value = value.TrimStart('@');
        if (host == "facebook.com" && (value == "profile.php" || value.StartsWith("profile.php?", StringComparison.Ordinal)))
        {
            if (query.Length == 0 && value.Length > "profile.php".Length) query = value["profile.php".Length..];
            var identifiers = query.TrimStart('?').Split('&').Where(part => part.StartsWith("id=", StringComparison.Ordinal)).ToArray();
            if (identifiers.Length != 1 || identifiers[0].Length is < 4 or > 27 || !identifiers[0][3..].All(char.IsAsciiDigit))
                throw new InvalidData("Informe um link de perfil do Facebook com um identificador válido.");
            return $"profile.php?{identifiers[0]}";
        }
        if (value.Length is < 1 or > 64 || !char.IsAsciiLetterOrDigit(value[0]) && value[0] != '_'
            || value.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '_' or '-')))
            throw new InvalidData($"Informe um perfil válido em {label}.");
        return value;
    }
}
