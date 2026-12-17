using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityVisitFormModel(SecurityScheduling scheduling, SecurityOperations security, SecurityChecklists checklists, SecurityAssets assets) : SecurityScheduleForm
{
    [BindProperty] public VisitInput Input { get; set; } = new(Guid.Empty, null, null, null, "Corretiva",
        SecurityScheduling.LocalDate(DateTimeOffset.UtcNow), new TimeOnly(8, 0), 60, null);
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? SiteFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltarAgenda")] public string? AgendaOrigin { get; set; }
    public VisitRow? Detail { get; private set; }

    public string Back
    {
        get
        {
            var path = Request.PathBase + "/agenda";
            if (AgendaOrigin is not null && Url.IsLocalUrl(AgendaOrigin) &&
                AgendaOrigin.StartsWith(path + "?", StringComparison.Ordinal))
            {
                var query = QueryHelpers.ParseQuery(AgendaOrigin[path.Length..]);
                var filters = new[] { "visao", "data", "inicio", "fim", "unidade", "tecnico", "plano", "status", "p" };
                return QueryHelpers.AddQueryString(path, filters.Where(query.ContainsKey).ToDictionary(key => key, key => (string?)query[key].ToString()));
            }
            return SiteFilter is Guid site ? QueryHelpers.AddQueryString(path, "unidade", site.ToString("D")) : path;
        }
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, DateOnly? data, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } row)
        {
            var visit = row.Visit;
            if (visit.OrderId.HasValue || visit.Cancelled.HasValue) return LocalRedirect(VisitDetail(visit.Id));
            Input = new(visit.SiteId, visit.SystemId, row.ChecklistId, visit.TechnicianId, visit.Kind, SecurityScheduling.LocalDate(visit.Starts),
                SecurityScheduling.LocalTime(visit.Starts), (int)(visit.Ends - visit.Starts).TotalMinutes, visit.Note, visit.Version, visit.AssetId);
        }
        else if (AssetFilter is Guid assetId)
        {
            var asset = (await assets.DetailAsync(assetId, ct)).Asset;
            Input = Input with { SiteId = asset.SiteId, SystemId = asset.SystemId, AssetId = asset.Id };
        }
        else if (SiteFilter.HasValue) Input = Input with { SiteId = SiteFilter.Value };
        if (id is null && data is { Year: >= 2000 and <= 2100 } date) Input = Input with { Date = date };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        return await PersistAsync(() => scheduling.SaveVisitAsync(id, Input, ct), "/SecurityAgenda", "Visita salva.",
            saved => LocalRedirect(VisitDetail(saved)));
    }

    private string VisitDetail(Guid visit) => QueryHelpers.AddQueryString(Back, "id", visit.ToString("D"));

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        await LoadOptionsAsync(security, checklists, ct);
        if (id.HasValue) Detail = await scheduling.VisitAsync(id.Value, ct);
        Assets = await assets.OptionsAsync(ct, Detail?.Visit.AssetId);
    }
}
