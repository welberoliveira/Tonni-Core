using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalDreAdjustmentDirectoryModel(RentalManagementReports reports) : RecordForm
{
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Report => Request.PathBase + RentalManagementReports.Path + "?visao=dre";
    public bool MayManage => reports.MayManageDre;
    public RentalDreAdjustmentRow? Detail { get; private set; }
    public RentalDreAdjustmentPage Results { get; private set; } = new([], false);

    public string Link(Guid? id = null, int? page = null) =>
        DirectoryAddress(Request, RentalManagementReports.DreAdjustmentsPath, id, Search, page ?? PageNumber, Archived);

    public string Editor(Guid? id = null) =>
        Address(Request, RentalManagementReports.DreAdjustmentsPath.TrimStart('/'), id, Search, PageNumber, Archived);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros de ajustes do DRE.");
        if (id.HasValue) Detail = await reports.ReadDreAdjustmentAsync(id.Value, ct);
        else Results = await reports.DreAdjustmentsAsync(Search, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || version <= 0) throw new InvalidData("Confira a revisão do ajuste.");
            await reports.SetDreAdjustmentActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Ajuste restaurado." : "Ajuste arquivado.";
            return LocalRedirect(Link(id));
        }
        catch (ConcurrentEdit error)
        {
            Detail = await reports.ReadDreAdjustmentAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }
}
