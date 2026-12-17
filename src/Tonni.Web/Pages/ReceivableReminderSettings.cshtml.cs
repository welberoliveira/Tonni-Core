using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ReceivableReminderSettingsModel(ReceivableReminders reminders) : RecordForm
{
    [BindProperty] public bool Enabled { get; set; }
    [BindProperty] public string? Channel { get; set; }
    [BindProperty] public string? Time { get; set; }
    [BindProperty] public string? Offsets { get; set; }
    [BindProperty] public int Version { get; set; }
    public IReadOnlyList<ReceivableReminderChannel> Channels { get; private set; } = [];
    public ReceivableReminderPreview? Preview { get; private set; }
    public string Root => Request.PathBase + ReceivableReminders.Path;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var settings = await reminders.SettingsAsync(ct);
        Channels = settings.Channels;
        var input = settings.Input;
        (Enabled, Channel, Time, Offsets, Version) = (input.Enabled, input.Channel, input.Time.ToString("HH:mm", CultureInfo.InvariantCulture),
            string.Join(", ", input.Offsets!), input.Version);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        Channels = (await reminders.SettingsAsync(ct)).Channels;
        try
        {
            await reminders.SaveAsync(ReadInput(), ct);
            TempData["RegistroSalvo"] = Enabled ? "Régua de cobrança ativa." : "Régua de cobrança pausada.";
            return LocalRedirect(Root);
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostPreverAsync(CancellationToken ct)
    {
        Channels = (await reminders.SettingsAsync(ct)).Channels;
        try
        {
            Preview = await reminders.PreviewAsync(ReadInput(), ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private ReceivableReminderInput ReadInput()
    {
        var culture = CultureInfo.InvariantCulture;
        if (!ModelState.IsValid || !TimeOnly.TryParseExact(Time, "HH:mm", culture, DateTimeStyles.None, out var time)
            || Offsets is not { Length: > 0 and <= 35 })
            throw new InvalidData("Informe o horário e os prazos da régua.");
        var offsets = Offsets.Split(',', StringSplitOptions.TrimEntries)
            .Select(value => int.TryParse(value, NumberStyles.AllowLeadingSign, culture, out var offset) ? offset
                : throw new InvalidData("Informe os dias em números inteiros separados por vírgula.")).ToArray();
        return new(Enabled, Channel, time, offsets, Version);
    }
}
