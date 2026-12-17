using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateBillFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? ClientId { get; set; }
    public Guid? ContractId { get; set; }
    public Guid? OrderId { get; set; }
    public string? Kind { get; set; } = ClimateBilling.Income;
    public string? Description { get; set; }
    public string? CategorySelection { get; set; }
    public Guid? SupplierId { get; set; }
    public Guid? CostCenterId { get; set; }
    public DateOnly? DueOn { get; set; }
    public string? Amount { get; set; }
    public int Version { get; set; }
    public string? Note { get; set; }
    public int Installments { get; set; } = 1;
    public bool AlreadySettled { get; set; }
    public DateOnly? PaidOn { get; set; }
    public string? PaymentMethod { get; set; }
    public Guid? CashAccountId { get; set; }
}

[ValidateRecordFormContext]
public sealed class ClimateBillFormModel(ClimateBilling service, WorkService work, ClimateFinancialCategories categories, ClimateSuppliers suppliers,
    ClimateCostCenters centers) : ClimateBillPage(service)
{
    [BindProperty] public ClimateBillFields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public ClimateBillRow? Existing { get; private set; }
    public bool FixedOrigin => Existing?.InstallmentNumber.HasValue == true;
    public IReadOnlyList<ClimateChoice> PaymentAccounts { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Clients { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Contracts { get; private set; } = [];
    public ClimateFinancialCategoryField CategoryField { get; private set; } = new(null, [], null, null, null);
    public IReadOnlyList<ClimateSupplierOption> SupplierChoices { get; private set; } = [];
    public IReadOnlyList<ClimateCostCenterRow> CenterChoices { get; private set; } = [];
    public string Back => Id is Guid id ? Link($"/{id:D}") : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require(true);
        Id = id;
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o vínculo e os filtros do lançamento.");
        ClimateBillRow? existing = null;
        if (id.HasValue)
        {
            existing = Existing = (await Service.GetAsync(id.Value, ct)).Bill;
            if (!existing.Editable || existing.OrderId.HasValue && !ViewOrders) return LocalRedirect(Back);
            Input = new() { ClientId = existing.ClientId, ContractId = existing.ContractId, OrderId = existing.OrderId, Kind = existing.Kind,
                Description = existing.Description, Note = existing.Note, DueOn = existing.DueOn, Amount = existing.Amount.ToString("0.00", Pt), Version = existing.Version,
                CategorySelection = ClimateFinancialCategoryField.Selected(existing.CategoryId, existing.Category), SupplierId = existing.SupplierId, CostCenterId = existing.CostCenterId };
        }
        else if (Order.HasValue)
        {
            var linked = await work.GetAsync(Order.Value, false, ct);
            Input = new() { OrderId = Order, ClientId = linked.Order.ClientUnitId, Kind = ClimateBilling.Expense,
                Description = linked.Order.Title, DueOn = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow) };
        }
        else
        {
            Input.Kind = Kind == ClimateBilling.Expense || SupplierFilter.HasValue ? ClimateBilling.Expense : ClimateBilling.Income;
            Input.ContractId = Contract;
            if (Contract is Guid contract) Input.ClientId = await Service.ContractClientAsync(contract, ct);
        }
        if (!id.HasValue) Input.PaidOn = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        await OptionsAsync(ct);
        if (!id.HasValue && SupplierFilter is Guid supplier)
        {
            if (!SupplierChoices.Any(item => item.Id == supplier && item.Active)) throw new MissingRecord();
            Input.SupplierId = supplier;
        }
        if (!id.HasValue && CenterChoices.Any(item => item.Id == CostCenterFilter && item.Active)) Input.CostCenterId = CostCenterFilter;
        if (!id.HasValue && Input.ClientId is null && Clients.Any(item => item.Id == ClientFilter)) Input.ClientId = ClientFilter;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid || !Input.DueOn.HasValue) throw new Tonni.Application.InvalidData("Confira os dados do lançamento.");
            if (Order.HasValue && Input.OrderId != Order) throw new Tonni.Application.InvalidData("Mantenha a ordem de origem.");
            if (Input.AlreadySettled && !Input.PaidOn.HasValue) throw new Tonni.Application.InvalidData("Informe a data da baixa.");
            var payment = Input.AlreadySettled
                ? new ClimateBillInitialPayment(Input.PaidOn!.Value, Input.PaymentMethod ?? "", Input.CashAccountId) : null;
            var saved = await Service.SaveAsync(id, new(Input.Operation, Input.ClientId, Input.ContractId,
                Input.OrderId, Input.Kind ?? "", Input.Description ?? "", Input.DueOn.Value, ReadAmount(Input.Amount), Input.Version,
                ClimateFinancialCategoryField.Read(Input.CategorySelection), Input.SupplierId, Input.CostCenterId,
                Input.Note ?? "", Input.Installments, payment), ct);
            TempData["RegistroSalvo"] = !id.HasValue && Input.Installments > 1 ? "Parcelas registradas." : "Lançamento salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await RecoverOptionsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await RecoverOptionsAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task RecoverOptionsAsync(CancellationToken ct)
    {
        if (Id is Guid id) Existing = (await Service.GetAsync(id, ct)).Bill;
        if (FixedOrigin)
        {
            Input.ClientId = Existing!.ClientId;
            Input.Kind = Existing.Kind;
            Input.OrderId = Existing.OrderId;
            Input.ContractId = Existing.ContractId;
            Input.SupplierId = Existing.SupplierId;
            foreach (var field in new[] { "ClientId", "Kind", "OrderId", "ContractId", "SupplierId" })
                ModelState.Remove("Input." + field);
        }
        await OptionsAsync(ct);
    }

    private async Task OptionsAsync(CancellationToken ct)
    {
        CategoryField = new(Input.CategorySelection, await categories.EntryChoicesAsync(ct), Existing?.CategoryId, Existing?.Kind, Existing?.Category);
        SupplierChoices = await suppliers.EntryChoicesAsync(Existing?.SupplierId, ct);
        CenterChoices = await centers.EntryChoicesAsync(Existing?.CostCenterId, ct);
        Clients = await Service.ClientsAsync(ct, Existing?.ClientId);
        if (!Input.OrderId.HasValue) Contracts = await Service.ContractsAsync(ct, Existing?.ContractId);
        if (!Id.HasValue) PaymentAccounts = await Service.InitialPaymentAccountsAsync(ct);
    }
}
