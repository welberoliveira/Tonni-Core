using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestIssuerModel(PestIssuer issuer) : RecordForm
{
    [BindProperty] public PestIssuerDetails Input { get; set; } = new();
    [BindProperty] public string? RepresentativeCpf { get; set; }
    [BindProperty] public bool ClearCpf { get; set; }
    [BindProperty] public int Version { get; set; }
    public bool HasCpf { get; private set; }
    public string FormAddress => Request.PathBase + PestIssuer.Path;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var view = await issuer.GetAsync(ct);
        Input = view.Details;
        HasCpf = view.HasRepresentativeCpf;
        Version = view.Version;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados e a validade da licença.");
            await issuer.SaveAsync(new(Input, RepresentativeCpf, ClearCpf, Version), ct);
            TempData["RegistroSalvo"] = "Dados do emitente salvos.";
            return LocalRedirect(FormAddress);
        }
        catch (InvalidData error)
        {
            HasCpf = (await issuer.GetAsync(ct)).HasRepresentativeCpf;
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            HasCpf = (await issuer.GetAsync(ct)).HasRepresentativeCpf;
            return FormError(error.Message, 409);
        }
    }
}
