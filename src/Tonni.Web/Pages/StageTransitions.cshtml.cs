using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class StageTransitionsModel(StageTransitions transitions) : PageModel
{
    public bool MayEdit => transitions.MayEdit;
    public StageTransitionsView Settings { get; private set; } = null!;
    public IReadOnlyList<Stage> Stages => Settings.Stages;
    public string? Error { get; private set; }
    public async Task OnGetAsync(CancellationToken ct) => Settings = await transitions.ReadAsync(ct);
    public string DefaultDestination(int index) => index + 1 < Stages.Count ? Title(Stages[index + 1]) : "Concluir a ordem";
    public string Title(Stage stage) => Settings.Rules.GetValueOrDefault(stage.Key)?.Title is { Length: > 0 } title ? title : stage.Title;
    public string Destination(Stage stage, StageTransition? transition, int index) =>
        StageTransitions.Options(Stages, stage).FirstOrDefault(option => option.Key == transition?.Destination)?.Label ?? DefaultDestination(index);

    public async Task<IActionResult> OnPostSituacaoAsync(string key, bool active, int version, CancellationToken ct)
    {
        try { await transitions.SetActiveAsync(key, active, version, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReopenAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReopenAsync(error.Message, 409, ct); }
        TempData["RegistroSalvo"] = active ? "Etapa restaurada nas novas ordens." : "Etapa arquivada nas novas ordens.";
        return RedirectToPage();
    }

    private async Task<IActionResult> ReopenAsync(string error, int status, CancellationToken ct)
    {
        await OnGetAsync(ct);
        Error = error;
        Response.StatusCode = status;
        return Page();
    }
}
