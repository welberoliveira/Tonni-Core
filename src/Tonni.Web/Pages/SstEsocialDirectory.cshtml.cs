using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstEsocialDirectoryModel(SstEsocialProfiles service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ambiente")] public string? Environment { get; set; }
    public EsocialProfilePage? Results { get; private set; }
    public EsocialProfileDetail? Detail { get; private set; }
    public Guid CheckOperation { get; private set; }
    public string BasePath => $"{Request.PathBase}/config-esocial";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
    {
        ["q"] = Search, ["ambiente"] = Environment, ["arquivados"] = Archived ? "true" : null,
        ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null
    });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da configuração.");
        if (id.HasValue)
        {
            Detail = await service.DetailAsync(id.Value, Index, ct);
            CheckOperation = Guid.NewGuid();
        }
        else Results = await service.ListAsync(Search, Environment, Archived, Index, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostConferirAsync([FromRoute] Guid id, EsocialProfileCheckInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a versão da configuração.");
        await service.QueueCheckAsync(id, input, ct);
        TempData["RegistroSalvo"] = "Conferência enfileirada.";
        return LocalRedirect(BasePath + $"/{id:D}");
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação escolhida.");
        await service.SetActiveAsync(id, version, active, ct);
        TempData["RegistroSalvo"] = active ? "Configuração restaurada." : "Configuração arquivada.";
        return LocalRedirect(BasePath + $"/{id:D}");
    }
}
