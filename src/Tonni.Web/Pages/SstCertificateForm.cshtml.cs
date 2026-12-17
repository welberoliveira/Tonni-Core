using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstCertificateFormModel(SstCertificates service, SstAgenda agenda, SstInspections inspections, SstStructure structure)
    : SstCertificatePageModel(service, agenda, inspections)
{
    [BindProperty] public SstCertificateInput Input { get; set; } = new(null, null, null, null, null, null, null, false, null, null);
    [BindProperty] public IFormFile? Document { get; set; }
    [BindProperty(Name = "painel", SupportsGet = true)] public bool FromDashboard { get; set; }
    [BindProperty(Name = "periodo", SupportsGet = true)] public string? ReturnPeriod { get; set; }
    public SstCertificateDetail? Detail { get; private set; }
    public SstCertificateOrigin? Origin { get; private set; }
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public Guid? FixedWorker => Detail?.Record.WorkerId ?? Origin?.Worker ?? Worker;
    public string FormAddress
    {
        get
        {
            var form = Link(Detail is null ? "/novo" : $"/{Detail.Record.Id:D}/editar", period: ReturnPeriod);
            return FromDashboard ? QueryHelpers.AddQueryString(form, "painel", "true") : form;
        }
    }
    public string Back => Detail is not null ? Link($"/{Detail.Record.Id:D}") : Encounter is Guid encounter
        ? $"{Request.PathBase}/clinica/{encounter:D}" : Worker is Guid worker ? $"{Request.PathBase}/trabalhadores/{worker:D}"
        : FromDashboard && MayReport ? Link("/painel", page: 1, period: ReturnPeriod) : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do atestado.");
        await LoadAsync(id, ct);
        var today = SstTrainings.Today;
        var kind = SstCertificates.Kinds.Contains(Kind) ? Kind! : SstCertificates.Kinds[0];
        Input = Detail is { Record: var row } ? new(row.WorkerId, row.EncounterId, row.Kind, row.StartsOn, row.EndsOn, row.IssuedOn, row.Issuer,
            row.CountsAsAbsence, row.Classification, row.ClassificationGroup, row.Version, Guid.NewGuid())
            : new(FixedWorker, Origin?.Id, kind, today, today, null, null, kind == SstCertificates.Kinds[0], null, null, Operation: Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Input.Encounter != Origin?.Id || FixedWorker.HasValue && Input.Worker != FixedWorker)
                throw new Tonni.Application.InvalidData("Confira os dados e a origem do atestado.");
            await using var stream = Document?.OpenReadStream();
            var upload = Document is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var saved = await Service.SaveAsync(id, Input, upload, ct);
            TempData["RegistroSalvo"] = Input.ConfirmRegistration ? "Atestado registrado." : "Atestado salvo em rascunho.";
            return LocalRedirect(!id.HasValue && (Worker.HasValue || Encounter.HasValue) ? Back : Link($"/{saved:D}"));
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
            if (Detail.Record.Status != SstCertificates.Draft) throw new Tonni.Application.InvalidData("Altere apenas atestados em rascunho.");
            Origin = Detail.Origin;
        }
        else if (Encounter is Guid encounter)
        {
            Origin = await Service.EncounterAsync(encounter, ct);
            if (Origin.Status == SstEncounters.Canceled) throw new Tonni.Application.InvalidData("Selecione um atendimento disponível.");
        }
        if (Worker.HasValue && Origin?.Worker is Guid linked && Worker != linked) throw new MissingRecord();
        Workers = await structure.WorkerChoicesAsync(null, ct);
        if (FixedWorker is Guid selected && !Workers.Any(worker => worker.Id == selected))
        {
            if (Detail is not { Record: var row }) throw new MissingRecord();
            Workers = [.. Workers, new(row.WorkerId, $"{row.Registration} · {row.Worker}", row.EstablishmentId)];
        }
    }
}
