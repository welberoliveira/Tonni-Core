using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstPcmsoAnnualHistoryModel(SstPcmsoAnnualIssuance issuance) : RecordForm
{
    public Guid ProgramId { get; private set; }
    public SstPcmsoAnnualDetail? Detail { get; private set; }
    public SstPcmsoAnnualHistory History { get; private set; } = new([], false);
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string ReportPath => $"{Request.PathBase}/pcmso/{ProgramId:D}/relatorio-anual";
    public string HistoryPath => ReportPath + "/emissoes";
    public string IssuePath(Guid issue) => $"{HistoryPath}/{issue:D}";

    public async Task OnGetAsync([FromRoute] Guid id, [FromRoute] Guid? issue, CancellationToken ct)
    {
        ProgramId = id;
        if (issue.HasValue) Detail = await issuance.ReadAsync(id, issue.Value, ct);
        else History = await issuance.HistoryAsync(id, Index, ct);
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, [FromRoute] Guid issue, string formato, CancellationToken ct)
    {
        if (formato is not ("pdf" or "word")) throw new Tonni.Application.InvalidData("Selecione PDF ou Word.");
        var file = await issuance.DownloadAsync(id, issue, formato == "word", ct);
        return File(file.Content, file.MediaType, file.Name);
    }
}
