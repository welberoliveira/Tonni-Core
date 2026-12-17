using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCompanyPageModel(ClimateCompanyIdentity identity, Access access) : PageModel
{
    public static readonly (string Tab, string Label)[] Tabs =
        [("dados", "Dados"), ("marca", "Marca"), ("responsavel-tecnico", "Responsável técnico"), ("atendimento", "Atendimento"), ("fiscal", "Fiscal")];
    public static readonly (string Color, string Label)[] Colors =
        [("#0D5D73", "Azul-petróleo"), ("#2457A7", "Azul"), ("#2F7152", "Verde"), ("#9F3C68", "Rosa"), ("#A55A13", "Âmbar"), ("#404652", "Grafite")];

    [BindProperty] public ClimateCompanyData Data { get; set; } = new(null, null, Provider: new());
    [BindProperty] public ClimateCompanyBrand Brand { get; set; } = new(null, null, null);
    [BindProperty] public ClimateCompanyTechnical Technical { get; set; } = new(null, null);
    [BindProperty] public ClimateCompanyServiceSettings Service { get; set; } = new(null);
    [BindProperty] public bool RequireAttendancePhoto { get; set; }
    [BindProperty] public bool RequireCustomerSignature { get; set; }
    [BindProperty] public bool? ShowCustomerMaintenanceSpending { get; set; }
    [BindProperty] public bool? AcceptQrServiceRequests { get; set; }
    [BindProperty] public bool? UseSensorAutomaticOrders { get; set; }
    [BindProperty] public ClimateServiceDeadline[]? DeadlineRows { get; set; }
    public ClimateServiceDeadline[] DeadlinesForForm => ClimateServiceDeadlines.Rows(DeadlineRows);
    [BindProperty] public IFormFile? Logo { get; set; }
    [BindProperty] public bool RemoveLogo { get; set; }

    public string Tab { get; private set; } = "dados";
    public string? LogoPath { get; private set; }
    public string? Error { get; private set; }
    public bool MayManageFiscal => ClimatePermissions.CanFiscal(access.Unit, ClimatePermissions.FiscalRead);
    public bool MayReadFeedback => ClimateFeedback.CanRead(access.Unit);
    public bool MayShareCustomerSpending => access.Unit.Can(Tonni.Modules.Permission.Finance);
    public bool MayConfigureQr => ClimateQrRequests.CanManage(access.Unit);
    public bool MayConfigureAlarmOrders => identity.MayConfigureAlarmOrders;
    public string Branch => access.Unit.Branch;
    public bool MayEdit => identity.MayEdit;
    public string Address => Request.PathBase + ClimateCompanyIdentity.Path;

    public async Task OnGetAsync(string? aba, CancellationToken ct)
    {
        var current = await identity.ReadAsync(ct);
        Tab = Tabs.Any(item => item.Tab == aba) ? aba! : "dados";
        Data = current.Data with { Provider = current.Data.Provider ?? new() };
        Brand = current.Brand;
        Technical = current.Technical;
        Service = current.Service;
        RequireAttendancePhoto = Service.RequireAttendancePhoto == true;
        RequireCustomerSignature = Service.RequireCustomerSignature == true;
        DeadlineRows = Service.Deadlines;
        ShowCustomerMaintenanceSpending = Service.ShowCustomerMaintenanceSpending;
        AcceptQrServiceRequests = Service.AcceptQrServiceRequests;
        UseSensorAutomaticOrders = Service.UseSensorAutomaticOrders;
        LogoPath = current.LogoPath;
    }

    public Task<IActionResult> OnPostDadosAsync(CancellationToken ct) =>
        SaveAsync("dados", () => identity.SaveDataAsync(Data, ct), ct);

    public Task<IActionResult> OnPostMarcaAsync(CancellationToken ct) =>
        SaveAsync("marca", async () =>
        {
            using var uploads = new UploadedFiles(Logo is null ? [] : [Logo]);
            await identity.SaveBrandAsync(Brand, uploads.Items.SingleOrDefault(), RemoveLogo, ct);
        }, ct);

    public Task<IActionResult> OnPostTecnicoAsync(CancellationToken ct) =>
        SaveAsync("responsavel-tecnico", () => identity.SaveTechnicalAsync(Technical, ct), ct);

    public Task<IActionResult> OnPostAtendimentoAsync(CancellationToken ct) =>
        SaveAsync("atendimento", () => identity.SaveServiceAsync(Service with
        {
            RequireAttendancePhoto = RequireAttendancePhoto, RequireCustomerSignature = RequireCustomerSignature, Deadlines = DeadlineRows,
            ShowCustomerMaintenanceSpending = ShowCustomerMaintenanceSpending, AcceptQrServiceRequests = AcceptQrServiceRequests,
            UseSensorAutomaticOrders = UseSensorAutomaticOrders
        }, ct), ct);

    private async Task<IActionResult> SaveAsync(string tab, Func<Task> save, CancellationToken ct)
    {
        identity.RequireEditor();
        Tab = tab;
        LogoPath = (await identity.ReadAsync(ct)).LogoPath;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos de Minha empresa.");
            await save();
        }
        catch (Tonni.Application.InvalidData error) { return Fail(error.Message, 400); }
        catch (ConcurrentEdit error) { return Fail(error.Message, 409); }
        catch (DbUpdateConcurrencyException) { return Fail(new ConcurrentEdit().Message, 409); }
        TempData["RegistroSalvo"] = "Configuração da empresa salva.";
        return LocalRedirect(Address + "?aba=" + tab);
    }

    private IActionResult Fail(string message, int status)
    {
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
