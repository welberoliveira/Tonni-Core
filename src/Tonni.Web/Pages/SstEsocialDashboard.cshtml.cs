using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstEsocialDashboardModel(SstEsocialEvents service, Access access) : RecordForm
{
    [BindProperty(Name = "projeto", SupportsGet = true)] public Guid? Project { get; set; }
    [BindProperty(Name = "estabelecimento", SupportsGet = true)] public Guid? Establishment { get; set; }
    [BindProperty(Name = "tipo", SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(Name = "situacao", SupportsGet = true)] public string? Status { get; set; }
    [BindProperty(Name = "ambiente", SupportsGet = true)] public string? Environment { get; set; }
    [BindProperty(Name = "de", SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(Name = "ate", SupportsGet = true)] public DateOnly? Through { get; set; }
    public string Root => Request.PathBase + SstEsocialEvents.DashboardPath;
    public string EventsPath => Request.PathBase + "/eventos-esocial";
    public bool CanExport => access.Unit.Can(Permission.Reports);
    public SstEsocialDashboardChoices Choices { get; private set; } = new([], []);
    public SstEsocialDashboardResult? Result { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public IEnumerable<string> Kinds => SstEsocialSources.Kinds.Keys.Where(kind => kind != SstEsocialSources.Exposure || CanExport);
    public string EventLink(Guid id) => QueryHelpers.AddQueryString($"{EventsPath}/{id:D}", "volta", Link(CurrentPage));
    public string Link(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["q"] = Search, ["projeto"] = Project?.ToString("D"), ["estabelecimento"] = Establishment?.ToString("D"),
        ["tipo"] = Kind, ["situacao"] = Status, ["ambiente"] = Environment, ["de"] = DateValue(From), ["ate"] = DateValue(Through),
        ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });

    public static string? DateValue(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Display(DateTimeOffset date) =>
        TimeZoneInfo.ConvertTime(date, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"))
            .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public Task<IActionResult> OnGetAsync(CancellationToken ct) => ReadAsync(false, ct);
    public Task<IActionResult> OnGetExportarAsync(CancellationToken ct) => ReadAsync(true, ct);

    private async Task<IActionResult> ReadAsync(bool export, CancellationToken ct)
    {
        service.Require();
        if (export) access.Require(Permission.Reports);
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a seleção do painel.");
            Result = await service.DashboardAsync(new(Project, Establishment, Search, Kind, Status, Environment, From, Through),
                CurrentPage, export, ct);
            if (export) return File(SstEsocialDashboardFile.Summary(Result), SstEsocialDashboardFile.ContentType, SstEsocialDashboardFile.Name);
            From = Result.From;
            Through = Result.Through;
        }
        catch (InvalidData error)
        {
            Choices = await service.DashboardChoicesAsync(ct);
            return FormError(error.Message);
        }
        Choices = await service.DashboardChoicesAsync(ct);
        return Page();
    }
}
