using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarCompanyExportsModel(SolarCompanyExports exports) : RecordForm
{
    public SolarCompanyExportsView History { get; private set; } = null!;
    public string PageAddress => Request.PathBase + SolarCompanyExports.Path;
    [BindProperty] public Guid Operation { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        History = await exports.ReadAsync(ct);
        Operation = Guid.NewGuid();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await exports.RequestAsync(Operation, ct);
        TempData["RegistroSalvo"] = "A solicitação foi registrada. Atualize a lista para acompanhar a geração.";
        return LocalRedirect(PageAddress);
    }

    public async Task<IActionResult> OnGetBaixarAsync(Guid id, CancellationToken ct)
    {
        var package = await exports.DownloadAsync(id, ct);
        return File(package.Bytes, "application/zip", package.Name);
    }
}
