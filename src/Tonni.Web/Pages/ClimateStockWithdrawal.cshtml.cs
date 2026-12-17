using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateStockWithdrawalModel(ClimateInventory inventory) : ClimateStockPage(inventory)
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public string? Product { get; set; }
        public string? Location { get; set; }
        public string? Quantity { get; set; }
        public string? UnitCost { get; set; }
        public string? Note { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public ClimateCustomerWithdrawalOptions? Options { get; private set; }
    public IReadOnlyList<ClimateChoice> Customers { get; private set; } = [];
    public IReadOnlyList<string> Locations { get; private set; } = [];
    public string FormAction => Link("/baixar");
    private Guid Customer => Client is Guid id && id != Guid.Empty ? id
        : throw new Tonni.Application.InvalidData("Selecione um cliente para registrar a baixa.");

    public async Task OnGetAsync(Guid? peca, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o cliente e a peça informados.");
        if (Client is null && peca is null && Order is null)
        {
            Customers = await Inventory.WithdrawalClientsAsync(ct);
            return;
        }
        var options = await LoadAsync(ct);
        if (peca is Guid id)
        {
            var choice = options.Parts.SingleOrDefault(row => row.Id == id) ?? throw new MissingRecord();
            Input.Product = Key(choice);
            Input.Location = choice.Location;
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        Inventory.RequireWithdrawal();
        var customer = Customer;
        try
        {
            if (!ModelState.IsValid || Input.Product?.Split(':', 2) is not { Length: 2 } token
                || !Guid.TryParseExact(token[0], "D", out var part)
                || !int.TryParse(token[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version))
                throw new Tonni.Application.InvalidData("Selecione uma peça do estoque do cliente.");
            var quantity = ReadDecimal(Input.Quantity, "Quantidade") ?? throw new Tonni.Application.InvalidData("Informe a quantidade.");
            var saved = await Inventory.WithdrawAsync(customer, new(Input.Operation, part, Input.Location, quantity,
                ReadDecimal(Input.UnitCost, "Custo unitário"), Input.Note, version), ct);
            TempData["RegistroSalvo"] = "Baixa registrada no estoque do cliente.";
            return LocalRedirect($"{Link()}#movimento-{saved:D}");
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(ct); return FormError(error.Message, 409); }
    }

    public static string Key(ClimatePartView part) =>
        string.Create(CultureInfo.InvariantCulture, $"{part.Id:D}:{part.Version}");

    private async Task<ClimateCustomerWithdrawalOptions> LoadAsync(CancellationToken ct)
    {
        var options = await Inventory.WithdrawalOptionsAsync(Customer, ct);
        Options = options;
        Locations = options.Parts.Select(part => part.Location).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        return options;
    }
}