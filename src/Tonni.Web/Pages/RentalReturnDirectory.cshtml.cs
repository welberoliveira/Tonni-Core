using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalReturnDirectoryModel(RentalDeliveries deliveries) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }

    public RentalReturnDirectoryPage? Directory { get; private set; }
    public string Base => $"{Request.PathBase}{RentalDeliveries.ReturnPath}";
    public bool HasFilters => !string.IsNullOrWhiteSpace(Search) || !string.IsNullOrEmpty(Status) || From.HasValue || To.HasValue;
    public string List(string? status, int page = 1) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = status, ["inicio"] = Date(From), ["fim"] = Date(To),
        ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });
    public static string? Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<IActionResult> OnGetAsync(bool? registradas, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as datas e os filtros das devoluções.");
            if (Status is null && registradas.HasValue)
                Status = registradas.Value ? RentalDeliveries.ReceivedReturn : RentalDeliveries.PendingReturn;
            Directory = await deliveries.ListReturnsAsync(new(Search, Status, From, To, PageNumber ?? 1), ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
