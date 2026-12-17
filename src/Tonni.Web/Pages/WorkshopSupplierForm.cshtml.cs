using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WorkshopSupplierFormModel(WorkshopSuppliers service, PurchaseFormDrafts drafts) : RecordForm
{
    [BindProperty] public WorkshopSupplierInput Input { get; set; } = new(null);
    [BindProperty(SupportsGet = true, Name = "rascunhoCompra")] public Guid? PurchaseDraft { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public WorkshopSupplier? Detail { get; private set; }
    private PurchaseFormDraft? Source { get; set; }
    public string Back => Source?.Return() ?? WorkshopSuppliersModel.Address(Request, Detail?.Id, Search, PageNumber, Archived, service.IsRental ? Status : null);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, false, ct);
        if (id.HasValue)
        {
            if (!Detail!.Active) return LocalRedirect(Back);
            Input = new(Detail.Name, Detail.TaxId, Detail.Category, Detail.Phone, Detail.WhatsApp, Detail.Email, Detail.City, Detail.Address, Detail.Note, Detail.Version);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, true, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do fornecedor.");
            var saved = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Fornecedor salvo.";
            return LocalRedirect(Source?.Return(saved) ?? WorkshopSuppliersModel.Address(Request, saved, Search, PageNumber, Archived, service.IsRental ? Status : null));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, bool saving, CancellationToken ct)
    {
        service.Require(manage: true);
        if (Request.Query.ContainsKey("rascunhoCompra") && !PurchaseDraft.HasValue || PurchaseDraft.HasValue && id.HasValue)
            throw new MissingRecord();
        if (PurchaseDraft.HasValue) Source = await drafts.SourceAsync(PurchaseDraft.Value, PurchaseDraftDestination.Supplier, saving, ct);
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
    }
}
