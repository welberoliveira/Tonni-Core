using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstRiskObservationFormModel(SstRiskObservations service, SstAgenda agenda, SstStructure structure) : SstRiskObservationPage
{
    [BindProperty] public SstRiskObservationInput Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "origem")] public string? Origin { get; set; }
    [BindProperty(SupportsGet = true, Name = "registroOrigem")] public Guid? OriginId { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? Return { get; set; }
    public SstRiskObservationView? Detail { get; private set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstChoice> Risks { get; private set; } = [];
    public Guid? OriginSite { get; private set; }
    public bool FixSite => Detail is not null || OriginSite.HasValue;
    public bool FixWorker => Origin == "trabalhador" && OriginSite.HasValue;
    public bool FixRisk => Origin == "risco" && OriginSite.HasValue;
    private string? OriginPath { get; set; }
    public string Back => Detail is { } saved ? Address($"/{saved.Record.Id:D}") : OriginPath ?? Address();
    public string FormPath => Detail is { } saved ? Address($"/{saved.Record.Id:D}/editar") : QueryHelpers.AddQueryString(
        Address("/novo"), new Dictionary<string, string?> { ["origem"] = Origin, ["registroOrigem"] = OriginId?.ToString("D"), ["voltar"] = OriginPath });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o contexto de cadastro do informe.");
        await LoadAsync(id, ct);
        var operation = Guid.NewGuid();
        Input = Detail?.Input(operation) ?? OriginInput(new()
        {
            Operation = operation, Day = SstTrainings.Today,
            Site = Sites.Any(row => row.Id == Site) ? Site : null,
            Worker = Workers.Any(row => row.Id == FilterId(Worker) && row.Establishment == Site) ? FilterId(Worker) : null,
            Risk = Risks.Any(row => row.Id == FilterId(Risk) && row.Establishment == Site) ? FilterId(Risk) : null,
            Type = Kind is not null && SstRiskObservations.Types.Contains(Kind) ? Kind : null
        });
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do informe.");
            Input = OriginInput(Input);
            var saved = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Informe atualizado." : "Informe cadastrado.";
            return LocalRedirect(OriginPath ?? Address($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require();
        if (id.HasValue && (Origin is not null || OriginId.HasValue)) throw new MissingRecord();
        if (id is Guid key)
        {
            Detail = await service.ReadAsync(key, ct);
            if (!service.MayEdit(Detail)) throw new AccessDenied();
        }
        Sites = await agenda.SitesAsync(id is null, ct);
        Risks = await service.RiskChoicesAsync(true, Detail?.Record.RiskId, ct);
        Workers = await structure.WorkerChoicesAsync(null, ct);
        if (Detail is { } row)
        {
            Sites = Sites.Where(site => site.Id == row.Record.EstablishmentId).ToArray();
            if (row.Record.WorkerId is Guid worker && !Workers.Any(item => item.Id == worker))
                Workers = [..Workers, new(worker, row.Worker ?? "Trabalhador arquivado", row.Record.EstablishmentId)];
        }
        if (Origin is null && OriginId is null) return;
        if (OriginId is not Guid source) throw new MissingRecord();
        string sourcePath;
        switch (Origin)
        {
            case "estabelecimento":
                OriginSite = source;
                sourcePath = "empregadores";
                break;
            case "trabalhador":
                OriginSite = Workers.SingleOrDefault(person => person.Id == source)?.Establishment;
                sourcePath = "trabalhadores";
                break;
            case "risco":
                OriginSite = Risks.SingleOrDefault(risk => risk.Id == source)?.Establishment;
                sourcePath = "inventario-riscos";
                break;
            default: throw new MissingRecord();
        }
        if (OriginSite is null || !Sites.Any(site => site.Id == OriginSite)) throw new MissingRecord();
        var expected = $"{Request.PathBase}/{sourcePath}/{source:D}";
        var local = LocalReturn(Return, $"/{sourcePath}");
        OriginPath = local is not null && local.Split('?', 2)[0] == expected ? local : expected;
        Sites = Sites.Where(site => site.Id == OriginSite).ToArray();
    }

    private SstRiskObservationInput OriginInput(SstRiskObservationInput input) => input with
    {
        Site = OriginSite ?? input.Site,
        Worker = FixWorker ? OriginId : input.Worker,
        Risk = FixRisk ? OriginId : input.Risk
    };
}
