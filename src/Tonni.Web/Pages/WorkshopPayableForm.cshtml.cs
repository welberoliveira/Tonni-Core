using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopPayableFormModel(WorkshopPayables service, WorkshopExpenses expenses) : RecordForm
{
    [BindProperty] public Guid? SupplierId { get; set; }
    [BindProperty] public DateOnly? IssuedOn { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public string? Parts { get; set; }
    [BindProperty] public string? DreLine { get; set; }
    [BindProperty] public string? ExpenseCategory { get; set; }
    [BindProperty(SupportsGet = true, Name = "despesa")] public bool ExpenseMode { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty(SupportsGet = true, Name = "compra")] public Guid? PurchaseId { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public PayableDetail? Detail { get; private set; }
    public bool IsRental => service.IsRental;
    public bool ShowExpenseCategory => service.IsWorkshop && PurchaseId is null;
    public bool IsExpense => ShowExpenseCategory && (ExpenseMode || ExpenseCategory is not null);
    public IReadOnlyList<string> ExpenseCategories { get; private set; } = [];
    public PayableSource? Source { get; private set; }
    public IReadOnlyList<WorkshopSupplierOption> Suppliers { get; private set; } = [];
    public string Back => Detail is null && Source is not null && service.CanVisitPurchase
        ? $"{Request.PathBase}/compras/{Source.Id:D}" : Detail is null && IsExpense ? Request.PathBase + WorkshopExpenses.Path : Address(Detail?.Header.Id);

    private string Address(Guid? id) => WorkshopPayablesModel.Address(Request, id.HasValue ? $"/{id.Value:D}" : "",
        Search, Status, From, To, PageNumber);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(manage: true);
        if (id.HasValue)
        {
            var detail = Detail = await service.GetAsync(id.Value, ct);
            if (detail.Header.Cancelled || detail.Header.ActivityRecorded || detail.Header.ExpensePlanId.HasValue) return LocalRedirect(Back);
            PurchaseId = detail.Header.PurchaseId;
            SupplierId = detail.Header.SupplierId;
            IssuedOn = detail.Header.IssuedOn;
            Description = detail.Header.Description;
            Reference = detail.Header.Reference;
            DreLine = detail.Header.DreLine;
            ExpenseCategory = detail.Header.ExpenseCategory;
            Version = detail.Header.Version;
            Parts = string.Join('\n', detail.Parts.Select(row => $"{WorkshopPayablesModel.Iso(row.DueOn)}: {UiAmount(row.Amount)}"));
        }
        else IssuedOn = WorkshopPayables.Today;

        if (PurchaseId is Guid purchase)
        {
            Source = await service.PurchaseSourceAsync(purchase, ct);
            if (!id.HasValue)
            {
                if (Source.ExistingPayableId.HasValue) return LocalRedirect(Address(Source.ExistingPayableId));
                SupplierId = Source.SupplierId;
                Description = "Compra " + Source.Number;
                if (IsRental) IssuedOn = Source.IssuedOn;
                var due = IsRental && Source.DueOn is DateOnly purchaseDue && purchaseDue >= Source.IssuedOn ? purchaseDue
                    : IsRental ? Source.IssuedOn : WorkshopPayables.Today;
                Parts = $"{WorkshopPayablesModel.Iso(due)}: {UiAmount(Source.Amount)}";
            }
        }
        else await LoadSuppliersAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(manage: true);
        if (id.HasValue)
        {
            Detail = await service.GetAsync(id.Value, ct);
            PurchaseId = Detail.Header.PurchaseId;
        }
        if (PurchaseId.HasValue) Source = await service.PurchaseSourceAsync(PurchaseId.Value, ct);
        else await LoadSuppliersAsync(ct);
        try
        {
            if (!ModelState.IsValid || !SupplierId.HasValue || !IssuedOn.HasValue)
                throw new Tonni.Application.InvalidData("Informe o fornecedor, a data de emissão e as parcelas.");
            if (ShowExpenseCategory && ExpenseMode && string.IsNullOrWhiteSpace(ExpenseCategory))
                throw new InvalidData("Informe a categoria da despesa.");
            var category = ShowExpenseCategory && Request.Form.ContainsKey(nameof(ExpenseCategory)) ? ExpenseCategory ?? "" : null;
            var saved = await service.SaveAsync(id, new(SupplierId.Value, PurchaseId, Description, Reference, IssuedOn.Value,
                ReadParts(Parts), Version, Operation, DreLine, category), ct);
            TempData["RegistroSalvo"] = "Conta salva.";
            return LocalRedirect(Address(saved));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadSuppliersAsync(CancellationToken ct)
    {
        var rows = await service.SuppliersAsync(ct);
        if (Detail is { } account && !rows.Any(row => row.Id == account.Header.SupplierId))
            rows = [new(account.Header.SupplierId, account.Header.Supplier), .. rows];
        Suppliers = rows;
        if (ShowExpenseCategory) ExpenseCategories = await expenses.CategoriesAsync(ct, choices: true);
    }

    internal static PayablePartInput[] ReadParts(string? text)
    {
        if (text is not { Length: > 0 and <= 1800 }) throw new Tonni.Application.InvalidData("Informe as parcelas.");
        return text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(line =>
        {
            var values = line.Split(':', StringSplitOptions.TrimEntries);
            if (values.Length != 2 || !DateOnly.TryParseExact(values[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                throw new Tonni.Application.InvalidData("Informe uma parcela por linha no formato AAAA-MM-DD: valor.");
            return new PayablePartInput(day, WorkshopStockModel.ReadQuantity(values[1]));
        }).ToArray();
    }

    internal static string UiAmount(decimal amount) => amount.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
}
