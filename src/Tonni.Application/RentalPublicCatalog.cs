using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalListingInput(Guid Operation, Guid Asset, bool Visible, string? Category, string? Description, string? Contact, int Version = 0);
public sealed record RentalListingRow(Guid Id, Guid Asset, string Code, string Name, bool AssetActive, bool Visible, bool Archived,
    string Category, string Description, string Contact, int Version);
public sealed record RentalPublicationView(Guid? Key, bool Active, int Version);
public sealed record RentalListingPage(RentalPublicationView Publication, IReadOnlyList<RentalListingRow> Rows, int Page, bool More);
public sealed record RentalPublicItem(Guid Id, string Name, string Category, string Description, string Contact, decimal? Daily, bool AvailableToday);
public sealed record RentalPublicPage(IReadOnlyList<RentalPublicItem> Items, int Page, bool More)
{
    public RentalStorefrontPresentation? Presentation { get; init; }
}

public sealed partial class RentalPublicCatalog(TonniDb db, Access access, AccessService audit, Product product, RentalPricing pricing, RentalQuotes quotes,
    FileVerification? verifier = null)
{
    public const string Title = "Catálogo público de locação";
    public const string Path = "/catalogo-publico";
    public const string StorefrontPath = "/catalogo";
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<RentalPublication> Publications => db.RentalPublications.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<RentalPublishedEquipment> Listings => db.RentalPublishedEquipment.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<CatalogItem> Assets => db.Catalog.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    public bool CanManage => product.Slug == "locacao" && pricing.Manage;

    public void Require()
    {
        RequireProduct();
        pricing.Require(manage: true);
        RentalModules.RequireEnabled(RentalModules.Catalog, access.RentalModuleEnabled(RentalModules.Catalog));
    }

    private void RequireProduct()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        RentalModules.RequireEnabled(RentalModules.Catalog, await RentalModules.EnabledAsync(db, Company, Branch, RentalModules.Catalog, ct));
    }

    private sealed class ListingSelection
    {
        public RentalPublishedEquipment Listing { get; init; } = null!;
        public CatalogItem Asset { get; init; } = null!;
        public RentalListingRow Describe() => new(Listing.Id, Asset.Id, Asset.Code, Asset.Name, Asset.Active, Listing.Visible,
            Listing.Archived, Listing.Category, Listing.Description, Listing.Contact, Listing.Version);
    }

    private IQueryable<ListingSelection> Selections => from listing in db.RentalPublishedEquipment.AsNoTracking()
        join asset in db.Catalog.AsNoTracking() on listing.AssetId equals asset.Id
        select new ListingSelection { Listing = listing, Asset = asset };

    private IQueryable<ListingSelection> LocalSelections => Selections.Where(row => row.Listing.CompanyId == Company && row.Listing.BranchId == Branch);

    private IQueryable<ListingSelection> PublishedSelections(RentalPublication publication) => Selections
        .Where(row => row.Listing.CompanyId == publication.CompanyId && row.Listing.BranchId == publication.BranchId
            && row.Listing.PublicationId == publication.Id && row.Listing.Visible && !row.Listing.Archived && row.Asset.Active);

    public async Task<RentalListingPage> ListAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        var publication = await Publications.AsNoTracking().SingleOrDefaultAsync(ct);
        var rows = LocalSelections.Where(row => row.Listing.Archived == archived);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0) rows = rows.Where(row => row.Asset.Code.Contains(term) || row.Asset.Name.Contains(term) || row.Listing.Category.Contains(term));
        page = Math.Clamp(page, 1, 2200);
        var ordered = await rows.OrderBy(row => row.Asset.Name).ThenBy(row => row.Asset.Code).Skip((page - 1) * RentalAvailability.PageSize)
            .Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        return new(new(publication?.Id, publication?.Active ?? false, publication?.Version ?? 0),
            ordered.Take(RentalAvailability.PageSize).Select(row => row.Describe()).ToArray(), page, ordered.Count > RentalAvailability.PageSize);
    }

    public async Task<RentalListingRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await LocalSelections.SingleOrDefaultAsync(row => row.Listing.Id == id, ct) ?? throw new MissingRecord();
        return row.Describe();
    }

    public async Task<Guid?> FindAssetAsync(Guid asset, CancellationToken ct)
    {
        Require();
        return await Listings.Where(row => row.AssetId == asset).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    public Task<IReadOnlyList<RentalOption>> AssetOptionsAsync(Guid? existing, CancellationToken ct)
    {
        Require();
        return pricing.AssetsAsync(existing, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalListingInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty || input.Asset == Guid.Empty) throw new InvalidData("Selecione um equipamento do acervo.");
        var category = CompanyService.Text(input.Category, "Categoria", 80, false);
        var description = CompanyService.Text(input.Description, "Texto de apresentação", 1000, false);
        var contact = CompanyService.Text(input.Contact, "Canal de contato", 150, false);
        var hash = RentalPricing.Hash(new { input.Asset, input.Visible, category, description, contact });
        var row = await Listings.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null) return row.CreateHash == hash ? key : throw new ConcurrentEdit("O identificador já foi usado.");
        if (id.HasValue && row is null) throw new MissingRecord();
        var mayHideArchivedAsset = row is not null && !input.Visible;
        if (!await Assets.AnyAsync(item => item.Id == input.Asset && (item.Active || mayHideArchivedAsset), ct))
            throw new InvalidData("Selecione um equipamento ativo da filial para publicar.");
        if (row is null)
        {
            if (await Listings.AnyAsync(item => item.AssetId == input.Asset, ct))
                throw new ConcurrentEdit("O equipamento já tem uma ficha no catálogo. Consulte também os arquivados.");
            var publication = await Publications.SingleOrDefaultAsync(ct);
            if (publication is null)
            {
                publication = new() { CompanyId = Company, BranchId = Branch };
                db.RentalPublications.Add(publication);
            }
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, AssetId = input.Asset, PublicationId = publication.Id, CreateHash = hash };
            db.RentalPublishedEquipment.Add(row);
        }
        else
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (row.Archived || row.AssetId != input.Asset) throw new InvalidData("Edite uma ficha ativa e mantenha o equipamento vinculado.");
            row.Version++;
        }
        row.Visible = input.Visible;
        row.Category = category;
        row.Description = description;
        row.Contact = contact;
        audit.Log(key, id.HasValue ? "locacao.catalogo_equipamento_editar" : "locacao.catalogo_equipamento_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetArchivedAsync(Guid id, int version, bool archived, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Listings.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Archived == archived) return;
        row.Archived = archived;
        if (archived) row.Visible = false;
        row.Version++;
        audit.Log(id, archived ? "locacao.catalogo_equipamento_arquivar" : "locacao.catalogo_equipamento_restaurar");
        await db.SaveChangesAsync(ct);
    }

    public async Task SetPublishedAsync(int version, bool active, CancellationToken ct, int? storefrontVersion = null)
    {
        await LockAsync(ct);
        var publication = await Publications.SingleOrDefaultAsync(ct) ?? throw new InvalidData("Cadastre um equipamento no catálogo.");
        if (publication.Version != version) throw new ConcurrentEdit();
        var site = active ? await Storefronts.SingleOrDefaultAsync(row => row.Id == publication.Id, ct) : null;
        if (active && storefrontVersion.HasValue && storefrontVersion.Value != (site?.Version ?? 0)) throw new ConcurrentEdit();
        var pending = site is not null && site.Version != site.PublishedVersion;
        if (publication.Active == active && !pending) return;
        if (active && !await PublishedSelections(publication).AnyAsync(ct))
            throw new InvalidData("Marque pelo menos um equipamento ativo como visível.");
        if (pending && site is not null)
        {
            site.Published = site.Draft;
            site.PublicBanner = site.DraftBanner;
            site.PublicBannerType = site.DraftBannerType;
            site.PublishedVersion = site.Version;
        }
        publication.Active = active;
        publication.Version++;
        audit.Log(publication.Id, active ? "locacao.catalogo_publicar" : "locacao.catalogo_despublicar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<RentalPublicPage> PreviewCatalogAsync(string? search, int page, CancellationToken ct)
    {
        Require();
        var publication = await Publications.AsNoTracking().SingleOrDefaultAsync(ct);
        if (publication is null) return new([], 1, false) { Presentation = DefaultPresentation() };
        var result = await PublicCatalogAsync(publication, search, page, ct);
        return result with { Presentation = await StorefrontPresentationAsync(publication.Id, draft: true, ct) };
    }

    public async Task<RentalPublicPage> PublicCatalogAsync(Guid key, string? search, int page, CancellationToken ct)
    {
        var publication = await PublicContextAsync(key, ct);
        var result = await PublicCatalogAsync(publication, search, page, ct);
        return result with { Presentation = await StorefrontPresentationAsync(publication.Id, draft: false, ct) };
    }

    private async Task<RentalPublication> PublicContextAsync(Guid key, CancellationToken ct)
    {
        RequireProduct();
        if (key == Guid.Empty) throw new MissingRecord();
        var publication = await db.RentalPublications.AsNoTracking().IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == key && row.Active, ct)
            ?? throw new MissingRecord();
        if (db.Database.CurrentTransaction is not null)
        {
            if (!await DbScope.LockOpenRentalCompanyAsync(db, publication.CompanyId, ct))
                throw new MissingRecord();
        }
        else if (!await db.Companies.AsNoTracking().IgnoreQueryFilters().AnyAsync(row => row.Id == publication.CompanyId
            && row.RentalClosedAt == null, ct))
            throw new MissingRecord();
        DbScope.Context(db, publication.CompanyId, [publication.BranchId], null);
        if (!await db.Branches.AsNoTracking().IgnoreQueryFilters().AnyAsync(row => row.CompanyId == publication.CompanyId
            && row.Id == publication.BranchId && row.Active, ct))
            throw new MissingRecord();
        if (!await RentalModules.EnabledAsync(db, publication.CompanyId, publication.BranchId, RentalModules.Catalog, ct))
            throw new MissingRecord();
        return publication;
    }

    private async Task<RentalPublicPage> PublicCatalogAsync(RentalPublication publication, string? search, int page, CancellationToken ct)
    {
        var query = PublishedSelections(publication);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0) query = query.Where(row => row.Asset.Name.Contains(term) || row.Listing.Category.Contains(term));
        page = Math.Clamp(page, 1, 2200);
        var rows = await query.OrderBy(row => row.Listing.Category).ThenBy(row => row.Asset.Name).ThenBy(row => row.Listing.Id)
            .Skip((page - 1) * RentalAvailability.PageSize).Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        var visible = rows.Take(RentalAvailability.PageSize).ToArray();
        if (visible.Length == 0) return new([], page, false);
        var assets = visible.Select(row => row.Asset.Id).ToArray();
        var codes = visible.Select(row => row.Asset.Code).ToArray();
        var today = RentalAvailability.Today;
        var tomorrow = today.AddDays(1);
        var company = publication.CompanyId;
        var branch = publication.BranchId;
        var rates = await RentalPricing.EffectiveRates(db, company, branch, today, assets).ToDictionaryAsync(row => row.AssetId, row => row.Daily, ct);
        var reserved = await RentalAvailability.ReservationsDuring(db, company, branch, today, today, tomorrow)
            .Where(row => codes.Contains(row.Asset)).Select(row => row.Asset).ToArrayAsync(ct);
        var held = await RentalAvailability.HoldsDuring(db, company, branch, today, today, tomorrow)
            .Where(row => codes.Contains(row.Code)).Select(row => row.Code).ToArrayAsync(ct);
        var maintenance = await RentalAvailability.MaintenanceDuring(db, company, branch, today, tomorrow)
            .Where(row => assets.Contains(row.AssetId)).Select(row => row.AssetId).ToArrayAsync(ct);
        var blocked = reserved.Concat(held).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(visible.Select(row => Item(row, rates.GetValueOrDefault(row.Asset.Id),
            !blocked.Contains(row.Asset.Code) && !maintenance.Contains(row.Asset.Id))).ToArray(), page, rows.Count > RentalAvailability.PageSize);
    }

    private static RentalPublicItem Item(ListingSelection row, decimal? daily, bool available) =>
        new(row.Listing.Id, row.Asset.Name, row.Listing.Category, row.Listing.Description, row.Listing.Contact, daily, available);

    private async Task<ListingSelection> FindPublishedAsync(RentalPublication publication, Guid listing, CancellationToken ct) =>
        await PublishedSelections(publication).SingleOrDefaultAsync(row => row.Listing.Id == listing, ct) ?? throw new MissingRecord();

    public async Task<RentalPublicItem> PublicItemAsync(Guid key, Guid listing, CancellationToken ct)
    {
        var publication = await PublicContextAsync(key, ct);
        var row = await FindPublishedAsync(publication, listing, ct);
        var today = RentalAvailability.Today;
        var rate = await RentalPricing.EffectiveRates(db, publication.CompanyId, publication.BranchId, today, [row.Asset.Id]).SingleOrDefaultAsync(ct);
        return Item(row, rate?.Daily, await AvailableAsync(publication, row.Asset.Code, today, today.AddDays(1), ct));
    }

    private async Task<bool> AvailableAsync(RentalPublication publication, string code, DateOnly from, DateOnly until, CancellationToken ct)
    {
        var scope = new WorkOrder { CompanyId = publication.CompanyId, BranchId = publication.BranchId };
        try { await RentalAvailability.CheckReservationAsync(db, scope, code, from, until, ct); return true; }
        catch (ConcurrentEdit) { return false; }
    }
}
