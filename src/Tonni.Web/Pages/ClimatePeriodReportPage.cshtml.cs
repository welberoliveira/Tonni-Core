using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimatePeriodReportPageModel(ClimatePeriodReports reports) : RecordForm
{
    public ClimatePeriodReportDetail Detail { get; private set; } = null!;
    public ClimatePeriodReportCheck? Confirmation { get; private set; }
    public bool MayReadContent => !Detail.Layout.IncludesValue || reports.MayValue;
    public string ReportPath => Request.PathBase + ClimatePeriodReports.Path;

    public async Task<IActionResult> OnGetAsync(Guid id, bool conferir, CancellationToken ct)
    {
        Detail = await reports.ReadAsync(id, ct);
        if (!conferir || !Detail.MayChange || !MayReadContent) return Page();
        try
        {
            var pdf = await reports.PreviewAsync(id, ct);
            Confirmation = new(pdf.Version, pdf.Digest);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    public async Task<IActionResult> OnGetPreviaAsync(Guid id, string digest, CancellationToken ct)
    {
        var pdf = await reports.PreviewAsync(id, ct);
        if (pdf.Digest != digest) throw new ConcurrentEdit("As ordens ou a marca da empresa mudaram. Gere uma nova prévia.");
        Response.Headers.CacheControl = "no-store";
        Response.Headers.ContentDisposition = "inline";
        return File(pdf.Content, "application/pdf");
    }

    public async Task<IActionResult> OnGetPdfAsync(Guid id, CancellationToken ct)
    {
        var pdf = await reports.DownloadAsync(id, ct);
        Response.Headers.CacheControl = "no-store";
        return File(pdf.Content, "application/pdf", pdf.Name);
    }

    public async Task<IActionResult> OnPostEmitirAsync(Guid id, int version, string digest, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Gere uma prévia válida antes da emissão.");
            await reports.IssueAsync(id, new(version, digest), ct);
            TempData["RegistroSalvo"] = "Relatório emitido.";
            return LocalRedirect($"{ReportPath}/{id:D}");
        }
        catch (InvalidData error)
        {
            Detail = await reports.ReadAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Detail = await reports.ReadAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }
}
