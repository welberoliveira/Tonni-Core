using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarSizingDirectoryModel(SolarEngineering service, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    public SolarSizingOrigin? Origin { get; private set; }
    public SolarSizingView? Detail { get; private set; }
    public SolarPage<SolarSizingView> Scenarios { get; private set; } = new([], false);
    public bool CanSelect { get; private set; }
    public bool Finance => service.Finance;
    public bool MayCompare => Finance && access.SolarModuleEnabled(SolarPlanModules.Comparison);
    public string? MissingBasis { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/dimensionamento";
    public string NewLink => Order is Guid id ? QueryHelpers.AddQueryString($"{Base}/novo", "ordem", id.ToString("D")) : $"{Base}/novo";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["p"] = page?.ToString(), ["arquivados"] = Archived ? "true" : null, ["ordem"] = Order?.ToString("D") });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key)
        {
            Detail = await service.ReadSizingAsync(key, ct);
            if (Detail.Active && Detail.Confirmed && !Detail.Selected) CanSelect = await service.CanSelectSizingAsync(Detail.Order, ct);
        }
        else
        {
            Scenarios = await service.ListSizingAsync(Order, Search, Archived, Index, ct);
            if (Order is Guid order)
            {
                try { Origin = await service.ReadSizingOriginAsync(order, ct); }
                catch (InvalidData error) { MissingBasis = error.Message; }
            }
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string action, CancellationToken ct)
    {
        try
        {
            await service.UpdateSizingAsync(id, version, action, ct);
            return Saved("/SolarSizingDirectory", id, action == "selecionar" ? "Cenário selecionado para o dimensionamento da operação." : "Situação do cenário atualizada.");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
