using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestInspectionPageModel(PestMonitoring service) : RecordForm
{
    protected PestMonitoring Service { get; } = service;
    [BindProperty(Name = "cliente", SupportsGet = true)] public Guid? Client { get; set; }
    [BindProperty(Name = "area", SupportsGet = true)] public Guid? Area { get; set; }
    [BindProperty(Name = "ponto", SupportsGet = true)] public Guid? Point { get; set; }
    [BindProperty(Name = "ordem", SupportsGet = true)] public Guid? Order { get; set; }
    [BindProperty(Name = "situacao", SupportsGet = true)] public string? State { get; set; }
    [BindProperty(Name = "evidencia", SupportsGet = true)] public string? Evidence { get; set; }
    [BindProperty(Name = "de", SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(Name = "ate", SupportsGet = true)] public DateOnly? To { get; set; }
    public string BasePath => $"{Request.PathBase}/mip";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool MayReport => Service.MayReport;
    public bool MayManage => Service.MayManage;
    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? point = null) => QueryHelpers.AddQueryString(
        BasePath + suffix, new Dictionary<string, string?> { ["q"] = Search, ["cliente"] = Client?.ToString("D"), ["area"] = Area?.ToString("D"),
            ["ponto"] = (point ?? Point)?.ToString("D"), ["ordem"] = Order?.ToString("D"), ["situacao"] = State, ["evidencia"] = Evidence,
            ["de"] = Iso(From), ["ate"] = Iso(To), ["handler"] = handler,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null });

    public static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed class PestInspectionDirectoryModel(PestMonitoring service) : PestInspectionPageModel(service)
{
    public PestInspectionDetail? Detail { get; private set; }
    public PestInspectionPage? Results { get; private set; }
    public IReadOnlyList<PestChoice> Clients { get; private set; } = [];
    public IReadOnlyList<PestChoice> Areas { get; private set; } = [];
    public IReadOnlyList<PestChoice> Points { get; private set; } = [];
    public string? Review { get; private set; }
    public string? Reason { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de inspeção.");
        if (id.HasValue) Detail = await Service.InspectionAsync(id.Value, ct);
        else
        {
            Clients = await Service.ClientsAsync(ct);
            Areas = await Service.ChoicesAsync(PestMonitoring.Area, Client, ct);
            Points = await Service.ChoicesAsync(PestMonitoring.Point, Client, ct);
            if (Point is Guid point && !Points.Any(item => item.Id == point))
            {
                var current = (await Service.AssetAsync(point, ct)).Item;
                Points = [.. Points, new(point, $"{current.Record.Reference} · {current.Record.Name}")];
            }
            Results = await Service.ListAsync(new(Client, Area, Point, Order, Search, State, Evidence, From, To), Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string? destino, string? nota, CancellationToken ct)
    {
        Service.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação da inspeção.");
            await Service.ChangeAsync(id, new(version, destino, nota), ct);
            TempData["RegistroSalvo"] = "Situação da inspeção atualizada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            if (destino == PestMonitoring.Reviewed) Review = nota;
            if (destino == PestMonitoring.Canceled) Reason = nota;
            Detail = await Service.InspectionAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Detail = await Service.InspectionAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await Service.ReportAsync(id, ct);
        return File(file.Content, "application/pdf", file.Name);
    }
}
