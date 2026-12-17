using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherAgendaDocumentsPageModel(ExtinguisherAgendaDocuments service) : RecordForm
{
    [BindProperty] public ExtinguisherAgendaContactInput Input { get; set; } = new(Guid.Empty, Guid.Empty, 0, 0, 0, 0, 0);
    [BindProperty] public string? Destination { get; set; }
    public ExtinguisherAgendaReview Detail { get; private set; } = null!;
    private static readonly string PageSuffix = ExtinguisherAgendaDocuments.Suffix;

    public async Task OnGetAsync(Guid id, CancellationToken ct) => await ReadAsync(id, ct);

    public async Task<IActionResult> OnGetPdfAsync(Guid id, CancellationToken ct)
    {
        var pdf = await service.PdfAsync(id, ct);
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
                throw new InvalidData("Confira os dados e selecione um destinatário.");
            var input = Input with { Recipient = recipient, RecipientVersion = revision };
            if (email)
            {
                await service.QueueEmailAsync(id, input, ct);
                TempData["RegistroSalvo"] = "Envio solicitado. Acompanhe o histórico.";
                return LocalRedirect(Request.PathBase + $"/agenda/{id:D}" + PageSuffix);
            }
            var link = await service.WhatsAppAsync(id, input, ct);
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers.Location = link.Url;
            return StatusCode(StatusCodes.Status303SeeOther);
        }
        catch (InvalidData error)
        {
            await ReadAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await ReadAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }

    private async Task ReadAsync(Guid id, CancellationToken ct)
    {
        Detail = await service.ReadAsync(id, ct);
        Input = new(Guid.NewGuid(), Guid.Empty, 0, Detail.AppointmentVersion, Detail.OrderVersion, Detail.ClientVersion, Detail.UnitVersion);
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }
}
