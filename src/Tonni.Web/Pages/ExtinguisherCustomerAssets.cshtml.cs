using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherCustomerAssetsModel(ExtinguisherCustomerAssets reports, Access access) : PageModel
{
    public CustomerAssetReport Report { get; private set; } = null!;
    public IReadOnlyList<AllowedUnit> Branches { get; private set; } = [];
    public bool CurrentBranch => Report.Branch == access.BranchId;
    public bool CanOpenAsset => CurrentBranch && access.Unit.Can(Permission.Operations);

    public async Task<IActionResult> OnGetAsync(Guid? filial, Guid? cliente, string? q, DateOnly? inicio, DateOnly? fim, string? situacao,
        int? p, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos ativos de clientes.");
        var export = WorkshopManagementReportFiles.Export(formato);
        Report = await reports.ReadAsync(new(filial, cliente, q, inicio, fim, situacao), p ?? 1, export, ct);
        if (export)
            return File(WorkshopManagementReportFiles.CustomerAssets(Report, formato!, access.Unit.Company),
                WorkshopManagementReportFiles.ContentType(formato!), "ativos-de-clientes." + formato);
        Branches = reports.Units();
        return Page();
    }
}
