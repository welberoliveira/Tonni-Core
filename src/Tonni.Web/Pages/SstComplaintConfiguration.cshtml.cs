using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstComplaintConfigurationModel(SstComplaints service) : RecordForm
{
    [BindProperty] public SstComplaintConfig Input { get; set; } = new(null, 0, null, false, []);
    public SstComplaintOption[] Staff { get; private set; } = [];
    public string Root => Request.PathBase + SstComplaints.Path;
    public string FormAddress => Root + "/configuracao";
    public string? PublicAddress => Input.Channel is Guid id ? $"{Request.PathBase}{SstComplaints.PublicPath}/{id:D}" : null;

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        (Input, Staff) = await service.ConfigurationAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do canal.");
            await service.ConfigureAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração do canal salva.";
            return LocalRedirect(FormAddress);
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Staff = (await service.ConfigurationAsync(ct)).Staff;
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
