using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopExpensePlanFormModel(WorkshopExpenses service, WorkshopPayables payables) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid SupplierId { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? Category { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public int IntervalMonths { get; set; } = 1;
    [BindProperty] public DateOnly? FirstDue { get; set; } = WorkshopPayables.Today;
    [BindProperty] public DateOnly? EndsOn { get; set; }
    [BindProperty] public bool Automatic { get; set; }
    public WorkshopExpensePlanRow? Detail { get; private set; }
    public IReadOnlyList<WorkshopSupplierOption> Suppliers { get; private set; } = [];
    public IReadOnlyList<string> Categories { get; private set; } = [];
    private string Root => Request.PathBase + WorkshopExpenses.Path + "/recorrentes";
    public string Back => Detail is null ? Root : $"{Root}/{Detail.Id:D}";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is not { } row) return Page();
        if (!row.Active) return LocalRedirect(Back);
        Operation = Guid.Empty;
        Version = row.Version;
        SupplierId = row.SupplierId;
        Description = row.Description;
        Category = row.Category;
        Reference = row.Reference;
        Amount = row.Amount.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
        IntervalMonths = row.IntervalMonths;
        FirstDue = row.FirstDue;
        EndsOn = row.EndsOn;
        Automatic = row.Automatic;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || !FirstDue.HasValue || SupplierId == Guid.Empty)
                throw new InvalidData("Confira o fornecedor e o primeiro vencimento.");
            var saved = await service.SaveAsync(id, new(Operation, Version, SupplierId, Description, Category, Reference,
                CommercialNumber.Parse(Amount, "Valor"), IntervalMonths, FirstDue.Value, EndsOn, Automatic), ct);
            TempData["RegistroSalvo"] = "Recorrência salva.";
            return LocalRedirect($"{Root}/{saved:D}");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require(true);
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
        Suppliers = await payables.SuppliersAsync(ct);
        Categories = await service.CategoriesAsync(ct, choices: true);
    }
}
