using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ApprovalRulesModel(ApprovalPolicies policies, WorkService work) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "arquivadas")] public bool Archived { get; set; }
    public bool MayEdit => policies.MayEdit;
    public ApprovalRulesView Settings { get; private set; } = new(1, []);
    private Dictionary<string, Stage> stages = [];
    public string StageName(string key) => stages.GetValueOrDefault(key)?.Title ?? "Etapa";
    public string? FieldName(ApprovalRule rule) => stages.GetValueOrDefault(rule.Stage)?.Fields.FirstOrDefault(field => field.Key == rule.Field)?.Label;
    public async Task OnGetAsync(CancellationToken ct)
    {
        Settings = await policies.ReadAsync(ct);
        stages = (await work.CurrentStagesAsync(ct, includeArchived: true)).ToDictionary(stage => stage.Key);
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await policies.SetActiveAsync(id, active, version, ct);
        TempData["RegistroSalvo"] = active ? "Regra restaurada na nova versão do fluxo." : "Regra arquivada na nova versão do fluxo.";
        return RedirectToPage(new { arquivadas = Archived });
    }
}
