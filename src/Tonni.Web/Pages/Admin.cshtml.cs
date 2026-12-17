using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class AdminModel(Access access, CompanyService company, ProductSession session, TeamAdministration team) : PageModel
{
    public Access Access => access;
    public Product Product => session.Product;
    public Company Profile { get; private set; } = null!;
    public bool MayEditCompany => company.MayEditCompany;

    public bool HasCommercialProfile => Product.Slug == "seguranca";
    [BindProperty] public SecurityCompanyProfile? Commercial { get; set; }
    public CompanyChange Draft { get; private set; } = new("", null, 0);
    public string? CompanyError { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Profile = await company.ProfileAsync(ct);
        Draft = new(Profile.Name, Profile.TaxId, Profile.Version);
        Commercial = CompanyService.ReadSecurityCompanyProfile(Profile) ?? new();
    }

    public async Task<IActionResult> OnPostFilialAsync(string name, string city, CancellationToken ct)
    {
        await company.AddBranchAsync(name, city, ct);
        return RedirectToPage();
    }
    public async Task<IActionResult> OnPostConvidarAsync(string email, string role, string[] permissions, CancellationToken ct)
    {
        var origin = session.PublicOrigin ?? throw new InvalidOperationException("Configure a origem pública dos convites.");
        await team.InviteAsync(new(email, role, permissions, [access.BranchId]), origin + Request.PathBase + "/ativar", ct);
        return RedirectToPage();
    }
    public async Task<IActionResult> OnPostPermissaoAsync(Guid id, string role, string[] permissions, bool active, CancellationToken ct)
    {
        await team.UpdateMemberAsync(id, new(role, permissions, active, 0, null), legacy: true, ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostEmpresaAsync(string name, string? document, int version, CancellationToken ct)
    {
        if (!HasCommercialProfile)
        {
            await company.UpdateCompanyAsync(name, document, version, ct);
            return RedirectToPage();
        }

        Profile = await company.ProfileAsync(ct);
        Draft = new(name ?? "", document, version);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da empresa.");
            var postedCommercial = Request.HasFormContentType && Request.Form.Keys.Any(key => key.StartsWith("Commercial.", StringComparison.OrdinalIgnoreCase));
            await company.UpdateCompanyAsync(Draft.Name, Draft.Document, Draft.Version, ct, postedCommercial ? Commercial : null);
        }
        catch (Tonni.Application.InvalidData error) { CompanyError = error.Message; Response.StatusCode = StatusCodes.Status400BadRequest; }
        catch (ConcurrentEdit error) { CompanyError = error.Message; Response.StatusCode = StatusCodes.Status409Conflict; }
        if (CompanyError is not null)
        {
            Commercial ??= CompanyService.ReadSecurityCompanyProfile(Profile) ?? new();
            return Page();
        }
        TempData["RegistroSalvo"] = "Dados da empresa atualizados.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostEditarFilialAsync(Guid id, string name, string city, int version, CancellationToken ct)
    {
        await company.UpdateBranchAsync(id, name, city, version, ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSituacaoFilialAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        await company.SetBranchActiveAsync(id, active, version, ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRevogarConviteAsync(Guid id, CancellationToken ct)
    {
        await team.RevokeAsync(id, ct);
        return RedirectToPage();
    }
}
