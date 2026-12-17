using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateQrInboxModel(ClimateQrRequests requests) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public string Selected => Status is "Todas" or ClimateQrRequests.Converted or ClimateQrRequests.Rejected ? Status : ClimateQrRequests.Pending;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}{ClimateQrRequests.Path}";
    public ClimateQrInbox Result { get; private set; } = new([], false);

    public string Link(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = Selected, ["p"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture)
    });

    public async Task OnGetAsync(CancellationToken ct) => Result = await requests.ListAsync(Search, Selected, Index, ct);
}
