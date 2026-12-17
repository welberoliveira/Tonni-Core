using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarUnitsModel(SolarSales sales) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? Client { get; set; }
    public SolarUnitView? Detail { get; private set; }
    public SolarPage<SolarUnitView> Units { get; private set; } = new([], false);
    public bool Finance => sales.Finance;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/unidades";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["q"] = Search, ["p"] = page?.ToString(), ["arquivados"] = Archived ? "true" : null, ["cliente"] = Client?.ToString("D")
    });
    public string NewLink => Client is Guid client ? QueryHelpers.AddQueryString($"{Base}/novo", "cliente", client.ToString("D")) : $"{Base}/novo";

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) Detail = await sales.ReadUnitAsync(key, ct);
        else Units = await sales.ListUnitsAsync(Search, Client, Archived, Index, ct);
    }

    public async Task<IActionResult> OnGetContaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await sales.DownloadBillAsync(id, null, ct);
        return File(file.Content, file.Media, file.Name);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await sales.SetUnitActiveAsync(id, version, active, ct);
            return Saved("/SolarUnits", id, active ? "Unidade restaurada." : "Unidade arquivada.");
        }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
