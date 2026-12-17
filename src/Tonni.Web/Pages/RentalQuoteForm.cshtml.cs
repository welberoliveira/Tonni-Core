using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using System.Globalization;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalQuoteFormModel(RentalQuotes quotes, RentalQuoteClientDrafts clientDrafts) : RecordForm
{
    public sealed record Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid? Client { get; set; }
        public string? Title { get; set; }
        public string? Site { get; set; }
        public DateOnly? From { get; set; }
        public DateOnly? Until { get; set; }
        public Guid[] Assets { get; set; } = [];
        public string? Freight { get; set; }
        public string? DiscountMode { get; set; } = RentalQuotes.FixedDiscount;
        public string? Discount { get; set; }
        public bool Invoice { get; set; }
        public string? Notes { get; set; }
        public int Version { get; set; }
        public string? PricingProof { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public RentalQuoteOrigin? Source { get; private set; }
    public RentalQuoteView? Existing { get; private set; }
    public RentalQuotePreview? Preview { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<RentalOption> Assets { get; private set; } = [];
    public bool CanAddClient => quotes.ClientsPermission && Source is null && Existing?.Record.OrderId is null;
    public string Base => $"{Request.PathBase}/orcamentos";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Id is Guid id ? $"{Base}/{id:D}/editar" : $"{Base}/novo",
        new Dictionary<string, string?> { ["ordem"] = Id is null ? Source?.Order.ToString("D") : null, ["voltar"] = Back });
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");
    public string NewClientAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "NovoCliente");

    private async Task LoadAsync(Guid? id, Guid? ordem, string? voltar, CancellationToken ct)
    {
        quotes.Require();
        Id = id;
        if (id.HasValue) Existing = await quotes.ReadAsync(id.Value, ct);
        var order = id.HasValue ? Existing!.Record.OrderId : ordem;
        if (order.HasValue && (Existing is null || Existing is { Record.State: RentalQuotes.Draft, Record.Archived: false }))
            Source = await quotes.OriginAsync(order.Value, ct);
        Clients = await quotes.ClientsAsync(ct);
        Assets = await quotes.AssetOptionsAsync(ct);
        Back = LocalReturn(voltar, "/orcamentos", "/tabela-precos", "/cadastros", "/operacao/orcamentos", "/disponibilidade", RentalOperationsDirectory.Path)
            ?? (id.HasValue ? $"{Base}/{id:D}" : Source is { } origin ? $"{Request.PathBase}/operacao/orcamentos/{origin.Order:D}" : Base);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? ordem, Guid? equipamento, DateOnly? inicio, DateOnly? fim,
        string? voltar, [FromQuery(Name = RentalQuoteClientDrafts.Parameter)] Guid? draftToken, CancellationToken ct)
    {
        await LoadAsync(id, ordem, voltar, ct);
        if (Request.Query.ContainsKey(RentalQuoteClientDrafts.Parameter))
        {
            if (draftToken is not Guid token || ordem.HasValue) throw new MissingRecord();
            var draft = clientDrafts.Read(token);
            if (draft.Quote != id) throw new MissingRecord();
            RentalQuoteClientDrafts.CheckEditable(Existing?.Record, draft.Fields.Version);
            Back = draft.Back;
            Input = draft.Fields with { Assets = draft.Fields.Assets.ToArray() };
            if (Input.Client is Guid client && client != Guid.Empty && !Clients.Any(item => item.LocalId == client)
                || Input.Assets.Any(selected => !Assets.Any(item => item.Id == selected)))
                return FormError("Confira o cliente e os equipamentos ativos antes de continuar.", StatusCodes.Status409Conflict);
            return Page();
        }
        if (Existing is { Record: var row } view)
        {
            if (row.State != RentalQuotes.Draft || row.Archived) return LocalRedirect(Back);
            var price = view.Scope;
            Input = new() { Client = row.ClientUnitId, Title = row.Title, Site = row.Site, From = row.Starts, Until = row.Ends,
                Assets = price.Lines.Select(line => line.Asset).ToArray(), Freight = Format(price.FreightOverride), DiscountMode = price.DiscountMode,
                Discount = Format(price.DiscountValue), Invoice = row.Invoice, Notes = row.Notes, Version = row.Version };
        }
        else
        {
            if (equipamento.HasValue && !Assets.Any(row => row.Id == equipamento)) throw new MissingRecord();
            var today = RentalAvailability.Today;
            Input = new() { Client = Source?.Client, Title = Source?.Title, From = inicio ?? today, Until = fim ?? today.AddDays(7),
                Assets = Source?.Assets ?? (equipamento.HasValue ? [equipamento.Value] : []) };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostNovoClienteAsync([FromRoute] Guid? id, Guid? ordem, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, ordem, voltar, ct);
        if (!CanAddClient) throw new AccessDenied();
        if (!ModelState.IsValid) return FormError("Confira os dados preenchidos antes de cadastrar o cliente.");
        RentalQuoteClientDrafts.CheckEditable(Existing?.Record, Input.Version);
        try
        {
            var token = clientDrafts.Save(new(id, FormAddress, Back, Input));
            return LocalRedirect(QueryHelpers.AddQueryString($"{Request.PathBase}/clientes/novo",
                RentalQuoteClientDrafts.Parameter, token.ToString("D")));
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    internal static string? Format(decimal? value) => value?.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? ordem, string? voltar, CancellationToken ct) => SubmitAsync(id, ordem, voltar, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? ordem, string? voltar, CancellationToken ct) => SubmitAsync(id, ordem, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? ordem, string? voltar, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, ordem, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do orçamento.");
            var data = new RentalQuoteInput(Input.Operation, Input.Client ?? Guid.Empty, Source?.Order ?? Existing?.Record.OrderId, Input.Title, Input.Site, Input.From, Input.Until,
                Input.Assets, Input.Freight, Input.DiscountMode, Input.Discount, Input.Invoice, Input.Notes, Input.Version, Input.PricingProof);
            if (preview)
            {
                Preview = await quotes.PreviewAsync(id, data, ct);
                Input.PricingProof = Preview.PricingProof;
                ModelState.Remove("Input.PricingProof");
                return Page();
            }
            var key = await quotes.SaveAsync(id, data, ct);
            TempData["RegistroSalvo"] = "Orçamento salvo.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{key:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
