using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalRateFormModel(RentalPricing pricing) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Asset { get; set; }
        public DateOnly? StartsOn { get; set; }
        public string? Daily { get; set; }
        public string? Weekly { get; set; }
        public string? Fortnightly { get; set; }
        public string? Monthly { get; set; }
        public string? Freight { get; set; }
        public int Days { get; set; } = 7;
        public int Version { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public Guid? Source { get; private set; }
    public RentalRateView? Existing { get; private set; }
    public IReadOnlyList<RentalOption> Assets { get; private set; } = [];
    public RentalRateTotal? Preview { get; private set; }
    public string Base => $"{Request.PathBase}/tabela-precos";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Id is Guid id ? $"{Base}/{id:D}/editar" : $"{Base}/novo",
        new Dictionary<string, string?> { ["equipamento"] = Source?.ToString("D"), ["voltar"] = Back });
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task LoadAsync(Guid? id, Guid? asset, string? voltar, CancellationToken ct)
    {
        pricing.Require(manage: true);
        Id = id;
        Source = id is null ? asset : null;
        if (id.HasValue) Existing = await pricing.ReadAsync(id.Value, ct);
        Assets = await pricing.AssetsAsync(Existing?.Rate.AssetId, ct);
        if (Source.HasValue && !Assets.Any(row => row.Id == Source)) throw new MissingRecord();
        Back = LocalReturn(voltar, "/tabela-precos", "/cadastros") ?? (id.HasValue ? $"{Base}/{id:D}" : Base);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? equipamento, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, equipamento, voltar, ct);
        if (Existing is { Rate: var rate })
        {
            if (!rate.Active || !Existing.AssetActive) return LocalRedirect(Back);
            Input = new() { Asset = rate.AssetId, StartsOn = rate.StartsOn, Daily = RentalQuoteFormModel.Format(rate.Daily), Weekly = RentalQuoteFormModel.Format(rate.Weekly),
                Fortnightly = RentalQuoteFormModel.Format(rate.Fortnightly), Monthly = RentalQuoteFormModel.Format(rate.Monthly),
                Freight = RentalQuoteFormModel.Format(rate.Freight), Version = rate.Version };
        }
        else Input = new() { Asset = Source ?? Guid.Empty, StartsOn = RentalAvailability.Today };
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? equipamento, string? voltar, CancellationToken ct) => SubmitAsync(id, equipamento, voltar, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? equipamento, string? voltar, CancellationToken ct) => SubmitAsync(id, equipamento, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? asset, string? voltar, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, asset, voltar, ct);
        try
        {
            if (!ModelState.IsValid || Source.HasValue && Source != Input.Asset) throw new InvalidData("Confira os campos e o equipamento da tabela.");
            var data = new RentalRateInput(Input.Operation, Input.Asset, Input.StartsOn, Input.Daily, Input.Weekly, Input.Fortnightly,
                Input.Monthly, Input.Freight, Input.Version);
            if (preview) { Preview = await pricing.PreviewAsync(data, Input.Days, ct); return Page(); }
            var key = await pricing.SaveAsync(id, data, ct);
            TempData["RegistroSalvo"] = "Tabela de preços salva.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{key:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
