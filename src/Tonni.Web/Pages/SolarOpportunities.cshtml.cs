using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarOpportunitiesModel(SolarSales sales) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem")] public string? Origin { get; set; }
    [BindProperty(SupportsGet = true, Name = "responsavel")] public Guid? Responsible { get; set; }
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? Unit { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? Until { get; set; }
    [BindProperty(SupportsGet = true, Name = "campanha")] public Guid? Campaign { get; set; }
    public bool Finance => sales.Finance;
    public bool ShowRadar => sales.ShowRadar;
    public SolarOpportunityView? Detail { get; private set; }
    public SolarPage<SolarOpportunityView> Opportunities { get; private set; } = new([], false);
    public IReadOnlyList<SolarOpportunityTotal> Totals { get; private set; } = [];
    public IReadOnlyList<SolarOpportunityChange> History { get; private set; } = [];
    public IReadOnlyList<SolarResponsible> People { get; private set; } = [];
    public IReadOnlyList<SolarPremiseView> Premises { get; private set; } = [];
    public bool CanAttachPremise { get; private set; }
    public bool IsOpen => Detail is { State: not (SolarSales.Lost or SolarSales.Won) };
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/oportunidades";
    public string NewLink => Unit is Guid unit ? QueryHelpers.AddQueryString($"{Base}/novo", "unidade", unit.ToString("D")) : $"{Base}/novo";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["q"] = Search, ["p"] = page?.ToString(), ["situacao"] = State, ["origem"] = Origin, ["responsavel"] = Responsible?.ToString("D"),
        ["unidade"] = Unit?.ToString("D"), ["inicio"] = From?.ToString("yyyy-MM-dd"), ["fim"] = Until?.ToString("yyyy-MM-dd"), ["campanha"] = Campaign?.ToString("D")
    });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key)
        {
            Detail = await sales.ReadOpportunityAsync(key, ct);
            History = await sales.HistoryAsync(key, ct);
            if (Finance && IsOpen)
            {
                CanAttachPremise = Detail.Order is Guid order && await sales.CanAttachPremiseAsync(order, ct);
                if (!Detail.HasOrder || CanAttachPremise) Premises = await sales.ConfirmedPremisesAsync(Detail.Unit, ct);
            }
        }
        else
        {
            var filter = new SolarOpportunityFilter(Search, State, Origin, Responsible, Unit, Index, From, Until, Campaign);
            Opportunities = await sales.ListOpportunitiesAsync(filter, ct);
            Totals = await sales.TotalsAsync(filter, ct);
            People = await sales.PeopleAsync(ct);
        }
    }

    public async Task<IActionResult> OnPostMoverAsync([FromRoute] Guid id, int version, string action, string? note, CancellationToken ct)
    {
        try
        {
            await sales.MoveAsync(id, version, action, note, ct);
            return Saved("/SolarOpportunities", id, "Situação atualizada.");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostOperacaoAsync([FromRoute] Guid id, int version, Guid? premise, DateOnly? due, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o prazo e o cenário selecionado.");
            var order = await sales.OpenWorkAsync(id, version, premise, due, ct);
            TempData["RegistroSalvo"] = "Operação vinculada à oportunidade.";
            return LocalRedirect($"{Request.PathBase}/ordens/{order:D}");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostPremissasAsync([FromRoute] Guid id, int version, Guid premise, CancellationToken ct)
    {
        try
        {
            await sales.AttachPremiseAsync(id, version, premise, ct);
            return Saved("/SolarOpportunities", id, "Revisão das premissas vinculada.");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
