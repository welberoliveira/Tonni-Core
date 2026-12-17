using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstTechnicalDirectoryModel(SstTechnicalReports service, SstRelationships relationships) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public SstTechnicalDetail? Detail { get; private set; }
    public SstTechnicalPage? Results { get; private set; }
    public SstTechnicalPreview? Preview { get; private set; }
    public IReadOnlyList<SstEmployerChoice> Employers { get; private set; } = [];
    public bool MayArchive => service.MayArchive;
    public string BasePath => $"{Request.PathBase}/laudos";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public Guid Operation { get; private set; }
    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
    {
        ["q"] = Search, ["empregador"] = Employer?.ToString("D"), ["tipo"] = Kind, ["situacao"] = Status,
        ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null
    });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da carteira.");
        if (id.HasValue) Detail = await service.DetailAsync(id.Value, ct);
        else
        {
            service.Require();
            Employers = await relationships.EmployersAsync(false, ct);
            Results = await service.ListAsync(new(Search, Kind, Employer, Status), Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnGetPreviaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Detail = await service.DetailAsync(id, ct);
        Preview = await service.PreviewAsync(id, ct);
        Operation = Guid.NewGuid();
        return Page();
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, [FromQuery] int? revisao, [FromQuery] bool word, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a revisão e o formato.");
        var file = await service.ExportAsync(id, revisao, word, ct);
        return File(file.Content, file.MediaType, file.Name);
    }

    public async Task<IActionResult> OnPostPublicarAsync([FromRoute] Guid id, SstTechnicalPublish input, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a revisão do laudo.");
        var revision = await service.PublishAsync(id, input, ct);
        TempData["RegistroSalvo"] = $"Revisão {revision} publicada no Arquivo digital SST.";
        return LocalRedirect(Link($"/{id:D}"));
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação informada.");
        await service.SetActiveAsync(id, version, active, ct);
        TempData["RegistroSalvo"] = active ? "Laudo restaurado." : "Laudo arquivado.";
        return LocalRedirect(Link($"/{id:D}"));
    }
}
