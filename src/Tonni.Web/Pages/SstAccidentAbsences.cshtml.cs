using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstAccidentAbsencesModel(SstAccidents service, Access access) : SstAccidentPage(service)
{
    [BindProperty(SupportsGet = true, Name = "protocolo")] public string? Protocol { get; set; }
    public SstAccidentView Detail { get; private set; } = null!;
    public IReadOnlyList<SstAccidentAbsence> Candidates { get; private set; } = [];
    public bool MayLink => Accidents.MayLinkAbsences(Detail.Record);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira o protocolo do atestado.");
        return Page();
    }

    public async Task<IActionResult> OnPostVincularAsync([FromRoute] Guid id, Guid atestado, int version, bool remover, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid || atestado == Guid.Empty || version <= 0)
                throw new InvalidData("Confira o atestado e a versão do registro.");
            await Accidents.SetAbsenceAsync(id, atestado, version, !remover, ct);
            TempData["RegistroSalvo"] = remover ? "Afastamento desvinculado." : "Afastamento vinculado à ocorrência.";
            return LocalRedirect(Link($"/{id:D}/afastamentos"));
        }
        catch (Exception error) when (error is InvalidData or ConcurrentEdit)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Accidents.Require();
        access.Require(Permission.Clinical);
        Detail = await Accidents.ReadAsync(id, ct);
        if (MayLink) Candidates = await Accidents.AbsenceCandidatesAsync(id, Protocol, ct);
    }
}
