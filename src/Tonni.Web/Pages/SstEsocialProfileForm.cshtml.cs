using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstEsocialProfileFormModel(SstEsocialProfiles service) : RecordForm
{
    [BindProperty] public EsocialProfileInput Input { get; set; } = new(Guid.Empty, null, null, null, null, null, null, null);
    public EsocialProfileRow? Detail { get; private set; }
    public IReadOnlyList<EsocialEmployer> Employers { get; private set; } = [];
    public EsocialProfilePreview? Preview { get; private set; }
    public string BasePath => $"{Request.PathBase}/config-esocial";
    public string Back => Detail is { } detail ? BasePath + $"/{detail.Record.Id:D}" : BasePath;
    public string FormAddress => Detail is null ? BasePath + "/novo" : Back + "/editar";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? empregador, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o empregador selecionado.");
        await LoadAsync(id, ct);
        var source = Employers.SingleOrDefault(row => row.Id == empregador);
        Input = Detail?.ToInput(Guid.NewGuid()) ?? Input with { Operation = Guid.NewGuid(), Employer = source?.Id,
            Environment = IntegrationCatalog.Testing, Registration = source?.Document, Transmitter = source?.Document };
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, false, ct);
    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do perfil.");
            if (preview)
            {
                Preview = await service.PreviewAsync(id, Input, ct);
                return Page();
            }
            var saved = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Configuração salva.";
            return LocalRedirect(BasePath + $"/{saved:D}");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.RequireManagement();
        if (id.HasValue)
        {
            Detail = (await service.DetailAsync(id.Value, 1, ct)).Row;
            if (!Detail.Record.Active) throw new Tonni.Application.InvalidData("Restaure a configuração antes de editar.");
        }
        Employers = await service.OptionsAsync(Detail?.Record.EmployerId, ct);
    }
}
