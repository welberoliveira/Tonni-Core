using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityQuoteFormModel(SecurityQuotes service) : SecurityQuotePageModel
{
    [BindProperty(SupportsGet = true, Name = "origem")] public Guid? SourceSite { get; set; }
    [BindProperty] public SecurityQuoteInput Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty, null, null, null, null);
    [BindProperty] public string? Total { get; set; }
    public SecurityQuoteView? Detail { get; private set; }
    public SecurityQuoteChoices Choices { get; private set; } = new([], [], []);
    public SecurityQuoteChoice? Source { get; private set; }
    public string Back => Detail is { } detail ? Link($"/{detail.Quote.Id:D}")
        : Source is { } source ? $"{Request.PathBase}/unidades?id={source.Id:D}" : Link();
    public string FormAddress => SourceSite is Guid source
        ? QueryHelpers.AddQueryString(Link(Detail is { } row ? $"/{row.Quote.Id:D}/editar" : "/novo"), "origem", source.ToString("D"))
        : Link(Detail is { } saved ? $"/{saved.Quote.Id:D}/editar" : "/novo");
    public IEnumerable<SecurityQuoteChoice> EquipmentOptions => Detail is { } detail
        ? Choices.Systems.Concat(detail.Equipment.Where(item => !Choices.Systems.Any(option => option.Id == item.Id))
            .Select(item => new SecurityQuoteChoice(item.Id, item.Name + " · Arquivado", detail.Quote.SiteId))) : Choices.Systems;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a unidade de origem.");
        await LoadAsync(id, ct);
        if (Detail is { } detail)
        {
            var quote = detail.Quote;
            if (quote.Status != SecurityQuotes.Draft) return LocalRedirect(Back);
            Input = new(Guid.NewGuid(), quote.ClientUnitId, quote.SiteId, detail.Equipment.Select(item => item.Id).ToArray(),
                quote.Services, quote.ValidUntil, quote.Total, quote.Version);
            Total = quote.Total?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
        }
        else Input = new(Guid.NewGuid(), Source?.Parent ?? Guid.Empty, Source?.Id ?? Guid.Empty, null, null, null, null);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Source is { } source && (Input.SiteId != source.Id || Input.ClientUnitId != source.Parent))
                throw new Tonni.Application.InvalidData("Confira os dados do orçamento e a unidade de origem.");
            var saved = await service.SaveAsync(id, Input with { Total = ReadTotal() }, ct);
            TempData["RegistroSalvo"] = "Orçamento salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private decimal? ReadTotal()
    {
        if (string.IsNullOrWhiteSpace(Total)) return null;
        if (Total.Length > 15 || !decimal.TryParse(Total.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount))
            throw new Tonni.Application.InvalidData("Informe o total em reais, com até duas casas decimais.");
        return amount;
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require();
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
        Choices = await service.ChoicesAsync(Detail?.Quote.SiteId ?? SourceSite, ct);
        if (SourceSite is Guid source && Detail is null)
            Source = Choices.Sites.SingleOrDefault(item => item.Id == source) ?? throw new MissingRecord();
    }
}
