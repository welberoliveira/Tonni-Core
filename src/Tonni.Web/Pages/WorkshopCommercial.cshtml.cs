using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WorkshopCommercialModel(WorkshopCommercialSettings settings, Product product, Access access) : RecordForm
{
    [BindProperty] public WorkshopCommercialDefaults Input { get; set; } = new();
    [BindProperty] public WorkshopCommercialContacts Contacts { get; set; } = new();
    public string FormAddress => Request.PathBase + WorkshopCommercialSettings.Path;
    public bool Water => product.Slug == "agua-e-gas";
    public bool MayConfigureNotices => access.Unit.Can(Permission.Clients);
    public bool MayManageSupply => access.Unit.Can(Permission.Operations);

    public async Task OnGetAsync(CancellationToken ct)
    {
        Input = await settings.GetAsync(ct);
        Contacts = Input.Contacts ?? new();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o prazo, a mensagem do recibo e os dados comerciais.");
            await settings.SaveAsync(Input with { Contacts = Contacts }, ct);
            TempData["RegistroSalvo"] = "Configurações comerciais salvas.";
            return LocalRedirect(FormAddress);
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
