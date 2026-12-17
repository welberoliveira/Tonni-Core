using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherRechargePlansModel(ExtinguisherRechargePlans plans, FiscalDocuments fiscal, Access access) : PageModel
{
    public RechargePlanRow? Detail { get; private set; }
    public IReadOnlyList<RechargePlanRow> Rows { get; private set; } = [];
    public IReadOnlyList<RechargeOccurrenceRow> Occurrences { get; private set; } = [];
    public bool ShowPrice => plans.ShowPrice;
    public bool CanContact => access.Unit.Can(Tonni.Modules.Permission.Clients);
    private IReadOnlyDictionary<Guid, Guid> Charges { get; set; } = new Dictionary<Guid, Guid>();
    public string? FiscalLink(RechargeOccurrenceRow entry) => entry.OrderId is Guid order && entry.Status == "Concluído"
        && Charges.TryGetValue(order, out var charge) ? $"{Request.PathBase}/fiscal/novo?origem=cobranca:{charge:D}" : null;
    public string DocumentPath(Guid id) => Request.PathBase + $"/recargas-programadas/{id:D}" + ExtinguisherRechargeDocuments.Suffix;
    public DateOnly Today => ExtinguisherAgendaModelDate.Today;
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? ListStatus { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? ListPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "historico")] public int? HistoryPage { get; set; }
    public string Status => ListStatus ?? "ativos";
    public int PageNumber => Math.Clamp(ListPage ?? 1, 1, 10000);
    public int OccurrencePage => Math.Clamp(HistoryPage ?? 1, 1, 10000);
    public string? Error { get; private set; }
    public Guid Operation { get; } = Guid.NewGuid();
    public const int PageSize = 25;
    public static string Money(decimal? amount) => amount?.ToString("C", CultureInfo.GetCultureInfo("pt-BR")) ?? "—";

    public static string Address(HttpRequest request, Guid? id, string? search, string? status, int? page)
    {
        var path = $"{request.PathBase}/recargas-programadas";
        if (id.HasValue) path += $"/{id.Value:D}";
        return QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
        {
            ["q"] = search, ["situacao"] = status, ["p"] = page?.ToString(CultureInfo.InvariantCulture)
        });
    }

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        plans.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de recarga.");
        if (id.HasValue) await LoadAsync(id.Value, ct);
        else Rows = await plans.ListAsync(Search, Status, Today, PageNumber, PageSize, ct);
    }

    public async Task<IActionResult> OnPostProgramarAsync(Guid id, Guid operation, int version, CancellationToken ct)
    {
        try
        {
            await plans.GenerateAsync(id, operation, version, ct);
            TempData["RegistroSalvo"] = "Recarga agendada. Confira o compromisso e a próxima data do plano.";
            return RedirectToPage(new { id, q = Search, situacao = ListStatus, p = ListPage, historico = HistoryPage });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            await plans.SetActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Plano de recarga reativado." : "Plano de recarga cancelado.";
            return RedirectToPage(new { id, q = Search, situacao = ListStatus, p = ListPage, historico = HistoryPage });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await plans.GetAsync(id, ct);
        Occurrences = await plans.HistoryAsync(id, OccurrencePage, PageSize, ct);
        Charges = await fiscal.WorkshopChargesForCompletedOrdersAsync(Occurrences.Where(row => row.Status == "Concluído")
            .Select(row => row.OrderId).OfType<Guid>(), ct);
    }

    private async Task<IActionResult> RetryAsync(Guid id, Exception error, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Error = error.Message;
        Response.StatusCode = status;
        return Page();
    }
}
