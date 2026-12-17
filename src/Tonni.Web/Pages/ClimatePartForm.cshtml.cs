using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimatePartFormModel(ClimateInventory inventory, ClimateAgenda agenda, ClimateOrderCatalogRegistration registration) : ClimateStockPage(inventory)
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public string? Name { get; set; }
        public string Location { get; set; } = "";
        public string Unit { get; set; } = "un";
        public string? Supplier { get; set; }
        public Guid? Client { get; set; }
        public Guid? Model { get; set; }
        public string? UnitCost { get; set; }
        public string? Opening { get; set; }
        public string? OpeningNote { get; set; }
        public string? Product { get; set; }
    }

    [BindProperty(SupportsGet = true, Name = "rascunhoItem")] public Guid? OrderDraft { get; set; }
    [BindProperty] public int DraftVersion { get; set; }
    [BindProperty] public Fields Input { get; set; } = new();
    private ClimateOrderDraftData? Draft { get; set; }
    public ClimatePartView? Existing { get; private set; }
    public IReadOnlyList<ClimateChoice> Clients { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Models { get; private set; } = [];
    public ClimateCustomerStockRegistrationOptions? Registration { get; private set; }
    public string Back => OrderDraft is Guid draft ? ClimateOrderLinks.Draft(Request, draft)
        : Existing is { } row ? Link($"/{row.Id:D}") : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Inventory.Require(true);
        if (Request.Query.ContainsKey("rascunhoItem") && !OrderDraft.HasValue) throw new MissingRecord();
        if (OrderDraft.HasValue)
        {
            await LoadDraftAsync(id, ct);
            DraftVersion = Draft!.Opening.DraftVersion;
            Input.Client = Draft.Client;
        }
        if (id.HasValue)
        {
            var part = Existing = await Inventory.GetAsync(id.Value, ct);
            if (!part.Active) return LocalRedirect(Back);
            Input = new() { Operation = part.Id, Version = part.Version, Name = part.Name, Location = part.Location, Unit = part.Unit,
                Supplier = part.Supplier, Client = part.ClientId, Model = part.ModelId,
                UnitCost = part.UnitCost?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")) };
        }
        else if (OrderDraft is null) Input.Client = Client;
        await OptionsAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Inventory.Require(true);
        if (OrderDraft.HasValue) await LoadDraftAsync(id, ct);
        if (id.HasValue) Existing = await Inventory.GetAsync(id.Value, ct);
        try
        {
            if (!ModelState.IsValid || id is null && Client.HasValue && Input.Client != Client)
                throw new Tonni.Application.InvalidData("Confira os dados e o cliente de origem.");
            var customerRegistration = id is null && Client.HasValue;
            var opening = ReadDecimal(Input.Opening, customerRegistration ? "Quantidade de entrada" : "Saldo inicial");
            if (customerRegistration && opening is not > 0) throw new Tonni.Application.InvalidData("Informe uma quantidade de entrada maior que zero.");
            var (source, sourceVersion) = SelectedProduct(customerRegistration);
            var input = new ClimatePartInput(Input.Operation, Input.Name ?? "", Input.Location, Input.Unit, Input.Supplier,
                Input.Client, Input.Model, ReadDecimal(Input.UnitCost, "Custo unitário"), opening, id is null && opening > 0 ? Order : null,
                Input.Version, source, sourceVersion, Input.OpeningNote);
            if (OrderDraft is Guid draft)
            {
                await registration.RegisterProductAsync(draft, new(DraftVersion, input), ct);
                TempData["RegistroSalvo"] = "Produto cadastrado e incluído no rascunho.";
                return LocalRedirect(Back);
            }
            var saved = await Inventory.SaveAsync(id, input, ct);
            TempData["RegistroSalvo"] = customerRegistration ? "Entrada registrada." : "Peça salva.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await OptionsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OptionsAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadDraftAsync(Guid? id, CancellationToken ct)
    {
        if (id.HasValue || Client.HasValue || Order.HasValue) throw new MissingRecord();
        Draft = await registration.OpenAsync(OrderDraft!.Value, product: true, ct);
    }

    private (Guid? Source, int? Version) SelectedProduct(bool customerRegistration)
    {
        if (string.IsNullOrWhiteSpace(Input.Product)) return (null, null);
        var selected = Input.Product.Split(':');
        if (!customerRegistration || selected.Length != 2 || !Guid.TryParseExact(selected[0], "D", out var source) ||
            !int.TryParse(selected[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new Tonni.Application.InvalidData("Selecione um produto disponível no estoque.");
        return (source, version);
    }

    private async Task OptionsAsync(CancellationToken ct)
    {
        if (Existing is not null) return;
        Clients = await agenda.ClientsAsync(ct);
        if (Draft is not null) Clients = Clients.Where(row => row.Id == Draft.Client).ToArray();
        if (Client is Guid client)
        {
            if (Clients.All(row => row.Id != client)) throw new MissingRecord();
            Registration = await Inventory.RegistrationOptionsAsync(client, ct);
        }
        Models = await Inventory.ModelsAsync(ct);
    }
}
