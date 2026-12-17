using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class PestFinanceDashboardPageModel(PestReports reports, Access access) : PageModel
{
    public PestFinanceDashboard Data { get; private set; } = null!;
    public string Branch => access.Unit.Branch;
    public bool MayOpenOrders => access.Unit.Can(Permission.Operations);
    public bool MayManageCash => PestCashPositions.CanManage(access.Unit);

    public async Task OnGetAsync(string? mes, string? regime, CancellationToken ct) =>
        Data = await reports.ReadFinanceDashboardAsync(mes, regime, ct);
}
