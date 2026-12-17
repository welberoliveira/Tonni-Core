using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalBookingFormModel(RentalBookings service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Client { get; set; }
        public Guid[] Assets { get; set; } = [];
        public DateOnly? Starts { get; set; }
        public DateOnly? Ends { get; set; }
        public DateOnly? ValidUntil { get; set; }
        public string? AgreedAmount { get; set; }
        public int Version { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public RentalBookingView? Existing { get; private set; }
    public RentalQuoteView? Quote { get; private set; }
    public Guid? Id { get; private set; }
    public IReadOnlyList<RentalOption> Assets { get; private set; } = [];
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public RentalBookingAvailability? Preview { get; private set; }
    public string Base => $"{Request.PathBase}/reservas";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Id is Guid id ? $"{Base}/{id:D}/editar" : $"{Base}/novo",
        new Dictionary<string, string?> { ["orcamento"] = Id is null ? Quote?.Record.Id.ToString("D") : null, ["voltar"] = Back });
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task LoadAsync(Guid? id, Guid? orcamento, string? voltar, CancellationToken ct)
    {
        service.Require(finance: true);
        Id = id;
        if (id.HasValue) Existing = await service.ReadAsync(id.Value, ct);
        var quote = id.HasValue ? Existing!.Quote : orcamento;
        if (quote.HasValue && (Existing is null || MayEdit(Existing))) Quote = await service.QuoteSourceAsync(quote.Value, ct);
        Back = LocalReturn(voltar, "/reservas", "/orcamentos", "/disponibilidade", "/operacao/reservas")
            ?? (id.HasValue ? $"{Base}/{id:D}" : Quote is not null ? $"{Request.PathBase}/orcamentos/{Quote.Record.Id:D}" : Base);
        Assets = await service.AssetsAsync(ct);
        Clients = await service.ClientsAsync(ct);
    }

    public static bool MayEdit(RentalBookingView row) => row.Summary.Order is null && row.Summary.Status is RentalBookings.Draft or RentalBookings.Expired;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? orcamento, Guid? equipamento, DateOnly? inicio, DateOnly? fim,
        string? voltar, CancellationToken ct)
    {
        if (id is null && orcamento.HasValue && await service.FindByQuoteAsync(orcamento.Value, ct) is Guid linked)
            return LocalRedirect($"{Base}/{linked:D}");
        await LoadAsync(id, orcamento, voltar, ct);
        if (Existing is { } row)
        {
            if (!MayEdit(row)) return LocalRedirect(Back);
            Input = new() { Client = row.Client, Assets = row.Assets.Where(asset => asset.Id.HasValue).Select(asset => asset.Id!.Value).ToArray(),
                Starts = row.Summary.Starts, Ends = row.Summary.Ends, ValidUntil = row.Summary.ValidUntil,
                AgreedAmount = RentalQuoteFormModel.Format(row.AgreedAmount), Version = row.Version };
        }
        else if (Quote is { } quote)
        {
            Input = new() { Client = quote.Record.ClientUnitId, Starts = quote.Record.Starts, Ends = quote.Record.Ends,
                Assets = quote.Scope.Lines.Select(line => line.Asset).ToArray() };
        }
        else
        {
            if (equipamento.HasValue && !Assets.Any(item => item.Id == equipamento)) throw new MissingRecord();
            var today = RentalAvailability.Today;
            Input = new() { Starts = inicio ?? today, Ends = fim ?? today.AddDays(7), Assets = equipamento.HasValue ? [equipamento.Value] : [] };
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? orcamento, string? voltar, CancellationToken ct) => SubmitAsync(id, orcamento, voltar, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? orcamento, string? voltar, CancellationToken ct) => SubmitAsync(id, orcamento, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? orcamento, string? voltar, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, orcamento, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da reserva.");
            var data = new RentalBookingInput(Input.Operation, Input.Client, Quote?.Record.Id ?? Existing?.Quote, Input.Assets,
                Input.Starts, Input.Ends, Input.ValidUntil, Input.AgreedAmount, Input.Version);
            if (preview) { Preview = await service.PreviewDraftAsync(data, id, ct); return Page(); }
            var key = await service.SaveAsync(id, data, ct);
            TempData["RegistroSalvo"] = "Rascunho da reserva salvo.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{key:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
