using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WaterSupplierFormModel(WaterPurchasing purchasing, PurchaseFormDrafts drafts) : WaterBuyingPage(purchasing)
{
    protected override bool SuppliersSection => true;
    [BindProperty] public WaterSupplierInput Input { get; set; } = new(null, null);
    [BindProperty(SupportsGet = true, Name = "rascunhoCompra")] public Guid? PurchaseDraft { get; set; }
    public WaterSupplier? Detail { get; private set; }
    private PurchaseFormDraft? Source { get; set; }
    public string Form => QueryHelpers.AddQueryString(Link(Detail is { } supplier ? $"/{supplier.Id:D}/editar" : "/novo"),
        new Dictionary<string, string?> { ["rascunhoCompra"] = PurchaseDraft?.ToString("D") });
    public string Back => Source?.Return() ?? Link(Detail is { } supplier ? $"/{supplier.Id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, false, ct);
        if (Detail is { } supplier)
        {
            if (!supplier.Active) return LocalRedirect(Back);
            Input = new(supplier.Name, supplier.Phone, supplier.Version, BrazilianTaxDocument.Format(supplier.TaxId), supplier.WhatsApp, supplier.BusinessArea);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, true, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do fornecedor.");
            var saved = await Purchasing.SaveSupplierAsync(id, Input with
            {
                TaxId = Input.TaxId ?? "",
                WhatsApp = Input.WhatsApp ?? "",
                BusinessArea = Input.BusinessArea ?? ""
            }, ct);
            TempData["RegistroSalvo"] = "Fornecedor salvo.";
            return LocalRedirect(Source?.Return(saved) ?? Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, bool saving, CancellationToken ct)
    {
        Purchasing.Require(manage: true);
        if (Request.Query.ContainsKey("rascunhoCompra") && !PurchaseDraft.HasValue || PurchaseDraft.HasValue && id.HasValue)
            throw new MissingRecord();
        if (PurchaseDraft.HasValue) Source = await drafts.SourceAsync(PurchaseDraft.Value, PurchaseDraftDestination.Supplier, saving, ct);
        if (id.HasValue) Detail = await Purchasing.SupplierAsync(id.Value, ct);
    }
}
