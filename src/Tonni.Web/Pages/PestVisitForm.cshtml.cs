using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestVisitFormModel(PestVisits visits, PestPlaces places) : PestVisitPageModel(visits)
{
    [BindProperty(Name = "anterior", SupportsGet = true)] public Guid? Previous { get; set; }
    [BindProperty] public PestVisitInput Input { get; set; } = new(Guid.Empty, null, null, null, null, null, null, null, null, null, null, null, null);
    public PestVisitRow? Detail { get; private set; }
    public PestVisitSource? Source { get; private set; }
    public PestVisitRow? Origin { get; private set; }
    public IReadOnlyList<PestChoice> Orders { get; private set; } = [];
    public IReadOnlyList<PestChoice> Clients { get; private set; } = [];
    public IReadOnlyList<PestChoice> Technicians { get; private set; } = [];
    public IReadOnlyList<PestAddressOption> Addresses { get; private set; } = [];
    private Guid? SelectedAddress { get; set; }
    public bool SelectOrigin => Detail is null && Returns && Source is null;
    public string Back => Detail is { Visit.Id: var id } ? Link($"/{id:D}") : Origin is { Visit.Id: var prior }
        ? $"{Request.PathBase}/visitas/{prior:D}" : Order is Guid order ? $"{Request.PathBase}/ordens/{order:D}" : Link();
    public string FormAddress => Link(Detail is { Visit.Id: var id } ? $"/{id:D}/editar" : "/novo", previous: Previous);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do agendamento.");
        await LoadAsync(id, ct);
        var row = Detail?.Visit;
        if (row is not null && Detail!.Status != PestVisits.Scheduled) return LocalRedirect(Back);
        var prior = Origin?.Visit;
        var suggested = prior is null ? PestMonitoring.Today.AddDays(1) : ClimateAgenda.LocalDay(prior.Starts).AddDays(Source?.Interval ?? 1);
        if (suggested < PestMonitoring.Today) suggested = PestMonitoring.Today;
        if (prior is not null && Source?.RecurringThrough is DateOnly through)
        {
            if (through < PestMonitoring.Today || through <= ClimateAgenda.LocalDay(prior.Starts))
                throw new Tonni.Application.InvalidData("O prazo para programar novas visitas deste contrato foi encerrado.");
            if (suggested > through) suggested = through;
        }
        Input = row is not null
            ? new(Guid.NewGuid(), row.OrderId, row.ClientUnitId, row.TechnicianId, row.Kind, row.Site, ClimateAgenda.LocalDay(row.Starts),
                ClimateAgenda.LocalTime(row.Starts), (int)(row.Ends - row.Starts).TotalMinutes, row.Reason, row.PreviousResult,
                row.InspectionId, row.PreviousId, row.Version, SelectedAddress)
            : new(Guid.NewGuid(), Source?.Id, Source?.Client, prior?.TechnicianId ?? Source?.Technician,
                prior is not null ? PestVisits.Recurring : Returns ? PestVisits.Return : PestVisits.Appointment, prior?.Site ?? Source?.Site,
                Date ?? suggested, prior is null ? new TimeOnly(9, 0) : ClimateAgenda.LocalTime(prior.Starts), 60, null,
                prior?.Result ?? (Returns ? Source?.PreviousResult : null), null, prior?.Id, AddressId: SelectedAddress);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || SelectOrigin || Source is not null && Input.Order != Source.Id
                || Detail is null && Input.Kind != (Origin is not null ? PestVisits.Recurring : Returns ? PestVisits.Return : PestVisits.Appointment)
                || Origin is not null && Input.Previous != Origin.Visit.Id)
                throw new Tonni.Application.InvalidData("Confira os vínculos e os dados do agendamento.");
            var saved = await Visits.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Visita agendada.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Visits.Require(true);
        if (id.HasValue) Detail = (await Visits.DetailAsync(id.Value, ct)).Item;
        if (!id.HasValue && Previous is Guid prior) Origin = (await Visits.DetailAsync(prior, ct)).Item;
        if ((Detail?.Visit.OrderId ?? Origin?.Visit.OrderId ?? Order) is Guid order) Source = await Visits.SourceAsync(order, ct);
        Technicians = await Visits.TechniciansAsync(ct);
        if (SelectOrigin) Orders = await Visits.ReturnOriginsAsync(Search, ct);
        else if (Source is null) Clients = await Visits.ClientsAsync(ct);
        if (!SelectOrigin)
        {
            var place = Detail is not null ? Detail.Visit.PlaceId : Origin is not null ? Origin.Visit.PlaceId : Source?.PlaceId;
            SelectedAddress = (await places.ReadAsync(place, ct))?.AddressId;
            Addresses = await places.OptionsAsync(place, ct);
        }
    }
}
