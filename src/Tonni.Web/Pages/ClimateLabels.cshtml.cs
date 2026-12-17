using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateLabelsModel(ClimateAssets service, ProductSession session) : RecordForm
{
    private const string Resource = "equipamentos";
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    [BindProperty] public string? Code { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}/equipamentos/etiquetas";
    public IReadOnlyList<ClimateRow> Rows { get; private set; } = [];
    public IReadOnlyList<ClimateRow> Labels { get; private set; } = [];
    public string Image(Guid id) => ClimateLabelCode.Render(session, id);

    public string Link(int page) => WithFilters(Root, page);
    public string EquipmentLink(Guid? id = null) => WithFilters($"{Request.PathBase}/equipamentos" + (id.HasValue ? $"/{id:D}" : ""), Index);

    private string WithFilters(string path, int page) => QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
    {
        ["q"] = Search, ["pai"] = Parent?.ToString("D"), ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });

    public async Task<IActionResult> OnGetAsync([FromQuery(Name = "equipamento")] Guid[] ids, CancellationToken ct)
    {
        service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a seleção de equipamentos.");
        if (ids.Length > 0) Labels = await service.LabelsAsync(ids.Distinct().ToArray(), ct);
        Rows = await service.ListAsync(Resource, Search, false, Parent, Index, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostCodigoAsync(CancellationToken ct)
    {
        try
        {
            var id = await service.ResolveLabelAsync(null, Code, ct);
            return LocalRedirect($"{Request.PathBase}{ClimateLabelCode.EquipmentPath}{id:D}");
        }
        catch (Tonni.Application.InvalidData error)
        {
            Rows = await service.ListAsync(Resource, null, false, null, 1, ct);
            return FormError(error.Message);
        }
        catch (MissingRecord)
        {
            Rows = await service.ListAsync(Resource, null, false, null, 1, ct);
            return FormError("Código de equipamento indisponível nesta filial.", 404);
        }
    }
}
