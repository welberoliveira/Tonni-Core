using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstInspectionReportModel(SstInspections inspections) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Establishment { get; set; }
    [BindProperty(SupportsGet = true, Name = "setor")] public string? Sector { get; set; }
    [BindProperty(SupportsGet = true, Name = "checklist")] public Guid? Checklist { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "acoes")] public bool? Actions { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacaoAcao")] public string? ActionState { get; set; }
    [BindProperty(SupportsGet = true, Name = "formato")] public string? Format { get; set; }
    public bool IncludeActions { get; private set; }
    public SstInspectionReportOptions Options { get; private set; } = new([], [], []);
    public SstInspectionReport? Report { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? acao, CancellationToken ct)
    {
        IncludeActions = Actions ?? acao is null;
        Format ??= "pdf";
        if (acao is null)
        {
            var today = SstTrainings.Today;
            if (State == SstInspections.ScheduledFilter)
            {
                var first = today.AddDays(1);
                var last = today.AddDays(30);
                From ??= To is DateOnly end && end < first ? end : first;
                To ??= From is DateOnly start && start > last ? start : last;
            }
            else
            {
                From ??= today.AddDays(-29);
                To ??= today;
            }
        }
        Options = await inspections.ReportOptionsAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do relatório.");
            if (acao is null) return Page();
            var export = acao == "emitir";
            if (!export && acao != "consultar") throw new Tonni.Application.InvalidData("Selecione uma ação do relatório.");
            if (export) SstInspectionReportFiles.CheckFormat(Format);
            Report = await inspections.ReportAsync(new(Establishment, Sector, Checklist, From, To, State, IncludeActions, ActionState, Kind), export, ct);
            if (!export) return Page();
            var file = SstInspectionReportFiles.Create(Report, Format);
            return File(file.Content, file.MediaType, file.Name);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
