using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ApprovalRuleFormModel(ApprovalPolicies policies, WorkService work, Access access) : RecordForm
{
    [BindProperty] public ApprovalInput Input { get; set; } = new(null, null, ApprovalPolicies.BranchAdministrator, ApprovalPolicies.Always, null, null, null);
    [BindProperty] public string? Sample { get; set; }
    [BindProperty] public DateOnly Day { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public bool Editing { get; private set; }
    public bool? Preview { get; private set; }
    public IReadOnlyList<Stage> Stages { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        policies.RequireEditor();
        Editing = id.HasValue;
        await LoadStagesAsync(ct);
        var state = await policies.ReadAsync(ct);
        if (id is Guid key)
        {
            var rule = state.Rules.SingleOrDefault(item => item.Id == key) ?? throw new MissingRecord();
            if (!rule.Active || Stages.All(stage => stage.Key != rule.Stage)) return RedirectToPage("/ApprovalRules", new { arquivadas = !rule.Active });
            Input = new(rule.Name, rule.Stage, rule.Approver, rule.Condition, rule.Field, rule.Value, rule.Starts, state.Version);
        }
        else Input = Input with { Version = state.Version };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        policies.RequireEditor();
        Editing = id.HasValue;
        await LoadStagesAsync(ct);
        if (!ModelState.IsValid) return FormError("Confira os dados da regra.");
        try { await policies.SaveAsync(id, Input, ct); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        TempData["RegistroSalvo"] = "Regra publicada em uma nova versão do fluxo.";
        return RedirectToPage("/ApprovalRules");
    }

    public async Task<IActionResult> OnPostTesteAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        policies.RequireEditor();
        Editing = id.HasValue;
        await LoadStagesAsync(ct);
        if (!ModelState.IsValid || Day == default) return FormError("Confira os dados e a data de exemplo.");
        try { Preview = await policies.PreviewAsync(Input, Day, Sample, ct); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        return Page();
    }

    private async Task LoadStagesAsync(CancellationToken ct)
    {
        if (!access.CanManageCompany) throw new AccessDenied();
        Stages = await work.CurrentStagesAsync(ct);
    }
}
