using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class PestExpenseFormModel(PestExpenses expenses, PestExpenseCatalog catalog) : PestExpensePageModel(expenses)
{
    [BindProperty] public Guid Operation { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Type { get; set; }
    [BindProperty] public string? Payee { get; set; }
    [BindProperty] public Guid? Supplier { get; set; }
    [BindProperty] public Guid? Category { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public DateOnly? IssuedOn { get; set; }
    [BindProperty] public DateOnly? DueOn { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public string? Schedule { get; set; }
    [BindProperty] public string? CommissionCategory { get; set; }
    [BindProperty] public string? CommissionMonth { get; set; }
    [BindProperty] public Guid? CommissionPerson { get; set; }
    [BindProperty] public IFormFile? Attachment { get; set; }
    public IReadOnlyList<PestChoice> CommissionPeople { get; private set; } = [];
    public IReadOnlyList<PestExpenseReferenceRow> SupplierOptions { get; private set; } = [];
    public IReadOnlyList<PestExpenseReferenceRow> CategoryOptions { get; private set; } = [];
    public PestExpenseSource? Source { get; private set; }
    public PestExpenseView? Detail { get; private set; }
    public string FormAddress => Link(Detail is null ? "/novo" : $"/{Detail.Row.Id:D}/editar");
    public string Back => Detail is not null ? Link($"/{Detail.Row.Id:D}") : ReturnToSource() ?? Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Expenses.Require(true);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os vínculos e filtros da despesa.");
        Operation = Guid.NewGuid();
        if (!id.HasValue)
        {
            Source = await Expenses.SourceAsync(Order, Receivable, true, ct);
            Type = Receivable.HasValue || Kind == PestExpenses.Commission ? PestExpenses.Commission : PestExpenses.Kinds[0];
            if (Receivable.HasValue) CommissionCategory = PestExpenses.Sale;
            IssuedOn = DueOn = WorkshopPayables.Today;
            await LoadChoicesAsync(ct);
            Supplier = SupplierOptions.Any(row => row.Active && row.Id == SupplierFilter) ? SupplierFilter : null;
            Category = CategoryOptions.Any(row => row.Active && row.Id == CategoryFilter) ? CategoryFilter : null;
            return Page();
        }
        var current = Detail = await Expenses.DetailAsync(id.Value, ct);
        if (!current.CanEdit) return LocalRedirect(Back);
        Source = current.Source;
        Version = current.Row.Version;
        Type = current.Row.Kind;
        Payee = current.Row.Payee;
        Supplier = current.Row.SupplierId;
        Category = current.Row.CategoryId;
        Description = current.Row.Description;
        Reference = current.Row.Reference;
        IssuedOn = current.Row.IssuedOn;
        DueOn = current.Row.DueOn;
        Amount = WorkshopPayableFormModel.UiAmount(current.Row.Amount);
        if (current.Commission is { } commission)
        {
            CommissionCategory = commission.Category == PestExpenses.Unclassified ? null : commission.Category;
            CommissionMonth = commission.Month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            CommissionPerson = commission.PersonId;
        }
        await LoadChoicesAsync(ct);
        if (current.Parts.Count > 1)
            Schedule = string.Join('\n', current.Parts.Select(row => $"{PestVisitPageModel.Iso(row.DueOn)}: {WorkshopPayableFormModel.UiAmount(row.Amount)}"));
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Expenses.Require(true);
        if (id.HasValue) Detail = await Expenses.DetailAsync(id.Value, ct);
        Source = Detail?.Source ?? await Expenses.SourceAsync(Order, Receivable, true, ct);
        try
        {
            if (!ModelState.IsValid || !IssuedOn.HasValue || !DueOn.HasValue)
                throw new Tonni.Application.InvalidData("Confira os dados da despesa e informe emissão e vencimento.");
            await using var stream = Attachment?.OpenReadStream();
            var upload = Attachment is null ? null : new Upload(Attachment.FileName, stream!, Attachment.Length);
            var amount = WorkshopStockModel.ReadQuantity(Amount);
            var parts = string.IsNullOrWhiteSpace(Schedule) ? [new PayablePartInput(DueOn.Value, amount)] : WorkshopPayableFormModel.ReadParts(Schedule);
            var month = Type == PestExpenses.Commission ? string.IsNullOrWhiteSpace(CommissionMonth)
                ? new DateOnly(IssuedOn.Value.Year, IssuedOn.Value.Month, 1) : PestCommissionClosings.ReadMonth(CommissionMonth) : (DateOnly?)null;
            var saved = await Expenses.SaveAsync(id, new(Operation, Type, Payee, Description, Reference, IssuedOn.Value,
                DueOn.Value, amount, Source.OrderId, Source.ReceivableId, Version, parts, CommissionCategory, month, CommissionPerson,
                Supplier, Category), upload, ct);
            TempData["RegistroSalvo"] = "Despesa salva.";
            return LocalRedirect(id.HasValue ? Link($"/{saved:D}") : ReturnToSource() ?? Link($"/{saved:D}"));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await LoadChoicesAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest);
        }
    }

    private async Task LoadChoicesAsync(CancellationToken ct)
    {
        CommissionPeople = await Expenses.CommissionTeamAsync(Detail?.Commission?.PersonId, Detail?.Row.Payee, ct);
        SupplierOptions = await catalog.OptionsAsync(PestExpenseCatalog.Suppliers, false, Detail?.Row.SupplierId, ct);
        CategoryOptions = await catalog.OptionsAsync(PestExpenseCatalog.Categories, false, Detail?.Row.CategoryId, ct);
    }

    private string? ReturnToSource() => (Origin, Source?.OrderId, Source?.ReceivableId) switch
    {
        ("ordem", Guid order, _) when Source?.CanOpenOrder == true => $"{Request.PathBase}/ordens/{order:D}",
        ("cobranca", _, Guid receipt) => $"{Request.PathBase}/contas-a-receber/{receipt:D}",
        _ => null
    };
}
