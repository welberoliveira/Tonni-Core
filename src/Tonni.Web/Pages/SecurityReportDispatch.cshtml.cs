using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityReportDispatchModel(SecurityReportDeliveries reports) : PageModel
{
    public SecurityReportDeliveryPanel Panel { get; private set; } = null!;
    public SecurityReportDeliveryPreview? Preview { get; private set; }
    public Guid Order { get; private set; }
    public Guid Document { get; private set; }
    public int Index { get; private set; }
    public string? Error { get; private set; }
    [BindProperty] public Guid Operacao { get; set; }
    [BindProperty] public string? Canal { get; set; }
    [BindProperty] public string? Destino { get; set; }
    [BindProperty] public string? Recebedor { get; set; }
    [BindProperty] public string? Confirmacao { get; set; }

    public string Address(string? handler = null, int? page = null) =>
        $"{Request.PathBase}/ordens/{Order:D}/documentos/{Document:D}/entrega?p={page ?? Index}"
        + (handler is null ? "" : $"&handler={handler}");

    public Task OnGetAsync([FromRoute] Guid id, [FromRoute] Guid documento, int p, CancellationToken ct) => LoadAsync(id, documento, p, ct);

    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid id, [FromRoute] Guid documento, CancellationToken ct) =>
        SubmitAsync(id, documento, preview: true, ct);

    public Task<IActionResult> OnPostConfirmarAsync([FromRoute] Guid id, [FromRoute] Guid documento, CancellationToken ct) =>
        SubmitAsync(id, documento, preview: false, ct);

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid id, [FromRoute] Guid documento, Guid entrega, int p, CancellationToken ct)
    {
        await reports.RevokeAsync(id, documento, entrega, ct);
        TempData["RegistroSalvo"] = "Link revogado.";
        return RedirectToPage(new { id, documento, p = Math.Clamp(p, 1, 10000) });
    }

    private async Task<IActionResult> SubmitAsync(Guid id, Guid documento, bool preview, CancellationToken ct)
    {
        try
        {
            var input = ReadInput();
            if (preview)
            {
                Preview = await reports.PreviewAsync(id, documento, input, ct);
                await LoadAsync(id, documento, 1, ct);
                return Page();
            }
            await reports.ConfirmAsync(id, documento, input, ct);
            TempData["RegistroSalvo"] = Canal == SecurityReportDeliveries.InPerson ? "Entrega presencial registrada." : "Envio solicitado.";
            return RedirectToPage(new { id, documento });
        }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, documento, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, documento, error.Message, 409, ct); }
    }

    private SecurityReportDeliveryInput ReadInput()
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da entrega.");
        if (Canal != SecurityReportDeliveries.Email) return new(Operacao, Canal, null, 0, Recebedor, Confirmacao);
        var fields = Destino?.Split('/', 2);
        if (fields is not { Length: 2 } || !Guid.TryParseExact(fields[0], "D", out var recipient)
            || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            throw new Tonni.Application.InvalidData("Selecione um contato com e-mail cadastrado.");
        return new(Operacao, Canal, recipient, version, Recebedor, Confirmacao);
    }

    private async Task<IActionResult> ReviewAsync(Guid id, Guid document, string error, int status, CancellationToken ct)
    {
        await LoadAsync(id, document, 1, ct);
        Error = error;
        Response.StatusCode = status;
        return Page();
    }

    private async Task LoadAsync(Guid id, Guid document, int page, CancellationToken ct)
    {
        Order = id;
        Document = document;
        Index = Math.Clamp(page, 1, 10000);
        Panel = await reports.PanelAsync(id, document, Index, ct);
    }
}
