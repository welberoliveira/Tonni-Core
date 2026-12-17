using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterSalesResultModel(WaterSalesResults reports, Access access) : PageModel
{
    public bool MayReadCosts => WaterStockCosts.CanRead(access.Unit);
    public WaterSalesReport? Report { get; private set; }
    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync(DateOnly? inicio, DateOnly? fim, CancellationToken ct)
    {
        if (!WaterSalesResults.CanRead(access.Unit)) throw new AccessDenied();
        To = fim ?? WaterPricing.Today;
        From = inicio ?? WorkshopCash.MonthOf(To);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as datas do relatório.");
            Report = await reports.ReadAsync(From, To, auditRead: true, ct);
        }
        catch (InvalidData error)
        {
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
        }
    }
}
