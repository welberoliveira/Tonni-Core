using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstPpePurchasePage : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    public string BasePath => $"{Request.PathBase}/epis/compras";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public static string Code(ushort number) => RecordCode.Format(number, SstPpe.PurchasePrefix);
    public static string ReceiptCode(ushort number) => RecordCode.Format(number, SstPpe.PurchaseReceiptPrefix);
    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(BasePath + suffix,
        new Dictionary<string, string?> { ["q"] = Search, ["situacao"] = Status, ["de"] = SstPpePage.Iso(From), ["ate"] = SstPpePage.Iso(To),
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null });
}

public sealed class SstPpePurchasesModel(SstPpe service) : SstPpePurchasePage
{
    public SstPpePurchaseView? Detail { get; private set; }
    public IReadOnlyList<SstPpePurchaseSummary> Rows { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da compra.");
        if (id is Guid purchase) Detail = await service.PurchaseAsync(purchase, ct);
        else Rows = await service.PurchasesAsync(Search, Status, From, To, Index, ct);
    }

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct)
    {
        try
        {
            await service.CancelPurchaseAsync(id, version, reason, ct);
            TempData["RegistroSalvo"] = "Saldo da compra cancelado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await service.PurchaseAsync(id, ct); return FormError(error.Message); }
    }
}
