using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateServiceVisitFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? Client { get; set; }
    public Guid? Place { get; set; }
    public Guid? Technician { get; set; }
    public DateOnly? Day { get; set; }
    public TimeOnly? Time { get; set; }
    public int? Minutes { get; set; } = 60;
    public Guid[] Orders { get; set; } = [];
    public Guid[] Equipment { get; set; } = [];
    public string? Note { get; set; }
    public int Version { get; set; }
}

public sealed class ClimateServiceVisitFormModel(ClimateServiceVisits visits) : RecordForm
{
    [BindProperty] public ClimateServiceVisitFields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public ClimateServiceVisitOptions Options { get; private set; } = new([], [], [], [], []);
    public string Link(string suffix = "") => $"{Request.PathBase}{ClimateServiceVisits.Path}{suffix}";
    public string Back => Link(Id is Guid id ? $"/{id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue ? !visits.MayEdit : !visits.MayPlan) return Forbid();
        Id = id;
        if (id is Guid key)
        {
            var detail = await visits.DetailAsync(key, ct);
            var visit = detail.Visit;
            if (visit.Arrived.HasValue || visit.Cancelled.HasValue) return LocalRedirect(Back);
            Input = new() { Operation = key, Client = visit.ClientId, Place = visit.PlaceId, Technician = visit.TechnicianId,
                Day = visit.Day, Time = visit.Starts is { } begins ? ClimateAgenda.LocalTime(begins) : null,
                Minutes = visit.Starts.HasValue && visit.Ends.HasValue ? (int)(visit.Ends.Value - visit.Starts.Value).TotalMinutes : 60,
                Version = visit.Version, Note = visit.Note, Orders = detail.Members.Select(item => item.OrderId).ToArray() };
        }
        else Input.Day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        Options = await visits.OptionsAsync(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue ? !visits.MayEdit : !visits.MayPlan) return Forbid();
        Id = id;
        try
        {
            if (!ModelState.IsValid || Input.Day is not DateOnly date || Input.Client is not Guid client || Input.Place is not Guid place)
                throw new InvalidData("Confira o cliente, o local e a data da visita.");
            var saved = await visits.SaveAsync(id, new(Input.Operation, client, place, Input.Technician, date, Input.Time, Input.Minutes,
                Input.Orders, Input.Equipment, Input.Note, Input.Version), ct);
            TempData["RegistroSalvo"] = "Visita salva.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (InvalidData error) { Options = await visits.OptionsAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Options = await visits.OptionsAsync(id, ct); return FormError(error.Message, 409); }
    }
}
