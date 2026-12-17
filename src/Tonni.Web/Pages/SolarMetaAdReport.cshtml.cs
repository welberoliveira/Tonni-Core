using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarMetaAdReportModel(SolarMetaConnections connections, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public SolarMetaReport? Report { get; private set; }
    public string FormAddress => Request.PathBase + SolarMetaConnections.ReportPath;
    public bool MayConfigure => SolarMetaConnections.CanManage(access.Unit);
    public bool ShowSpend => access.Unit.Can(Tonni.Modules.Permission.Finance);

    public async Task<IActionResult> OnGetAsync(bool consultar, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!SolarMetaConnections.CanReport(access.Unit)) throw new AccessDenied();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as datas do período.");
            (From, To) = SolarMetaConnections.ReportPeriod(From, To);
            if (consultar) Report = await connections.ReportAsync(From, To, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
