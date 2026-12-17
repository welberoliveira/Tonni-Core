using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateTodayPageModel(ClimateToday service, Access access) : PageModel
{
    private static readonly CultureInfo BrazilianPortuguese = CultureInfo.GetCultureInfo("pt-BR");

    public ClimateTodayView Result { get; private set; } = null!;
    public bool MayCreate => ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate);
    public bool MayViewAgenda => ClimatePermissions.CanReadAgenda(access.Unit);
    public string Link(string destination) => $"{Request.PathBase}{destination}";

    public static string DateLabel(DateOnly day) => day.ToString("dddd, d 'de' MMMM 'de' yyyy", BrazilianPortuguese);
    public static string Stamp(DateTimeOffset value) =>
        $"{ClimateAgenda.LocalDay(value):dd/MM/yyyy} às {ClimateAgenda.LocalTime(value):HH:mm}";

    public async Task OnGetAsync(int? hoje, int? pendentes, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Informe uma página válida para as ordens.");
        Result = await service.ReadAsync(hoje ?? 1, pendentes ?? 1, ct);
    }

    public string PageLink(bool pending, int page) => QueryHelpers.AddQueryString(Link(ClimateToday.Path), new Dictionary<string, string?>
    {
        [pending ? "pendentes" : "hoje"] = page.ToString(CultureInfo.InvariantCulture),
        [pending ? "hoje" : "pendentes"] = (pending ? Result.Today.Page : Result.Pending.Page).ToString(CultureInfo.InvariantCulture)
    }) + (pending ? "#ordens-pendentes" : "#ordens-hoje");
}
