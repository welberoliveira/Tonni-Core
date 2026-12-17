using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestQuotesModel(PestCommercial commercial, PestVisits visits) : PestCommercialPageModel(commercial)
{
    protected override string Resource => "orcamentos";
    public PestQuoteView? Detail { get; private set; }
    public IReadOnlyList<PestQuoteView> Rows { get; private set; } = [];
    public IReadOnlyList<PestChoice> Technicians { get; private set; } = [];
    public PestConversionPreview? Preview { get; private set; }
    [BindProperty] public PestConversionInput Conversion { get; set; } = new(Guid.Empty, 0, default, null);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue)
        {
            await LoadDetailAsync(id.Value, ct);
            Conversion = new(Guid.NewGuid(), Detail!.Record.Version, PestMonitoring.Today, null);
        }
        else
        {
            var rows = await Commercial.QuotesAsync(Search, Status, Opportunity, PageIndex, ct);
            HasNext = rows.Length > PestCommercial.PageSize;
            Rows = rows.Take(PestCommercial.PageSize).ToArray();
        }
        return Page();
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var pdf = await Commercial.QuotePdfAsync(id, ct);
        return File(pdf.Bytes, "application/pdf", pdf.Name);
    }

    public async Task<IActionResult> OnPostDecisaoAsync([FromRoute] Guid id, string decision, int version, string? reason, CancellationToken ct)
    {
        try
        {
            await Commercial.DecideQuoteAsync(id, decision, new(version, reason), ct);
            TempData["RegistroSalvo"] = "Decisão registrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { await LoadDetailAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { await LoadDetailAsync(id, ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostConverterAsync([FromRoute] Guid id, bool confirmar, CancellationToken ct)
    {
        await LoadDetailAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da contratação.");
            if (confirmar)
            {
                var order = await Commercial.ConvertAsync(id, Conversion, ct);
                TempData["RegistroSalvo"] = "Contratação aberta. Revise as próximas etapas da ordem.";
                return LocalRedirect($"{Request.PathBase}/ordens/{order:D}");
            }
            Preview = await Commercial.PreviewConversionAsync(id, Conversion, ct);
            return Page();
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await Commercial.QuoteAsync(id, ct);
        if (Detail.Record.Status == PestCommercial.Approved && !Detail.Expired) Technicians = await visits.TechniciansAsync(ct);
    }
}
