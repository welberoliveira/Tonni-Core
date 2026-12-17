using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstEsocialEventFormModel(SstEsocialEvents service, SstEsocialSources sources) : RecordForm
{
    [BindProperty] public EsocialEventInput Input { get; set; } = new(Guid.Empty);
    public EsocialEventPreview? Preview { get; private set; }
    public IReadOnlyList<EsocialEmployer> Employers { get; private set; } = [];
    public IReadOnlyList<EsocialSourceOption> Sources { get; private set; } = [];
    public Guid? EditId { get; private set; }
    public bool Ending => Input.AbsenceStartId.HasValue;
    public string BasePath => $"{Request.PathBase}/eventos-esocial";
    public string Back => (EditId ?? Input.AbsenceStartId) is Guid id ? $"{BasePath}/{id:D}" : BasePath;
    public string FormPath => EditId.HasValue ? $"{Back}/editar" : $"{BasePath}/novo";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] string? tipo, [FromQuery] Guid? empregador,
        [FromQuery] Guid? origem, [FromQuery] string? ambiente, [FromQuery] Guid? encerrar, CancellationToken ct)
    {
        service.Require();
        EditId = id;
        if (!id.HasValue && encerrar is Guid initial)
        {
            Input = await service.BeginAbsenceEndAsync(initial, ct);
            await LoadAsync(ct);
            return Page();
        }
        if (!id.HasValue && origem.HasValue && !empregador.HasValue && tipo is not null && SstEsocialSources.Kinds.ContainsKey(tipo))
            empregador = (await sources.ReadAsync(tipo, origem.Value, ct)).Employer;
        if (!id.HasValue && ambiente is not null && !SstEsocialProfiles.Environments.Contains(ambiente))
            throw new Tonni.Application.InvalidData("Selecione o ambiente do eSocial.");
        Input = id is Guid existing ? await service.EditAsync(existing, ct)
            : new(Guid.NewGuid(), SstEsocialSources.Kinds.ContainsKey(tipo ?? "") ? tipo : SstEsocialSources.Accident, empregador, origem,
                ambiente ?? IntegrationCatalog.Testing);
        await LoadAsync(ct);
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, false, ct);
    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, bool preview, CancellationToken ct)
    {
        service.Require();
        EditId = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do evento.");
            if (preview)
            {
                Preview = await service.PreviewAsync(id, Input, ct);
                HideDocument();
                Input = Input with { ReviewToken = Preview.ReviewToken };
                ModelState.Remove("Input.ReviewToken");
                await LoadAsync(ct);
                return Page();
            }
            var saved = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Rascunho salvo.";
            return LocalRedirect($"{BasePath}/{saved:D}");
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            HideDocument();
            await LoadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private void HideDocument()
    {
        Input = Input with { WorkerDocument = null };
        ModelState.Remove("Input.WorkerDocument");
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Employers = await service.EmployersAsync(ct);
        if (!Ending && Input.Kind is { } kind && SstEsocialSources.Kinds.ContainsKey(kind))
            Sources = await sources.OptionsAsync(kind, Input.Employer, Search, Input.Source, ct);
    }
}
