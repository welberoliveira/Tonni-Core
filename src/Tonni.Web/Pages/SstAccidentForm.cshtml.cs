using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstAccidentFormModel(SstAccidents service, SstStructure structure, SstInspections inspections, SstPrevention prevention)
    : SstAccidentPage(service)
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    [BindProperty] public SstAccidentInput Input { get; set; } = new(null, null, null, null, null, null, null, null);
    [BindProperty] public string? LocalTime { get; set; }
    [BindProperty] public IFormFile? Evidence { get; set; }
    public SstAccidentView? Detail { get; private set; }
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public IReadOnlyList<SstChoice> People { get; private set; } = [];
    public string FormAddress => Detail is { } detail ? Link($"/{detail.Record.Id:D}/editar") : Link("/novo");
    public string Back => Detail is { } detail ? Link($"/{detail.Record.Id:D}") : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } found && !Accidents.CanEdit(found.Record)) return LocalRedirect(Back);
        if (Parent.HasValue && Detail is null && !Sites.Any(site => site.Id == Parent)) throw new MissingRecord();
        var row = Detail?.Record;
        Input = row is null ? new(Parent, null, null, People.Count == 1 ? People[0].Id : null, null, null, null, SstAccidents.Open, Operation: Guid.NewGuid())
            : new(row.EstablishmentId, row.WorkerId, row.GroupId, row.InvestigatorId, row.Occurred, row.Description, row.Findings, row.Status,
                row.Version, Guid.NewGuid(), row.AccidentType);
        LocalTime = Ui.DateTimeLocal(row?.Occurred ?? DateTimeOffset.UtcNow);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || !DateTime.TryParseExact(LocalTime, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
                || SaoPaulo.IsInvalidTime(local) || SaoPaulo.IsAmbiguousTime(local)) throw new Tonni.Application.InvalidData("Informe a data e a hora da ocorrência.");
            if (id is null && Parent.HasValue && Input.Establishment != Parent) throw new Tonni.Application.InvalidData("O estabelecimento foi definido na origem deste cadastro.");
            var timestamp = new DateTimeOffset(local, SaoPaulo.GetUtcOffset(local));
            await using var stream = Evidence?.OpenReadStream();
            var attachment = Evidence is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var saved = await Accidents.SaveAsync(id, Input with { Occurred = timestamp }, attachment, ct);
            TempData["RegistroSalvo"] = Input.Status == SstAccidents.Closed ? "Investigação concluída." : "Ocorrência salva.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Accidents.Require();
        if (id is Guid record) Detail = await Accidents.ReadAsync(record, ct);
        Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        Workers = await structure.WorkerChoicesAsync(null, ct);
        Groups = await inspections.GroupOptionsAsync(ct);
        People = await prevention.AssigneesAsync(ct);
        if (Detail is { } detail && !Workers.Any(worker => worker.Id == detail.Record.WorkerId))
            Workers = [.. Workers, new(detail.Record.WorkerId, detail.Record.Registration + " · " + detail.Record.Worker, detail.Record.EstablishmentId)];
    }
}
