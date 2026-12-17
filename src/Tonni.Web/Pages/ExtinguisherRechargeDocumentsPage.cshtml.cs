using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherRechargeDocumentsPageModel(ExtinguisherRechargeDocuments documents) : RecordForm
{
    [BindProperty] public RechargeContactInput Input { get; set; } = new(Guid.Empty, Guid.Empty, 0, 0, 0, 0, 0);
    [BindProperty] public string? Destination { get; set; }
    public RechargeDocumentReview Detail { get; private set; } = null!;
    public string PlanPath => Request.PathBase + $"/recargas-programadas/{Detail.Plan:D}";
    public string DocumentPath => PlanPath + ExtinguisherRechargeDocuments.Suffix;

    public Task OnGetAsync(Guid id, CancellationToken ct) => LoadAsync(id, ct);

    public async Task<IActionResult> OnGetPdfAsync(Guid id, bool incluirValor, CancellationToken ct)
    {
        var pdf = await documents.PdfAsync(id, incluirValor, ct);
        return File(pdf.Content, "application/pdf", pdf.Name);
    }

    public Task<IActionResult> OnPostEmailAsync(Guid id, CancellationToken ct) => SubmitAsync(id, email: true, ct);
    public Task<IActionResult> OnPostWhatsAppAsync(Guid id, CancellationToken ct) => SubmitAsync(id, email: false, ct);

    private async Task<IActionResult> SubmitAsync(Guid id, bool email, CancellationToken ct)
    {
        try
        {
            var selected = Destination?.Split(':', 2);
            if (!ModelState.IsValid || selected is not { Length: 2 } || !Guid.TryParseExact(selected[0], "D", out var recipient)
                || !int.TryParse(selected[1], NumberStyles.None, CultureInfo.InvariantCulture, out var revision))
                throw new InvalidData("Selecione um destinatário cadastrado.");
            var input = Input with { Recipient = recipient, RecipientVersion = revision };
            if (email)
            {
                await documents.QueueEmailAsync(id, input, ct);
                TempData["RegistroSalvo"] = "Envio solicitado. Acompanhe o histórico.";
                return LocalRedirect(Request.PathBase + $"/recargas-programadas/{id:D}" + ExtinguisherRechargeDocuments.Suffix);
            }
            var link = await documents.WhatsAppAsync(id, input, ct);
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers.Location = link.Url;
            return StatusCode(StatusCodes.Status303SeeOther);
        }
        catch (InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await documents.ReadAsync(id, ct);
        Input = new(Guid.NewGuid(), Guid.Empty, 0, Detail.PlanVersion, Detail.ClientVersion, Detail.UnitVersion, Detail.AssetVersion);
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }
}
