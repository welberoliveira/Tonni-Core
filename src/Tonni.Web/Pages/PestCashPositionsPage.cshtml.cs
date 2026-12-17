using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestCashPositionsPageModel(PestCashPositions positions, Access access) : RecordForm
{
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public PestCashPositionList Results { get; private set; } = new([], false);
    public bool MayOpenDashboard => PestReports.CanReadFinanceDashboard(access.Unit);
    public string Root => Request.PathBase + PestCashPositions.Path;
    public string List(int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["arquivados"] = Archived ? "true" : null, ["p"] = (page ?? Index).ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["handler"] = handler
    });

    public async Task OnGetAsync(CancellationToken ct) => Results = await positions.ListAsync(Archived, Index, ct);

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a posição de caixa selecionada.");
            await positions.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Posição de caixa restaurada." : "Posição de caixa arquivada.";
            return LocalRedirect(List());
        }
        catch (ConcurrentEdit error) { Results = await positions.ListAsync(Archived, Index, ct); return FormError(error.Message, 409); }
        catch (InvalidData error) { Results = await positions.ListAsync(Archived, Index, ct); return FormError(error.Message); }
    }
}
