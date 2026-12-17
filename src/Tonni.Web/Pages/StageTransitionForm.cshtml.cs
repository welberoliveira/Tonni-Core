using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class StageTransitionFormModel(StageTransitions transitions, Product product) : RecordForm
{
    [BindProperty] public StageTransitionInput Input { get; set; } = new(null, null, null, null, null, null);
    [BindProperty] public string? Sample { get; set; }
    public Stage Stage { get; private set; } = null!;
    public bool Creating { get; private set; }
    public bool Custom => Creating || WorkflowStages.IsCustom(Stage.Key);
    public IReadOnlyList<Stage> Anchors => product.Stages;
    public IReadOnlyList<string> Classifications => WorkflowStages.Classifications(product);
    private IReadOnlyList<Stage> stages = [];
    public string? Preview { get; private set; }
    public IEnumerable<StageDestination> Destinations => StageTransitions.Options(stages, Stage);

    public async Task OnGetAsync([FromRoute] string? etapa, CancellationToken ct)
    {
        transitions.RequireEditor();
        var settings = await LoadStageAsync(etapa, ct);
        var current = etapa is null ? null : settings.Rules.GetValueOrDefault(etapa);
        var transition = current?.Transition;
        Input = new(string.IsNullOrWhiteSpace(current?.Title) ? Stage.Title : current.Title, transition?.Executor ?? StageTransitions.Authorized,
            transition?.Destination, transition?.Condition ?? StageTransitions.Conditions[0], transition?.Field, transition?.Value, settings.Version, current?.Required,
            current?.Custom?.After, current?.Custom?.Classification ?? WorkflowStages.Operations, current?.Custom?.FieldWork ?? false,
            current?.Custom?.PhotoRequired ?? false, current?.Custom?.SignatureRequired ?? false);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string? etapa, CancellationToken ct)
    {
        transitions.RequireEditor();
        await LoadStageAsync(etapa, ct);
        if (!ModelState.IsValid) return FormError("Confira os dados da etapa.");
        try { await transitions.SaveAsync(etapa, Input, ct); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        TempData["RegistroSalvo"] = "Configuração da etapa publicada.";
        return RedirectToPage("/StageTransitions");
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] string? etapa, CancellationToken ct)
    {
        transitions.RequireEditor();
        await LoadStageAsync(etapa, ct);
        if (!ModelState.IsValid) return FormError("Confira os dados da etapa.");
        try { Preview = await transitions.PreviewAsync(etapa, Input, Sample, ct); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        return Page();
    }

    private async Task<StageTransitionsView> LoadStageAsync(string? key, CancellationToken ct)
    {
        var state = await transitions.ReadAsync(ct);
        stages = state.Stages;
        Creating = key is null;
        Stage = Creating ? new("", "", [.. WorkflowStages.DefaultFields]) : stages.FirstOrDefault(item => item.Key == key) ?? throw new MissingRecord();
        return state;
    }
}
