using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstQuestionnaireDirectoryModel(SstQuestionnaires service, ProductSession session) : SstQuestionnairePageModel(service)
{
    public SstQuestionnairePage? Results { get; private set; }
    public SstQuestionnaireDetail? Detail { get; private set; }
    public string AnswerAddress(Guid id) => SstQuestionnaireOutput.Address(Request, session, id);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos questionários.");
        if (id is Guid key) Detail = await Service.DetailAsync(key, ct);
        else await LoadResultsAsync(ct);
        return Page();
    }

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, SstQuestionnaireStatus input, CancellationToken ct) =>
        HandleAsync(id, async () =>
        {
            await Service.ChangeStatusAsync(id, input, ct);
            return Saved(id, "Situação da coleta atualizada.");
        }, ct);

    public Task<IActionResult> OnPostCodigosAsync([FromRoute] Guid id, SstQuestionnaireBatch input, CancellationToken ct) =>
        HandleAsync(id, async () => CodeFile(id, await Service.IssueAsync(id, input, ct)), ct);

    public Task<IActionResult> OnPostBaixarLoteAsync([FromRoute] Guid id, Guid lote, CancellationToken ct) =>
        HandleAsync(id, async () => CodeFile(id, await Service.DownloadCodesAsync(id, lote, ct)), ct);

    public Task<IActionResult> OnPostAvaliacaoAsync([FromRoute] Guid id, SstQuestionnaireEvidence input, CancellationToken ct) =>
        HandleAsync(id, async () =>
        {
            await Service.SetEvidenceAsync(id, input, ct);
            return Saved(id, input.Include ? "Resultados coletivos incluídos no rascunho." : "Resultados coletivos retirados do rascunho.");
        }, ct);

    public Task<IActionResult> OnGetResultadosAsync([FromRoute] Guid id, CancellationToken ct) =>
        HandleAsync(id, async () => File(SstQuestionnaireOutput.Results(await Service.ExportAsync(id, ct)), "text/csv; charset=utf-8", "resultados-coletivos.csv"), ct);

    public Task<IActionResult> OnPostEncerrarSelecaoAsync(string[]? selected, CancellationToken ct) =>
        HandleSelectionAsync(selected, async selection =>
        {
            await Service.CloseSelectedAsync(selection, ct);
            TempData["RegistroSalvo"] = "Coletas selecionadas encerradas.";
            return LocalRedirect(Link());
        }, ct);

    public Task<IActionResult> OnPostExportarSelecaoAsync(string[]? selected, CancellationToken ct) =>
        HandleSelectionAsync(selected, async selection => File(SstQuestionnaireOutput.Selection(
            await Service.ExportSelectedAsync(selection.Select(row => row.Id).ToArray(), ct)),
            "text/csv; charset=utf-8", "questionarios-resultados-coletivos.csv"), ct);

    private async Task LoadResultsAsync(CancellationToken ct)
    {
        Results = await Service.ListAsync(Search, Assessment, Site, Status, Index, ct, Employer, Group);
        Assessments = await Service.AssessmentOptionsAsync(false, ct);
    }

    private async Task<IActionResult> HandleSelectionAsync(string[]? selected, Func<SstQuestionnaireSelection[], Task<IActionResult>> action, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos questionários.");
        try
        {
            if (selected is not { Length: >= 1 and <= SstQuestionnaires.PageSize })
                throw new Tonni.Application.InvalidData("Selecione um ou mais questionários da página.");
            var selection = new List<SstQuestionnaireSelection>(selected.Length);
            foreach (var item in selected)
            {
                var marker = item.Split(':', 2);
                if (marker.Length != 2 || !Guid.TryParseExact(marker[0], "D", out var id)
                    || !int.TryParse(marker[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
                    throw new Tonni.Application.InvalidData("Atualize a lista para selecionar as versões atuais.");
                selection.Add(new(id, version));
            }
            return await action(selection.ToArray());
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await LoadResultsAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private IActionResult CodeFile(Guid id, IEnumerable<string> codes) =>
        File(SstQuestionnaireOutput.Codes(codes, AnswerAddress(id)), "text/csv; charset=utf-8", "codigos-de-participacao.csv");

    private IActionResult Saved(Guid id, string message)
    {
        TempData["RegistroSalvo"] = message;
        return LocalRedirect(Link($"/{id:D}"));
    }

    private async Task<IActionResult> HandleAsync(Guid id, Func<Task<IActionResult>> action, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da operação.");
            return await action();
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Detail = await Service.DetailAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
