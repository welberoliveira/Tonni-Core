using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarPremisesModel(SolarSales sales) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? Unit { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public SolarUnitView? Context { get; private set; }
    public SolarPremiseView? Detail { get; private set; }
    public SolarPage<SolarPremiseView> Premises { get; private set; } = new([], false);
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/consumo";
    public string NewLink => Unit is Guid id ? QueryHelpers.AddQueryString($"{Base}/novo", "unidade", id.ToString("D")) : $"{Base}/novo";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["p"] = page?.ToString(), ["q"] = Search, ["situacao"] = State, ["unidade"] = Unit?.ToString("D")
    });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        sales.Require(financial: true);
        if (id is Guid key)
        {
            Detail = await sales.ReadPremiseAsync(key, ct);
            Context = await sales.ReadUnitAsync(Detail.Record.UnitId, ct);
        }
        else
        {
            if (Unit.HasValue) Context = await sales.ReadUnitAsync(Unit.Value, ct);
            Premises = await sales.ListPremisesAsync(Unit, Search, State, Index, ct);
        }
    }

    public async Task<IActionResult> OnGetContaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var premise = await sales.ReadPremiseAsync(id, ct);
        var file = await sales.DownloadBillAsync(premise.Record.UnitId, id, ct);
        return File(file.Content, file.Media, file.Name);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string action, CancellationToken ct)
    {
        try
        {
            await sales.SetPremiseStateAsync(id, version, action, ct);
            return Saved("/SolarPremises", id, action == "conferir" ? "Premissas conferidas." : "Situação atualizada.");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
