using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalBookingsModel(RentalBookings service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public RentalBookingPage Bookings { get; private set; } = new([], 1, false);
    public RentalBookingView? Detail { get; private set; }
    public RentalBookingAvailability? Preview { get; private set; }
    public RentalBookingCancellation? Cancellation { get; private set; }
    public string? Reason { get; private set; }
    public bool CanPrepare => service.CanPrepare;
    public bool CanCancel => service.CanCancel;
    public string Base => $"{Request.PathBase}/reservas";
    public string Back { get; private set; } = "";
    public string List(int page = 1) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["situacao"] = State, ["p"] = page > 1 ? page.ToString() : null });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List(Bookings.Page) : Back);
    public string NewLink => QueryHelpers.AddQueryString($"{Base}/novo", "voltar", List(Bookings.Page));
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, string? previa, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da carteira de reservas.");
            if (id.HasValue)
            {
                await LoadAsync(id.Value, voltar, ct);
                if (previa == "disponibilidade") Preview = await service.PreviewAsync(id.Value, ct);
                if (previa == "cancelamento") Cancellation = await service.PreviewCancelAsync(id.Value, ct);
            }
            else Bookings = await service.ListAsync(Search, State, PageNumber ?? 1, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await service.ReadAsync(id, ct);
        Back = LocalReturn(voltar, "/reservas", "/orcamentos", "/disponibilidade", "/operacao/reservas") ?? Base;
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, string? voltar, int version, string? acao, string? motivo, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados e a versão da reserva.");
            switch (acao)
            {
                case "bloquear":
                    await service.HoldAsync(id, version, ct);
                    TempData["RegistroSalvo"] = "Equipamentos bloqueados até o fim da validade.";
                    break;
                case "confirmar":
                    var result = await service.ConfirmAsync(id, version, ct);
                    TempData["RegistroSalvo"] = result.Reserved ? "Reserva confirmada. O contrato está disponível na operação."
                        : result.Pending ? "A operação aguarda aprovação interna." : "Confira a próxima etapa da operação.";
                    break;
                case "cancelar":
                    await service.CancelAsync(id, version, motivo, ct);
                    TempData["RegistroSalvo"] = "Reserva cancelada.";
                    break;
                default:
                    throw new InvalidData("Selecione uma ação da reserva.");
            }
            await LoadAsync(id, voltar, ct);
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { await ReloadAsync(); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await ReloadAsync(); return FormError(error.Message, 409); }

        async Task ReloadAsync()
        {
            await LoadAsync(id, voltar, ct);
            Reason = motivo;
            if (acao == "cancelar") Cancellation = await service.PreviewCancelAsync(id, ct);
            if (acao is "bloquear" or "confirmar") Preview = await service.PreviewAsync(id, ct);
        }
    }
}
