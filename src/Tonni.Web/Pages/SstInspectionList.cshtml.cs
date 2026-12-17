using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstInspectionPage(SstInspections service) : RecordForm
{
    protected SstInspections Inspections { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool Administrator => Inspections.Administrator;
    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? file = null) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}/inspecoes{suffix}", new Dictionary<string, string?>
        { ["q"] = Search, ["pai"] = Parent?.ToString("D"), ["tipo"] = Kind, ["situacao"] = State, ["arquivados"] = Archived ? "true" : null,
            ["de"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["ate"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler, ["arquivo"] = file?.ToString("D") });
}

public sealed class SstInspectionListModel(SstInspections inspections, SstStructure structure, Access access) : SstInspectionPage(inspections)
{
    public IReadOnlyList<SstInspectionView> Rows { get; private set; } = [];
    public IReadOnlyList<SstChoice> Establishments { get; private set; } = [];
    public SstInspectionView? Detail { get; private set; }
    public bool MayReport => access.Unit.Can(Permission.Reports);
    public bool MayEdit => Detail is { } view && Inspections.MayEdit(view);
    public bool MayStartAction => Detail is { } view && Inspections.MayOpenAction(view);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros informados.");
        if (id is Guid record) Detail = await Inspections.ReadAsync(record, ct);
        else
        {
            Establishments = await structure.OptionsAsync(SstStructure.Groups, ct);
            Rows = await Inspections.ListAsync(Search, Parent, Kind, State, Archived, Index, ct, From, To);
        }
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, Guid arquivo, CancellationToken ct)
    {
        var file = await Inspections.EvidenceFileAsync(id, arquivo, ct);
        return File(file.Content, file.MediaType, file.Name);
    }

    public async Task<IActionResult> OnGetRelatorioAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await Inspections.ExportAsync(id, ct);
        return File(file.Content, file.MediaType, file.Name);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a versão da inspeção.");
            await Inspections.SetActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Inspeção restaurada." : "Inspeção arquivada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Inspections.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Inspections.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
