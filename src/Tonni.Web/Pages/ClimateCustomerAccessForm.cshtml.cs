using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCustomerAccessFormModel(ClimateCustomerSpace space, ProductSession session) : RecordForm
{
    [BindProperty] public ClimateCustomerInvitation Input { get; set; } = new(Guid.NewGuid(), null, null, null, false);
    public ClimateCustomerHeader Customer { get; private set; } = null!;
    public Guid? Id { get; private set; }
    public IReadOnlyList<ClimateChoice> Locations { get; private set; } = [];
    public string Back => $"{Request.PathBase}/clientes/{Customer.ClientId:D}/espaco?aba=acessos";
    public bool CanSend => !string.IsNullOrWhiteSpace(session.PublicOrigin);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid cliente, [FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(cliente, id, ct);
        if (id is Guid key)
        {
            var row = await space.MemberAsync(cliente, key, ct);
            if (row.Revoked.HasValue) return LocalRedirect(Back);
            Input = new(row.Id, row.Name, row.Email, row.PlaceId, false, row.Version);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid cliente, [FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(cliente, id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o nome, o e-mail e o local.");
            await space.SaveAsync(cliente, id, Input, session.PublicOrigin, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Acesso atualizado." : Input.Send ? "Convite incluído na fila de e-mail." : "Acesso convidado.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid cliente, Guid? id, CancellationToken ct)
    {
        Id = id;
        Customer = await space.CustomerAsync(cliente, ct);
        Locations = await space.LocationsAsync(cliente, ct);
    }
}
