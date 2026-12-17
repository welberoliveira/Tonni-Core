using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ApprovalQueueModel(WorkService work) : PageModel
{
    public const int PageSize = 25;
    public int PageNumber { get; private set; }
    public IReadOnlyList<ApprovalQueueItem> Rows { get; private set; } = [];
    public async Task OnGetAsync(int? p, CancellationToken ct)
    {
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        Rows = await work.ApprovalQueueAsync((PageNumber - 1) * PageSize, PageSize, ct);
    }
}
