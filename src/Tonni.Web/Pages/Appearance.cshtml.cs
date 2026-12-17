using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class AppearanceModel(AppearanceService appearance, Product product, Access access) : PageModel
{
    [BindProperty] public AppearanceInput Input { get; set; } = new(null, null, null, null);
    [BindProperty] public IFormFile? Logo { get; set; }
    [BindProperty] public bool RemoveLogo { get; set; }
    public AppearanceView Current { get; private set; } = AppearanceService.Default(product);
    public bool MayEdit => appearance.MayEdit;
    public string Company => access.Unit.Company;
    public string LogoPath => Current.Logo(product);
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        appearance.RequireViewer();
        Current = await appearance.ReadAsync(ct);
        Input = new(Current.DisplayName, Current.FieldName, Current.Color, Current.Description, Current.Version);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        appearance.RequireEditor();
        Current = await appearance.ReadAsync(ct);
        if (!ModelState.IsValid) return Fail("Confira os campos da configuração.", 400);
        try
        {
            using var uploads = new UploadedFiles(Logo is null ? [] : [Logo]);
            await appearance.SaveAsync(Input, uploads.Items.SingleOrDefault(), RemoveLogo, ct);
        }
        catch (Tonni.Application.InvalidData error) { return Fail(error.Message, 400); }
        catch (ConcurrentEdit error) { return Fail(error.Message, 409); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException) { return Fail(new ConcurrentEdit().Message, 409); }
        TempData["RegistroSalvo"] = "Configuração da empresa salva.";
        return RedirectToPage();
    }

    private IActionResult Fail(string message, int status)
    {
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
