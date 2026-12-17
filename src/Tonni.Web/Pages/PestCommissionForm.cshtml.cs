using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestCommissionFormModel(PestCommissionClosings service) : PestCommissionPage(service)
{
    public IReadOnlyList<PestCommissionPerson> People { get; private set; } = [];
    public PestCommissionPreview? Preview { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Service.RequireManager();
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostPreviaAsync(CancellationToken ct)
    {
        Service.RequireManager();
        try
        {
            Preview = await Service.PreviewAsync(Month, Person, ct);
            await LoadAsync(ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadAsync(ct);
            return FormError(error.Message);
        }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? token, CancellationToken ct)
    {
        Service.RequireManager();
        try
        {
            var id = await Service.ConfirmAsync(token, ct);
            TempData["RegistroSalvo"] = "Fechamento registrado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await LoadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        try { Month = Competence(PestCommissionClosings.ReadMonth(Month)); }
        catch (Tonni.Application.InvalidData) { Month = Competence(PestCommissionClosings.ReadMonth(null)); ModelState.Remove("mes"); }
        var data = await Service.DashboardAsync(new(Month, null, null), false, ct);
        People = data.Choices;
    }
}
