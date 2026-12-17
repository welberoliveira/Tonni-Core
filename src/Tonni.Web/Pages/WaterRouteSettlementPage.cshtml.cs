using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterRouteSettlementPageModel(WaterRouteSettlements settlements) : RecordForm
{
    [BindProperty] public WaterSettlementInput Input { get; set; } = new(Guid.Empty, null, null, null, null, null, null, null);
    [BindProperty] public string? Fingerprint { get; set; }
    public WaterSettlementView State { get; private set; } = null!;
    public WaterSettlementPreview? Preview { get; private set; }
    public WaterSettlementReport? Report => Preview?.Report ?? State.Document?.Report ?? State.Live;
    public string Back => RouteAddress(State.Route.Id);
    private string RouteAddress(Guid id) => $"{Request.PathBase}/rotas/{id:D}";

    public string Link(int? revision = null, string? handler = null) => QueryHelpers.AddQueryString(Back + "/fechamento", new Dictionary<string, string?>
    {
        ["revisao"] = revision?.ToString(CultureInfo.InvariantCulture), ["handler"] = handler
    });

    public async Task OnGetAsync([FromRoute] Guid id, int? revisao, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a revisão da conciliação.");
        State = await settlements.ViewAsync(id, revisao, ct);
        Input = new(Guid.NewGuid(), WaterPricing.Today, null, null, null, "0", null, null);
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        State = await settlements.ViewAsync(id, null, ct);
        try
        {
            EnsureForm();
            Preview = await settlements.PreviewAsync(id, Input, ct);
            Fingerprint = Preview.Fingerprint;
            ModelState.Remove(nameof(Fingerprint));
            return Page();
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostFecharAsync([FromRoute] Guid id, CancellationToken ct)
    {
        try
        {
            EnsureForm();
            var revision = await settlements.CloseAsync(id, Input, Fingerprint, ct);
            TempData["RegistroSalvo"] = "Conciliação registrada.";
            return LocalRedirect(QueryHelpers.AddQueryString(RouteAddress(id) + "/fechamento", "revisao", revision.ToString(CultureInfo.InvariantCulture)));
        }
        catch (ConcurrentEdit error) { State = await settlements.ViewAsync(id, null, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { State = await settlements.ViewAsync(id, null, ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostReabrirAsync([FromRoute] Guid id, int revisao, string? reason, CancellationToken ct)
    {
        try
        {
            EnsureForm();
            await settlements.ReopenAsync(id, revisao, reason, ct);
            TempData["RegistroSalvo"] = "Conciliação reaberta.";
            return LocalRedirect(RouteAddress(id) + "/fechamento");
        }
        catch (ConcurrentEdit error) { State = await settlements.ViewAsync(id, revisao, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { State = await settlements.ViewAsync(id, revisao, ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, int revisao, CancellationToken ct)
    {
        var report = await settlements.ExportAsync(id, revisao, ct);
        var brand = await settlements.ClosingBrandAsync(report, ct);
        return File(WaterRouteSettlementExport.Pdf(report, brand), "application/pdf", WaterRouteSettlementExport.Name(report, "pdf"));
    }

    public async Task<IActionResult> OnGetCsvAsync([FromRoute] Guid id, int revisao, CancellationToken ct)
    {
        var report = await settlements.ExportAsync(id, revisao, ct);
        return File(WaterRouteSettlementExport.Csv(report), "text/csv; charset=utf-8", WaterRouteSettlementExport.Name(report, "csv"));
    }

    private void EnsureForm()
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da conciliação.");
    }
}
