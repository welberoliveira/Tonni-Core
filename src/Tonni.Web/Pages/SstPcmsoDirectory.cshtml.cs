using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstPcmsoPageModel(SstPcmso service) : RecordForm
{
    protected SstPcmso Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public string BasePath => $"{Request.PathBase}/pcmso";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool MayManage => Service.MayManage;
    public bool MayReport => Service.MayReport;
    public bool MayUseCats => Service.MayUseCats;

    public string Link(string suffix = "", int? page = null, string? state = null, string? handler = null, Guid? revision = null) => QueryHelpers.AddQueryString(
        BasePath + suffix, new Dictionary<string, string?> { ["pai"] = Site?.ToString("D"), ["q"] = Search, ["situacao"] = state ?? State,
            ["handler"] = handler, ["revisao"] = revision?.ToString("D"),
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null });
}

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstPcmsoDirectoryModel(SstPcmso service, SstAgenda agenda) : SstPcmsoPageModel(service)
{
    public SstPcmsoPage? Results { get; private set; }
    public SstPcmsoDetail? Detail { get; private set; }
    public SstPcmsoProgramPreview? Preview { get; private set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public Guid Operation { get; } = Guid.NewGuid();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do PCMSO.");
        if (id.HasValue) Detail = await Service.ReadAsync(id.Value, ct);
        else
        {
            Sites = await agenda.SitesAsync(false, ct);
            Results = await Service.ListAsync(new(Site, Search, State), Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnGetConferirAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Preview = await Service.ReviewProgramAsync(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnGetPreviaAsync([FromRoute] Guid id, bool word, string? fingerprint, CancellationToken ct)
    {
        var file = await Service.PreviewAsync(id, word, ct, fingerprint);
        return File(file.Content, file.MediaType, file.Name);
    }

    public async Task<IActionResult> OnGetRevisaoAsync([FromRoute] Guid id, Guid revisao, bool word, CancellationToken ct)
    {
        var file = await Service.DownloadAsync(id, revisao, word, ct);
        return File(file.Content, file.MediaType, file.Name);
    }

    public async Task<IActionResult> OnPostPublicarAsync([FromRoute] Guid id, SstPcmsoPublication input, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a revisão para publicar.");
            await Service.PublishAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Revisão do PCMSO publicada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return await ExplainAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ExplainAsync(id, error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, SstPcmsoActivation input, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do programa.");
            await Service.ActivateAsync(id, input, ct);
            TempData["RegistroSalvo"] = input.Active ? "Programa restaurado." : "Programa arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return await ExplainAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ExplainAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> ExplainAsync(Guid id, string message, int status, CancellationToken ct)
    {
        Detail = await Service.ReadAsync(id, ct);
        return FormError(message, status);
    }
}
