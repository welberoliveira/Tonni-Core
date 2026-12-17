using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarLayoutsModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    public SolarPage<SolarLayoutView> Arrangements { get; private set; } = new([], false);
    public SolarLayoutView? Detail { get; private set; }
    public bool CanChange { get; private set; }
    public bool Manage => service.Manage;
    public bool MayOpenProposal => service.Finance;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/projeto-tecnico";
    public string NewLink => Order.HasValue ? QueryHelpers.AddQueryString($"{Base}/novo", "ordem", Order.Value.ToString("D")) : $"{Base}/novo";
    public string List(int? page = null, Guid? order = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["p"] = page?.ToString(), ["arquivados"] = Archived ? "true" : null, ["ordem"] = (order ?? Order)?.ToString("D") });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue)
        {
            Detail = await service.ReadLayoutAsync(id.Value, ct);
            CanChange = await service.MayChangeLayoutAsync(Detail.Order, ct);
            return;
        }
        Arrangements = await service.ListLayoutsAsync(Order, Search, Archived, Index, ct);
        CanChange = Order.HasValue ? await service.MayChangeLayoutAsync(Order.Value, ct) : (await service.LayoutOrdersAsync(ct)).Count > 0;
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string action, CancellationToken ct)
    {
        try
        {
            await service.UpdateLayoutAsync(id, version, action, ct);
            return Saved("/SolarLayouts", id, action == "aprovar" ? "Arranjo aprovado e vinculado à operação." : "Situação do arranjo atualizada.");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetPlantaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var plan = await service.DownloadPlanAsync(id, ct);
        return File(plan.Content, plan.Media, plan.Name);
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var pdf = await service.LayoutPdfAsync(id, ct);
        return File(pdf.Content, pdf.Media, pdf.Name);
    }
}
