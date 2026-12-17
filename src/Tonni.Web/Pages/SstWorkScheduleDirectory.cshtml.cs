using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstWorkSchedulePage(Access access) : RecordForm
{
    [BindProperty(Name = "voltar", SupportsGet = true)] public string? ReturnTo { get; set; }
    [BindProperty(Name = "unidade", SupportsGet = true)] public Guid? Site { get; set; }
    public string BasePath => $"{Request.PathBase}/atestados/jornadas";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Back => LocalReturn(ReturnTo, "/atestados/painel", "/trabalhadores")
        ?? $"{Request.PathBase}/{(access.Unit.Can(Permission.Clinical) && access.Unit.Can(Permission.Reports) ? "atestados/painel" : "trabalhadores")}";

    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(BasePath + suffix,
        new Dictionary<string, string?> { ["voltar"] = ReturnTo, ["unidade"] = Site?.ToString("D"), ["q"] = Search,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            ["arquivados"] = Archived ? "true" : null });
}

public sealed class SstWorkScheduleDirectoryModel(SstWorkSchedules service, SstAgenda agenda, Access access) : SstWorkSchedulePage(access)
{
    public IReadOnlyList<SstWorkScheduleRow> Rows { get; private set; } = [];
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public bool HasNext { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das jornadas.");
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool arquivar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Atualize a lista e confira a situação da jornada.");
            await service.SetArchivedAsync(id, version, arquivar, ct);
            TempData["RegistroSalvo"] = arquivar ? "Jornada arquivada." : "Jornada restaurada.";
            return LocalRedirect(Link());
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(ct);
            return FormError(error.Message, 409);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        (Rows, HasNext) = await service.ListAsync(Search, Site, Archived, Index, ct);
        Sites = await agenda.SitesAsync(false, ct);
    }
}
