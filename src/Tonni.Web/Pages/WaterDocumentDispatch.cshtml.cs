using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterDocumentDispatchModel(WaterDocumentDeliveries documents) : PageModel
{
    public WaterDocumentDeliveryPanel Delivery { get; private set; } = null!;
    public string Kind { get; private set; } = "";
    public Guid DocumentId { get; private set; }
    public int Index { get; private set; } = 1;
    public string? Error { get; private set; }
    public string Source => $"{Request.PathBase}/{SourceDirectory}/{DocumentId:D}";
    private string SourceDirectory => Kind switch
    {
        WaterDocumentDeliveries.Order => "ordens",
        WaterDocumentDeliveries.Loan => "comodato",
        _ => "contratos"
    };
    public string Address(string? handler = null, int? page = null) =>
        $"{Request.PathBase}{WaterDocumentDeliveries.Path}/{Kind}/{DocumentId:D}"
        + (handler is null ? $"?p={page ?? Index}" : $"?p={page ?? Index}&handler={handler}");

    public async Task OnGetAsync([FromRoute] string tipo, [FromRoute] Guid id, CancellationToken ct, int p = 1)
    {
        SetHeaders();
        Kind = tipo;
        DocumentId = id;
        Index = Math.Clamp(p, 1, 10000);
        Delivery = await documents.PanelAsync(tipo, id, ct, Index);
    }

    public async Task<IActionResult> OnPostEnviarAsync([FromRoute] string tipo, [FromRoute] Guid id, Guid operacao, int versao,
        string? canal, string? destinatario, CancellationToken ct)
    {
        try
        {
            var fields = destinatario?.Split('/', 2);
            if (!ModelState.IsValid || fields is not { Length: 2 } || !Guid.TryParseExact(fields[0], "D", out var recipient)
                || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var recipientVersion))
                throw new Tonni.Application.InvalidData("Selecione um contato para enviar o documento.");
            await documents.QueueAsync(tipo, id, new(operacao, versao, recipient, recipientVersion, canal), ct);
            return Confirm(tipo, id, 1, "Envio solicitado. Acompanhe a situação no histórico.");
        }
        catch (ConcurrentEdit error) { return await ReviewAsync(tipo, id, error.Message, StatusCodes.Status409Conflict, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(tipo, id, error.Message, StatusCodes.Status400BadRequest, ct); }
    }

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] string tipo, [FromRoute] Guid id, Guid envio, CancellationToken ct, int p = 1)
    {
        await documents.RevokeAsync(tipo, id, envio, ct);
        return Confirm(tipo, id, Math.Clamp(p, 1, 10000), "Link revogado.");
    }

    private IActionResult Confirm(string kind, Guid id, int page, string message)
    {
        SetHeaders();
        TempData["RegistroSalvo"] = message;
        return RedirectToPage(new { tipo = kind, id, p = page });
    }

    private async Task<IActionResult> ReviewAsync(string kind, Guid id, string error, int status, CancellationToken ct)
    {
        await OnGetAsync(kind, id, ct);
        Error = error;
        Response.StatusCode = status;
        return Page();
    }

    private void SetHeaders() => Response.Headers.CacheControl = "no-store";
}
