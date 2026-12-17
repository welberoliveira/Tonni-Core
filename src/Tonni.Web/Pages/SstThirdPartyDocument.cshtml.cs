using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstThirdPartyDocumentModel(SstThirdPartyPortal portal) : RecordForm
{
    public SstArchiveDetail Document { get; private set; } = null!;
    public string Root => $"{Request.PathBase}{SstThirdPartyAccess.Path}";
    public string Back => Root + "?aba=documentos" + (Document.Record.WorkerId is Guid worker ? $"&trabalhador={worker:D}" : "");
    public async Task OnGetAsync(Guid id, CancellationToken ct) => Document = await portal.DocumentAsync(id, ct);

    public async Task<IActionResult> OnGetArquivoAsync(Guid id, int revisao, bool previa, CancellationToken ct)
    {
        if (!ModelState.IsValid || revisao < 1) throw new Tonni.Application.InvalidData("Selecione a revisão do documento.");
        var file = await portal.FileAsync(id, revisao, previa, ct);
        return previa ? File(file.Bytes, SstArchiveApi.PreviewType(Response, file)) : File(file.Bytes, file.MediaType, file.Name);
    }
}
