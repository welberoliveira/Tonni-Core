using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ReceivablePixTitleModel(ReceivablePix service) : RecordForm
{
    public ReceivablePixTitleView Data { get; private set; } = null!;
    public string TitlePath => $"{Request.PathBase}/contas-a-receber/{Data.Title.Id:D}";
    public string ChargePath(int part, Guid? id = null) =>
        $"{TitlePath}/pix?parcela={part}" + (id.HasValue ? $"&cobranca={id:D}" : "");
    public string ReceivePath(ReceivablePixChargeView charge) => TitlePath
        + (Data.Parts.Count == 1 ? "/baixar" : $"/parcelas/{charge.PartNumber}/baixar") + $"?pix={charge.Id:D}";

    public async Task OnGetAsync([FromRoute] Guid id, int? parcela, Guid? cobranca, CancellationToken ct)
    {
        Response.Headers.CacheControl = "private, no-store";
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a parcela da cobrança Pix.");
        Data = await service.ViewAsync(id, parcela, cobranca, ct);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, int partNumber, int receivableVersion, int settingsVersion, CancellationToken ct)
    {
        service.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a parcela da cobrança Pix.");
            var charge = await service.IssueAsync(id, new(partNumber, receivableVersion, settingsVersion), ct);
            return LocalRedirect($"{Request.PathBase}/contas-a-receber/{id:D}/pix?parcela={partNumber}&cobranca={charge:D}");
        }
        catch (Tonni.Application.InvalidData error)
        {
            Data = await service.ViewAsync(id, partNumber > 0 ? partNumber : null, null, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Data = await service.ViewAsync(id, null, null, ct);
            return FormError(error.Message, 409);
        }
    }
}
