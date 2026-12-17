using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstStructurePage(SstStructure service) : RecordForm
{
    protected SstStructure Structure { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    [BindProperty(SupportsGet = true, Name = "afastados-hoje")] public bool AbsentToday { get; set; }
    [BindProperty(SupportsGet = true, Name = "exames-pendentes")] public bool PendingExams { get; set; }
    [BindProperty(SupportsGet = true, Name = "vinculo")] public string? Employment { get; set; }
    [BindProperty(SupportsGet = true, Name = "terceiro")] public Guid? ThirdParty { get; set; }
    [BindProperty(SupportsGet = true, Name = "encarregados")] public bool Supervisors { get; set; }
    [BindProperty(SupportsGet = true, Name = "biometria")] public string? WorkerBiometricStatus { get; set; }
    public bool MayManageWorkerBiometrics => Resource == SstStructure.Workers && Structure.MayManageWorkerBiometrics;
    [BindProperty(SupportsGet = true, Name = "s2240-desatualizado")] public bool ReviewExposure { get; set; }
    [BindProperty(SupportsGet = true, Name = "ambiente")] public string? SelectedExposureEnvironment { get; set; }
    [BindProperty(SupportsGet = true, Name = "nome")] public string? DirectoryName { get; set; }
    [BindProperty(SupportsGet = true, Name = "inscricao")] public string? SiteRegistration { get; set; }
    [BindProperty(SupportsGet = true, Name = "ambienteGhe")] public string? GroupEnvironment { get; set; }
    [BindProperty(SupportsGet = true, Name = "projeto")] public string? GroupProject { get; set; }
    [BindProperty(SupportsGet = true, Name = "finalInscricao")] public string? TaxIdEnding { get; set; }
    [BindProperty(SupportsGet = true, Name = "empregador")] public string? SiteEmployer { get; set; }
    [BindProperty(SupportsGet = true, Name = "responsavel")] public string? SiteResponsible { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public string? DirectoryEstablishment { get; set; }
    [BindProperty(SupportsGet = true, Name = "cbo")] public string? RoleCbo { get; set; }
    [BindProperty(SupportsGet = true, Name = "funcao")] public string? DirectoryRoleName { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? DirectoryState { get; set; }
    [BindProperty(SupportsGet = true, Name = "funcaoId")] public Guid? WorkerRole { get; set; }
    [BindProperty(SupportsGet = true, Name = "matricula")] public string? WorkerRegistration { get; set; }
    [BindProperty(SupportsGet = true, Name = "ghe")] public Guid? WorkerGroup { get; set; }
    [BindProperty(SupportsGet = true, Name = "buscaCpf")] public string? WorkerCpfFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public string? DirectoryOrder { get; set; }
    [BindProperty(SupportsGet = true, Name = "linhas")] public int? DirectoryLineLimit { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltarLista")] public bool ReturnToDirectory { get; set; }
    public string ExposureEnvironment => SelectedExposureEnvironment ?? IntegrationCatalog.Production;
    public string Resource { get; private set; } = "";
    public bool HasDirectory => Resource is SstStructure.Establishments or SstStructure.Roles or SstStructure.Workers or SstStructure.Groups;
    public string DirectoryStateFilter => DirectoryState ?? (Archived ? "arquivados" : "ativos");
    public string Title => Resource switch
    {
        SstStructure.Establishments => "Estabelecimentos",
        SstStructure.Roles => "Setores e funções",
        SstStructure.Workers => Supervisors ? "Encarregados" : "Trabalhadores",
        SstStructure.ExternalEnvironments => "Ambientes externos",
        SstStructure.ThirdParties => "Empresas e prestadores terceirizados",
        _ => "Ambientes e grupos de exposição"
    };
    public string RecordName => Resource switch
    {
        SstStructure.Establishments => "estabelecimento", SstStructure.Roles => "função",
        SstStructure.Workers => Supervisors ? "encarregado" : "trabalhador",
        SstStructure.ExternalEnvironments => "ambiente externo", SstStructure.ThirdParties => "terceiro", _ => "grupo de exposição"
    };
    public string NameLabel => Resource switch
    {
        SstStructure.Establishments => "Estabelecimento", SstStructure.Roles => "Função", SstStructure.Workers => "Nome do trabalhador",
        SstStructure.ExternalEnvironments => "Nome do ambiente", SstStructure.ThirdParties => "Nome do terceiro", _ => "Nome do grupo"
    };
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    protected void SetResource(string resource)
    {
        Structure.Require(resource);
        Resource = resource;
    }

    public string Link(string suffix = "", int? page = null, string? handler = null, string? order = null, bool? returnToDirectory = null, bool clearWorkerCpf = false) =>
        QueryHelpers.AddQueryString($"{Request.PathBase}/{Resource}{suffix}", new Dictionary<string, string?>
        {
            ["q"] = Search, ["pai"] = Parent?.ToString("D"), ["arquivados"] = Archived ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler,
            ["afastados-hoje"] = AbsentToday ? "true" : null, ["exames-pendentes"] = PendingExams ? "true" : null,
            ["vinculo"] = Employment, ["s2240-desatualizado"] = ReviewExposure ? "true" : null,
            ["terceiro"] = Resource == SstStructure.Workers ? ThirdParty?.ToString("D") : null,
            ["encarregados"] = Resource == SstStructure.Workers && Supervisors ? "true" : null,
            ["biometria"] = MayManageWorkerBiometrics ? WorkerBiometricStatus : null,
            ["ambiente"] = ReviewExposure ? ExposureEnvironment : null,
            ["nome"] = Resource is SstStructure.Establishments or SstStructure.Workers or SstStructure.Groups ? DirectoryName : null,
            ["ambienteGhe"] = Resource == SstStructure.Groups ? GroupEnvironment : null,
            ["projeto"] = Resource == SstStructure.Groups ? GroupProject : null,
            ["inscricao"] = Resource == SstStructure.Establishments ? SiteRegistration : null,
            ["finalInscricao"] = Resource == SstStructure.ThirdParties ? TaxIdEnding : null,
            ["empregador"] = Resource == SstStructure.Establishments ? SiteEmployer : null,
            ["responsavel"] = Resource == SstStructure.Establishments ? SiteResponsible : null,
            ["estabelecimento"] = Resource is SstStructure.Roles or SstStructure.Workers ? DirectoryEstablishment : null,
            ["cbo"] = Resource == SstStructure.Roles ? RoleCbo : null,
            ["funcao"] = Resource is SstStructure.Roles or SstStructure.Workers or SstStructure.Groups ? DirectoryRoleName : null,
            ["situacao"] = Resource is SstStructure.Roles or SstStructure.Workers ? DirectoryState : null,
            ["funcaoId"] = Resource == SstStructure.Workers ? WorkerRole?.ToString("D") : null,
            ["matricula"] = Resource == SstStructure.Workers ? WorkerRegistration : null,
            ["ghe"] = Resource == SstStructure.Workers ? WorkerGroup?.ToString("D") : null,
            ["buscaCpf"] = Resource == SstStructure.Workers && !clearWorkerCpf ? WorkerCpfFilter : null,
            ["ordem"] = HasDirectory ? order ?? DirectoryOrder : null,
            ["linhas"] = HasDirectory ? DirectoryLineLimit?.ToString(CultureInfo.InvariantCulture) : null,
            ["voltarLista"] = HasDirectory && (returnToDirectory ?? ReturnToDirectory) ? "true" : null
        });
}

public sealed class SstStructureDirectoryModel(SstStructure service, Access access, SstWorkerTransfers transfers, SstPpeSignatures signatures) : SstStructurePage(service)
{
    public bool MayReadClient => access.Unit.Can(Tonni.Modules.Permission.Clients);
    public bool MayExportExternal => Resource == SstStructure.ExternalEnvironments && Structure.MayExportOccupationalStructure;
    public bool MayReadClinical => access.Unit.Can(Tonni.Modules.Permission.Clinical);
    public bool MayReviewExposure => Structure.MayReviewExposure;
    public bool MayManageExamContact => access.Unit.Administrator;
    public bool MayReadPpeSheets => access.Unit.Can(Tonni.Modules.Permission.Reports);
    public bool MayTransferWorkers => access.Unit.Administrator;
    public IReadOnlyList<SstTransferRelation> Transfers { get; private set; } = [];
    public IReadOnlyDictionary<Guid, SstWorkerTermStatus> WorkerTerms { get; private set; } = new Dictionary<Guid, SstWorkerTermStatus>();
    public bool TransferredOut => Transfers.Any(row => row.Outgoing);
    public IReadOnlyList<SstStructureRow> Rows { get; private set; } = [];
    public SstDirectoryPage<SstEstablishmentFilter, SstStructureRow>? SitePage { get; private set; }
    public SstDirectoryPage<SstRoleDirectoryFilter, SstStructureRow>? RolePage { get; private set; }
    public SstDirectoryPage<SstWorkerDirectoryFilter, SstWorkerDirectoryRow>? WorkerPage { get; private set; }
    public SstDirectoryPage<SstGroupDirectoryFilter, SstGroupDirectoryRow>? GroupPage { get; private set; }
    public IReadOnlyList<SstChoice> GroupSites { get; private set; } = [];
    public IReadOnlyList<SstChoice> RoleSites { get; private set; } = [];
    public IReadOnlyList<SstChoice> ThirdPartyEmployers { get; private set; } = [];
    public IReadOnlyList<SstChoice> WorkerThirdParties { get; private set; } = [];
    public IReadOnlyList<SstChoice> WorkerGroups { get; private set; } = [];
    public SstChoice? WorkerRoleOption { get; private set; }
    public SstStructureRow? Detail { get; private set; }
    public SstMembership Membership { get; private set; } = new([], [], []);
    public IReadOnlyList<SstExposureReview> ExposureReviews { get; private set; } = [];

    public string ExposureLink(Guid id) => ReviewExposure ? Link($"/{id:D}") : Link($"/{id:D}?s2240-desatualizado=true");
    public string DirectorySort(string column) => Link(page: 1, order: (DirectoryOrder ?? "nome") == column ? "-" + column : column);
    public string DirectorySortDirection(string column) => (DirectoryOrder ?? "nome") == column ? "ascending"
        : DirectoryOrder == "-" + column ? "descending" : "none";
    public string RoleWorkers(SstStructureRow role) => QueryHelpers.AddQueryString($"{Request.PathBase}/trabalhadores",
        new Dictionary<string, string?> { ["pai"] = role.Form.Parent?.ToString("D"), ["funcaoId"] = role.Id.ToString("D") });
    public string WorkerTermLink(Guid id, bool detail = false) => QueryHelpers.AddQueryString($"{Request.PathBase}/epis/assinaturas/termo/{id:D}",
        "voltar", Link(detail ? $"/{id:D}" : ""));

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do cadastro.");
        if (id.HasValue) await LoadAsync(id.Value, ct);
        else if (recurso == SstStructure.Workers)
        {
            try { await LoadWorkerDirectoryAsync(ct); }
            catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        }
        else if (recurso == SstStructure.Groups)
        {
            GroupSites = await Structure.GroupDirectorySitesAsync(ct);
            try
            {
                GroupPage = await Structure.GroupDirectoryAsync(new(Search, Parent, DirectoryName, GroupEnvironment, DirectoryRoleName,
                    GroupProject, Archived, DirectoryOrder, Index, DirectoryLineLimit), ct);
                PageNumber = GroupPage.Page;
            }
            catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        }
        else if (HasDirectory && !AbsentToday && !PendingExams && !ReviewExposure && string.IsNullOrWhiteSpace(Employment))
        {
            if (recurso == SstStructure.Roles) RoleSites = await Structure.RoleDirectorySitesAsync(ct);
            try
            {
                if (recurso == SstStructure.Establishments)
                {
                    SitePage = await Structure.EstablishmentPageAsync(new(Search, Parent, DirectoryName, SiteRegistration, SiteEmployer,
                        SiteResponsible, Archived, DirectoryOrder, Index, DirectoryLineLimit), ct);
                    PageNumber = SitePage.Page;
                }
                else
                {
                    RolePage = await Structure.RoleDirectoryAsync(new(Search, Parent, DirectoryEstablishment, RoleCbo, DirectoryRoleName,
                        DirectoryStateFilter, DirectoryOrder, Index, DirectoryLineLimit), ct);
                    PageNumber = RolePage.Page;
                }
            }
            catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        }
        else if (recurso == SstStructure.ThirdParties)
        {
            ThirdPartyEmployers = await Structure.ThirdPartyEmployersAsync(Archived, ct);
            try { Rows = await Structure.ListAsync(recurso, Search, Parent, Archived, Index, ct, taxIdEnding: TaxIdEnding); }
            catch (Tonni.Application.InvalidData error) { TaxIdEnding = null; return FormError(error.Message); }
        }
        else Rows = await Structure.ListAsync(recurso, Search, Parent, Archived, Index, ct, AbsentToday, PendingExams,
            Employment, ReviewExposure, ExposureEnvironment);
        return Page();
    }

    public async Task<IActionResult> OnPostBuscarCpfAsync([FromRoute] string recurso, string? cpf, CancellationToken ct)
    {
        SetResource(recurso);
        if (recurso != SstStructure.Workers) throw new MissingRecord();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do cadastro.");
            WorkerCpfFilter = await Structure.CreateWorkerCpfFilterAsync(cpf, ct);
            return LocalRedirect(Link(page: 1));
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadWorkerOptionsAsync(ct);
            return FormError(error.Message);
        }
    }

    private async Task LoadWorkerDirectoryAsync(CancellationToken ct)
    {
        await LoadWorkerOptionsAsync(ct);
        WorkerPage = await Structure.WorkerDirectoryAsync(new(Search, Parent, WorkerRole, WorkerGroup, DirectoryName, WorkerRegistration,
            DirectoryEstablishment, DirectoryRoleName, DirectoryStateFilter, DirectoryOrder, Index, DirectoryLineLimit,
            AbsentToday, PendingExams, Employment, ReviewExposure, ExposureEnvironment, WorkerCpfFilter, Supervisors, ThirdParty,
            WorkerBiometricStatus), ct);
        PageNumber = WorkerPage.Page;
        if (MayReadPpeSheets)
            WorkerTerms = await signatures.WorkerTermStatusesAsync(WorkerPage.Items.Select(row => row.Worker.Id).ToArray(), ct);
    }

    private async Task LoadWorkerOptionsAsync(CancellationToken ct)
    {
        if (WorkerRole is Guid role)
        {
            WorkerRoleOption = await Structure.WorkerRoleOptionAsync(role, Parent, ct);
            Parent ??= WorkerRoleOption.Establishment;
        }
        RoleSites = await Structure.RoleDirectorySitesAsync(ct);
        WorkerGroups = await Structure.WorkerDirectoryGroupsAsync(null, ct);
        WorkerThirdParties = await Structure.ThirdPartyOptionsAsync(null, true, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] string recurso, [FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        SetResource(recurso);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a versão do cadastro.");
            await Structure.SetActiveAsync(recurso, id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Cadastro restaurado." : "Cadastro arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnGetPlanilhaAsync([FromRoute] string recurso, [FromQuery] Guid[]? selecionados, CancellationToken ct)
    {
        SetResource(recurso);
        if (Resource != SstStructure.ExternalEnvironments) throw new MissingRecord();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos ambientes externos.");
        var rows = await Structure.ExportExternalEnvironmentsAsync(Parent, Search, Archived, selecionados, ct);
        return File(SstExternalSpreadsheet.Write(rows), SpreadsheetExport.ContentType, "ambientes-externos.xlsx");
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        if (ReviewExposure) ExposureReviews = await Structure.ExposureReviewsAsync(Resource, id, ExposureEnvironment, ct);
        Detail = await Structure.GetAsync(Resource, id, ct);
        Membership = await Structure.MembershipAsync(Resource, id, ct);
        if (Resource == SstStructure.Workers) Transfers = await transfers.RelationsAsync(id, ct);
    }
}
