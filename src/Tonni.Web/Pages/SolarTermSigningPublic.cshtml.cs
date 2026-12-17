using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting(SolarEngineering.PublicProposalPolicy)]
public sealed class SolarTermSigningPublicModel(SolarHandoverSignatures service) : PageModel
{
    [BindProperty] public string? Code { get; set; }
    [BindProperty] public string? VerificationCode { get; set; }
    [BindProperty] public string? Proof { get; set; }
    [BindProperty] public bool Agreed { get; set; }
    public SolarSigningLanding? Landing { get; private set; }
    public SolarSigningDocument? Document { get; private set; }
    public string? Notice { get; private set; }
    public string? Error { get; private set; }
    public string Address => $"{Request.PathBase}{SolarHandoverSignatures.PublicPath}";

    public void OnGet() => SetHeaders();
    public Task<IActionResult> OnPostAsync(CancellationToken ct) => RunAsync(async () =>
    {
        Landing = await service.OpenAsync(Code, ct);
        return Page();
    });

    public Task<IActionResult> OnPostEnviarAsync(CancellationToken ct) => RunAsync(async () =>
    {
        (Landing, Notice) = await service.SendCodeAsync(Code, ct);
        return Page();
    });

    public Task<IActionResult> OnPostVerificarAsync(CancellationToken ct) => RunAsync(async () =>
    {
        var (landing, result) = await service.VerifyAsync(Code, VerificationCode?.Trim(), ct);
        Landing = landing;
        if (result is null) Error = "Código inválido ou expirado. Confira o código ou solicite outro.";
        else (Proof, Document) = (result.Proof, result.Document);
        return Page();
    });

    public Task<IActionResult> OnPostAssinarAsync(CancellationToken ct) => RunAsync(async () =>
    {
        if (!Agreed)
        {
            Document = await service.ReadVerifiedAsync(Code, Proof, ct);
            Error = "Confirme que você leu e aceitou o termo de entrega.";
            Response.StatusCode = 400;
            return Page();
        }
        Document = await service.AcceptAsync(Code, Proof, Agreed, ct);
        Notice = "Assinatura registrada. O comprovante está disponível para baixar.";
        return Page();
    });

    public Task<IActionResult> OnPostTermoAsync(CancellationToken ct) => DownloadAsync(false, ct);
    public Task<IActionResult> OnPostComprovanteAsync(CancellationToken ct) => DownloadAsync(true, ct);

    private Task<IActionResult> DownloadAsync(bool receipt, CancellationToken ct) => RunAsync(async () =>
    {
        var file = await service.DownloadAsync(Code, Proof, receipt, ct);
        return File(file.Content, "application/pdf", file.Name);
    });

    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action)
    {
        SetHeaders();
        Code = Code?.Trim();
        try { return await action(); }
        catch (MissingRecord)
        {
            Code = null;
            Proof = null;
            Response.StatusCode = 404;
            Error = "Este acesso está indisponível. Confira o link ou solicite outro convite.";
            return Page();
        }
        catch (Tonni.Application.InvalidData error)
        {
            Response.StatusCode = 400;
            Error = error.Message;
            return Page();
        }
    }

    private void SetHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
}
