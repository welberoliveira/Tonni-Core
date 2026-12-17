using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstRiskMatrixDirectoryModel(SstPrevention prevention) : RecordForm
{
    public string BasePath => Request.PathBase + SstPrevention.RiskMatricesPath;
    public bool MayMaintain => prevention.IsAdministrator;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public IReadOnlyList<SstRiskMatrixEntry> Rows { get; private set; } = [];
    public SstRiskMatrixDetail? Detail { get; private set; }
    public SstRiskMatrixRevision? Revision { get; private set; }

    public async Task OnGetAsync(Guid? id, int? revisao, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a revisão e a página informadas.");
        if (id.HasValue) await LoadAsync(id.Value, revisao, ct);
        else Rows = await prevention.RiskMatricesAsync(Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a versão da matriz.");
            await prevention.SetRiskMatrixActiveAsync(id, active, version, ct);
            return LocalRedirect($"{BasePath}/{id:D}");
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, null, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, null, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid id, int? revision, CancellationToken ct)
    {
        Detail = await prevention.RiskMatrixAsync(id, ct);
        Revision = Detail.History.FirstOrDefault(row => row.Revision == (revision ?? Detail.Matrix.Revision))
            ?? throw new MissingRecord();
    }
}
