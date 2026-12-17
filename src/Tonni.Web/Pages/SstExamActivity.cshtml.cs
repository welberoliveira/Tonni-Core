using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstExamActivityModel(SstExams service, SstAgenda agenda, SstInspections inspections, SstPcmso pcmso) : SstExamPageModel(service)
{
    public SstExamActivity Data { get; private set; } = null!;
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public bool MayReadConference => pcmso.MayReadConference;
    public string Root => Request.PathBase + SstExams.ActivityPath;

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos exames realizados.");
        Data = await Service.ActivityAsync(new(Worker, Order, Site, Group, Search, Kind, State, From, To), Index, ct);
        From = Data.From;
        To = Data.To;
        Sites = await agenda.SitesAsync(false, ct);
        Groups = await inspections.GroupOptionsAsync(ct);
    }
}
