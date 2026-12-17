using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstArchiveFormModel(SstArchive archive, SstRelationships relationships, SstAgenda agenda, SstStructure structure) : SstArchivePageModel
{
    [BindProperty] public SstArchiveInput Input { get; set; } = new(Guid.Empty, null, null, null, null, null, null, null);
    [BindProperty] public IFormFile? Document { get; set; }
    [BindProperty(SupportsGet = true, Name = "fichaEpi")] public Guid? HistoricalWorker { get; set; }
    [BindProperty(SupportsGet = true, Name = "origemCipa")] public Guid? SourceCipa { get; set; }
    [BindProperty(SupportsGet = true, Name = "origemTerceiro")] public Guid? SourceThirdParty { get; set; }
    public SstArchiveDetail? Detail { get; private set; }
    public IReadOnlyList<SstEmployerChoice> Employers { get; private set; } = [];
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstArchiveCipaChoice> Cipas { get; private set; } = [];
    public IReadOnlyList<SstChoice> ThirdParties { get; private set; } = [];
    public IReadOnlyList<string> Categories => archive.Categories
        .Where(category => !(SourceCipa.HasValue || SourceThirdParty.HasValue || Detail?.Record.ThirdPartyId is not null)
            || category != SstArchive.HistoricalPpe)
        .Where(category => Detail is null || (Detail.Record.Category == SstArchive.Financial) == (category == SstArchive.Financial)).ToArray();
    public bool CanUseClinical => archive.CanUseClinical;
    public bool Historical => HistoricalWorker.HasValue || Detail?.Record.Category == SstArchive.HistoricalPpe;
    public bool FixedContext => HistoricalWorker.HasValue || SourceCipa.HasValue || SourceThirdParty.HasValue || Detail is not null;
    public string Back => Detail is { } saved ? Link($"/{saved.Record.Id:D}")
        : HistoricalWorker is Guid worker ? WorkerPath(worker) : SourceCipa is Guid cycle ? CyclePath(cycle)
        : SourceThirdParty is Guid party ? $"{Request.PathBase}/terceiros/{party:D}" : Link();
    public string FormAddress => Detail is { } saved ? Link($"/{saved.Record.Id:D}/editar") : HistoricalWorker is Guid worker
        ? QueryHelpers.AddQueryString(Link("/novo"), "fichaEpi", worker.ToString("D")) : SourceCipa is Guid cycle
        ? QueryHelpers.AddQueryString(Link("/novo"), "origemCipa", cycle.ToString("D")) : SourceThirdParty is Guid party
        ? QueryHelpers.AddQueryString(Link("/novo"), "origemTerceiro", party.ToString("D")) : Link("/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o contexto do documento.");
        await LoadAsync(id, ct);
        if (HistoricalWorker.HasValue)
        {
            Input = FixedPpeInput(Input with { Operation = Guid.NewGuid() });
            return Page();
        }
        if (SourceCipa.HasValue)
        {
            Input = FixedCipaInput(Input with { Operation = Guid.NewGuid() });
            return Page();
        }
        if (SourceThirdParty.HasValue)
        {
            Input = FixedThirdPartyInput(Input with { Operation = Guid.NewGuid() });
            return Page();
        }
        var sourceParty = ThirdParties.SingleOrDefault(row => row.Id == ThirdParty && (Employer == null || row.Employer == Employer));
        var sourceCycle = Cipas.SingleOrDefault(row => row.Id == Cipa && (Employer == null || row.Employer == Employer)
            && (Site == null || row.Site == Site));
        var sourceSite = Sites.SingleOrDefault(row => row.Id == Site && (Employer == null || row.EmployerId == Employer));
        var employer = sourceParty?.Employer ?? sourceCycle?.Employer ?? sourceSite?.EmployerId ?? (Employers.Any(row => row.Id == Employer) ? Employer : null);
        var site = sourceParty is null ? sourceCycle?.Site ?? sourceSite?.Id : null;
        var worker = sourceCycle is null && Workers.Any(row => row.Id == Worker && row.Establishment == site) ? Worker : null;
        var operation = Guid.NewGuid();
        Input = Detail?.Record.Input(operation) ?? Input with { Operation = operation, Employer = employer, Site = site, Worker = worker,
            Cipa = sourceParty is null ? sourceCycle?.Id : null, ThirdParty = sourceParty?.Id,
            Category = Category is { } kind && Categories.Contains(kind) ? kind : null };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        archive.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do documento.");
            if (HistoricalWorker.HasValue || SourceCipa.HasValue || SourceThirdParty.HasValue)
            {
                await LoadAsync(id, ct);
                Input = HistoricalWorker.HasValue ? FixedPpeInput(Input) : SourceCipa.HasValue ? FixedCipaInput(Input) : FixedThirdPartyInput(Input);
            }
            await using var stream = Document?.OpenReadStream();
            var upload = Document is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var saved = await archive.SaveAsync(id, Input, upload, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Revisão registrada." : "Documento cadastrado.";
            if (HistoricalWorker is Guid worker) return LocalRedirect(WorkerPath(worker));
            if (SourceCipa is Guid cycle) return LocalRedirect(CyclePath(cycle));
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        archive.Require();
        var sources = new[] { HistoricalWorker, SourceCipa, SourceThirdParty }.Count(source => source.HasValue);
        if (sources > 1 || id.HasValue && sources > 0)
            throw new MissingRecord();
        if (HistoricalWorker is Guid workerId)
        {
            var target = await archive.PpeTargetAsync(workerId, ct);
            Employers = [new(target.Site.EmployerId, target.Site.Employer)];
            Sites = [target.Site];
            Workers = [target.Worker];
            return;
        }
        if (id.HasValue)
        {
            Detail = await archive.DetailAsync(id.Value, ct);
            if (!Detail.CanEdit) throw new AccessDenied();
            var saved = Detail.Record;
            Employers = [new(saved.EmployerId, saved.Employer)];
            if (saved.SiteId is Guid site) Sites = [new(site, saved.EmployerId, saved.Employer, saved.Establishment)];
            if (saved.WorkerId is Guid worker) Workers = [new(worker, saved.Worker, saved.SiteId)];
            if (saved.CipaId is Guid cycle) Cipas = await archive.CipaChoicesAsync(false, ct, cycle);
            if (saved.ThirdPartyId is Guid party) ThirdParties = [new(party, saved.ThirdPartyName!) { Employer = saved.EmployerId }];
            return;
        }
        if (SourceThirdParty is Guid sourceParty)
        {
            ThirdParties = await structure.ThirdPartyOptionsAsync(null, false, ct, sourceParty);
            var party = ThirdParties.SingleOrDefault() ?? throw new MissingRecord();
            Employers = (await relationships.EmployersAsync(true, ct)).Where(employer => employer.Id == party.Employer).ToArray();
            return;
        }
        if (SourceCipa is Guid source)
        {
            Cipas = await archive.CipaChoicesAsync(true, ct, source);
            var cycle = Cipas.SingleOrDefault() ?? throw new MissingRecord();
            Employers = [new(cycle.Employer, cycle.EmployerName)];
            Sites = [new(cycle.Site, cycle.Employer, cycle.EmployerName, cycle.SiteName)];
            return;
        }
        Employers = await relationships.EmployersAsync(true, ct);
        Sites = await agenda.SitesAsync(true, ct);
        Workers = await structure.WorkerChoicesAsync(null, ct);
        Cipas = await archive.CipaChoicesAsync(true, ct);
        ThirdParties = await structure.ThirdPartyOptionsAsync(null, false, ct);
    }

    private string WorkerPath(Guid worker) => $"{Request.PathBase}/trabalhadores/{worker:D}";
    private string CyclePath(Guid cycle) => $"{Request.PathBase}/cipa/{cycle:D}";

    private SstArchiveInput FixedPpeInput(SstArchiveInput input) => input with
    {
        Employer = Employers.Single().Id, Site = Sites.Single().Id, Worker = Workers.Single().Id,
        Category = SstArchive.HistoricalPpe, Cipa = null, ThirdParty = null
    };

    private SstArchiveInput FixedCipaInput(SstArchiveInput input)
    {
        var cycle = Cipas.Single();
        return input with { Employer = cycle.Employer, Site = cycle.Site, Worker = null, Cipa = cycle.Id, ThirdParty = null };
    }

    private SstArchiveInput FixedThirdPartyInput(SstArchiveInput input)
    {
        var party = ThirdParties.Single();
        return input with { Employer = party.Employer, Site = null, Worker = null, Cipa = null, ThirdParty = party.Id };
    }
}
