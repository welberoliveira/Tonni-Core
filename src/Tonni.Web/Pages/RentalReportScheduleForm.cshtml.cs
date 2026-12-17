using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalReportScheduleFormModel(RentalReportSchedules schedules) : RecordForm
{
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? View { get; set; }
    [BindProperty] public string Frequency { get; set; } = RentalReportSchedules.Monthly;
    [BindProperty] public int? WeekDay { get; set; }
    [BindProperty] public int? MonthDay { get; set; } = 1;
    [BindProperty] public string? Time { get; set; } = "08:00";
    [BindProperty] public string Format { get; set; } = "pdf";
    [BindProperty] public Guid? Recipient { get; set; }
    [BindProperty] public Guid? Equipment { get; set; }
    [BindProperty] public string? BookingStatus { get; set; }
    [BindProperty] public string? ReportSearch { get; set; }
    [BindProperty] public string? Movement { get; set; }
    [BindProperty] public string? Category { get; set; }
    [BindProperty] public Guid? CashAccount { get; set; }
    [BindProperty] public Guid? Client { get; set; }
    [BindProperty] public string? TitleStatus { get; set; }
    [BindProperty] public string? CustomerClass { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty(SupportsGet = true, Name = "pausados")] public bool Paused { get; set; }
    public Guid? Id { get; private set; }
    public string Back => RentalReportScheduleDirectoryModel.Address(Request, Id, Search, PageNumber, Paused);
    public string Submit => RentalReportScheduleDirectoryModel.Address(Request, Id, Search, PageNumber, Paused, edit: true);
    public string PreviewAddress => QueryHelpers.AddQueryString(Submit, "handler", "Prever");
    public RentalReportScheduleOptions Options { get; private set; } = null!;
    public RentalReportSchedulePreview? Preview { get; private set; }
    public IReadOnlyList<string> WeekDays { get; } = new CultureInfo("pt-BR").DateTimeFormat.DayNames;

    public async Task OnGetAsync([FromRoute] Guid? id, string? visao, Guid? equipamento, string? situacao, string? qRelatorio, string? tipo,
        string? categoria, Guid? conta, Guid? cliente, string? classe, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (id is not Guid key)
        {
            View = Options.Reports.FirstOrDefault(report => report.Key == visao)?.Key ?? Options.Reports[0].Key;
            if (View == RentalManagementReports.WeeklyReport)
            {
                Frequency = RentalReportSchedules.Weekly;
                WeekDay = (int)DayOfWeek.Monday;
            }
            if (View == RentalManagementReports.Equipment && Options.Equipment.Any(item => item.Id == equipamento)) Equipment = equipamento;
            if (View == RentalManagementReports.Booked && RentalBookings.States.Contains(situacao)) BookingStatus = situacao;
            (ReportSearch, Movement, Category, CashAccount, Client, TitleStatus, CustomerClass) = (qRelatorio, tipo, categoria, conta, cliente, situacao, classe);
            return;
        }
        var data = (await schedules.ReadAsync(key, 1, ct)).Input;
        (Name, View, Frequency, Format, Recipient, Equipment, BookingStatus, Version) =
            (data.Name, data.View, data.Frequency!, data.Format!, data.Recipient, data.Equipment, data.BookingStatus, data.Version);
        if (data.Selection is { } selected)
            (ReportSearch, Movement, Category, CashAccount, Client, TitleStatus, CustomerClass) =
                (selected.Search, selected.Movement, selected.Category, selected.CashAccount, selected.Client, selected.TitleStatus, selected.CustomerClass);
        if (Frequency == RentalReportSchedules.Weekly) WeekDay = data.Day;
        if (Frequency == RentalReportSchedules.Monthly) MonthDay = data.Day;
        Time = data.Time.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            var saved = await schedules.SaveAsync(id, ReadInput(), ct);
            TempData["RegistroSalvo"] = "Agendamento salvo.";
            return LocalRedirect(RentalReportScheduleDirectoryModel.Address(Request, saved, Search, PageNumber, Paused));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    public async Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (id is Guid key) await schedules.ReadAsync(key, 1, ct);
        try { Preview = await schedules.PreviewAsync(ReadInput(), ct); return Page(); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        Options = await schedules.OptionsAsync(ct);
    }

    private RentalReportScheduleInput ReadInput()
    {
        if (!ModelState.IsValid || !TimeOnly.TryParseExact(Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new Tonni.Application.InvalidData("Confira os dados e o horário do relatório.");
        return new(Name, View, Frequency, Frequency == RentalReportSchedules.Weekly ? WeekDay : MonthDay, time, Format,
            Recipient ?? Guid.Empty, Equipment, BookingStatus, Version, Operation,
            new(ReportSearch, Movement, Category, CashAccount, Client, TitleStatus, CustomerClass: CustomerClass));
    }
}
