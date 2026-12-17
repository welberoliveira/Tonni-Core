using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ClientFormModel(CompanyService service, Access access, WaterPublicOrders publicOrders, RentalPublicCatalog rentalCatalog,
    LocalFormDrafts drafts, Product product, SecurityClientEquipmentRegistration equipmentRegistration, SecurityAssets assets,
    ClimateClientRegistration climateRegistration, ClimateAssets climateAssets, RentalQuoteClientDrafts quoteDrafts) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "solicitacao")] public Guid? PublicRequest { get; set; }
    [BindProperty(SupportsGet = true, Name = "pedidoLocacao")] public Guid? RentalRequest { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? RentalReturn { get; set; }
    [BindProperty(SupportsGet = true, Name = "rascunhoOrdem")] public Guid? OrderDraft { get; set; }
    [BindProperty(SupportsGet = true, Name = RentalQuoteClientDrafts.Parameter)] public Guid? QuoteDraft { get; set; }
    [BindProperty(SupportsGet = true, Name = RentalOpeningClientDraft.Parameter)] public Guid? OpeningDraft { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltarEmpregadores")] public string? EmployerReturn { get; set; }
    [BindProperty(SupportsGet = true, Name = "origemPmoc")] public bool PmocOrigin { get; set; }
    public string? PmocReturn => PmocOrigin && product.Slug == "climatizacao" ? $"{Request.PathBase}{ClimateSitePmocs.Path}/novo" : null;
    [BindProperty(SupportsGet = true, Name = RentalClientRoutes.ReturnParameter)] public string? RentalDirectoryReturn { get; set; }
    [BindProperty] public int RentalVersion { get; set; }
    private OrderClientDraft? OrderSource { get; set; }
    private RentalQuoteClientDraft? QuoteSource { get; set; }
    private RentalOpeningClientDraft? OpeningSource { get; set; }
    public string? OpeningFormUrl => OpeningDraft is Guid token ? OpeningSource?.Resume(token) : null;
    public string? OrderFormUrl => OrderDraft is Guid token ? OrderSource?.Return(token) : null;
    public string? QuoteFormUrl => QuoteDraft is Guid token ? QuoteSource?.Resume(token) : null;
    public string? PublicRequestUrl => PublicRequest is Guid source ? $"{Request.PathBase}/link-pedido/solicitacoes/{source:D}" : null;
    public string? RentalRequestUrl
    {
        get
        {
            if (RentalRequest is not Guid id) return null;
            var path = $"{RentalPublicCatalog.Path}/solicitacoes/{id:D}";
            var expected = Request.PathBase + path;
            var requested = LocalReturn(RentalReturn, path);
            return requested?.Split('?', 2)[0] == expected ? requested : expected;
        }
    }
    public ClientInput Fields { get; private set; } = new("", null, "", "", "");
    public bool Sst => product.Slug == "sst";
    public bool Climate => product.Slug == "climatizacao";
    public bool ClimateRegistration => Climate && Client is null;
    public bool MayConfigureClimateAlarmOrder => service.MayConfigureClimateClientAlarmOrder;
    public IReadOnlyList<ClimateChoice> ClimateAlarmAssignees { get; private set; } = [];
    public bool ClimateRegistrationOperations => ClimateRegistration && ClimatePermissions.CanManageAssets(access.Unit);
    [BindProperty] public ClimateClientRegistrationFields ClimateInitial { get; set; } = new();
    [BindProperty] public string? ClimateConfirmation { get; set; }
    public ClimateInitialClientOverview? ClimateReview { get; private set; }
    public IReadOnlyList<ClimateChoice> ClimateModels { get; private set; } = [];
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? ClimateStatus { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? ClimateSize { get; set; }
    [BindProperty(SupportsGet = true, Name = "portal")] public bool ClimatePortalOnly { get; set; }
    private ClimateClientFilter ClimateFilter => new(Search, ClimateStatus ?? (Archived ? "inativos" : null), PageNumber, ClimateSize, ClimatePortalOnly);
    public string? ClimateDirectoryReturn => Climate ? ClimateClientRoutes.Directory(Request, ClimateFilter) : null;
    public bool Security => product.Slug == "seguranca";
    public bool AddInitialAddress => Security && Client is null;
    public bool MayRegisterEquipment => Security && Client is null && access.Unit.Can(Permission.Operations);
    [BindProperty] public List<SecurityInitialEquipmentForm> InitialEquipment { get; set; } = [];
    [BindProperty] public Guid RegistrationOperation { get; set; }
    [BindProperty] public int? EquipmentRevision { get; set; }
    public SecurityAssetFieldConfiguration EquipmentFields { get; private set; } = new(1, []);
    private SecurityClientFilter SecurityFilter => SecurityClientRoutes.Read(Request, Search, Archived);
    public string? SecurityReturnUrl => Security ? SecurityClientRoutes.Directory(Request, SecurityFilter, PageNumber) : null;
    public string? EmployerReturnUrl => Sst ? SstEmployerRoutes.SafeDirectory(Request, Url, EmployerReturn) : null;
    public string? RentalDirectoryReturnUrl => product.Slug == "locacao"
        ? RentalClientRoutes.SafeDirectory(Request, Url, RentalDirectoryReturn) : null;
    public ClientRow? Client { get; private set; }
    public int Version { get; private set; }
    public int CompanyVersion { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        access.RequireClients(product.Slug, manage: true);
        await RequireSourceShapeAsync(id, false, ct);
        await LoadClimateAlarmAssigneesAsync(ct);
        if (id is null)
        {
            if (RentalRequest is Guid rental)
            {
                var request = await rentalCatalog.ReadRequestAsync(rental, ct);
                if (request.Decided.HasValue || request.Client.HasValue) return LocalRedirect(RentalRequestUrl!);
                Fields = Fields with { Name = request.Row.Customer, Contact = request.Phone };
                RentalVersion = request.Version;
            }
            else if (await RequestSourceAsync(ct) is { } pending)
                Fields = Fields with { Name = pending.Row.Customer, Address = $"{pending.Street}, {pending.Number}", Contact = pending.Phone };
            if (ClimateRegistration)
            {
                ClimateInitial.Operation = Guid.NewGuid();
                await LoadClimateModelsAsync(ct);
            }
            if (MayRegisterEquipment)
            {
                RegistrationOperation = Guid.NewGuid();
                EquipmentFields = await assets.FormConfigurationAsync(ct);
            }
            return Page();
        }
        Client = Security ? await service.SecurityClientAsync(id.Value, ct) : await service.ClientAsync(id.Value, ct);
        if (!Client.Active && !Security)
        {
            if (Climate) return LocalRedirect(ClimateClientRoutes.Directory(Request, ClimateFilter with { Status = "inativos" }, id));
            return (EmployerReturnUrl ?? RentalDirectoryReturnUrl) is { } back
                ? LocalRedirect(QueryHelpers.AddQueryString(back, "id", id.Value.ToString("D")))
                : RedirectToPage("/Clients", new { id, q = Search, p = PageNumber, arquivados = true });
        }
        Fields = new(Client.Name, Client.Document, Client.Address, Client.Contact, Client.Email, Client.EmployerGroup, Client.SecurityProfile,
            Active: Security ? Client.Active : null, ClimateProfile: Client.ClimateProfile);
        Version = Client.Version;
        CompanyVersion = Client.CompanyVersion;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, int version, int companyVersion,
        string? name, string? document, string? address, string? contact, string? email, string? employerGroup, string? climateAction,
        [FromForm] Guid formCompany, [FromForm] Guid formBranch, CancellationToken ct)
    {
        access.RequireClients(product.Slug, manage: true);
        RequireFormContext(access, formCompany, formBranch);
        await RequireSourceShapeAsync(id, true, ct);
        if (id.HasValue) Client = await service.ClientAsync(id.Value, ct);
        var profile = Security && Request.HasFormContentType ? SubmittedSecurityProfile() : null;
        var initialAddress = Security && Request.HasFormContentType ? SubmittedInitialAddress() : null;
        var submittedStatus = Security && Request.HasFormContentType ? Submitted("active") : null;
        var active = submittedStatus switch { "true" => true, "false" => false, _ => (bool?)null };
        var climateProfile = Climate && Request.HasFormContentType ? SubmittedClimateProfile() : null;
        Fields = new(name ?? "", document, address ?? "", contact ?? "", email ?? "", Sst ? employerGroup ?? "" : null,
            profile, initialAddress, active, climateProfile);
        Version = version;
        CompanyVersion = companyVersion;
        if (MayRegisterEquipment) EquipmentFields = await assets.FormConfigurationAsync(ct);
        await LoadClimateAlarmAssigneesAsync(ct);
        if (ClimateRegistration) await LoadClimateModelsAsync(ct);
        try
        {
            if ((!ClimateRegistration || id.HasValue) && (climateAction is not null || ClimateInitial.Operation != Guid.Empty))
                throw new Tonni.Application.InvalidData("Use esta conferência ao cadastrar um cliente de Climatização.");
            if (InitialEquipment.Count > 0 || (Request.HasFormContentType &&
                Request.Form.Keys.Any(key => key.StartsWith("InitialEquipment[", StringComparison.OrdinalIgnoreCase))))
            {
                if (!Security || id.HasValue) return FormError("Inclua equipamentos no cadastro inicial do cliente.");
                access.Require(Permission.Operations);
                if (!ModelState.IsValid || InitialEquipment.Count == 0 || EquipmentRevision is null)
                    return FormError("Confira os dados dos equipamentos informados.");
            }
            if (submittedStatus is not null && active is null)
                return FormError("Selecione Ativo ou Inativo para a situação do cliente.");
            if (OrderSource is not null && active == false)
                return FormError("Cadastre o cliente como ativo para selecioná-lo nesta ordem.");
            if (id is null)
            {
                if (RentalRequest is Guid rental)
                {
                    if (!ModelState.IsValid) return FormError("Confira a solicitação que originou o cadastro.");
                    await rentalCatalog.RegisterClientAsync(rental, RentalVersion, Fields, ct);
                    TempData["RegistroSalvo"] = "Cliente cadastrado e vinculado à solicitação.";
                    return LocalRedirect(RentalRequestUrl!);
                }
                var source = await RequestSourceAsync(ct);
                var preserve = source is not null || OrderSource is not null || QuoteSource is not null || OpeningSource is not null;
                Guid created;
                Guid? createdSite = null;
                if (ClimateRegistration && (ClimateInitial.Operation != Guid.Empty || climateAction is not null))
                {
                    if (climateAction == "editar") return Page();
                    if (climateAction == "adicionar" || climateAction?.StartsWith("remover-", StringComparison.Ordinal) == true)
                        return ChangeClimateEquipment(climateAction);
                    if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do cliente e dos equipamentos.");
                    var input = ClimateInitial.Read(Fields);
                    if (climateAction != "salvar")
                    {
                        ClimateReview = await climateRegistration.PreviewAsync(input, ct);
                        return Page();
                    }
                    var result = await climateRegistration.SaveAsync(new(input, ClimateConfirmation), ct);
                    created = result.ClientId;
                    createdSite = result.SiteId;
                }
                else if (InitialEquipment.Count == 0) created = await service.AddClientAsync(Fields, ct, preserve);
                else
                {
                    var equipment = InitialEquipment.Select(item => new SecurityInitialEquipment(
                        item.Input with { FieldConfigurationVersion = EquipmentRevision },
                        item.SystemKind, item.UseClientAddress ? null : item.Address)).ToArray();
                    var result = await equipmentRegistration.RegisterAsync(new(RegistrationOperation, Fields, equipment), ct, preserve);
                    created = result.ClientId;
                }
                if (OrderSource is { } order && OrderDraft is Guid token)
                {
                    TempData["RegistroSalvo"] = "Cliente cadastrado e selecionado na operação.";
                    return LocalRedirect(order.Return(token, created));
                }
                if (QuoteSource is { } quote)
                {
                    TempData["RegistroSalvo"] = "Cliente selecionado no orçamento.";
                    return LocalRedirect(quoteDrafts.SelectClient(quote, created));
                }
                if (OpeningSource is { } opening)
                {
                    var updated = opening with { Fields = opening.Fields with { Client = created, Proof = null, Confirmed = false } };
                    TempData["RegistroSalvo"] = "Cliente selecionado na locação.";
                    return LocalRedirect(updated.Resume(drafts.Save(access, updated, 24 * 1024)));
                }
                if (source is not null)
                {
                    TempData["RegistroSalvo"] = "Cliente cadastrado.";
                    return LocalRedirect($"{PublicRequestUrl}?cliente={created:D}");
                }
                if (PmocReturn is string pmoc)
                {
                    TempData["RegistroSalvo"] = "Cliente cadastrado. Escolha o local do PMOC.";
                    return LocalRedirect(QueryHelpers.AddQueryString(pmoc, new Dictionary<string, string?>
                    { ["cliente"] = created.ToString("D"), ["local"] = createdSite?.ToString("D") }));
                }
                var message = createdSite.HasValue ? "Cliente e local cadastrados." : InitialEquipment.Count == 0
                    ? "Cadastro salvo." : "Cliente e equipamentos salvos.";
                return ClientSaved(created, message, active ?? true);
            }
            await service.EditClientAsync(id.Value, Fields, Version, CompanyVersion, ct);
            return ClientSaved(id.Value, "Alterações salvas.", active ?? Client!.Active);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error)
        {
            if (MayRegisterEquipment) EquipmentFields = await assets.FormConfigurationAsync(ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }

    private async Task LoadClimateAlarmAssigneesAsync(CancellationToken ct)
    {
        if (MayConfigureClimateAlarmOrder) ClimateAlarmAssignees = await service.ClimateAlarmOrderAssigneesAsync(ct);
    }

    private ClimateClientProfile SubmittedClimateProfile()
    {
        var mode = Submitted("climateProfile.AlarmOrder.Mode");
        var value = Submitted("climateProfile.AlarmOrder.Assignee");
        Guid? responsible = string.IsNullOrWhiteSpace(value) ? null : Guid.TryParse(value, out var id) ? id : Guid.Empty;
        return new(Submitted("climateProfile.PersonType") ?? "", Submitted("climateProfile.Phone") ?? "",
            Submitted("climateProfile.Notes"), mode is null ? null : new(mode, responsible));
    }

    private async Task LoadClimateModelsAsync(CancellationToken ct)
    {
        if (ClimateRegistrationOperations) ClimateModels = await climateAssets.ModelsAsync(ct);
    }

    private IActionResult ChangeClimateEquipment(string action)
    {
        access.Require(Permission.Operations);
        if (action == "adicionar" && ClimateInitial.Equipment.Count < ClimateClientRegistration.MaxLines)
            ClimateInitial.Equipment.Add(new());
        else if (action.StartsWith("remover-", StringComparison.Ordinal) && int.TryParse(action.AsSpan(8), out var index)
            && index >= 0 && index < ClimateInitial.Equipment.Count)
            ClimateInitial.Equipment.RemoveAt(index);
        else throw new Tonni.Application.InvalidData("Confira as quantidades e os equipamentos do cadastro.");
        ModelState.Clear();
        return Page();
    }

    private SecurityClientProfile SubmittedSecurityProfile() => new(
        Submitted("securityProfile.TradeName"), Submitted("securityProfile.Phone"),
        Submitted("securityProfile.WhatsApp"), Submitted("securityProfile.Notes"), Submitted("securityProfile.PersonType"));

    private SecurityClientAddressInput SubmittedInitialAddress() => new(
        Submitted("initialAddress.PostalCode"), Submitted("initialAddress.Street"), Submitted("initialAddress.Number"),
        Submitted("initialAddress.Complement"), Submitted("initialAddress.District"), Submitted("initialAddress.City"), Submitted("initialAddress.State"));

    private string? Submitted(string key) => Request.Form.TryGetValue(key, out var value) ? value.ToString() : null;

    private IActionResult ClientSaved(Guid id, string message, bool active)
    {
        if (Security)
        {
            var filter = SecurityFilter;
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(SecurityClientRoutes.Directory(Request, filter with { Archived = !active },
                filter.Archived == !active ? PageNumber : 1, id));
        }
        if (Climate)
        {
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(ClimateClientRoutes.Directory(Request, ClimateFilter, id));
        }
        var back = EmployerReturnUrl ?? RentalDirectoryReturnUrl;
        if (back is null) return Saved("/Clients", id, message);
        TempData["RegistroSalvo"] = message;
        return LocalRedirect(QueryHelpers.AddQueryString(back, "id", id.ToString("D")));
    }

    private async Task RequireSourceShapeAsync(Guid? client, bool saving, CancellationToken ct)
    {
        if (Request.Query.ContainsKey(RentalOpeningClientDraft.Parameter) && !OpeningDraft.HasValue) throw new MissingRecord();
        if (OpeningDraft is Guid opening)
        {
            if (product.Slug != "locacao" || client.HasValue || OrderDraft.HasValue || QuoteDraft.HasValue
                || RentalRequest.HasValue || PublicRequest.HasValue) throw new MissingRecord();
            access.RequireAdmin();
            access.Require(Permission.Operations);
            access.Require(Permission.Finance);
            OpeningSource = drafts.Read<RentalOpeningClientDraft>(access, opening) ?? throw new MissingRecord();
        }
        if (Request.Query.ContainsKey(RentalQuoteClientDrafts.Parameter) && !QuoteDraft.HasValue) throw new MissingRecord();
        if (QuoteDraft is Guid quoteToken)
        {
            if (product.Slug != "locacao" || client.HasValue || OrderDraft.HasValue || RentalRequest.HasValue || PublicRequest.HasValue)
                throw new MissingRecord();
            QuoteSource = await quoteDrafts.ClientSourceAsync(quoteToken, saving, ct);
        }
        if (Request.Query.ContainsKey("pedidoLocacao") && !RentalRequest.HasValue || RentalRequest.HasValue && (client.HasValue || PublicRequest.HasValue))
            throw new MissingRecord();
        if (Request.Query.ContainsKey("rascunhoOrdem") && !OrderDraft.HasValue) throw new MissingRecord();
        if (OrderDraft is not Guid token) return;
        if (client.HasValue || RentalRequest.HasValue || PublicRequest.HasValue) throw new MissingRecord();
        access.Require(Permission.Operations);
        OrderSource = drafts.Read<OrderClientDraft>(access, token) ?? throw new MissingRecord();
    }

    private async Task<WaterPublicRequestDetail?> RequestSourceAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid && Request.Query.ContainsKey("solicitacao")) throw new MissingRecord();
        if (PublicRequest is not Guid id) return null;
        var pending = await publicOrders.RequestAsync(id, ct);
        if (pending.Row.Status != "Pendente" || pending.ClientId.HasValue)
            throw new Tonni.Application.InvalidData("O pedido já tem um cliente ou foi analisado.");
        return pending;
    }
}
