using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstExposureDispatchFormModel(SstEsocialEvents events, Access access) : RecordForm
{
    [BindProperty(Name = "operacao")] public string? Operation { get; set; }
    [BindProperty(Name = "eventos")] public Guid[] Selected { get; set; } = [];
    [BindProperty(Name = "voltar")] public string? Back { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? EventKind { get; set; }
    [BindProperty(Name = "abrangencia")] public string? Scope { get; set; }
    [BindProperty(Name = "filtro")] public EsocialEventFilter Filter { get; set; } = new();
    public SstEsocialDispatchPreview? Preview { get; private set; }
    public string Kind => EventKind == SstEsocialSources.Medical ? SstEsocialSources.Medical : SstEsocialSources.Exposure;
    public string ReturnUrl => LocalReturn(Back, "/eventos-esocial") ?? $"{Request.PathBase}/eventos-esocial?tipo={Kind}";
    public string OperationLabel => Operation == SstEsocialEvents.SendExposure ? "Enviar XMLs validados" : "Consultar protocolos";

    public IActionResult OnGet()
    {
        NoStore();
        events.Require();
        access.Require(Permission.Reports);
        return LocalRedirect(ReturnUrl);
    }

    public async Task<IActionResult> OnPostVerificarAsync(CancellationToken ct)
    {
        NoStore();
        try
        {
            ValidateForm();
            Preview = Kind == SstEsocialSources.Medical
                ? await events.PreviewMedicalDispatchAsync(new(Operation, Scope == "recorte" ? null : Selected, Scope == "recorte" ? Filter : null), ct)
                : await events.PreviewExposureDispatchAsync(new(Operation, Selected), ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? previa, CancellationToken ct)
    {
        NoStore();
        ValidateForm();
        var result = Kind == SstEsocialSources.Medical
            ? await events.ConfirmMedicalDispatchAsync(previa, ct)
            : await events.ConfirmExposureDispatchAsync(previa, ct);
        TempData["RegistroSalvo"] = result.Action == SstEsocialEvents.SendExposure
            ? $"Envio para produção restrita enfileirado para {result.Jobs.Count} evento(s)."
            : $"Consulta enfileirada para {result.Jobs.Count} protocolo(s).";
        return LocalRedirect(ReturnUrl);
    }

    private void NoStore() => Response.Headers.CacheControl = "no-store";

    private void ValidateForm()
    {
        if (!ModelState.IsValid || EventKind is not (null or SstEsocialSources.Medical or SstEsocialSources.Exposure)
            || Scope is not (null or "marcados" or "recorte") || Scope == "recorte" && Kind != SstEsocialSources.Medical)
            throw new Tonni.Application.InvalidData("Confira os eventos e a operação selecionada.");
    }
}
