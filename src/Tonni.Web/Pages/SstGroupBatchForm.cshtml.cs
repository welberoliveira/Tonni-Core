using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstGroupBatchFormModel(SstGroupBatches batches) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "grupos")] public Guid[] Groups { get; set; } = [];
    [BindProperty(SupportsGet = true, Name = "acao")] public string? ActionKey { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? Back { get; set; }
    [BindProperty] public Guid[] Items { get; set; } = [];
    public IReadOnlyDictionary<string, string> Actions { get; private set; } = new Dictionary<string, string>();
    public SstGroupBatchOptions? Options { get; private set; }
    public SstGroupBatchPreview? Preview { get; private set; }
    public string ReturnUrl => LocalReturn(Back, "/ghe") ?? $"{Request.PathBase}/ghe";

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Actions = batches.Actions();
        if (Groups.Length == 0) return FormError("Selecione pelo menos um grupo ativo na carteira.");
        ActionKey ??= SstGroupBatches.Copy;
        try
        {
            await LoadAsync(ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostVerificarAsync(CancellationToken ct)
    {
        try
        {
            await LoadAsync(ct);
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da ação em massa.");
            Preview = await batches.PreviewAsync(new(ActionKey, Groups, Items), ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? previa, CancellationToken ct)
    {
        var count = await batches.ConfirmAsync(previa, ct);
        TempData["RegistroSalvo"] = count == 1 ? "Ação em massa concluída para um grupo." : $"Ação em massa concluída com {count} alterações.";
        return LocalRedirect(ReturnUrl);
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Actions = batches.Actions();
        Options = await batches.OptionsAsync(new(ActionKey, Groups, null), Search, ct);
    }
}
