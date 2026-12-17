using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateProceduresModel(ClimateProcedures service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    public IReadOnlyList<ClimateProcedureEntry> Rows { get; private set; } = [];
    public ClimateProcedureEntry? Detail { get; private set; }
    public ClimateProcedureSpec? Spec { get; private set; }
    public IReadOnlyList<int> Revisions { get; private set; } = [];
    public bool CanManage => service.CanManage;
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string ListAddress => QueryHelpers.AddQueryString($"{Request.PathBase}/procedimentos", new Dictionary<string, string?>
    {
        ["q"] = Search, ["tipo"] = Kind, ["arquivados"] = Archived ? "true" : null
    });

    public async Task OnGetAsync(Guid? id, int? revisao, CancellationToken ct)
    {
        if (id is Guid key)
        {
            Detail = await service.GetAsync(key, revisao, ct);
            Spec = ClimateProcedureSpec.Read(Detail.Revision);
            Revisions = await service.HistoryAsync(key, ct);
        }
        else Rows = await service.ListAsync(Search, Kind, Archived, CurrentPage, 30, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await service.SetActiveAsync(id, version, active, ct);
            return Saved("/ClimateProcedures", id, active ? "Procedimento restaurado." : "Procedimento arquivado.");
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(id, null, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, null, ct); return FormError(error.Message, 409); }
    }
}
