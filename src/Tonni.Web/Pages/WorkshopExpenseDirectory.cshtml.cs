using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopExpenseDirectoryModel(WorkshopExpenses service) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "inativas")] public bool Inactive { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;
    public bool Manage => service.Manage;
    public bool Recurrences { get; private set; }
    public IReadOnlyList<string> Categories { get; private set; } = [];
    public WorkshopExpensePage<WorkshopExpenseEntry> Entries { get; private set; } = new([], false);
    public WorkshopExpensePage<WorkshopExpensePlanRow> Plans { get; private set; } = new([], false);
    public WorkshopExpensePlanRow? Detail { get; private set; }
    public string? Error { get; private set; }

    public string Root => Request.PathBase + WorkshopExpenses.Path;
    public string FilterPath => Root + (Recurrences ? "/recorrentes" : "");
    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(FilterPath + suffix, new Dictionary<string, string?>
    {
        ["q"] = Search, ["categoria"] = Category, ["inicio"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["fim"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["inativas"] = Inactive ? "true" : null,
        ["p"] = (page ?? PageNumber) is > 1 ? (page ?? PageNumber).ToString(CultureInfo.InvariantCulture) : null
    });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros das despesas.");
        PageNumber = Math.Clamp(PageNumber, 1, 10000);
        Recurrences = Request.Path.StartsWithSegments(WorkshopExpenses.Path + "/recorrentes");
        if (id.HasValue) await LoadAsync(id.Value, ct);
        else
        {
            Categories = await service.CategoriesAsync(ct);
            if (Recurrences) Plans = await service.PlanListAsync(Search, Category, Inactive, PageNumber, ct);
            else Entries = await service.EntriesAsync(Search, Category, From, To, PageNumber, ct);
        }
    }

    public async Task<IActionResult> OnPostGerarAsync([FromRoute] Guid id, int version, DateOnly due, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o vencimento da despesa.");
            var issued = await service.GenerateAsync(id, version, due, ct);
            TempData["RegistroSalvo"] = "Despesa lançada em contas a pagar.";
            return LocalRedirect($"{Request.PathBase}/contas-a-pagar/{issued:D}");
        }
        catch (InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        Recurrences = true;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação da recorrência.");
            await service.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Recorrência reativada." : "Recorrência inativada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Recurrences = true;
        Detail = await service.GetAsync(id, ct);
        Entries = await service.EntriesAsync(null, null, null, null, PageNumber, ct, id);
    }

    private async Task<IActionResult> RetryAsync(Guid id, string message, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
