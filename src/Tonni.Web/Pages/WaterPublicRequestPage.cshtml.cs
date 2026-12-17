using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterPublicRequestPageModel(WaterPublicOrders orders, ClientDirectory directory) : RecordForm
{
    public WaterPublicRequestDetail Detail { get; private set; } = null!;
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? Client { get; set; }
    [BindProperty] public DateOnly Delivery { get; set; } = WaterPricing.Today;
    [BindProperty] public string? Reason { get; set; }
    public string Root => $"{Request.PathBase}/link-pedido";
    public string Self => $"{Root}/solicitacoes/{Detail.Row.Id:D}";

    public Task OnGetAsync([FromRoute] Guid id, CancellationToken ct) => LoadAsync(id, ct);

    public async Task<IActionResult> OnPostAceitarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Client is not Guid client) throw new Tonni.Application.InvalidData("Confira o cliente e a data de entrega.");
            var order = await orders.AcceptAsync(id, version, client, Delivery, ct);
            TempData["RegistroSalvo"] = "Pedido encaminhado para a operação.";
            return LocalRedirect($"{Request.PathBase}/operacao/produtos/{order:D}");
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostRecusarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            await orders.RejectAsync(id, version, Reason, ct);
            TempData["RegistroSalvo"] = "Solicitação recusada.";
            return LocalRedirect(Self);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await orders.RequestAsync(id, ct);
        if (Detail.Row.Status == "Pendente") Clients = await directory.OptionsAsync(false, ct);
        if (Request.Method == "GET")
        {
            Client = Detail.ClientId ?? (Clients.Any(option => option.LocalId == Client) ? Client : null);
            ModelState.Remove("cliente");
        }
    }
}
