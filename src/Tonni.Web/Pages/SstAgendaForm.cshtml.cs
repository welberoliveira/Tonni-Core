using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstAgendaFormModel(SstAgenda service, SstStructure structure, SstInspections inspections, SstPrevention prevention) : SstAgendaPage(service)
{
    [BindProperty] public SstAgendaInput Input { get; set; } = new(null, null, null, null, null, null, null, null, null);
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? FromWorker { get; set; }
    public SstAgendaDetail? Detail { get; private set; }
    public Guid? FixedSite => Detail?.Record.EstablishmentId ?? Site;
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public IReadOnlyList<SstChoice> People { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    private string WorkerPage => $"{Request.PathBase}/trabalhadores/{FromWorker:D}";
    public string FormAddress => QueryHelpers.AddQueryString(Detail is { } row ? Link($"/{row.Record.Id:D}/editar") : Link("/nova"),
        new Dictionary<string, string?> { ["trabalhador"] = FromWorker?.ToString("D") });
    public string Back => Detail is { } row ? Link($"/{row.Record.Id:D}") : FromWorker.HasValue ? WorkerPage : Link(OriginScreen);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem da atividade.");
        await LoadAsync(id, ct);
        if (Detail is { } entry && !Agenda.MayEdit(entry.Record)) return LocalRedirect(Back);
        Input = Detail is { } row
            ? new(row.Record.EstablishmentId, row.Record.WorkerId, row.Record.GroupId, row.Record.ResponsibleId, row.Record.Kind,
                row.Record.Title, row.Record.Day, row.Record.DueOn, row.Record.Note, row.Record.Version)
            : new(FixedSite, FromWorker, Group, People.Count == 1 ? People[0].Id : Responsible, FromWorker.HasValue ? "Convocação" : Kind,
                null, Anchor ?? SstAgenda.Today, null, null, Operation: Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || FixedSite.HasValue && Input.Site != FixedSite || FromWorker.HasValue && Input.Worker != FromWorker)
                throw new Tonni.Application.InvalidData("Confira os dados e a origem da atividade.");
            var saved = await Agenda.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Atividade salva.";
            return LocalRedirect(FromWorker.HasValue && !id.HasValue ? WorkerPage : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Agenda.Require();
        if (id.HasValue) Detail = await Agenda.ReadAsync(id.Value, ct);
        Sites = await Agenda.SitesAsync(true, ct);
        Groups = await inspections.GroupOptionsAsync(ct);
        People = await prevention.AssigneesAsync(ct);
        var workers = await structure.WorkerChoicesAsync(null, ct);
        if (FromWorker is Guid person)
        {
            var origin = workers.SingleOrDefault(item => item.Id == person) ?? throw new MissingRecord();
            if (FixedSite.HasValue && FixedSite != origin.Establishment) throw new MissingRecord();
            Site = origin.Establishment;
        }
        Workers = workers;
        if (FixedSite.HasValue && !Sites.Any(site => site.Id == FixedSite)) throw new MissingRecord();
    }
}
