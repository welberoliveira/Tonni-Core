using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstPcmsoCatDirectoryModel(SstPcmso service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "arquivadas")] public bool ShowArchived { get; set; }
    public Guid ProgramId { get; private set; }
    public SstPcmsoDetail ProgramInfo { get; private set; } = null!;
    public SstPcmsoCatPage Results { get; private set; } = new([], false);
    public string ProgramPath => $"{Request.PathBase}/pcmso/{ProgramId:D}";
    public string DirectoryPath => ProgramPath + "/cat";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string PageLink(int page) => QueryHelpers.AddQueryString(DirectoryPath, new Dictionary<string, string?>
    {
        ["de"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["ate"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["arquivadas"] = ShowArchived ? "true" : null,
        ["p"] = page.ToString(CultureInfo.InvariantCulture)
    });

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira as datas da emissão.");
        await LoadAsync(id, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, Guid record, SstPcmsoActivation input, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do registro.");
            await service.SetCatActiveAsync(id, record, input, ct);
            TempData["RegistroSalvo"] = input.Active ? "Registro da CAT restaurado." : "Registro da CAT arquivado.";
            return LocalRedirect($"{Request.PathBase}/pcmso/{id:D}/cat" + (input.Active ? "?arquivadas=true" : ""));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        ProgramId = id;
        Results = await service.ListCatsAsync(id, From, To, ShowArchived, Index, ct);
        ProgramInfo = await service.ReadAsync(id, ct);
    }
}
