using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstEncounterFormModel(SstEncounters service, SstStructure structure) : SstEncounterPageModel(service)
{
    [BindProperty] public SstEncounterInput Input { get; set; } = new(null, null, null, null, null, null);
    [BindProperty] public IFormFile? Evidence { get; set; }
    [BindProperty] public string? Labels { get; set; }
    public SstEncounterDetail? Detail { get; private set; }
    public SstEncounterOrigin? Origin { get; private set; }
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstClinicalPerson> Professionals { get; private set; } = [];
    public Guid? FixedWorker => Detail?.Record.WorkerId ?? Origin?.Worker ?? Worker;
    public Guid? ManagedProfessional { get; private set; }
    public string FormAddress => Detail is { } item ? Link($"/{item.Record.Id:D}/editar") : Link("/novo");
    public string Back => Detail is { } item ? Link($"/{item.Record.Id:D}") : Order.HasValue ? $"{Request.PathBase}/operacao/clinica/{Order:D}"
        : Worker.HasValue ? $"{Request.PathBase}/trabalhadores/{Worker:D}" : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do atendimento.");
        await LoadAsync(id, ct);
        Labels = Detail?.Record.Labels;
        Input = Detail is { Record: var row }
            ? new(row.WorkerId, row.OrderId, ManagedProfessional ?? row.ProfessionalId, row.Title, row.Day, row.Note, row.Version, Guid.NewGuid())
            : new(FixedWorker, Origin?.Id, ManagedProfessional ?? (Professionals.Count == 1 ? Professionals[0].Id : null),
                null, SstTrainings.Today, null, Operation: Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Input.Order != Origin?.Id || FixedWorker.HasValue && Input.Worker != FixedWorker)
                throw new Tonni.Application.InvalidData("Confira os dados e a origem do atendimento.");
            await using var stream = Evidence?.OpenReadStream();
            var upload = Evidence is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var saved = await Service.SaveAsync(id, Input with { Labels = Labels ?? "" }, upload, ct);
            TempData["RegistroSalvo"] = "Atendimento salvo.";
            return LocalRedirect(!id.HasValue && (Order.HasValue || Worker.HasValue) ? Back : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (id.HasValue)
        {
            Detail = await Service.ReadAsync(id.Value, ct);
            if (!SstEncounters.Editable(Detail.Record)) throw new Tonni.Application.InvalidData("O atendimento encerrado está disponível para consulta.");
            Origin = Detail.Origin;
        }
        else if (Order is Guid order) Origin = await Service.OriginAsync(order, ct);
        if (Worker.HasValue && Origin?.Worker is Guid linked && Worker != linked) throw new MissingRecord();
        Workers = await structure.WorkerChoicesAsync(null, ct);
        if (FixedWorker is Guid selected && !Workers.Any(worker => worker.Id == selected))
        {
            if (Detail is not { Record: var row }) throw new MissingRecord();
            Workers = [.. Workers, new(row.WorkerId, $"{row.Registration} · {row.Worker}", row.EstablishmentId)];
        }
        ManagedProfessional = await Service.ManagedProfessionalAsync(ct);
        Professionals = await Service.ProfessionalsAsync(Detail?.Record.ProfessionalId, ct);
    }
}
