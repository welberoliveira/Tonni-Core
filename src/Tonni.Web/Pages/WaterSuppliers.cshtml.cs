using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WaterSuppliersModel(WaterPurchasing purchasing) : WaterBuyingPage(purchasing)
{
    protected override bool SuppliersSection => true;
    public WaterSupplierPage? Results { get; private set; }
    public WaterSupplier? Detail { get; private set; }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de fornecedores.");
        if (id.HasValue) Detail = await Purchasing.SupplierAsync(id.Value, ct);
        else Results = await Purchasing.ListSuppliersAsync(Search, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do fornecedor.");
            await Purchasing.SetSupplierActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Fornecedor restaurado." : "Fornecedor arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error)
        {
            Detail = await Purchasing.SupplierAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await Purchasing.SupplierAsync(id, ct);
            return FormError(error.Message);
        }
    }
}
