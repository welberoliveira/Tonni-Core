using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopQuoteFormModel(WorkshopQuotes quotes, WorkshopServiceCatalog catalog) : WorkshopQuotePageModel
{
    [BindProperty] public WorkshopQuoteInput Input { get; set; } = new(Guid.Empty, Guid.Empty, default, null);
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "revisao")] public Guid? Revision { get; set; }
    [BindProperty(SupportsGet = true, Name = "buscarOrdem")] public string? OrderSearch { get; set; }
    [BindProperty(SupportsGet = true, Name = "daLista")] public bool FromList { get; set; }
    public WorkshopQuoteDetail? Detail { get; private set; }
    public WorkshopQuoteSource? Source { get; private set; }
    public IReadOnlyList<WorkshopCatalogServiceRow> Services { get; private set; } = [];
    public WorkshopQuoteDetail? Previous { get; private set; }
    public IReadOnlyList<WorkSummary> Choices { get; private set; } = [];
    public string Back => Detail is { } saved ? Link($"/{saved.Quote.Id:D}") : Revision is Guid review ? Link($"/{review:D}")
        : Order.HasValue && !FromList ? $"{Request.PathBase}/operacao/orcamentos/{Order.Value:D}" : Link();
    public string FormLink => QueryHelpers.AddQueryString(Link(Detail is { } saved ? $"/{saved.Quote.Id:D}/editar" : "/novo"),
        new Dictionary<string, string?> { ["ordem"] = Order?.ToString("D"), ["revisao"] = Revision?.ToString("D"), ["daLista"] = FromList ? "true" : null });
    public string Choice(Guid order) => QueryHelpers.AddQueryString(Link("/novo"),
        new Dictionary<string, string?> { ["ordem"] = order.ToString("D"), ["daLista"] = FromList ? "true" : null });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        quotes.Require(true);
        if (!ModelState.IsValid) throw new InvalidData("Confira a ordem de origem.");
        if (id.HasValue)
        {
            Detail = await quotes.DetailAsync(id.Value, ct);
            if (Detail.Quote.Status != WorkshopQuotes.Draft) return LocalRedirect(Back);
            Source = await quotes.SourceAsync(Detail.Quote.Order, ct);
            Input = new(Guid.Empty, Source.Order, Detail.Quote.ValidUntil, Detail.Items.Select(Line).ToArray(), Detail.Quote.Version);
        }
        else if (Order.HasValue || Revision.HasValue)
        {
            var previous = Revision is Guid revise ? await quotes.DetailAsync(revise, ct) : null;
            Previous = previous;
            if (previous is not null && (previous.Quote.Status != WorkshopQuotes.Rejected || Order.HasValue && Order != previous.Quote.Order))
                throw new InvalidData("Abra uma nova revisão a partir do orçamento reprovado da ordem.");
            Source = await quotes.SourceAsync(previous?.Quote.Order ?? Order!.Value, ct);
            var current = await quotes.ForOrderAsync(Source.Order, ct);
            if (current is not null && current.Status != WorkshopQuotes.Rejected) return LocalRedirect(Link($"/{current.Id:D}"));
            Input = new(Guid.NewGuid(), Source.Order, await quotes.SuggestedValidityAsync(ct), InitialLines(Source, previous));
        }
        else Choices = await quotes.ChoicesAsync(OrderSearch, ct);
        if (Source is not null) Services = await catalog.ChoicesAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        quotes.Require(true);
        if (id.HasValue) Detail = await quotes.DetailAsync(id.Value, ct);
        else if (Revision is Guid revise) Previous = await quotes.DetailAsync(revise, ct);
        Services = await catalog.ChoicesAsync(ct);
        Source = await quotes.SourceAsync(Detail?.Quote.Order ?? Order ?? Input.Order, ct);
        try
        {
            if (!ModelState.IsValid || Input.ValidUntil is null || Input.Order != Source.Order) throw new InvalidData("Confira a validade e os itens da ordem.");
            var saved = await quotes.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Orçamento salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private static WorkshopQuoteLineInput[] InitialLines(WorkshopQuoteSource source, WorkshopQuoteDetail? previous)
    {
        if (source.Items.Count == 0)
            return [previous is { Items.Count: > 0 } ? Line(previous.Items[0]) : new(null, null, null, Price(source.SuggestedPrice))];
        return source.Items.Select(item => previous?.Items.FirstOrDefault(row => row.Asset == item.AssetId) is { } prior
            ? Line(prior) : new WorkshopQuoteLineInput(item.AssetId, item.Inspection?.Result switch
            {
                "Recarga indicada" => WorkshopQuotes.Recharge, "Manutenção indicada" => WorkshopQuotes.Maintenance, _ => WorkshopQuotes.NoIntervention
            }, null, Price(source.Items.Count == 1 ? source.SuggestedPrice : null))).ToArray();
    }

    private static WorkshopQuoteLineInput Line(WorkshopQuoteItemRow row) => new(row.Asset, row.Service, row.Description, Price(row.Amount), row.Catalog?.Id);
    private static string? Price(decimal? value) => value?.ToString("0.00", CultureInfo.InvariantCulture);
}
