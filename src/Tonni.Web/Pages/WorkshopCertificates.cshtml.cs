using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WorkshopCertificatesModel(WorkshopCertificateLinks links, ProductSession session, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public string Root => $"{Request.PathBase}{WorkshopCertificateLinks.Path}";
    public WorkshopCertificateList? Items { get; private set; }
    public WorkshopCertificateRow? Link { get; private set; }
    public string? PublicAddress { get; private set; }
    public WorkshopCertificateDeliveryPanel? Deliveries { get; private set; }
    public Guid DeliveryOperation { get; } = Guid.NewGuid();
    public Guid WhatsAppOperation { get; } = Guid.NewGuid();
    public string? DeliveryChannel { get; private set; }
    public Guid? Recipient { get; private set; }
    public int RecipientVersion { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public string List(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = Status, ["p"] = page > 1 ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
    });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da carteira de certificados.");
        await LoadAsync(id, ct);
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (id is Guid link)
        {
            Link = await links.ReadAsync(link, ct);
            if (Link.Status == WorkshopCertificateLinks.Active)
                PublicAddress = WorkshopCertificateApi.Address(session, await links.AddressCodeAsync(link, ct));
            if (WorkshopCertificateLinks.CanSend(access.Unit)) Deliveries = await links.DeliveriesAsync(link, ct);
        }
        else Items = await links.ListAsync(Search, Status, CurrentPage, ct);
    }

    public Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, () => links.SetRevokedAsync(id, version, ct), "O acesso foi revogado.", ct);

    public Task<IActionResult> OnPostNovoCodigoAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, () => links.RotateAsync(id, version, ct), "Novo código gerado. O endereço anterior foi invalidado.", ct);

    public Task<IActionResult> OnPostEnviarAsync([FromRoute] Guid id, int version, Guid operation, string? recipient, string? channel, CancellationToken ct)
    {
        DeliveryChannel = channel ?? WorkshopCertificateLinks.Email;
        var selected = recipient?.Split(':', 2);
        if (selected is { Length: 2 } && Guid.TryParse(selected[0], out var key) && int.TryParse(selected[1], out var revision))
        {
            Recipient = key;
            RecipientVersion = revision;
        }
        return ChangeAsync(id, () => links.QueueDeliveryAsync(id, new(operation, version, Recipient, RecipientVersion, DeliveryChannel), ct),
            "Envio solicitado. Confira o histórico.", ct);
    }

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> change, string notice, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a revisão do vínculo.");
            await change();
            TempData["RegistroSalvo"] = notice;
            return LocalRedirect($"{Root}/{id:D}");
        }
        catch (InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
