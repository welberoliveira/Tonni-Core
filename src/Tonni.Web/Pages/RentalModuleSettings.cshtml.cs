using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalModuleSettingsModel(RentalModules modules, Access access) : RecordForm
{
    public string Branch => access.Unit.Branch;
    public IReadOnlyList<RentalModuleStatus> Entries { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) => Entries = await modules.ListAsync(ct);

    public async Task<IActionResult> OnPostSituacaoAsync(string key, bool? enabled, int? version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || string.IsNullOrEmpty(key) || enabled is null || version is null)
                throw new InvalidData("Informe o módulo e a situação desejada.");
            var entry = await modules.SetAsync(key, new(enabled.Value, version.Value), ct);
            TempData["RegistroSalvo"] = entry.Enabled ? "Módulo ativado nesta filial." : "Módulo desativado nesta filial.";
            return RedirectToPage("/RentalModuleSettings");
        }
        catch (Exception error) when (error is InvalidData or ConcurrentEdit)
        {
            Entries = await modules.ListAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
