using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstRiskMatrixFormModel(SstPrevention prevention) : RecordForm
{
    [BindProperty] public SstRiskMatrixInput Input { get; set; } = new(null, DefaultCells());
    public SstRiskMatrixEntry? Matrix { get; private set; }
    public string BasePath => Request.PathBase + SstPrevention.RiskMatricesPath;
    public string Back => Matrix is null ? BasePath : $"{BasePath}/{Matrix.Id:D}";
    public string FormAddress => Matrix is null ? $"{BasePath}/nova" : $"{Back}/editar";
    public int Cell(int index) => Input.Cells is { } cells && index < cells.Length ? cells[index] : SstPrevention.StandardRiskMatrixCells[index] - '0';

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        var detail = await AuthorizeAsync(id, ct);
        if (detail is not null)
        {
            if (!detail.Matrix.Active) return LocalRedirect(Back);
            var cells = detail.History.Single(row => row.Revision == detail.Matrix.Revision).Cells;
            Input = new(detail.Matrix.Name, cells.Select(value => value - '0').ToArray(), detail.Matrix.Version);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        await AuthorizeAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da matriz.");
            var saved = await prevention.SaveRiskMatrixAsync(id, Input, ct);
            return LocalRedirect($"{BasePath}/{saved:D}");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task<SstRiskMatrixDetail?> AuthorizeAsync(Guid? id, CancellationToken ct)
    {
        prevention.Require(SstPrevention.Risks);
        if (!prevention.IsAdministrator) throw new AccessDenied();
        if (!id.HasValue) return null;
        var detail = await prevention.RiskMatrixAsync(id.Value, ct);
        Matrix = detail.Matrix;
        return detail;
    }

    private static int[] DefaultCells() => SstPrevention.StandardRiskMatrixCells.Select(value => value - '0').ToArray();
}
