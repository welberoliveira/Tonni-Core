using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class ClimatePage(ClimateAssets service) : RecordForm
{
    protected ClimateAssets Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Situation { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? PageSize { get; set; }
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? RoomClient { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? RoomType { get; set; }
    [BindProperty(SupportsGet = true, Name = "fabricante")] public Guid? ModelManufacturer { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipoModelo")] public Guid? ModelType { get; set; }
    [BindProperty(SupportsGet = true, Name = "favoritos")] public bool FavoriteModelsOnly { get; set; }
    public string Resource { get; private set; } = "";
    public string Title => Resource switch { "locais" => "Locais atendidos", "ambientes" => "Ambientes climatizados",
        "modelos-equipamentos" => "Modelos, fabricantes e tipos", ClimateAssets.Manufacturers => "Fabricantes",
        ClimateAssets.EquipmentTypes => "Tipos de equipamento", _ => "Equipamentos de climatização" };
    public string Name => Resource switch { "locais" => "local", "ambientes" => "ambiente", "modelos-equipamentos" => "modelo",
        ClimateAssets.Manufacturers => "fabricante", ClimateAssets.EquipmentTypes => "tipo de equipamento", _ => "equipamento" };
    public string ParentLabel => Resource switch { "locais" => "Cliente", "ambientes" => "Local", _ => "Cliente, local e ambiente" };
    public bool IsReference => ClimateAssets.IsModelReference(Resource);
    public bool IsModel => Resource == "modelos-equipamentos";
    public bool IsLocation => Resource == "locais";
    public bool IsRoom => Resource == "ambientes";
    public bool IsEquipment => Resource == ClimateAssets.EquipmentPath;
    public bool HasClientFilter => IsRoom || IsEquipment;
    public bool HasAssetDirectory => IsLocation || HasClientFilter;
    public bool HasDirectoryFilters => IsReference || IsModel || HasAssetDirectory;
    public string AssetStatus => Situation ?? (Archived ? "Inativos" : "Todos");

    protected void SetResource(string resource, bool manage = false) { Service.Require(resource, manage); Resource = resource; }

    public string Link(string suffix = "", int? page = null, bool clearParent = false, bool clearRoomClient = false)
    {
        var index = page ?? PageNumber;
        return QueryHelpers.AddQueryString($"{Request.PathBase}/{Resource}{suffix}", new Dictionary<string, string?>
        {
            ["q"] = Search, ["pai"] = clearParent ? null : Parent?.ToString("D"), ["arquivados"] = Archived ? "true" : null,
            ["cliente"] = HasClientFilter && !clearRoomClient ? RoomClient?.ToString("D") : null,
            ["tipo"] = IsRoom ? RoomType : null,
            ["fabricante"] = IsModel ? ModelManufacturer?.ToString("D") : null,
            ["tipoModelo"] = IsModel ? ModelType?.ToString("D") : null,
            ["favoritos"] = IsModel && FavoriteModelsOnly ? "true" : null,
            ["situacao"] = HasDirectoryFilters ? Situation : null,
            ["tamanho"] = HasDirectoryFilters ? PageSize?.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            ["p"] = index is > 1 ? index.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
        });
    }
}

public sealed class ClimateDirectoryModel(ClimateAssets service, Access access, ClimateSitePmocs pmocs) : ClimatePage(service)
{
    public bool CanPlan => access.Unit.Administrator;
    public bool CanManageAssets => ClimatePermissions.CanManageAssets(access.Unit);
    public bool CanReadClimateOrders => ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
    public bool CanCreateClimateOrders => ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate);
    public bool CanEditClimateOrders => ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit);
    public bool CanScheduleClimateVisit => ClimatePermissions.CanManageAgenda(access.Unit)
        && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate)
        && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersAssign);
    public bool CanReadLocationPmoc => ClimateSitePmocs.CanRead(access.Unit);
    public ClimateAssetPage? AssetPage { get; private set; }
    public IReadOnlyList<ClimateChoice> LocationClients { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> AssetParents { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> ModelManufacturers { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> ModelTypes { get; private set; } = [];
    public string ModelStatus => Situation ?? (Archived ? "Arquivados" : "Ativos");
    public string RoomBatchAction => QueryHelpers.AddQueryString(Link(), "handler", "SituacaoEmLote");
    public string FavoriteAction => QueryHelpers.AddQueryString(Link(Detail is not null ? $"/{Detail.Id:D}" : ""), "handler", "Favorito");

    public static string TemperatureRange(ClimateRoomProfile? profile) =>
        profile is { MinimumTemperature: { } low, MaximumTemperature: { } high }
            ? $"{ClimateMonitoringFields.Number(low)} a {ClimateMonitoringFields.Number(high)} °C" : "Não informada";
    public IReadOnlyDictionary<Guid, ClimateLocationPmoc> LocationPmocs { get; private set; } = new Dictionary<Guid, ClimateLocationPmoc>();

    public string LocationPmocLink(Guid id) => LocationPmocs.TryGetValue(id, out var pmoc)
        ? $"{Request.PathBase}{ClimateSitePmocs.Path}/{pmoc.Id:D}"
        : $"{Request.PathBase}{ClimateSitePmocs.Path}?local={id:D}";

    public static string CityAndState(ClimateInput input) => (input.City, input.State) switch
    {
        ({ } city, { } state) => $"{city}/{state}",
        ({ } city, null) => city,
        (null, { } state) => state,
        _ => "Não informado"
    };
    public bool CanReadSensors => ClimatePermissions.CanMonitor(access.Unit, ClimatePermissions.DevicesRead);
    public bool CanManageQr => ClimateQrRequests.CanManage(access.Unit);
    public ClimateRow? Detail { get; private set; }
    public IReadOnlyList<ClimateOrderLink> Orders { get; private set; } = [];
    public IReadOnlyList<ClimateRow> Rows { get; private set; } = [];
    public ClimateReferenceCounts? ReferenceCounts { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string ReferenceStatus => Situation ?? (Archived ? "Arquivados" : "Todos");
    public bool HasNext => AssetPage is { } assets ? Index < assets.Pages
        : ReferenceCounts is { } counts ? Index * (PageSize ?? 25) < (ReferenceStatus switch
        { "Todos" => counts.Total, "Ativos" => counts.Active, _ => counts.Archived }) : Rows.Count == 25;

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso);
        if (id.HasValue) await LoadAsync(recurso, id.Value, ct);
        else
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do cadastro.");
            if (HasAssetDirectory)
            {
                AssetPage = recurso switch
                {
                    "locais" => await Service.LocationPageAsync(Search, Parent, AssetStatus, PageSize, Index, ct),
                    "ambientes" => await Service.RoomPageAsync(Search, Parent, RoomClient, RoomType, AssetStatus, PageSize, Index, ct),
                    _ => await Service.EquipmentPageAsync(Search, Parent, RoomClient, AssetStatus, PageSize, Index, ct)
                };
                Rows = AssetPage.Rows;
                PageNumber = AssetPage.Index;
                LocationClients = await Service.LocationClientsAsync(ct);
                if (IsRoom) AssetParents = await Service.RoomPlacesAsync(ct);
                if (IsEquipment) AssetParents = await Service.EquipmentRoomsAsync(ct);
                if (IsLocation && CanReadLocationPmoc)
                    LocationPmocs = await pmocs.LocationStatusesAsync(Rows.Select(row => row.Id).ToArray(), ct);
            }
            else if (IsModel)
            {
                AssetPage = await Service.ModelsPageAsync(new(Search, Parent, ModelManufacturer, ModelType,
                    FavoriteModelsOnly, ModelStatus, PageSize, Index), ct);
                Rows = AssetPage.Rows;
                PageNumber = AssetPage.Index;
                ModelManufacturers = await Service.ReferenceChoicesAsync(ClimateAssets.Manufacturers, ct, includeArchived: true);
                ModelTypes = await Service.ReferenceChoicesAsync(ClimateAssets.EquipmentTypes, ct, includeArchived: true);
            }
            else
            {
                Rows = await Service.ListAsync(recurso, Search, Archived, Parent, Index, ct, IsReference ? ReferenceStatus : null, PageSize);
                if (IsReference) ReferenceCounts = await Service.ReferenceCountsAsync(recurso, Search, ct);
            }
        }
        return Page();
    }

    public async Task<IActionResult> OnGetFichaAsync([FromRoute] string recurso, [FromRoute] Guid id, CancellationToken ct)
    {
        SetResource(recurso);
        if (!IsEquipment) throw new MissingRecord();
        var file = await Service.EquipmentPdfAsync(id, ct);
        return File(file.Content, "application/pdf", file.Name);
    }

    public async Task<IActionResult> OnPostFavoritoAsync([FromRoute] string recurso, [FromRoute] Guid? id, Guid modelo, bool? favorite,
        CancellationToken ct)
    {
        SetResource(recurso);
        if (!IsModel || id.HasValue && id != modelo) throw new MissingRecord();
        if (!ModelState.IsValid || favorite is not bool enabled) throw new Tonni.Application.InvalidData("Confira a seleção de favorito.");
        try
        {
            await Service.SetModelFavoriteAsync(modelo, enabled, ct);
            TempData["RegistroSalvo"] = enabled ? "Modelo adicionado aos favoritos." : "Modelo removido dos favoritos.";
            return LocalRedirect(Link(id is Guid detail ? $"/{detail:D}" : ""));
        }
        catch (Tonni.Application.InvalidData error)
        {
            await OnGetAsync(recurso, id, ct);
            return FormError(error.Message);
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] string recurso, [FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        SetResource(recurso);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do registro.");
            await Service.SetActiveAsync(recurso, id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Registro restaurado." : "Registro arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadAsync(recurso, id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(recurso, id, ct);
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnPostSituacaoEmLoteAsync([FromRoute] string recurso, [FromRoute] Guid? id,
        [FromForm] string? active, [FromForm] string[]? selected, CancellationToken ct)
    {
        if (recurso != "ambientes" || id.HasValue) throw new MissingRecord();
        SetResource(recurso, manage: true);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do cadastro.");

        try
        {
            if (!bool.TryParse(active, out var restore))
                throw new Tonni.Application.InvalidData("Escolha arquivar ou restaurar os ambientes selecionados.");
            if (selected is not { Length: >= 1 and <= 100 })
                throw new Tonni.Application.InvalidData("Selecione de 1 a 100 ambientes da página.");
            var count = await Service.SetRoomStatusesAsync(new(restore, selected.Select(ParseRoomSelection).ToArray()), ct);
            TempData["RegistroSalvo"] = count == 0 ? "Os ambientes selecionados já estão nessa situação."
                : restore ? $"Ambientes restaurados: {count}." : $"Ambientes arquivados: {count}.";
            return LocalRedirect(Link());
        }
        catch (Tonni.Application.InvalidData error)
        {
            await OnGetAsync(recurso, null, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await OnGetAsync(recurso, null, ct);
            return FormError(error.Message, 409);
        }
    }

    private static ClimateRoomStatusTarget ParseRoomSelection(string value)
    {
        var parts = value.Split(':', 2);
        return parts.Length == 2 && Guid.TryParseExact(parts[0], "D", out var id) && int.TryParse(parts[1], out var version)
            ? new(id, version) : throw new Tonni.Application.InvalidData("Confira a seleção de ambientes.");
    }

    private async Task LoadAsync(string resource, Guid id, CancellationToken ct)
    {
        Detail = await Service.GetAsync(resource, id, ct);
        if (resource == "equipamentos" && CanReadClimateOrders) Orders = await Service.RecentOrdersAsync(id, ct);
        if (IsLocation && CanReadLocationPmoc) LocationPmocs = await pmocs.LocationStatusesAsync([id], ct);
    }
}
