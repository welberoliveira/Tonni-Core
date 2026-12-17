using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalDispatchDirectoryModel(RentalDeliveries deliveries) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Type { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }

    public RentalDispatchPage? Directory { get; private set; }
    public string Base => $"{Request.PathBase}{RentalDeliveries.HandoffPath}";
    public bool HasFilters => !string.IsNullOrWhiteSpace(Search) || !string.IsNullOrEmpty(Status) || !string.IsNullOrEmpty(Type) || From.HasValue || To.HasValue;
    public string List(string? status, int page = 1) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = status, ["tipo"] = Type, ["inicio"] = Date(From), ["fim"] = Date(To),
        ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });
    public static string? Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<IActionResult> OnGetAsync(bool? registradas, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as datas e os filtros das saídas.");
            if (Status is null && registradas.HasValue)
                Status = registradas.Value ? RentalDeliveries.FinishedDispatch : RentalDeliveries.PendingDispatch;
            Directory = await deliveries.ListDispatchesAsync(new(Search, Status, Type, From, To, PageNumber ?? 1), ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
