using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WorkflowFieldFormModel(WorkflowFields fields, WorkService work, Access access) : RecordForm
{
    [BindProperty] public WorkflowFieldInput Input { get; set; } = new(null, null, "text", null, false, "Sempre", null, null);
    public bool Editing { get; private set; }
    public Field? Preview { get; private set; }
    public string? PreviewStage { get; private set; }
    public IReadOnlyList<Stage> Stages { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        fields.RequireEditor();
        Editing = id.HasValue;
        await LoadStagesAsync(ct);
        var state = await fields.ReadAsync(null, null, ct);
        Input = Input with { Version = state.Version };
        if (id is not Guid key) return Page();
        var row = state.Fields.SingleOrDefault(item => item.Definition.Id == key) ?? throw new MissingRecord();
        var field = row.Definition;
        if (!field.Active || Stages.All(stage => stage.Key != row.Stage)) return RedirectToPage("/WorkflowFields", new { arquivados = !field.Active });
        Input = new(field.Name, row.Stage, field.Kind, string.Join('\n', field.Options), field.Required, field.Condition, field.Field, field.Value, state.Version);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        fields.RequireEditor();
        Editing = id.HasValue;
        await LoadStagesAsync(ct);
        if (!ModelState.IsValid) return FormError("Confira os dados do campo.");
        try { await fields.SaveAsync(id, Input, ct); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        TempData["RegistroSalvo"] = "Campo publicado em uma nova versão do fluxo.";
        return RedirectToPage("/WorkflowFields");
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        fields.RequireEditor();
        Editing = id.HasValue;
        await LoadStagesAsync(ct);
        if (!ModelState.IsValid) return FormError("Confira os dados do campo.");
        try
        {
            var row = await fields.PreviewAsync(Input, ct);
            var stage = Stages.Single(item => item.Key == row.Stage);
            Preview = WorkflowFields.Descriptor(stage, row.Definition);
            PreviewStage = stage.Title;
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        return Page();
    }

    private async Task LoadStagesAsync(CancellationToken ct)
    {
        if (!access.CanManageCompany) throw new AccessDenied();
        Stages = await work.CurrentStagesAsync(ct);
    }
}
