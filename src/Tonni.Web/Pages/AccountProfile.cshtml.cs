using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class AccountProfileModel(AccountSettings settings, Access access, ProductSession segment) : PageModel
{
    [BindProperty] public AccountProfileInput Input { get; set; } = new(null, null, null, 0);
    public AccountProfileView Profile { get; private set; } = null!;
    public bool MayVerifyEmail => segment.Product.Slug == "seguranca" && Profile.Email.Length > 0 && !Profile.EmailVerified;
    public IEnumerable<AllowedUnit> Units => access.Units.Where(unit => unit.Active);
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Profile = await settings.ReadAsync(ct);
        var preferred = Units.Any(unit => unit.BranchId == Profile.PreferredBranchId) ? Profile.PreferredBranchId : null;
        Input = new(Profile.Name, Profile.Phone, preferred, Profile.Version);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do perfil.");
            await settings.SaveAsync(Input, ct);
            TempData["PerfilSalvo"] = "Perfil atualizado.";
            return RedirectToPage();
        }
        catch (Tonni.Application.InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        Profile = await settings.ReadAsync(ct);
        return Page();
    }
}
