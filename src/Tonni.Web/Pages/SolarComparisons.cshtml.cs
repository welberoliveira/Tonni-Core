using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarComparisonsModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    public SolarPage<SolarComparisonView> Comparisons { get; private set; } = new([], false);
    public SolarComparisonView? Detail { get; private set; }
    public IReadOnlyList<Guid> Linkable { get; private set; } = [];
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/cenarios";
    public string NewLink => Order.HasValue ? QueryHelpers.AddQueryString($"{Base}/novo", "ordem", Order.Value.ToString("D")) : $"{Base}/novo";
    public string List(int? page = null, Guid? order = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["p"] = page?.ToString(), ["arquivados"] = Archived ? "true" : null, ["ordem"] = (order ?? Order)?.ToString("D") });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue)
        {
            Detail = await service.ReadComparisonAsync(id.Value, ct);
            Linkable = await service.LinkableComparisonScenariosAsync(Detail, ct);
        }
        else Comparisons = await service.ListComparisonsAsync(Order, Search, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string action, Guid? scenario, CancellationToken ct)
    {
        try
        {
            await service.UpdateComparisonAsync(id, version, action, scenario, ct);
            return Saved("/SolarComparisons", id, action == "vincular" ? "Cenário vinculado à operação e disponível na proposta." : "Situação do comparativo atualizada.");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await service.ComparisonPdfAsync(id, ct);
        return File(file.Content, file.Media, file.Name);
    }
}
