using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ClimateOpportunitiesModel(ClimateCommercial service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "carteira")] public string? View { get; set; }
    [BindProperty(SupportsGet = true, Name = "desde")] public DateOnly? Since { get; set; }
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? ClientId { get; set; }
    public bool Unserved => View == "sem-atendimento";
    public bool Reports => service.Reports;
    public bool Finance => service.Finance;
    public bool MayReadQuotes => service.MayReadQuotes;
    public bool MayManageQuotes => service.MayManageQuotes;
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 3000);
    private ClimateCommercialFilter Filter => new(Search, Status, ClientId, CurrentPage);
    public ClimateOpportunityView? Detail { get; private set; }
    public ClimateCommercialPage<ClimateOpportunityView> Opportunities { get; private set; } = new([], false);
    public ClimateCommercialPage<ClientOption> Clients { get; private set; } = new([], false);
    public IReadOnlyList<ClimateQuote> Quotes { get; private set; } = [];
    public IReadOnlyList<ClimateOpportunityCount> Summary { get; private set; } = [];
    public string ListLink(int? page = null, bool? unserved = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/oportunidades", new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = unserved == true ? null : Status, ["p"] = page?.ToString(), ["cliente"] = ClientId?.ToString("D"),
        ["carteira"] = (unserved ?? Unserved) ? "sem-atendimento" : null, ["desde"] = (unserved ?? Unserved) ? Since?.ToString("yyyy-MM-dd") : null
    });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key)
        {
            Detail = await service.OpportunityAsync(key, ct);
            if (MayReadQuotes) Quotes = (await service.QuotesAsync(new(), key, ct)).Rows;
        }
        else if (Unserved) Clients = await service.UnservedClientsAsync(Search, Since, CurrentPage, ct);
        else
        {
            Opportunities = await service.OpportunitiesAsync(Filter, ct);
            if (Reports) Summary = await service.OpportunitySummaryAsync(Filter, ct);
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool lost, string? reason, CancellationToken ct)
    {
        try
        {
            await service.SetOpportunityLostAsync(id, version, lost, reason, ct);
            return Saved("/ClimateOpportunities", id, lost ? "Perda registrada." : "Oportunidade reaberta.");
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
