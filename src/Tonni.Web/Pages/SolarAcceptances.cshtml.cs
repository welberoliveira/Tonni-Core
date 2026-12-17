using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarAcceptancesModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "proposta")] public Guid? Proposal { get; set; }
    [BindProperty(SupportsGet = true, Name = "confirmados")] public bool? Confirmed { get; set; }
    public SolarPage<SolarAcceptanceView> Acceptances { get; private set; } = new([], false);
    public SolarAcceptanceView? Detail { get; private set; }
    public Guid Operation { get; } = Guid.NewGuid();
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/aceite";
    public string NewLink => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?> { ["proposta"] = Proposal?.ToString("D") });
    public string List(int? page = null, Guid? order = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["p"] = page?.ToString(), ["confirmados"] = Confirmed?.ToString().ToLowerInvariant(),
        ["ordem"] = (order ?? Order)?.ToString("D"), ["proposta"] = Proposal?.ToString("D") });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Detail = await service.ReadAcceptanceAsync(id.Value, ct);
        else Acceptances = await service.ListAcceptancesAsync(Order, Search, Confirmed, Index, ct);
    }

    public async Task<IActionResult> OnPostConfirmarAsync([FromRoute] Guid id, int version, Guid operation, CancellationToken ct)
    {
        try
        {
            var result = await service.ConfirmAcceptanceAsync(id, version, operation, ct);
            return Saved("/SolarAcceptances", id, result.Confirmed ? "Aceite confirmado. A proposta está disponível para conversão."
                : result.Pending ? "Aceite encaminhado para aprovação na operação." : "A regra de transição manteve a operação na etapa de aceite.");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetComprovanteAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await service.AcceptanceProofAsync(id, ct);
        return File(file.Content, file.Media, file.Name);
    }
}
