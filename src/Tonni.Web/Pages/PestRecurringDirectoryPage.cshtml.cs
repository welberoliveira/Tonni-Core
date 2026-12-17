using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestRecurringDirectoryPageModel(PestRecurringContracts contracts) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10_000);
    public PestRecurringDirectory Rows { get; private set; } = new([], false);
    public PestRecurringContract? Detail { get; private set; }
    public bool MayEnd => contracts.MayEnd;
    public string Root => Request.PathBase + PestRecurringContracts.Path;
    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(Root + suffix,
        new Dictionary<string, string?>
        {
            ["q"] = Search, ["situacao"] = State,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(System.Globalization.CultureInfo.InvariantCulture) : null
        });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da recorrência.");
        if (id is Guid order) Detail = await contracts.ReadAsync(order, ct);
        else Rows = await contracts.ListAsync(Search, State, Index, ct);
    }
}
