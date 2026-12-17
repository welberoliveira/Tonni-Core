using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ReceivablePixSettingsModel(ReceivablePix service) : RecordForm
{
    [BindProperty] public ReceivablePixSettingsInput Input { get; set; } = new(null, null, null, null, true, 0);
    public bool HasKey => Input.Version > 0;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var row = await service.SettingsAsync(ct);
        Input = new(row.KeyType, null, row.Receiver, row.City, row.Version == 0 || row.Enabled, row.Version);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        service.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da configuração Pix.");
            await service.SaveSettingsAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração Pix salva.";
            return LocalRedirect(Request.PathBase + "/contas-a-receber/pix");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
