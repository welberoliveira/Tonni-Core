using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SstQuestionnaireClimateModel(SstQuestionnaires service) : SstQuestionnairePageModel(service)
{
    [BindProperty(SupportsGet = true, Name = "periodo")] public string? Period { get; set; }
    public SstQuestionnaireClimateReport? Report { get; private set; }
    public string ExportLink(string format) => QueryHelpers.AddQueryString(Link("/relatorios", page: 1, handler: "Exportar"),
        new Dictionary<string, string?> { ["periodo"] = Period, ["formato"] = format });
    private SstQuestionnaireClimateFilter Filter => new(Assessment, Site, Employer, Group, Period);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Service.Require();
        Period ??= "30";
        Assessments = await Service.AssessmentOptionsAsync(false, ct);
        try
        {
            ValidateFilters();
            Report = await Service.ClimateReportAsync(Filter, false, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error)
        {
            return FormError(error.Message);
        }
    }

    public async Task<IActionResult> OnGetExportarAsync(string formato, CancellationToken ct)
    {
        Service.Require();
        ValidateFilters();
        if (formato is not ("pdf" or "csv")) throw new Tonni.Application.InvalidData("Selecione PDF ou CSV para exportar o relatório.");
        var file = SstQuestionnaireOutput.Climate(await Service.ClimateReportAsync(Filter, true, ct), formato);
        return File(file.Content, file.MediaType, file.Name);
    }

    private void ValidateFilters()
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do relatório de clima.");
    }
}
