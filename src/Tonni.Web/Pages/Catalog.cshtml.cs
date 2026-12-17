using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class CatalogModel(CatalogService catalog, Product product, ClimateAssets climate, SstStructure sst, Access access,
    RentalPurchasing purchasing, RentalAssets rental, ExtinguisherAssets extinguishers, CompanyService company) : PageModel
{
    public CatalogDefinition Definition => catalog.Definition;
    public IReadOnlyList<CatalogRow> Rows { get; private set; } = [];
    public CatalogRow? Detail { get; private set; }
    public RentalPurchaseOrigin? RentalPurchase { get; private set; }
    public RentalAssetDetail? RentalDetail { get; private set; }
    public IReadOnlyDictionary<Guid, RentalAssetRow> RentalRows { get; private set; } = new Dictionary<Guid, RentalAssetRow>();
    public IReadOnlyDictionary<Guid, ExtinguisherAssetRow> ExtinguisherRows { get; private set; } = new Dictionary<Guid, ExtinguisherAssetRow>();
    public ExtinguisherAssetDetails? ExtinguisherDetail { get; private set; }
    public IReadOnlyList<ClientOption> ExtinguisherClients { get; private set; } = [];
    public Guid? AssetClient { get; private set; }
    public string? AssetAgent { get; private set; }
    public string? Category { get; private set; }
    public string? AssetSituation { get; private set; }
    public bool BelowMinimum { get; private set; }
    public bool Archived { get; private set; }
    public string? Search { get; private set; }
    public int PageNumber { get; private set; }
    public bool ShowClimateLink => product.Slug == "climatizacao";
    public bool CanManageCatalog => !ShowClimateLink || ClimatePermissions.CanManageAssets(access.Unit);
    public bool ShowRentalImport => product.Slug == "locacao" && access.RentalModuleEnabled(RentalModules.Imports)
        && DirectoryCsvImports.Available(DirectoryCsvImports.Equipment, access.Unit);
    public bool ClimateProfile { get; private set; }
    public bool ShowSstLink => product.Slug == "sst";
    public bool ShowPestLots => product.Slug == "dedetizacao";
    public bool ShowRentalLinks => product.Slug == "locacao";
    public bool ShowRentalPurchaseLink => access.RentalModuleEnabled(RentalModules.Purchasing);
    public bool CanPublishRentalAsset => CanSeeRentalRates && CanScheduleRentalMaintenance && access.RentalModuleEnabled(RentalModules.Catalog);
    public bool ShowExtinguishers => product.Slug == "extintores";
    public bool CanSeeValidity => ShowExtinguishers && access.Unit.Can(Permission.Reports);
    public bool CanScheduleRentalMaintenance => ShowRentalLinks && access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    public bool CanSeeRentalRates => ShowRentalLinks && access.Unit.Can(Permission.Finance);
    public bool CanSeeRentalHistory => ShowRentalLinks && access.Unit.Can(Permission.Reports) && access.Unit.Can(Permission.Operations);
    public bool ShowWaterPrices => product.Slug == "agua-e-gas";
    public bool MaySellWater => ShowWaterPrices && access.Unit.Can(Permission.Operations) && access.Unit.Can(Permission.Finance);
    public bool MayAddWaterPrice => ShowWaterPrices && access.Unit.Administrator;
    public bool MayRegisterPestLot => ShowPestLots && access.Unit.Administrator;
    public bool SstProfile { get; private set; }
    public IReadOnlySet<Guid> SstProfiles { get; private set; } = new HashSet<Guid>();
    public const int PageSize = 25;

    public string? ListLink(int page, Guid? id = null) => Url.Page("/Catalog", new { q = Search, p = page, id, arquivados = Archived,
        categoria = Category, situacao = AssetSituation, cliente = AssetClient, agente = AssetAgent,
        abaixoDoMinimo = BelowMinimum ? true : (bool?)null });

    public async Task<IActionResult> OnGetAsync(string? q, Guid? id, bool arquivados, int? p, string? categoria, string? situacao,
        Guid? cliente, string? agente, bool abaixoDoMinimo, CancellationToken ct)
    {
        if (product.Slug == "energia-solar")
        {
            access.Require(Permission.Operations);
            return RedirectToPage("/SolarUnits", new { id, q, arquivados, p });
        }
        Archived = arquivados;
        Search = q;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        var offset = (PageNumber - 1) * PageSize;
        if (ShowRentalLinks)
        {
            Category = categoria;
            AssetSituation = arquivados ? null : situacao;
            var assets = await rental.ListAsync(q, Category, AssetSituation, Archived, offset, PageSize, ct);
            RentalRows = assets.ToDictionary(row => row.Item.Id);
            Rows = assets.Select(row => row.Item).ToArray();
        }
        else if (ShowExtinguishers)
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do extintor.");
            AssetClient = cliente;
            AssetAgent = agente;
            ExtinguisherClients = await company.OperationClientsAsync(ct);
            var assets = await extinguishers.ListAsync(q, cliente, agente, Archived, PageNumber, PageSize, ct);
            ExtinguisherRows = assets.ToDictionary(row => row.Id);
            Rows = assets.Select(AsCatalog).ToArray();
        }
        else if (ShowWaterPrices)
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de produtos.");
            Category = categoria;
            BelowMinimum = abaixoDoMinimo;
            Rows = await catalog.ListAsync(q, Archived, offset, PageSize, ct, Category, BelowMinimum);
        }
        else Rows = await catalog.ListAsync(q, Archived, offset, PageSize, ct);
        if (ShowSstLink && Rows.Count > 0) SstProfiles = await sst.ProfilesAsync(Rows.Select(row => row.Id).ToArray(), ct);
        if (id.HasValue)
        {
            if (ShowRentalLinks)
            {
                RentalDetail = await rental.DetailAsync(id.Value, ct);
                Detail = RentalDetail.Asset.Item;
                RentalPurchase = await purchasing.SourceForAssetAsync(id.Value, ct);
            }
            else if (ShowExtinguishers)
            {
                ExtinguisherDetail = await extinguishers.DetailsAsync(id.Value, ct);
                Detail = AsCatalog(ExtinguisherDetail.Asset);
            }
            else Detail = await catalog.GetAsync(id.Value, ct);
            if (ShowClimateLink) ClimateProfile = await climate.HasProfileAsync(id.Value, ct);
            if (ShowSstLink) SstProfile = await sst.ProfileAsync(id.Value, ct);
        }
        return Page();
    }

    internal static CatalogRow AsCatalog(ExtinguisherAssetRow row) => new()
    {
        Id = row.Id, Code = row.Serial, Name = row.Name, Detail = row.Site, Active = row.Active, Version = row.Version
    };

    public static string WaterSituation(CatalogRow row) => !row.Active ? "Arquivado"
        : row.Balance < row.MinimumStock ? "Abaixo do mínimo"
        : row.Balance == 0 ? "Sem estoque" : "Disponível";

    public async Task<IActionResult> OnGetFotoAsync(Guid id, CancellationToken ct)
    {
        var photo = await rental.PhotoAsync(id, ct);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(photo.Content, photo.MediaType);
    }

    public async Task<IActionResult> OnPostAsync(string code, string name, string? detail, int? balance, string? price, CancellationToken ct)
    {
        var id = await catalog.CreateAsync(new CatalogInput(code, name, detail, balance, ParsePrice(price)), ct);
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostEditarAsync(Guid id, int version, string name, string? detail, int? balance, string? price, CancellationToken ct)
    {
        await catalog.EditAsync(id, new EditCatalog(name, detail, balance, ParsePrice(price), version), ct);
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await catalog.SetActiveAsync(id, active, version, ct);
        return RedirectToPage(new { arquivados = !active });
    }

    internal static decimal? ParsePrice(string? value) =>
        decimal.TryParse(value?.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : null;
}
