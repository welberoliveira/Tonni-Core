using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed partial class ClimateFormModel(ClimateAssets service, LocalFormDrafts drafts, Access access, ClimateMaintenancePlans maintenance,
    ClimateNameplate nameplate) : ClimatePage(service)
{
    private sealed record ModelDraft(string Form, string Resource, Guid? ModelId, ClimateInput Input, Guid? EquipmentDraft);
    private ModelDraft? Source { get; set; }
    [BindProperty] public ClimateInput Input { get; set; } = new();
    [BindProperty] public bool ReferenceActive { get; set; } = true;
    [BindProperty] public bool LocationActive { get; set; } = true;
    [BindProperty] public bool RoomActive { get; set; } = true;
    public bool RoomRequiresPlace => IsRoom && (PlaceOrigin || EquipmentSource is not null);
    [BindProperty] public ClimatePlaceProfile Place { get; set; } = new();
    [BindProperty] public bool TypeIncludesInPmoc { get; set; }
    [BindProperty] public string? PlanSuggestion { get; set; }
    public const string AutomaticSuggestion = "padrao";
    public bool IsEquipmentType => Resource == ClimateAssets.EquipmentTypes;
    public IReadOnlyList<ClimateChoice> PlanChoices { get; private set; } = [];
    public sealed class RoomFields
    {
        public string? Type { get; set; }
        public int? FixedOccupants { get; set; }
        public int? FloatingOccupants { get; set; }
        public string? OutsideAir { get; set; }
        public string? Length { get; set; }
        public string? Width { get; set; }
        public string? Target { get; set; }
        public string? Minimum { get; set; }
        public string? Maximum { get; set; }
        public string? Humidity { get; set; }
    }

    public sealed record EquipmentFields
    {
        public DateOnly? WarrantyUntil { get; set; }
        public string? ReplacementEstimate { get; set; }
        public string? OperatingMode { get; set; }
        public string? Criticality { get; set; }
        public string? RatedCapacity { get; set; }
        public string? RatedUnit { get; set; }
        public string? AirFilter { get; set; }
        public string? Voltage { get; set; }
        public string? Current { get; set; }
        public string? Position { get; set; }
        public string? MinimumTemperature { get; set; }
        public string? MaximumTemperature { get; set; }
        public List<ClimateEquipmentField> AdditionalFields { get; set; } = [];
    }

    [BindProperty] public string? AreaText { get; set; }
    [BindProperty] public EquipmentFields Equipment { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "origemAmbiente")] public bool RoomOrigin { get; set; }
    public bool CanSeeReplacement => access.Unit.Can(Tonni.Modules.Permission.Finance);
    public bool CanReadNameplate => nameplate.Available;
    public string NameplateAddress => Request.PathBase + ClimateNameplate.ApiPath;
    [BindProperty] public RoomFields Room { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "origemLocal")] public bool PlaceOrigin { get; set; }
    [BindProperty(SupportsGet = true, Name = "local")] public Guid? OriginPlaceId { get; set; }
    [BindProperty(SupportsGet = true, Name = "rascunhoModelo")] public Guid? ModelDraftId { get; set; }
    [BindProperty(SupportsGet = true, Name = "origemPmoc")] public bool PmocOrigin { get; set; }
    public bool ReturnToPmoc => PmocOrigin && Resource == "locais" && !RecordId.HasValue;
    public Guid? RecordId { get; private set; }
    public bool Linking => Request.Path.Value?.EndsWith("/vincular", StringComparison.OrdinalIgnoreCase) == true;
    public IReadOnlyList<ClimateChoice> Parents { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Models { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> EquipmentPlaces { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Manufacturers { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Types { get; private set; } = [];
    public string NewManufacturer => QueryHelpers.AddQueryString(ModelForm(), "handler", "NovoFabricante");
    public string NewType => QueryHelpers.AddQueryString(ModelForm(), "handler", "NovoTipo");
    public string Back => ReturnToPmoc && Parent is Guid client ? $"{Request.PathBase}{ClimateSitePmocs.Path}/novo?cliente={client:D}"
        : Source is not null ? DraftReturn(Source) : EquipmentSource is not null && !IsEquipment ? EquipmentReturn(EquipmentSource)
        : Linking && RecordId.HasValue ? $"{Request.PathBase}/cadastros?id={RecordId.Value:D}"
        : RecordId.HasValue ? Link($"/{RecordId.Value:D}")
        : IsEquipment && PlaceOrigin && OriginPlaceId is Guid site ? $"{Request.PathBase}/locais/{site:D}"
        : Parent is not Guid parent ? Link() : Resource switch
        {
            "locais" => $"{Request.PathBase}/clientes?id={parent:D}",
            "ambientes" when PlaceOrigin => $"{Request.PathBase}/locais/{parent:D}",
            "equipamentos" when RoomOrigin => $"{Request.PathBase}/ambientes/{parent:D}",
            _ => Link()
        };

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, Guid? cadastrado, CancellationToken ct)
    {
        SetResource(Linking ? "equipamentos" : recurso, manage: true);
        RecordId = id;
        RequireValidDraftToken();
        if (IsReference) await LoadSourceAsync(false, ct);
        await LoadEquipmentSourceAsync(false, ct);
        if (id.HasValue)
        {
            if (Linking)
            {
                var legacy = await Service.LegacyAsync(id.Value, ct);
                Input = new() { ParentId = Parent, Code = legacy.Code, Notes = legacy.Detail, Version = legacy.Version };
            }
            else
            {
                var detail = await Service.GetAsync(Resource, id.Value, ct);
                if (!detail.Active && !IsReference && !IsLocation) return LocalRedirect(Back);
                Input = detail.Form;
                ReferenceActive = detail.Active;
                if (IsRoom) RoomActive = detail.Active;
                if (IsLocation)
                {
                    LocationActive = detail.Active;
                    Place = detail.Form.Place ?? new();
                    if (Place.HasAddress && Input.Address == Place.AddressText(Input.City, Input.State)) Input = Input with { Address = null };
                }
                if (detail.Form.TypeSettings is { } type)
                {
                    TypeIncludesInPmoc = type.IncludesInPmoc;
                    PlanSuggestion = type.SuggestedPlanId?.ToString("D") ?? (type.AutomaticallySuggestPlan ? AutomaticSuggestion : null);
                }
            }
        }
        else Input = new() { ParentId = Parent };
        AreaText = ClimateMonitoringFields.Number(Input.Area);
        if (Input.Room is { } profile)
            Room = new RoomFields { Type = profile.Type, FixedOccupants = profile.FixedOccupants, FloatingOccupants = profile.FloatingOccupants,
                OutsideAir = profile.OutsideAir, Target = ClimateMonitoringFields.Number(profile.TargetTemperature),
                Minimum = ClimateMonitoringFields.Number(profile.MinimumTemperature), Maximum = ClimateMonitoringFields.Number(profile.MaximumTemperature),
                Humidity = ClimateMonitoringFields.Number(profile.TargetHumidity) };
        if (Input.Equipment is { } equipment)
            Equipment = new EquipmentFields
            {
                WarrantyUntil = equipment.WarrantyUntil, ReplacementEstimate = ClimateMonitoringFields.Number(equipment.ReplacementEstimate),
                OperatingMode = equipment.OperatingMode, Criticality = equipment.Criticality, RatedCapacity = ClimateMonitoringFields.Number(equipment.RatedCapacity),
                RatedUnit = equipment.RatedUnit, AirFilter = equipment.AirFilter, Voltage = equipment.Voltage,
                Current = ClimateMonitoringFields.Number(equipment.Current), Position = equipment.Position,
                MinimumTemperature = ClimateMonitoringFields.Number(equipment.MinimumTemperature),
                MaximumTemperature = ClimateMonitoringFields.Number(equipment.MaximumTemperature),
                AdditionalFields = equipment.AdditionalFields?.ToList() ?? []
            };
        await LoadOptionsAsync(ct);
        if (IsEquipment && EquipmentSource is not null) RestoreEquipment(cadastrado);
        if (IsEquipment && !Input.PlaceId.HasValue)
            Input = Input with { PlaceId = Parents.FirstOrDefault(row => row.Id == Input.ParentId)?.PlaceId
                ?? (EquipmentPlaces.Any(row => row.Id == OriginPlaceId) ? OriginPlaceId : null) };
        if (IsRoom && EquipmentSource?.Place is Guid place && Parents.Any(row => row.Id == place))
            Input = Input with { ParentId = place };
        if (IsModel)
        {
            if (ModelDraftId is Guid token)
            {
                var draft = Draft(token);
                if (draft.Form != ModelForm() || draft.ModelId != RecordId || draft.EquipmentDraft != EquipmentDraftId)
                    throw new MissingRecord();
                if (draft.Input.Version != Input.Version) throw new ConcurrentEdit();
                Input = draft.Input;
                if (cadastrado is Guid created)
                {
                    var maker = draft.Resource == ClimateAssets.Manufacturers;
                    var options = maker ? Manufacturers : Types;
                    if (!options.Any(item => item.Id == created)) throw new MissingRecord();
                    Input = maker ? Input with { ManufacturerId = created } : Input with { EquipmentTypeId = created };
                }
            }
            else if (!id.HasValue && Parent is Guid reference)
            {
                if (Manufacturers.Any(row => row.Id == reference)) Input = Input with { ManufacturerId = reference };
                else if (Types.Any(row => row.Id == reference)) Input = Input with { EquipmentTypeId = reference };
            }
        }
        return Page();
    }

    public Task<IActionResult> OnPostNovoFabricanteAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct) =>
        StartDraftAsync(recurso, id, ClimateAssets.Manufacturers, ct);

    public Task<IActionResult> OnPostNovoTipoAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct) =>
        StartDraftAsync(recurso, id, ClimateAssets.EquipmentTypes, ct);

    private async Task<IActionResult> StartDraftAsync(string resource, Guid? id, string destination, CancellationToken ct)
    {
        if (resource != "modelos-equipamentos") throw new MissingRecord();
        SetResource(resource, manage: true);
        RecordId = id;
        RequireValidDraftToken();
        try
        {
            await LoadEquipmentSourceAsync(false, ct);
            var form = ModelForm();
            var size = 2048L + 2L * (form.Length + (Input.Name?.Length ?? 0) + (Input.Notes?.Length ?? 0)
                + (Input.Refrigerant?.Length ?? 0) + (PostedModelCode()?.Length ?? 0));
            if (!ModelState.IsValid || size > 16_000)
                throw new Tonni.Application.InvalidData("Confira os dados do modelo.");
            if (id.HasValue) await Service.CheckModelDraftAsync(id.Value, Input.Version, false, ct);
            var model = new ClimateInput
            {
                Name = Input.Name, ModelCode = PostedModelCode(), ManufacturerId = Input.ManufacturerId, EquipmentTypeId = Input.EquipmentTypeId,
                Capacity = Input.Capacity, Refrigerant = Input.Refrigerant, Notes = Input.Notes, Version = Input.Version
            };
            var token = drafts.Save(access, new ModelDraft(form, destination, id, model, EquipmentDraftId), size);
            return LocalRedirect(QueryHelpers.AddQueryString($"{Request.PathBase}/{destination}/novo", new Dictionary<string, string?>
            {
                ["rascunhoModelo"] = token.ToString("D"),
                ["rascunhoEquipamento"] = EquipmentDraftId?.ToString("D")
            }));
        }
        catch (Tonni.Application.InvalidData error) { await LoadOptionsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadOptionsAsync(ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(Linking ? "equipamentos" : recurso, manage: true);
        RecordId = id;
        RequireValidDraftToken();
        if (IsReference) await LoadSourceAsync(true, ct);
        if (Linking && id.HasValue) await Service.LegacyAsync(id.Value, ct);
        try
        {
            await LoadEquipmentSourceAsync(true, ct);
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos e valores do cadastro.");
            if (IsRoom)
            {
                if (!id.HasValue && Room.Type is null) throw new Tonni.Application.InvalidData("Selecione o tipo do ambiente.");
                if (RoomRequiresPlace && !Input.ParentId.HasValue)
                    throw new Tonni.Application.InvalidData("Selecione um local ativo para continuar.");
                var roomActive = Request.Form.ContainsKey(nameof(RoomActive)) ? RoomActive : Input.Active;
                if (EquipmentSource is not null && roomActive == false)
                    throw new Tonni.Application.InvalidData("Cadastre um ambiente ativo para vinculá-lo ao equipamento.");
                Input = Input with { Area = ReadArea(), Room = ReadRoomProfile(), Active = roomActive };
            }
            if (IsLocation)
            {
                var submittedSite = Request.Form.ContainsKey(nameof(LocationActive));
                if (ReturnToPmoc && submittedSite && !LocationActive)
                    throw new Tonni.Application.InvalidData("O PMOC precisa de um local ativo.");
                Input = Input with
                {
                    City = Input.City ?? "", State = Input.State ?? "",
                    Active = submittedSite ? LocationActive : Input.Active, Place = submittedSite ? Place : Input.Place
                };
            }
            if (IsEquipment) Input = Input with { Equipment = ReadEquipmentProfile() };
            if (IsModel) Input = Input with { ModelCode = PostedModelCode() };
            if (IsReference)
            {
                if (Source is not null && !ReferenceActive)
                    throw new Tonni.Application.InvalidData("Cadastre como ativo para vincular ao modelo em edição.");
                Input = Input with { Active = ReferenceActive, TypeSettings = IsEquipmentType ? ReadTypeSettings() : null };
            }
            var saved = await Service.SaveAsync(Resource, id, Input, ct);
            TempData["RegistroSalvo"] = "Cadastro salvo.";
            if (ReturnToPmoc && Input.ParentId is Guid client)
                return LocalRedirect($"{Request.PathBase}{ClimateSitePmocs.Path}/novo?cliente={client:D}&local={saved:D}");
            return LocalRedirect(Source is not null ? DraftReturn(Source, saved)
                : EquipmentSource is not null && !IsEquipment ? EquipmentReturn(EquipmentSource, saved) : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadOptionsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadOptionsAsync(ct); return FormError(error.Message, 409); }
    }

    private ClimateEquipmentTypeSettings ReadTypeSettings()
    {
        if (string.IsNullOrEmpty(PlanSuggestion)) return new(TypeIncludesInPmoc, false, null);
        if (PlanSuggestion == AutomaticSuggestion) return new(TypeIncludesInPmoc, true, null);
        if (Guid.TryParse(PlanSuggestion, out var plan) && plan != Guid.Empty) return new(TypeIncludesInPmoc, false, plan);
        throw new Tonni.Application.InvalidData("Selecione uma sugestão de plano válida.");
    }

    private decimal? ReadArea()
    {
        if (Room.Length is null && Room.Width is null) return ClimateMonitoringFields.Decimal(AreaText, "área em m²");
        var length = ClimateMonitoringFields.Decimal(Room.Length, "comprimento");
        var width = ClimateMonitoringFields.Decimal(Room.Width, "largura");
        if (length is not (> 0 and <= 10_000) || width is not (> 0 and <= 10_000))
            throw new Tonni.Application.InvalidData("Informe comprimento e largura positivos para calcular a área.");
        return decimal.Round(length.Value * width.Value, 2, MidpointRounding.AwayFromZero);
    }

    private ClimateRoomProfile ReadRoomProfile() => new()
    {
        Type = Room.Type, FixedOccupants = Room.FixedOccupants, FloatingOccupants = Room.FloatingOccupants, OutsideAir = Room.OutsideAir,
        TargetTemperature = ClimateMonitoringFields.Decimal(Room.Target, "temperatura de referência"),
        MinimumTemperature = ClimateMonitoringFields.Decimal(Room.Minimum, "temperatura mínima"),
        MaximumTemperature = ClimateMonitoringFields.Decimal(Room.Maximum, "temperatura máxima"),
        TargetHumidity = ClimateMonitoringFields.Decimal(Room.Humidity, "umidade-alvo")
    };

    private ClimateEquipmentProfile ReadEquipmentProfile() => new()
    {
        WarrantyUntil = Equipment.WarrantyUntil, ReplacementEstimate = ClimateMonitoringFields.Decimal(Equipment.ReplacementEstimate, "valor de reposição"),
        OperatingMode = Equipment.OperatingMode, Criticality = Equipment.Criticality,
        RatedCapacity = ClimateMonitoringFields.Decimal(Equipment.RatedCapacity, "capacidade da plaqueta"), RatedUnit = Equipment.RatedUnit,
        AirFilter = Equipment.AirFilter, Voltage = Equipment.Voltage, Current = ClimateMonitoringFields.Decimal(Equipment.Current, "corrente elétrica"),
        Position = Equipment.Position,
        MinimumTemperature = ClimateMonitoringFields.Decimal(Equipment.MinimumTemperature, "temperatura mínima do equipamento"),
        MaximumTemperature = ClimateMonitoringFields.Decimal(Equipment.MaximumTemperature, "temperatura máxima do equipamento"),
        AdditionalFields = Request.Form.ContainsKey("editarCamposAdicionais") || Equipment.AdditionalFields.Count != 0
            ? Equipment.AdditionalFields : null
    };

    private async Task LoadOptionsAsync(CancellationToken ct)
    {
        Parents = IsLocation && RecordId.HasValue ? await Service.LocationClientsAsync(ct) : await Service.ParentsAsync(Resource, ct);
        if (IsEquipment)
        {
            Models = await Service.ModelsAsync(ct);
            EquipmentPlaces = await Service.RoomPlacesAsync(ct, activeOnly: true);
        }
        if (IsEquipmentType)
        {
            PlanChoices = await maintenance.SuggestedPlanChoicesAsync(RecordId, ct);
            if (RecordId is Guid id && Guid.TryParse(PlanSuggestion, out var picked) && PlanChoices.All(row => row.Id != picked))
            {
                var current = await Service.GetAsync(Resource, id, ct);
                if (current.Form.TypeSettings?.SuggestedPlanId == picked)
                    PlanChoices = [.. PlanChoices, new(picked, "Plano atual indisponível")];
            }
        }
        if (IsModel)
        {
            Manufacturers = await Service.ReferenceChoicesAsync(ClimateAssets.Manufacturers, ct);
            Types = await Service.ReferenceChoicesAsync(ClimateAssets.EquipmentTypes, ct);
            if (Input.ManufacturerId is null && Input.Manufacturer is { Length: > 0 } maker)
                Input = Input with { ManufacturerId = Manufacturers.FirstOrDefault(row => row.Label.Equals(maker, StringComparison.OrdinalIgnoreCase))?.Id };
            if (Input.EquipmentTypeId is null && Input.Kind is { Length: > 0 } kind)
                Input = Input with { EquipmentTypeId = Types.FirstOrDefault(row => row.Label.Equals(kind, StringComparison.OrdinalIgnoreCase))?.Id };
        }
    }

    private string? PostedModelCode() => Request.Form.ContainsKey("Input.ModelCode") ? Input.ModelCode ?? "" : Input.ModelCode;

    private string ModelForm() => Link(RecordId is Guid id ? $"/{id:D}/editar" : "/novo");

    private void RequireValidDraftToken()
    {
        if (Request.Query.ContainsKey("rascunhoModelo") && !ModelDraftId.HasValue
            || Request.Query.ContainsKey("rascunhoEquipamento") && !EquipmentDraftId.HasValue)
            throw new MissingRecord();
    }

    private ModelDraft Draft(Guid id) => drafts.Read<ModelDraft>(access, id)
        ?? throw new Tonni.Application.InvalidData("O rascunho do modelo expirou. Abra o modelo e tente novamente.");

    private async Task LoadSourceAsync(bool saving, CancellationToken ct)
    {
        if (ModelDraftId is not Guid token) return;
        var source = Draft(token);
        if (RecordId.HasValue || source.Resource != Resource || source.EquipmentDraft != EquipmentDraftId) throw new MissingRecord();
        if (source.ModelId is Guid model) await Service.CheckModelDraftAsync(model, source.Input.Version, saving, ct);
        Source = source;
    }

    private string DraftReturn(ModelDraft source, Guid? reference = null) => QueryHelpers.AddQueryString(source.Form,
        new Dictionary<string, string?>
        {
            ["rascunhoModelo"] = ModelDraftId?.ToString("D"), ["rascunhoEquipamento"] = source.EquipmentDraft?.ToString("D"),
            ["cadastrado"] = reference?.ToString("D")
        });
}
