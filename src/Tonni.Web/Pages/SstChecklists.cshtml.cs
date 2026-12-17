using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstChecklistPage(SstInspections service) : RecordForm
{
    protected SstInspections Inspections { get; } = service;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool Administrator => Inspections.Administrator;
    public string Link(string suffix = "", int? page = null, string? handler = null, int? revision = null) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}/checklists{suffix}", new Dictionary<string, string?>
        { ["q"] = Search, ["arquivados"] = Archived ? "true" : null, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["revisao"] = revision?.ToString(CultureInfo.InvariantCulture) });
}

public sealed class SstChecklistsModel(SstInspections inspections, Access access) : SstChecklistPage(inspections)
{
    public IReadOnlyList<SstChecklistView> Rows { get; private set; } = [];
    public SstChecklistView? Detail { get; private set; }
    public IReadOnlyList<int> Revisions { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, int? revisao, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros informados.");
        if (id is Guid record) await LoadAsync(record, revisao, ct);
        else Rows = await Inspections.ListChecklistsAsync(Search, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a versão do checklist.");
            await Inspections.SetChecklistActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Checklist restaurado." : "Checklist arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, null, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, null, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoEmLoteAsync([FromRoute] Guid? id, [FromForm] Guid formCompany,
        [FromForm] Guid formBranch, [FromForm] string[] selecionados, CancellationToken ct)
    {
        if (id.HasValue) throw new MissingRecord();
        Inspections.Require();
        access.RequireAdmin();
        RequireFormContext(access, formCompany, formBranch);
        try
        {
            if (!ModelState.IsValid || selecionados.Length is < 1 or > SstInspections.PageSize)
                throw new Tonni.Application.InvalidData("Selecione os checklists desta página.");
            var count = await Inspections.SetChecklistsActiveAsync(selecionados.Select(ParseSelection).ToArray(), Archived, ct);
            TempData["RegistroSalvo"] = count switch
            {
                0 => "Os checklists selecionados já estavam nessa situação.",
                1 => Archived ? "1 checklist restaurado." : "1 checklist arquivado.",
                _ => Archived ? $"{count} checklists restaurados." : $"{count} checklists arquivados."
            };
            return LocalRedirect(Link());
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(null, null, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(null, null, ct); return FormError(error.Message, 409); }
    }

    private static SstChecklistSelection ParseSelection(string value)
    {
        var parts = value.Split(':', 2);
        if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "D", out var id)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new Tonni.Application.InvalidData("Confira a versão dos checklists selecionados.");
        return new(id, version);
    }

    private async Task LoadAsync(Guid id, int? revision, CancellationToken ct)
    {
        Detail = await Inspections.ChecklistAsync(id, revision, ct);
        Revisions = await Inspections.RevisionNumbersAsync(id, ct);
    }
}
