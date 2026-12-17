using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class FiscalIssuerModel(FiscalDocuments fiscal, Access access) : RecordForm
{
    [BindProperty] public FiscalIssuerInput Input { get; set; } = new(null, null, null, null, null, null);
    public string Branch => access.Unit.Branch;
    public bool MayConfigure => fiscal.MayConfigure;
    public string Company => access.Unit.Company;
    public string Back => $"{Request.PathBase}/fiscal";

    public async Task OnGetAsync(CancellationToken ct)
    {
        var row = await fiscal.IssuerAsync(ct);
        Input = new(row.Name, row.Cnpj, row.MunicipalRegistration, row.Municipality, row.Address, row.PostalCode, row.Version);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da filial emissora.");
            await fiscal.SaveIssuerAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração da filial emissora salva.";
            return LocalRedirect(Back);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
