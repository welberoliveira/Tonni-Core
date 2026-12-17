using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterSeparationModel(WorkService work, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public string Current => string.IsNullOrEmpty(Status) ? WorkService.WaterSeparationStates[0] : Status;
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public WaterSeparationQueue Queue { get; private set; } = new([], false);
    public string Root => $"{Request.PathBase}/separacao";
    public bool MayManage => access.Unit.Administrator;

    public string Link(string status, int page = 1) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["situacao"] = status, ["q"] = Search,
        ["p"] = page > 1 ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
    });

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da separação.");
        Queue = await work.WaterSeparationQueueAsync(Current, Search, CurrentPage, ct);
    }
}
