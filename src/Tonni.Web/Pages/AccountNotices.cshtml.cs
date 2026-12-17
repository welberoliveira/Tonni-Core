using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class AccountNoticesModel(AccountNotices notices, Access access) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public IReadOnlyList<AccountNotice> Items { get; private set; } = [];
    public string Branch => access.Unit.Branch;
    public async Task OnGetAsync(CancellationToken ct) => Items = await notices.ListAsync(Status, ct);

    public async Task<IActionResult> OnPostLerAsync(Guid id, string? tipo, CancellationToken ct)
    {
        await notices.MarkAsync(tipo, id, ct);
        return RedirectToPage(new { situacao = Status });
    }

    public async Task<IActionResult> OnPostLerTodasAsync(CancellationToken ct)
    {
        await notices.MarkAsync(null, null, ct);
        return RedirectToPage(new { situacao = Status });
    }
}
