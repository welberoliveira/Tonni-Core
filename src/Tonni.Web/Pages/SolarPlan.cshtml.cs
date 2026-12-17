using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarPlanModel(SolarPlanPortal portal, SolarPlanModules modules, ProductSession session) : RecordForm
{
    [BindProperty] public SolarPlanRequest Input { get; set; } = new(Guid.Empty, null, 0);
    public SolarPlanDirectory Directory { get; private set; } = null!;
    public SolarPlanAccessView ModuleAccess { get; private set; } = null!;
    public SolarPlanQuote? Quote { get; private set; }
    public bool HasSolarModules => portal.HasSolarModules;
    public bool RestrictsOperationsAfterExpiry => portal.IsExtinguisher;
    public bool SchedulesCancellation => portal.SchedulesCancellation;
    public string Title => SolarPlanPortal.TitleFor(session.Product.Slug);
    public bool MayManage => portal.MayManage;
    public string Segment => session.Product.Name;
    public string PlanAddress => Request.PathBase + SolarPlanPortal.Path;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Directory = await portal.ReadAsync(PageNumber ?? 1, ct);
        if (HasSolarModules) ModuleAccess = await modules.ReadAsync(ct);
    }

    public async Task<IActionResult> OnPostAplicarCupomAsync(string? codigoCupom, CancellationToken ct)
    {
        if (!HasSolarModules) return NotFound();
        try
        {
            var redeemed = await modules.RedeemAsync(new(codigoCupom), ct);
            TempData["RegistroSalvo"] = $"Cupom aplicado. Módulos disponíveis até {redeemed.Through:dd/MM/yyyy}.";
            return RedirectToPage("/SolarPlan", pageHandler: null, routeValues: null, fragment: "modulos");
        }
        catch (InvalidData error) { await OnGetAsync(ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostConferirAsync(CancellationToken ct)
    {
        try
        {
            Quote = await portal.PreviewAsync(Input, ct);
            Input = Input with { OperationId = Guid.NewGuid() };
            ModelState.Clear();
            await OnGetAsync(ct);
            return Page();
        }
        catch (InvalidData error) { await OnGetAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSolicitarAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Os dados da confirmação estão incompletos. Confira a oferta novamente.");
            var invoice = await portal.RequestAsync(Input, ct);
            TempData["RegistroSalvo"] = "A fatura foi emitida. A vigência será registrada depois da confirmação do pagamento.";
            return RedirectToPage("/SolarPlanInvoice", new { id = invoice });
        }
        catch (InvalidData error) { await OnGetAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(ct); return FormError(error.Message, 409); }
    }
}
