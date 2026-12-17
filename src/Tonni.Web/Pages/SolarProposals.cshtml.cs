using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarProposalsModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "comparar")] public Guid? Comparison { get; set; }
    public SolarPage<SolarProposalView> Proposals { get; private set; } = new([], false);
    public SolarProposalView? Detail { get; private set; }
    public SolarProposalView? Other { get; private set; }
    public bool CanPrepare { get; private set; }
    public bool MayShare => service.MayManageProposalDefaults;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/propostas";
    public string NewLink => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?> { ["ordem"] = Order?.ToString("D") });
    public string List(int? page = null, Guid? order = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["p"] = page?.ToString(), ["arquivados"] = Archived ? "true" : null, ["ordem"] = (order ?? Order)?.ToString("D") });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue)
        {
            Detail = await service.ReadProposalAsync(id.Value, ct);
            CanPrepare = await service.CanPrepareProposalAsync(Detail.Order, ct);
            if (Comparison.HasValue) Other = await service.CompareProposalAsync(id.Value, Comparison.Value, ct);
        }
        else Proposals = await service.ListProposalsAsync(Order, Search, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string action, CancellationToken ct)
    {
        try
        {
            await service.UpdateProposalAsync(id, version, action, ct);
            return Saved("/SolarProposals", id, action == "publicar" ? "Revisão publicada. Registre-a na operação para liberar o aceite." : "Situação da revisão atualizada.");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await service.ProposalPreviewPdfAsync(id, ct);
        return File(file.Content, file.Media, file.Name);
    }
}
