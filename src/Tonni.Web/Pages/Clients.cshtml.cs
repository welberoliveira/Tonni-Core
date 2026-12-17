using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;
public sealed class ClientsModel(CompanyService service, Product product, Access access) : PageModel
{
    public bool ShowClimatePlaces => product.Slug == "climatizacao" && access.Unit.Can(Permission.Operations);
    public bool CanReadClimateAssets => ShowClimatePlaces && ClimatePermissions.CanReadAssets(access.Unit);
    public bool CanReadClimateOrders => ShowClimatePlaces && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
    public bool CanManageClimateAssets => ShowClimatePlaces && ClimatePermissions.CanManageAssets(access.Unit);
    public bool CanReadClimateStock => ShowClimatePlaces && ClimatePermissions.CanReadStock(access.Unit);
    public bool CanManageClimateStock => ShowClimatePlaces && ClimatePermissions.CanManageStock(access.Unit);
    public bool CanWithdrawClimateStock => ShowClimatePlaces && ClimatePermissions.CanWithdrawStock(access.Unit);
    public bool CanAuditClimateClient => product.Slug == "climatizacao" && access.Unit.Administrator;
    public bool ShowClimateBills => product.Slug == "climatizacao" && access.Unit.Can(Permission.Finance);
    public bool ShowClimateQuotes => ShowClimatePlaces && ClimatePermissions.CanReadQuotes(access.Unit);
    public bool ShowClimatePortal => ShowClimatePlaces && ClimatePortal.CanManage(access.Unit);
    public bool Sst => product.Slug == "sst";
    public bool Rental => product.Slug == "locacao";
    public bool Security => product.Slug == "seguranca";
    public bool Climate => product.Slug == "climatizacao";
    public bool MayManageClients => access.CanAccessClients(product.Slug, manage: true);
    public bool MayManageClimateCustomerAccess => ShowClimatePlaces && ClimateCustomerSpace.CanManage(access.Unit);
    public ClimateClientFilter ClimateFilter { get; private set; } = new();
    public ClimateClientDirectoryPage? ClimateDirectory { get; private set; }
    public bool ShowSstEstablishments => Sst && access.Unit.Can(Permission.Operations);
    public bool ShowExtinguisherCustomerAssets => product.Slug == "extintores" && access.Unit.Can(Permission.Reports);
    public bool ShowSecurityEquipment => Security && access.Unit.Can(Permission.Operations);
    public bool ShowSolarUnits => product.Slug == "energia-solar" && access.Unit.Can(Permission.Operations);
    public bool ShowReceivableBalance => product.Slug is "agua-e-gas" or "locacao" && access.Unit.Can(Permission.Finance);
    public bool ShowRentalReminders => product.Slug == "locacao" && access.RentalModuleEnabled(RentalModules.Reminders) && access.Unit.Can(Permission.Operations);
    public bool ShowClientImport => product.Slug switch
    {
        "seguranca" => access.Unit.Can(Permission.Clients),
        "locacao" => access.RentalModuleEnabled(RentalModules.Imports) && DirectoryCsvImports.Available(DirectoryCsvImports.Clients, access.Unit),
        _ => false
    };
    public string ClientImportLabel => product.Slug == "seguranca" ? DirectoryCsvImports.SecurityTitle : "Importar CSV";
    public IReadOnlyList<ClientRow> Clients { get; private set; } = [];
    public ClientRow? Detail { get; private set; }
    public string? Search { get; private set; }
    public bool Archived { get; private set; }
    public int PageNumber { get; private set; }
    public SecurityClientFilter SecurityFilter { get; private set; } = new();
    public bool HasNextPage { get; private set; }
    public const int PageSize = 25;
    public SstEmployerFilter EmployerFilter { get; private set; } = new(null, null, null, null, null, null, null, null);
    public SstDirectoryPage<SstEmployerFilter, ClientRow>? Employers { get; private set; }
    public RentalClientFilter RentalFilter { get; private set; } = new();
    public RentalClientDirectoryPage? RentalDirectory { get; private set; }
    public string? Error { get; private set; }

    public string SecurityEquipmentForm(Guid customer) =>
        SecurityRecordForm.ClientRegistration(Request, "equipamentos", customer, SecurityFilter, PageNumber);

    public string DirectoryAddress(Guid? id = null, int? page = null) => Security
        ? SecurityClientRoutes.Directory(Request, SecurityFilter, page ?? PageNumber, id)
        : Climate ? ClimateClientRoutes.Directory(Request, ClimateFilter with { Page = page ?? ClimateFilter.Page }, id)
        : Url.Page("/Clients", new { id, q = Search, p = page ?? PageNumber, arquivados = Archived })!;

    public string StatusAction() => Security || Climate
        ? QueryHelpers.AddQueryString(DirectoryAddress(), "handler", "Situacao")
        : Url.Page("/Clients", "Situacao")!;

    public string EmployerAddress(Guid? id = null, int? page = null, string? order = null) =>
        SstEmployerRoutes.Directory(Request, EmployerFilter with { Page = page ?? EmployerFilter.Page, Order = order ?? EmployerFilter.Order }, id);

    public string FormAddress(Guid? id = null)
    {
        if (Rental)
            return QueryHelpers.AddQueryString(RecordForm.Address(Request, "clientes", id, null, null, false),
                RentalClientRoutes.ReturnParameter, RentalAddress());
        if (Security) return SecurityClientRoutes.Form(Request, SecurityFilter, PageNumber, id);
        if (Climate) return ClimateClientRoutes.Form(Request, ClimateFilter, id);
        if (!Sst) return RecordForm.Address(Request, "clientes", id, Search, PageNumber, Archived);
        var form = RecordForm.Address(Request, "clientes", id, null, null, false);
        return QueryHelpers.AddQueryString(form, "voltarEmpregadores", EmployerAddress());
    }

    public string EmployerOrder(string column) => EmployerAddress(page: 1, order: EmployerFilter.Order == column ? "-" + column : column);
    public string EmployerSort(string column) => EmployerFilter.Order == column ? "ascending"
        : EmployerFilter.Order == "-" + column ? "descending" : "none";
    public string ClimatePortalAddress(bool ownAccess) => ClimateClientRoutes.Directory(Request, ClimateFilter with { OwnAccess = ownAccess, Page = 1 });
    public string ClimateStatusAddress(string status) => ClimateClientRoutes.Directory(Request, ClimateFilter with { Status = status, Page = 1 });
    public string ClimateBatchAction() => QueryHelpers.AddQueryString(DirectoryAddress(), "handler", "SituacaoEmLote");
    public string RentalAddress(Guid? id = null, int? page = null) =>
        RentalClientRoutes.Directory(Request, RentalFilter with { Page = page ?? RentalFilter.Page }, id);
    public string RentalIndicator(string? indicator) =>
        RentalClientRoutes.Directory(Request, RentalFilter with { Page = 1, Indicator = indicator });

    public async Task OnGetAsync(string? q, Guid? id, bool arquivados, int? p, string? nome, string? email, string? inscricao,
        string? situacao, string? ordem, int? linhas, string? indicador, int? tamanho, bool portal, CancellationToken ct)
    {
        Search = q;
        Archived = arquivados;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id is Guid client)
            Detail = Security ? await service.SecurityClientAsync(client, ct) : await service.ClientAsync(client, ct);
        if (Climate)
        {
            await LoadClimateClientsAsync(new(q, situacao ?? (arquivados ? "inativos" : null), p, tamanho, portal), ct);
            return;
        }
        if (Rental)
        {
            RentalFilter = new(q, situacao ?? (Archived ? "arquivados" : "ativos"), indicador, PageNumber);
            try
            {
                if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de clientes.");
                RentalDirectory = await service.RentalClientsAsync(RentalFilter, ct);
                RentalFilter = RentalDirectory.Filter;
            }
            catch (Tonni.Application.InvalidData error)
            {
                Error = error.Message;
                Response.StatusCode = StatusCodes.Status400BadRequest;
            }
            return;
        }
        if (Security)
        {
            SecurityFilter = SecurityClientRoutes.Read(Request, q, arquivados);
            try
            {
                if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de clientes.");
                var rows = await service.SecurityClientsAsync(SecurityFilter, (PageNumber - 1) * PageSize, PageSize + 1, ct);
                Clients = rows.Take(PageSize).ToArray();
                HasNextPage = rows.Count > PageSize && PageNumber < 10000;
            }
            catch (Tonni.Application.InvalidData error)
            {
                Error = error.Message;
                Response.StatusCode = StatusCodes.Status400BadRequest;
            }
            return;
        }
        if (!Sst)
        {
            Clients = await service.ClientsAsync(q, (PageNumber - 1) * PageSize, PageSize, ct, Archived);
            HasNextPage = Clients.Count == PageSize;
            return;
        }
        EmployerFilter = new(q, nome, email, inscricao, situacao ?? (Archived ? "arquivados" : "ativos"), ordem, PageNumber, linhas);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de empregadores.");
            Employers = await service.SstEmployersAsync(EmployerFilter, ct);
            EmployerFilter = Employers.Filter with { Page = Employers.Page, Size = Employers.Size };
        }
        catch (Tonni.Application.InvalidData error)
        {
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
        }
    }
    public async Task<IActionResult> OnPostAsync(string name, string? document, string address, string? contact, string? email, CancellationToken ct)
    {
        await service.AddClientAsync(new ClientInput(name, document, address, contact ?? "", email ?? ""), ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostEditarAsync(Guid id, int version, int companyVersion, string name, string? document,
        string address, string? contact, string? email, CancellationToken ct)
    {
        await service.EditClientAsync(id, new ClientInput(name, document, address, contact ?? "", email ?? ""), version, companyVersion, ct);
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, bool active, int version, string? voltarEmpregadores, string? voltarClientesLocacao,
        string? q, int? p, bool arquivados, string? situacao, int? tamanho, bool portal, CancellationToken ct)
    {
        if (Climate) return await ChangeClimateStatusesAsync(new(active, [new(id, version)]), new(q, situacao ?? (arquivados ? "inativos" : null), p, tamanho, portal), ct);
        if (Security && !ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da ficha e da busca.");
        await service.SetClientActiveAsync(id, active, version, ct);
        if (Security)
        {
            var filter = SecurityClientRoutes.Read(Request, q, arquivados);
            var page = Math.Clamp(p ?? 1, 1, 10000);
            if (page > 1 && (await service.SecurityClientsAsync(filter, (page - 1) * PageSize, 1, ct)).Count == 0) page--;
            TempData["RegistroSalvo"] = active ? "Cliente restaurado." : "Cliente arquivado.";
            return LocalRedirect(SecurityClientRoutes.Directory(Request, filter, page));
        }
        if (Sst && SstEmployerRoutes.SafeDirectory(Request, Url, voltarEmpregadores) is { } back)
        {
            TempData["RegistroSalvo"] = active ? "Empregador restaurado." : "Empregador arquivado.";
            return LocalRedirect(back);
        }
        if (Rental && RentalClientRoutes.SafeDirectory(Request, Url, voltarClientesLocacao) is { } rentalBack)
        {
            TempData["RegistroSalvo"] = active ? "Cliente restaurado." : "Cliente arquivado.";
            return LocalRedirect(rentalBack);
        }
        return RedirectToPage(new { arquivados = !active });
    }

    public async Task<IActionResult> OnPostSituacaoEmLoteAsync(bool? active, string[]? selected, string? q, string? situacao, int? p, int? tamanho, bool portal, CancellationToken ct)
    {
        if (!Climate) throw new MissingRecord();
        var filter = new ClimateClientFilter(q, situacao, p, tamanho, portal);
        var targets = new List<ClimateClientStatusTarget>();
        foreach (var value in selected ?? [])
        {
            var parts = value.Split(':', 2);
            if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "D", out var id) || !int.TryParse(parts[1], out var version))
                return await ClimateDirectoryErrorAsync(filter, "Confira a seleção de clientes.", 400, ct);
            targets.Add(new(id, version));
        }
        return await ChangeClimateStatusesAsync(new(active, targets.ToArray()), filter, ct);
    }

    private async Task<IActionResult> ChangeClimateStatusesAsync(ClimateClientStatusInput input, ClimateClientFilter filter, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a seleção de clientes.");
            var count = await service.SetClimateClientStatusesAsync(input, ct);
            TempData["RegistroSalvo"] = count == 0 ? "Os clientes selecionados já estão nessa situação."
                : input.Active == true ? $"Clientes restaurados: {count}." : $"Clientes arquivados: {count}.";
            return LocalRedirect(ClimateClientRoutes.Directory(Request, filter));
        }
        catch (Tonni.Application.InvalidData error) { return await ClimateDirectoryErrorAsync(filter, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ClimateDirectoryErrorAsync(filter, error.Message, 409, ct); }
    }

    private async Task<IActionResult> ClimateDirectoryErrorAsync(ClimateClientFilter filter, string error, int status, CancellationToken ct)
    {
        await LoadClimateClientsAsync(filter, ct, validateBinding: false);
        Error = error;
        Response.StatusCode = status;
        return Page();
    }

    private async Task LoadClimateClientsAsync(ClimateClientFilter filter, CancellationToken ct, bool validateBinding = true)
    {
        ClimateFilter = filter;
        try
        {
            if (validateBinding && !ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de clientes.");
            ClimateDirectory = await service.ClimateClientsAsync(filter, ct);
            ClimateFilter = ClimateDirectory.Filter;
        }
        catch (Tonni.Application.InvalidData error)
        {
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
        }
    }
}
