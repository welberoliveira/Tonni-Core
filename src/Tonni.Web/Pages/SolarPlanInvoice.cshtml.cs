using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarPlanInvoiceModel(SolarPlanPortal portal, ProductSession session) : RecordForm
{
    public string Segment => session.Product.Name;
    public bool RestrictsOperationsAfterExpiry => portal.IsExtinguisher;
    public bool SchedulesCancellation => portal.SchedulesCancellation;
    public bool ShowCancellationReview { get; private set; }
    public DateOnly? PaidThrough { get; private set; }
    public SolarPlanInvoiceDetail Detail { get; private set; } = null!;

    public async Task OnGetAsync(Guid id, CancellationToken ct) =>
        Detail = await portal.InvoiceAsync(id, ct);

    public Task<IActionResult> OnPostCancelarFaturaAsync(Guid id, int version, CancellationToken ct) =>
        CancelAsync(id, version, subscription: false, ct);

    public Task<IActionResult> OnPostCancelarAssinaturaAsync(Guid id, int version, bool confirmado, CancellationToken ct) =>
        SchedulesCancellation && !confirmado
            ? OnGetConfirmarCancelamentoAsync(id, ct)
            : CancelAsync(id, version, subscription: true, ct);

    public async Task<IActionResult> OnGetConfirmarCancelamentoAsync(Guid id, CancellationToken ct)
    {
        if (!SchedulesCancellation) return NotFound();
        await OnGetAsync(id, ct);
        if (!Detail.Invoice.MayCancelSubscription) return RedirectToPage(new { id });
        PaidThrough = (await portal.ReadAsync(1, ct)).PaidThrough;
        ShowCancellationReview = true;
        return Page();
    }

    public async Task<IActionResult> OnPostRetirarCancelamentoAsync(Guid id, int version, CancellationToken ct)
    {
        if (!SchedulesCancellation) return NotFound();
        try
        {
            await portal.WithdrawCancellationAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Cancelamento retirado.";
            return RedirectToPage("/SolarPlan");
        }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task<IActionResult> CancelAsync(Guid id, int version, bool subscription, CancellationToken ct)
    {
        try
        {
            if (subscription) await portal.CancelSubscriptionAsync(id, version, ct);
            else await portal.CancelInvoiceAsync(id, version, ct);
            TempData["RegistroSalvo"] = subscription ? "Cancelamento registrado. A vigência paga segue disponível até a data indicada."
                : "A fatura foi cancelada.";
            return RedirectToPage(new { id });
        }
        catch (ConcurrentEdit error)
        {
            await OnGetAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }
}
