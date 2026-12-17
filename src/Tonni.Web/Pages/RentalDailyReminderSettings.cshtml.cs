using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalDailyReminderSettingsModel(RentalReminders reminders) : RecordForm
{
    [BindProperty] public RentalDailyReminderInput Input { get; set; } = new(false, true, false, RentalReminders.Panel, new(9, 0));
    public RentalDailyReminderStatus Status { get; private set; } = null!;
    public string BasePath => Request.PathBase + RentalReminders.DailyPath;
    public string Back => Request.PathBase + "/lembretes";

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Status = await reminders.DailySettingsAsync(ct);
        Input = Status.Input;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o horário e as opções da programação.");
            await reminders.SaveDailySettingsAsync(Input, ct);
            TempData["RegistroSalvo"] = Input.Enabled ? "Programação diária salva." : "Programação diária pausada.";
            return LocalRedirect(BasePath);
        }
        catch (Exception error) when (error is InvalidData or ConcurrentEdit)
        {
            Status = await reminders.DailySettingsAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
