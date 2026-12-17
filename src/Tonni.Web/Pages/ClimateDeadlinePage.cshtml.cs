using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateDeadlinePageModel(ClimateDeadlines service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "dias")] public int? Days { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? Size { get; set; }
    public ClimateDeadlinePage Deadlines { get; private set; } = null!;
    public string Root => Request.PathBase + ClimateDeadlines.Path;

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do painel.");
        Deadlines = await service.ReadAsync(new(Search, Category, State, Days ?? 30, PageNumber ?? 1, Size ?? 25), ct);
        return Page();
    }

    public string Link(string? state = null, int? page = null) =>
        QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
        {
            ["q"] = Deadlines.Filter.Search,
            ["tipo"] = Deadlines.Filter.Category,
            ["situacao"] = state ?? Deadlines.Filter.State,
            ["dias"] = Deadlines.Filter.Days.ToString(CultureInfo.InvariantCulture),
            ["tamanho"] = Deadlines.Filter.Size.ToString(CultureInfo.InvariantCulture),
            ["p"] = (page ?? Deadlines.Filter.Page).ToString(CultureInfo.InvariantCulture)
        });
}
