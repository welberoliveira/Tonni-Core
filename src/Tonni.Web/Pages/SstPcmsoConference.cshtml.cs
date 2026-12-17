using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPcmsoConferenceModel(SstPcmso service, SstAgenda agenda) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhadores")] public bool Workers { get; set; }
    [BindProperty(SupportsGet = true, Name = "falhas")] public bool Failed { get; set; }
    [BindProperty(SupportsGet = true, Name = "avisos")] public int NoticePage { get; set; } = 1;
    public SstPcmsoConference Data { get; private set; } = null!;
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public string Root => Request.PathBase + SstPcmso.ConferencePath;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public int NoticeIndex => Math.Clamp(NoticePage, 1, 10000);

    public string Link(bool workers, Guid? site, string? status = null, int page = 1, bool failed = false, int noticePage = 1) =>
        QueryHelpers.AddQueryString(Root, new Dictionary<string, string?> { ["trabalhadores"] = workers ? "true" : null,
            ["unidade"] = site?.ToString("D"), ["situacao"] = status, ["p"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["falhas"] = failed ? "true" : null, ["avisos"] = noticePage.ToString(System.Globalization.CultureInfo.InvariantCulture) });

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da conferência.");
        Data = await service.ConferenceAsync(new(Site, Status, Failed, Index, NoticeIndex), ct);
        Sites = await agenda.SitesAsync(activeOnly: true, ct);
    }

    public async Task<IActionResult> OnGetPlanilhaAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a unidade selecionada.");
        var units = await service.ExportConferenceAsync(Site, ct);
        return File(SstPcmsoConferenceOutput.Csv(units), "text/csv; charset=utf-8", SstPcmsoConferenceOutput.Name);
    }
}
