using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateFiscalConfigurationModel(FiscalDocuments fiscal, Access access) : RecordForm
{
    [BindProperty] public ClimateFiscalInput Input { get; set; } = new();
    public ClimateFiscalView View { get; private set; } = null!;
    public bool MayConfigure => fiscal.MayConfigure;
    public string Branch => access.Unit.Branch;
    public string Back => Request.PathBase + "/fiscal";

    public async Task OnGetAsync(CancellationToken ct)
    {
        View = await fiscal.ClimateConfigurationAsync(ct);
        Input = View.Input;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        View = await fiscal.ClimateConfigurationAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados fiscais e os números da DPS.");
            await fiscal.SaveClimateConfigurationAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração da NFS-e salva.";
            return LocalRedirect(Request.PathBase + FiscalDocuments.ClimateFiscalPath);
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }
}
