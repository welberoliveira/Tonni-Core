using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateRecurrencesModel(ClimateBilling service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public ClimateRecurrenceView? Detail { get; private set; }
    public IReadOnlyList<ClimateRecurrenceRow> Rows { get; private set; } = [];
    public bool Manage => service.Manage;
    public string BasePath => $"{Request.PathBase}/recebimentos/recorrencias";
    public string PageLink(int page) => QueryHelpers.AddQueryString(BasePath, new Dictionary<string, string?>
    {
        ["q"] = Search, ["tipo"] = Kind, ["arquivados"] = Archived ? "true" : null, ["p"] = page > 1 ? page.ToString() : null
    });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da lista.");
        if (id.HasValue) Detail = await service.RecurrenceAsync(id.Value, ct);
        else Rows = await service.RecurrencesAsync(Search, string.IsNullOrEmpty(Kind) ? null : Kind, Archived, PageIndex, ct);
    }

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct) =>
        ChangeAsync(id, async () =>
        {
            await service.SetRecurrenceActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Recorrência restaurada." : "Recorrência arquivada.";
            return LocalRedirect($"{BasePath}/{id:D}");
        }, ct);

    public Task<IActionResult> OnPostGerarAsync([FromRoute] Guid id, int version, DateOnly due, CancellationToken ct) =>
        ChangeAsync(id, async () =>
        {
            var bill = await service.GenerateRecurrenceAsync(id, version, due, ct);
            TempData["RegistroSalvo"] = "Lançamento da recorrência gerado.";
            return LocalRedirect($"{Request.PathBase}/recebimentos/{bill:D}");
        }, ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task<IActionResult>> action, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados enviados.");
            return await action();
        }
        catch (Tonni.Application.InvalidData error) { Detail = await service.RecurrenceAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await service.RecurrenceAsync(id, ct); return FormError(error.Message, 409); }
    }
}
