using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestCommercialPageModel(PestCommercial commercial) : RecordForm
{
    protected PestCommercial Commercial { get; } = commercial;
    public bool MayReadQuotes => Commercial.MayReadQuotes;
    [BindProperty(Name = "situacao", SupportsGet = true)] public string? Status { get; set; }
    [BindProperty(Name = "origem", SupportsGet = true)] public string? Origin { get; set; }
    [BindProperty(Name = "oportunidade", SupportsGet = true)] public Guid? Opportunity { get; set; }
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public bool HasNext { get; protected set; }
    protected abstract string Resource { get; }
    public string BasePath => $"{Request.PathBase}/{Resource}";
    protected bool ReturnsToFunnel => Opportunity.HasValue && Request.Query["volta"] == "funil";
    public string Link(string suffix = "", int? page = null, string? handler = null, bool confirm = false)
    {
        var query = FilterQuery(page);
        if (Opportunity is Guid source) query = query.Add("oportunidade", source.ToString("D"));
        if (ReturnsToFunnel) query = query.Add("volta", "funil");
        if (handler is not null) query = query.Add("handler", handler);
        if (confirm) query = query.Add("confirmar", "true");
        return BasePath + suffix + query;
    }

    protected QueryString FilterQuery(int? page = null)
    {
        var query = new QueryString();
        if (!string.IsNullOrWhiteSpace(Search)) query = query.Add("q", Search);
        if (!string.IsNullOrWhiteSpace(Status)) query = query.Add("situacao", Status);
        if ((Resource == "oportunidades" || ReturnsToFunnel) && !string.IsNullOrWhiteSpace(Origin)) query = query.Add("origem", Origin);
        var number = page ?? PageIndex;
        if (number > 1) query = query.Add("p", number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return query;
    }
    public static string Date(DateOnly? date) => date?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) ?? "—";
    public static string Currency(decimal? value) => value?.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) ?? "A definir";
}

public sealed class PestOpportunitiesModel(PestCommercial commercial, PestReports reports, PestIntake intake, Access access) : PestCommercialPageModel(commercial)
{
    protected override string Resource => "oportunidades";
    public PestOpportunityView? Detail { get; private set; }
    public IReadOnlyList<PestOpportunityView> Rows { get; private set; } = [];
    public IReadOnlyList<PestQuoteView> Quotes { get; private set; } = [];
    public bool MayCreateQuote => MayReadQuotes && Detail?.Status == PestCommercial.NewContact;
    public bool MayReadOrigins => reports.MayReadOrigins;
    public bool MayManageIntake => PestIntake.CanManage(access.Unit);
    public Guid? IntakeRequest { get; private set; }
    public string NewQuoteLink(Guid id) => $"{Request.PathBase}/orcamentos/novo" + FilterQuery().Add("oportunidade", id.ToString("D")).Add("volta", "funil");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue) await LoadDetailAsync(id.Value, ct);
        else
        {
            var rows = await Commercial.OpportunitiesAsync(Search, Status, Origin, PageIndex, ct);
            HasNext = rows.Length > PestCommercial.PageSize;
            Rows = rows.Take(PestCommercial.PageSize).ToArray();
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool perdida, int version, string? reason, CancellationToken ct)
    {
        try
        {
            await Commercial.SetOpportunityLostAsync(id, perdida, new(version, reason), ct);
            TempData["RegistroSalvo"] = perdida ? "Perda registrada." : "Oportunidade reaberta.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { await LoadDetailAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { await LoadDetailAsync(id, ct); return FormError(error.Message); }
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await Commercial.OpportunityAsync(id, ct);
        IntakeRequest = await intake.SourceAsync(id, ct);
        if (MayReadQuotes) Quotes = (await Commercial.OpportunityQuotesAsync(id, ct)).Take(PestCommercial.PageSize).ToArray();
    }
}
