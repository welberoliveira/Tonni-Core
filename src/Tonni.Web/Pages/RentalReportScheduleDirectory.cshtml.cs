using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalReportScheduleDirectoryModel(RentalReportSchedules schedules) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pausados")] public bool Paused { get; set; }
    public RentalReportSchedulesPage Entries { get; private set; } = new([], false);
    public RentalReportScheduleDetail? Detail { get; private set; }
    public int Current => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Link(Guid? id = null, int? page = null) => Address(Request, id, Search, page ?? Current, Paused);
    public string Edit(Guid? id = null) => Address(Request, id, Search, Current, Paused, edit: true);

    public static string Address(HttpRequest request, Guid? id, string? search, int? page, bool paused, bool edit = false)
    {
        var path = request.PathBase + RentalReportSchedules.Path;
        if (id.HasValue) path += $"/{id:D}";
        if (edit) path += id.HasValue ? "/editar" : "/novo";
        return QueryHelpers.AddQueryString(path, new Dictionary<string, string?> { ["q"] = search,
            ["p"] = page > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null, ["pausados"] = paused ? "true" : null });
    }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid schedule) Detail = await schedules.ReadAsync(schedule, Current, ct);
        else Entries = await schedules.ListAsync(Search, Paused, Current, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await schedules.ChangeStatusAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Agendamento retomado." : "Agendamento pausado.";
            return LocalRedirect(Address(Request, id, Search, 1, paused: !active));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await schedules.ReadAsync(id, Current, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await schedules.ReadAsync(id, Current, ct); return FormError(error.Message, StatusCodes.Status409Conflict); }
    }
}
