using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopCashFormModel(WorkshopCash service, WorkshopSuppliers suppliers, RentalCashAccounts accounts,
    RentalFinancialCategories categories) : WorkshopCashPage(service)
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public DateOnly? Day { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public string? Category { get; set; }
    [BindProperty] public Guid? SupplierId { get; set; }
    [BindProperty] public Guid? CashAccountId { get; set; }
    [BindProperty] public int Version { get; set; }
    public WorkshopCashEntryDetail? Detail { get; private set; }
    public WorkshopCashEntryPreview? Preview { get; private set; }
    public IReadOnlyList<WorkshopSupplierOption> Suppliers { get; private set; } = [];
    public IReadOnlyList<RentalCashAccountChoice> Accounts { get; private set; } = [];
    public IReadOnlyList<RentalFinancialChoice> Categories { get; private set; } = [];
    public string Back => Link(Detail is { } entry ? $"/{entry.Line.Id:D}" : "");
    public string FormAddress => Link(Detail is { } entry ? $"/{entry.Line.Id:D}/editar" : "/novo");
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require(manage: true);
        if (id.HasValue)
        {
            var entry = Detail = await Service.EntryAsync(id.Value, ct);
            if (entry.Closed || entry.Cancelled) return LocalRedirect(Back);
            Day = entry.Line.Day;
            Kind = entry.Line.Kind;
            Description = entry.Line.Description;
            Reference = entry.Line.Reference;
            Category = entry.Line.FinancialCategoryId?.ToString("D") ?? entry.Line.Category;
            SupplierId = entry.SupplierId;
            CashAccountId = entry.Line.CashAccountId.GetValueOrDefault();
            Amount = WorkshopPayableFormModel.UiAmount(Math.Abs(entry.Line.Amount));
            Version = entry.Version;
        }
        else
        {
            Day = WorkshopPayables.Today;
            CashAccountId = AccountFilter.GetValueOrDefault();
        }
        await LoadChoicesAsync(ct);
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => ApplyAsync(id, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, CancellationToken ct) => ApplyAsync(id, true, ct);

    private async Task<IActionResult> ApplyAsync(Guid? id, bool preview, CancellationToken ct)
    {
        Service.Require(manage: true);
        if (id.HasValue) Detail = await Service.EntryAsync(id.Value, ct);
        await LoadChoicesAsync(ct);
        try
        {
            if (!ModelState.IsValid || Day is null) throw new Tonni.Application.InvalidData("Confira a data e os dados do movimento.");
            var managed = Guid.TryParseExact(Category, "D", out var categoryId);
            var input = new WorkshopCashInput(Operation, Day.Value, Kind, Description, Reference, WorkshopStockModel.ReadQuantity(Amount), Version,
                managed ? null : Category, SupplierId, CashAccountId, managed ? categoryId : null);
            if (preview)
            {
                Preview = await Service.PreviewEntryAsync(id, input, ct);
                return Page();
            }
            var record = await Service.SaveAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Lançamento de caixa salvo.";
            return LocalRedirect(Link($"/{record:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadChoicesAsync(CancellationToken ct)
    {
        if (!IsRental) return;
        Suppliers = await suppliers.OptionsAsync(ct);
        Categories = await categories.EntryChoicesAsync(Detail?.Line.FinancialCategoryId, ct);
        var currentAccount = Detail?.Line.CashAccountId;
        Accounts = (await accounts.OptionsAsync(currentAccount.HasValue, ct)).Where(row => row.Active || row.Id == currentAccount).ToArray();
        if (Detail is { SupplierId: Guid id, Line.Supplier: { } name } && !Suppliers.Any(row => row.Id == id))
            Suppliers = [.. Suppliers, new(id, name)];
    }
}
