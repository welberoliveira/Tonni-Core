using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarRadarModel(SolarSales sales) : PageModel
{
    public SolarRadarReport Data { get; private set; } = null!;
    public IReadOnlyList<SolarResponsible> People { get; private set; } = [];
    public bool Preview { get; private set; }
    public string Root => $"{Request.PathBase}/relatorios/comercial";

    public async Task<IActionResult> OnGetAsync(string? etapa, string? origem, Guid? responsavel, DateOnly? inicio, DateOnly? fim,
        int? p, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid || formato is not (null or "" or "previa" or "csv" or "pdf"))
            throw new InvalidData("Confira os filtros e o formato do relatório.");
        var export = formato is "csv" or "pdf";
        Preview = formato == "previa";
        Data = await sales.ReadRadarAsync(new(etapa, origem, responsavel, inicio, fim), p ?? 1, export, ct);
        if (export)
        {
            Response.Headers.CacheControl = "private, no-store";
            return formato == "csv" ? File(SolarRadarOutput.Csv(Data), "text/csv; charset=utf-8", "energia-solar-radar.csv")
                : File(SolarRadarOutput.Pdf(Data), "application/pdf", "energia-solar-radar.pdf");
        }
        People = await sales.RadarPeopleAsync(ct);
        return Page();
    }

    public string Link(int? page = null, string? format = null) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["etapa"] = Data.Filter.State, ["origem"] = Data.Filter.Origin, ["responsavel"] = Data.Filter.Responsible?.ToString("D"),
        ["inicio"] = SolarRadarOutput.Iso(Data.Filter.From), ["fim"] = SolarRadarOutput.Iso(Data.Filter.Through),
        ["p"] = page > 1 ? page.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null, ["formato"] = format
    });
}
