using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestCommissionPage(PestCommissionClosings service) : RecordForm
{
    protected PestCommissionClosings Service { get; } = service;
    [BindProperty(Name = "mes", SupportsGet = true)] public string? Month { get; set; }
    [BindProperty(Name = "pessoa", SupportsGet = true)] public string? Person { get; set; }
    [BindProperty(Name = "situacao", SupportsGet = true)] public string? State { get; set; }
    public string BasePath => $"{Request.PathBase}{PestCommissionClosings.Path}";
    public bool CanManage => Service.CanManage;

    public string Link(string suffix = "", string? month = null, string? handler = null, string? format = null) =>
        QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        { ["mes"] = month ?? Month, ["pessoa"] = Person, ["q"] = Search, ["situacao"] = State, ["handler"] = handler, ["formato"] = format });

    public static string Competence(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public static string MonthLabel(DateOnly month) => month.ToString("MMMM 'de' yyyy", PestCommissionClosings.Portuguese);
}

public sealed class PestCommissionDirectoryModel(PestCommissionClosings service) : PestCommissionPage(service)
{
    public PestCommissionDashboard? Dashboard { get; private set; }
    public PestCommissionDetail? Detail { get; private set; }
    [BindProperty] public PestCommissionPayoutInput Payment { get; set; } = new(Guid.Empty, 0, null, null, null, 0);
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Reason { get; set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das comissões.");
        if (id.HasValue)
        {
            await LoadDetailAsync(id.Value, ct);
            return Page();
        }
        Dashboard = await Service.DashboardAsync(new(Month, Search, Person, State), formato == "csv", ct);
        Month = Competence(Dashboard.Month);
        return formato == "csv" ? PestCommissionExport.File(Dashboard) : Page();
    }

    public Task<IActionResult> OnPostPagarAsync([FromRoute] Guid id, CancellationToken ct) => ChangeAsync(id,
        () => Service.PayoutAsync(id, Payment, ct), "Baixa consolidada registrada.", ct);

    public Task<IActionResult> OnPostReabrirAsync([FromRoute] Guid id, CancellationToken ct) => ChangeAsync(id,
        () => Service.ReopenAsync(id, Version, Reason, ct), "Fechamento reaberto.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> action, string message, CancellationToken ct)
    {
        Service.RequireManager();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do fechamento.");
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await LoadDetailAsync(id, ct);
            ModelState.Clear();
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await Service.DetailAsync(id, ct);
        Month ??= Competence(Detail.Closing.Month);
        Payment = new(Guid.NewGuid(), Detail.Closing.Version, WorkshopPayables.Today, Payment.Method, Payment.Reference, (long)(100 * Detail.Balance));
        Version = Detail.Closing.Version;
    }
}
