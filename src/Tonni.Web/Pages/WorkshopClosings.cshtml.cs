using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopClosingsModel(WorkshopCash service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ano")] public int? Year { get; set; }
    [BindProperty] public string? Month { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public string? Fingerprint { get; set; }
    public WorkshopClosingPreview? Preview { get; private set; }
    public WorkshopClosingDetail? Detail { get; private set; }
    public IReadOnlyList<WorkshopClosingInfo> History { get; private set; } = [];
    public bool MayManage => service.MayManage;
    public string MaxMonth => Period(WorkshopCash.ThisMonth.AddMonths(-1));
    public static string Period(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public string Link(Guid? id = null, string? handler = null, string? format = null) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}/fechamentos" + (id.HasValue ? $"/{id:D}" : ""),
        new Dictionary<string, string?> { ["ano"] = Year?.ToString(CultureInfo.InvariantCulture), ["handler"] = handler, ["formato"] = format });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, CancellationToken ct)
    {
        service.Require();
        if (!ModelState.IsValid || formato is not (null or "pdf" or "csv") || formato is not null && id is null)
            throw new Tonni.Application.InvalidData("Confira a consulta do fechamento.");
        if (id.HasValue)
        {
            var detail = Detail = await service.ClosingAsync(id.Value, formato is not null, ct);
            var name = $"fechamento-{detail.Info.Code}";
            if (formato == "csv") return File(WorkshopCashExport.Csv(detail.Report, service.IsRental), "text/csv; charset=utf-8", name + ".csv");
            if (formato == "pdf")
            {
                var title = $"Fechamento mensal {detail.Info.Code} · Revisão {detail.Info.Revision}";
                var context = $"{detail.Info.Company} · {detail.Info.Branch}\nConfirmado por {detail.Info.Author} em {Ui.Date(detail.Info.ClosedAt)}";
                var brand = await service.ClosingBrandAsync(detail.Info, ct);
                return File(WorkshopCashExport.Pdf(detail.Report, title, context, brand: brand), "application/pdf", name + ".pdf");
            }
        }
        else
        {
            Month = MaxMonth;
            await LoadHistoryAsync(ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostPreverAsync(CancellationToken ct)
    {
        try
        {
            Preview = await service.PreviewAsync(ReadMonth(), ct);
            Fingerprint = Preview.Fingerprint;
            await LoadHistoryAsync(ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadHistoryAsync(ct);
            return FormError(error.Message);
        }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(CancellationToken ct)
    {
        try
        {
            var month = ReadMonth();
            var id = await service.CloseAsync(month, Operation, Fingerprint, ct);
            Year = month.Year;
            TempData["RegistroSalvo"] = "Fechamento mensal confirmado.";
            return LocalRedirect(Link(id));
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadHistoryAsync(ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await LoadHistoryAsync(ct);
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnPostReabrirAsync([FromRoute] Guid id, string? reason, CancellationToken ct)
    {
        try
        {
            await service.ReopenAsync(id, reason, ct);
            TempData["RegistroSalvo"] = "Competência reaberta.";
            return LocalRedirect(Link(id));
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await service.ClosingAsync(id, false, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Detail = await service.ClosingAsync(id, false, ct);
            return FormError(error.Message, 409);
        }
    }

    private DateOnly ReadMonth() => ModelState.IsValid && DateOnly.TryParseExact(Month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var month) ? month : throw new Tonni.Application.InvalidData("Informe a competência no formato mês e ano.");

    private async Task LoadHistoryAsync(CancellationToken ct)
    {
        Year ??= WorkshopCash.ThisMonth.AddMonths(-1).Year;
        History = await service.ClosingsAsync(Year.Value, ct);
    }
}
