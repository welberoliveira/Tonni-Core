using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherRoutePlannerModel(ExtinguisherRoutePlanning planning) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "data")] public DateOnly? Day { get; set; }
    [BindProperty] public ExtinguisherPlanInput Input { get; set; } = new(null, null, 1,
        ExtinguisherRoutePlanning.Simulation, ExtinguisherRoutePlanning.Heuristic);
    public ExtinguisherPlanCandidates Candidates { get; private set; } = new([], false);
    public ExtinguisherRoutePlan? Plan { get; private set; }
    public bool GoogleConfigured => planning.GoogleConfigured;

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Input = Input with { Day = Day };
        return await RenderAsync(false, ct);
    }

    public Task<IActionResult> OnPostAtualizarAsync(CancellationToken ct)
    {
        Input = Input with { Orders = null };
        return RenderAsync(false, ct);
    }

    public Task<IActionResult> OnPostPlanejarAsync(CancellationToken ct) => RenderAsync(true, ct);

    private async Task<IActionResult> RenderAsync(bool estimate, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            Candidates = await planning.CandidatesAsync(Input.Day, ct);
            if (!ModelState.IsValid) throw new InvalidData("Confira a data e a quantidade de veículos.");
            if (estimate) Plan = await planning.PreviewAsync(Input, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ExternalUnavailable error) { return FormError(error.Message, 503); }
    }
}
