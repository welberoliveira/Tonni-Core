using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstErgonomicFormModel(SstErgonomics service) : RecordForm
{
    [BindProperty] public SstErgonomicInput Input { get; set; } = new();
    [BindProperty] public IFormFile? Cover { get; set; }
    public string? CoverName { get; private set; }
    public Guid? Id { get; private set; }
    public bool Existing => Id.HasValue;
    public string Root => $"{Request.PathBase}/ergonomia";
    public string Back => Id is Guid id ? $"{Root}/{id:D}" : Root;
    public string FormAddress => Existing ? $"{Back}/editar" : $"{Root}/novo";
    public IReadOnlyList<SstErgonomicScope> Scopes { get; private set; } = [];
    public IReadOnlyList<SstProfessionalChoice> Professionals { get; private set; } = [];
    public IReadOnlyList<SstChoice> Preliminaries { get; private set; } = [];
    public IReadOnlyList<DocumentOption> Templates { get; private set; } = [];
    public bool MayChooseTemplate => service.MayExport;
    public string ProfessionalsUrl => $"{Request.PathBase}/profissionais";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? ghe, [FromQuery] Guid? preliminar, CancellationToken ct)
    {
        service.Require();
        Id = id;
        if (id.HasValue)
        {
            var detail = await service.DetailAsync(id.Value, ct);
            if (!detail.Active) return LocalRedirect(Back);
            Input = detail.Input with { Operation = Guid.NewGuid() };
            CoverName = detail.CoverName;
        }
        else Input = new() { Operation = Guid.NewGuid(), Kind = preliminar.HasValue ? SstErgonomics.Aet : SstErgonomics.Aep,
            Day = SstTrainings.Today, Group = ghe, Preliminary = preliminar, Findings = [new()] };
        if (Input.Kind == SstErgonomics.Aep && Input.Presentation?.EnvironmentColor is null)
            Input = Input with { Presentation = new() { EnvironmentColor = SstErgonomics.DefaultEnvironmentColor } };
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require();
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da avaliação e de seus fatores.");
            await using var stream = Cover?.OpenReadStream();
            var saved = await service.SaveAsync(id, Input,
                Cover is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null, ct);
            TempData["RegistroSalvo"] = "Rascunho da avaliação salvo.";
            return LocalRedirect($"{Root}/{saved:D}");
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (id.HasValue) CoverName = (await service.DetailAsync(id.Value, ct)).CoverName;
            await LoadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Scopes = await service.ScopeOptionsAsync(Input.Group, ct);
        Professionals = await service.ProfessionalsAsync(Input.Professional, ct);
        Preliminaries = await service.PreliminariesAsync(Input.Preliminary, ct);
        Templates = await service.TemplatesAsync(Input.Template, ct);
    }
}
