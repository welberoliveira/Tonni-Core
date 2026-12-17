using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WorkflowFieldsModel(WorkflowFields fields) : PageModel
{
    public bool MayEdit => fields.MayEdit;
    public WorkflowFieldsView Settings { get; private set; } = null!;
    public bool Archived { get; private set; }
    public int? Compare { get; private set; }
    public string? Error { get; private set; }
    public string Rule(WorkflowFieldRow row)
    {
        var field = row.Definition;
        if (!field.Required) return "Opcional";
        if (field.Field is null) return "Sempre obrigatório";
        var name = row.ConditionField;
        return field.Value is null ? $"Obrigatório quando {name} estiver preenchido" : $"Obrigatório quando {name} for {field.Value}";
    }

    public async Task OnGetAsync(int? versao, int? comparar, bool arquivados, CancellationToken ct)
    {
        Settings = await fields.ReadAsync(versao, comparar, ct);
        Archived = arquivados;
        Compare = comparar;
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, bool active, int version, bool arquivados, CancellationToken ct)
    {
        try { await fields.SetActiveAsync(id, active, version, ct); }
        catch (ConcurrentEdit error) { return await ReviewAsync(error.Message, 409, arquivados, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(error.Message, 400, arquivados, ct); }
        TempData["RegistroSalvo"] = active ? "Campo restaurado em nova versão do fluxo." : "Campo arquivado em nova versão do fluxo.";
        return RedirectToPage(new { arquivados });
    }

    private async Task<IActionResult> ReviewAsync(string error, int status, bool archived, CancellationToken ct)
    {
        await OnGetAsync(null, null, archived, ct);
        Response.StatusCode = status;
        Error = error;
        return Page();
    }
}
