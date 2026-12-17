using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

internal sealed record RentalOpeningClientDraft(string Form, RentalOpeningFormModel.Fields Fields)
{
    internal const string Parameter = "rascunhoLocacao";
    internal string Resume(Guid token) => QueryHelpers.AddQueryString(Form, Parameter, token.ToString("D"));
}

public sealed class RentalOpeningFormModel(RentalOpening opening, RentalQuotes quotes, RentalDeliveries deliveries, Access access,
    LocalFormDrafts drafts) : RecordForm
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
        public string? AgreedSubtotal { get; set; }
        public string? Freight { get; set; }
        public string? DiscountMode { get; set; } = RentalQuotes.FixedDiscount;
        public string? Discount { get; set; }
        public DateOnly? DueOn { get; set; }
        public bool Invoice { get; set; }
        public string? Notes { get; set; }
        public string? AcceptedBy { get; set; }
        public string? Contract { get; set; }
        public string? Delivery { get; set; } = RentalOpening.Unscheduled;
        public DateOnly? DeliveryDay { get; set; }
        public TimeOnly? DeliveryTime { get; set; }
        public Guid? DeliveryResponsible { get; set; }
        public string? Receiver { get; set; }
        public bool Confirmed { get; set; }
        public string? Proof { get; set; }

        public RentalOpeningInput Command() => new(
            new(Operation, Client ?? Guid.Empty, null, Title, Site, From, Until, Assets, Freight, DiscountMode, Discount, Invoice, Notes),
            AgreedSubtotal, DueOn, AcceptedBy, Contract, Delivery, DeliveryDay, DeliveryTime, DeliveryResponsible, Receiver, Confirmed, Proof);
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public RentalOpeningPreview? Preview { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<RentalOption> Assets { get; private set; } = [];
    public IReadOnlyList<TeamMember> People { get; private set; } = [];
    public bool CanAddClient => quotes.ClientsPermission;
    public string Back { get; private set; } = "";
    public string Form => QueryHelpers.AddQueryString($"{Request.PathBase}/locacoes/nova", "voltar", Back);
    public string PreviewForm => QueryHelpers.AddQueryString(Form, "handler", "Prever");
    public string ClientForm => QueryHelpers.AddQueryString(Form, "handler", "NovoCliente");

    private async Task LoadAsync(string? voltar, CancellationToken ct)
    {
        quotes.Require(manage: true);
        Clients = await quotes.ClientsAsync(ct);
        Assets = await quotes.AssetOptionsAsync(ct);
        People = await deliveries.PeopleAsync(ct);
        Back = LocalReturn(voltar, "/locacoes") ?? $"{Request.PathBase}/locacoes";
    }

    public async Task<IActionResult> OnGetAsync(string? voltar, [FromQuery(Name = RentalOpeningClientDraft.Parameter)] Guid? token,
        CancellationToken ct)
    {
        await LoadAsync(voltar, ct);
        if (Request.Query.ContainsKey(RentalOpeningClientDraft.Parameter))
        {
            if (!CanAddClient) throw new AccessDenied();
            var draft = drafts.Read<RentalOpeningClientDraft>(access, token) ?? throw new MissingRecord();
            if (draft.Form != Form) throw new MissingRecord();
            Input = draft.Fields with { Assets = draft.Fields.Assets.ToArray() };
            if (Input.Client is Guid client && !Clients.Any(row => row.LocalId == client)
                || Input.Assets.Any(selected => !Assets.Any(row => row.Id == selected)))
                return FormError("Confira o cliente e os equipamentos ativos antes de continuar.", StatusCodes.Status409Conflict);
        }
        else
        {
            var today = RentalAvailability.Today;
            Input = new() { From = today, Until = today.AddDays(7), DueOn = today.AddDays(7), DeliveryDay = today,
                DeliveryTime = new TimeOnly(9, 0) };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostNovoClienteAsync(string? voltar, CancellationToken ct)
    {
        await LoadAsync(voltar, ct);
        if (!CanAddClient) throw new AccessDenied();
        if (!ModelState.IsValid || Input.Assets.Length > 20 || Form.Length > 4096 || Input.Title is { Length: > 150 }
            || Input.Site is { Length: > 300 } || Input.Notes is { Length: > 1000 } || Input.Receiver is { Length: > 150 }
            || Input.AcceptedBy is { Length: > 150 } || Input.Contract is { Length: > 150 } || Input.DiscountMode is { Length: > 20 }
            || Input.Discount is { Length: > 16 } || Input.Freight is { Length: > 16 } || Input.AgreedSubtotal is { Length: > 16 }
            || Input.Delivery is { Length: > 20 } || Input.Proof is { Length: > 64 })
            return FormError("Confira os campos antes de cadastrar o cliente.");
        var token = drafts.Save(access, new RentalOpeningClientDraft(Form, Input with { Assets = Input.Assets.ToArray() }), 24 * 1024);
        return LocalRedirect(QueryHelpers.AddQueryString($"{Request.PathBase}/clientes/novo", RentalOpeningClientDraft.Parameter, token.ToString("D")));
    }

    public async Task<IActionResult> OnPostPreverAsync(string? voltar, CancellationToken ct)
    {
        await LoadAsync(voltar, ct);
        if (!ModelState.IsValid) return FormError("Confira os dados da abertura.");
        try
        {
            Preview = await opening.PreviewAsync(Input.Command(), ct);
            Input.Proof = Preview.Proof;
            ModelState.Remove("Input.Proof");
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostAsync(string? voltar, CancellationToken ct)
    {
        await LoadAsync(voltar, ct);
        if (!ModelState.IsValid) return FormError("Confira os dados da abertura.");
        try
        {
            var result = await opening.CreateAsync(Input.Command(), ct);
            TempData["RegistroSalvo"] = result.PendingApproval ? "Locação aberta. Confira a aprovação pendente."
                : result.Delivered ? "Locação aberta e entrega registrada."
                : result.Delivery.HasValue ? "Locação aberta e entrega agendada." : "Locação aberta. Confira a próxima etapa.";
            return LocalRedirect($"{Request.PathBase}/ordens/{result.Order:D}");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }
}
