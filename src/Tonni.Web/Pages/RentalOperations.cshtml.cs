using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalOperationsModel(RentalOperationsDirectory directory, RentalPricing pricing) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }

    public RentalOperationsPage? Directory { get; private set; }
    public bool CanReadQuotes => directory.CanReadQuotes;
    public string NewRental => pricing.Manage ? QueryHelpers.AddQueryString($"{Base}/nova", "voltar", List(Status, Directory?.Page ?? 1))
        : $"{Request.PathBase}/ordens/novo";
    public string Base => $"{Request.PathBase}{RentalOperationsDirectory.Path}";
    public string NewQuote => QueryHelpers.AddQueryString($"{Request.PathBase}/orcamentos/novo", "voltar", List(Status, Directory?.Page ?? 1));
    public bool HasFilters => !string.IsNullOrWhiteSpace(Search) || !string.IsNullOrEmpty(Status) || From.HasValue || To.HasValue;
    public string List(string? status, int page = 1) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = status, ["inicio"] = Date(From), ["fim"] = Date(To),
        ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });
    public static string? Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string Open(RentalOperationsRow row) => row.IsQuote
        ? QueryHelpers.AddQueryString($"{Request.PathBase}/orcamentos/{row.Id:D}", "voltar", List(Status, Directory?.Page ?? 1))
        : $"{Request.PathBase}/ordens/{row.Id:D}";

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as datas e os filtros da carteira.");
            Directory = await directory.ListAsync(new(Search, Status, From, To, PageNumber ?? 1), ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
