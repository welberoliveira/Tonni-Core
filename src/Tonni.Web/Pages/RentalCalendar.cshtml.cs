using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalCalendarModel(RentalCalendar calendar, Access access) : RecordForm
{
    public string Branch => access.Unit.Branch;
    public RentalCalendarStatus State { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct) => State = await calendar.ReadAsync(ct);

    public Task<IActionResult> OnPostSituacaoAsync(bool? enabled, int? version, CancellationToken ct) =>
        UpdateAsync(async () =>
        {
            if (!ModelState.IsValid || enabled is null || version is null) throw new InvalidData("Informe a situação e a revisão da configuração.");
            await calendar.ChangeAsync(new(enabled.Value, version.Value), ct);
            return enabled.Value ? "Sincronização ativada. A conferência da agenda entrou na fila." : "Sincronização pausada nesta filial.";
        }, ct);

    public Task<IActionResult> OnPostSincronizarAsync(CancellationToken ct) => UpdateAsync(async () =>
    {
        await calendar.RequestScanAsync(ct);
        return "Sincronização solicitada. Consulte o andamento na fila abaixo.";
    }, ct);

    private async Task<IActionResult> UpdateAsync(Func<Task<string>> action, CancellationToken ct)
    {
        try
        {
            TempData["RegistroSalvo"] = await action();
            return RedirectToPage("/RentalCalendar");
        }
        catch (Exception error) when (error is InvalidData or ConcurrentEdit)
        {
            State = await calendar.ReadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
