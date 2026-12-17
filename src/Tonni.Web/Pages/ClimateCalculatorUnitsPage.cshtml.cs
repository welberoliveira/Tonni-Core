using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCalculatorUnitsPageModel(ClimateCalculatorSettings settings) : PageModel
{
    [BindProperty] public ClimateCalculatorPreference Input { get; set; } = new("bar", "c", 0);
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Input = await settings.ReadAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as unidades e a revisão da configuração.");
            await settings.SaveAsync(Input, ct);
            TempData["RegistroSalvo"] = "Unidades padrão salvas.";
            return RedirectToPage();
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = StatusCodes.Status400BadRequest; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = StatusCodes.Status409Conflict; }
        return Page();
    }
}
