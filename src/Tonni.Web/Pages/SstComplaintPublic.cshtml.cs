using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("denuncia-reservada")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestFormLimits(MultipartBodyLengthLimit = 3L * 1024 * 1024)]
public sealed class SstComplaintPublicModel(SstComplaints service) : RecordForm
{
    public Guid ChannelId { get; private set; }
    public SstComplaintPublicChannel? Channel { get; private set; }
    public SstComplaintReceipt? Receipt { get; private set; }
    public SstComplaintPublicStatus? Tracking { get; private set; }
    public Guid SupplementOperation { get; } = Guid.NewGuid();
    public string FormAddress => $"{Request.PathBase}{SstComplaints.PublicPath}/{ChannelId:D}";
    [BindProperty] public string? Ticket { get; set; }
    [BindProperty] public string? Categoria { get; set; }
    [BindProperty] public string? Relato { get; set; }
    [BindProperty] public bool Confirmado { get; set; }
    [BindProperty] public IFormFile? Evidencia { get; set; }
    [BindProperty] public string? Chave { get; set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        if (Channel!.Open) Ticket = service.NewPublicTicket(id);
        return Page();
    }

    public async Task<IActionResult> OnPostReceberAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do relato.");
            await using var stream = Evidencia?.OpenReadStream();
            var upload = Evidencia is { Length: > 0 } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            Receipt = await service.ReceivePublicAsync(id, Ticket, Categoria, Relato, Confirmado, upload, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ExternalUnavailable error) { return FormError(error.Message, 503); }
        catch (Exception error) when (Conflict(error)) { return FormError("O canal está ocupado. Tente reenviar o formulário.", 409); }
    }

    public async Task<IActionResult> OnPostAcompanharAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        if (Channel!.Open) Ticket = service.NewPublicTicket(id);
        try
        {
            Tracking = await service.FollowPublicAsync(id, Chave, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ExternalUnavailable error) { return FormError(error.Message, 503); }
    }

    public async Task<IActionResult> OnPostComplementarAsync([FromRoute] Guid id, SstComplaintAction complemento, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        if (Channel!.Open) Ticket = service.NewPublicTicket(id);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da informação complementar.");
            await service.SupplementPublicAsync(id, Chave, complemento, ct);
            Tracking = await service.FollowPublicAsync(id, Chave, ct);
            return Page();
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit or ExternalUnavailable || Conflict(error))
        {
            if (error is not ExternalUnavailable)
            {
                try { Tracking = await service.FollowPublicAsync(id, Chave, ct); }
                catch (Tonni.Application.InvalidData) { }
            }
            return Conflict(error) ? FormError("O canal está ocupado. Confira o acompanhamento e tente novamente.", 409)
                : FormError(error.Message, error is ExternalUnavailable ? 503 : error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task<bool> LoadAsync(Guid id, CancellationToken ct)
    {
        ChannelId = id;
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        try { Channel = await service.PublicChannelAsync(id, ct); return true; }
        catch (MissingRecord) { return false; }
    }
    private static bool Conflict(Exception error) => error is DbUpdateConcurrencyException or MySqlException { Number: 1205 or 1213 }
        or DbUpdateException { InnerException: MySqlException { Number: 1062 or 1205 or 1213 } };
}
