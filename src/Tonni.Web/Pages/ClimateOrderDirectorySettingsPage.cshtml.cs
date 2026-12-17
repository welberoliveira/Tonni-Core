using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateOrderDirectorySettingsPageModel(ClimateOrderDirectorySettings settings) : PageModel
{
    [BindProperty] public ClimateOrderDirectoryPreferenceInput Input { get; set; } =
        new(ClimateOrderDirectory.DefaultPageSize, [], 0);
    public string? Error { get; private set; }
    public string Back => ClimateOrderLinks.Address(Request);

    public async Task OnGetAsync(CancellationToken ct)
    {
        var saved = await settings.ReadAsync(ct);
        Input = new(saved.PageSize, saved.Columns, saved.Version);
    }

    public async Task<IActionResult> OnPostAsync(bool restaurar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a quantidade por página, as colunas e a revisão.");
            var change = Input;
            if (restaurar)
            {
                var defaults = ClimateOrderDirectorySettings.Default(Input.Version);
                change = new(defaults.PageSize, defaults.Columns, defaults.Version);
            }
            await settings.SaveAsync(change, ct);
            TempData["RegistroSalvo"] = restaurar ? "Configuração padrão restaurada." : "Preferências da carteira salvas.";
            return LocalRedirect(ClimateOrderLinks.Address(Request, page: 1, useDefaultSize: true));
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = StatusCodes.Status400BadRequest; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = StatusCodes.Status409Conflict; }
        return Page();
    }
}
