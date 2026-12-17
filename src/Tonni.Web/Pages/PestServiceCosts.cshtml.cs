using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class PestServiceCostsModel(PestReports reports) : RecordForm
{
    public IReadOnlyList<PestServiceCost> Rows { get; private set; } = [];
    public string Report => Request.PathBase + PestReports.ProductCostPath;
    public string Root => Report + "/servicos";

    public async Task OnGetAsync(CancellationToken ct) => Rows = await reports.ServiceCostsAsync(Archived, ct);

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await reports.SetServiceCostActiveAsync(id, version, active, ct);
            return LocalRedirect(Root + (active ? "?arquivados=true" : ""));
        }
        catch (ConcurrentEdit error)
        {
            Rows = await reports.ServiceCostsAsync(active, ct);
            Archived = active;
            return FormError(error.Message, 409);
        }
    }
}
