using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstErgonomicFinding(Guid? Id = null, string? Hazard = null, string? Category = null,
    string? Exposure = null, byte? Probability = null, byte? Severity = null, string? Measure = null);
public sealed record SstErgonomicPresentation
{
    public string? EnvironmentColor { get; init; }
    public bool RemoveCover { get; init; }
}
public sealed record SstErgonomicInput
{
    public Guid Operation { get; init; }
    public int Version { get; init; }
    public Guid? Group { get; init; }
    public Guid? Professional { get; init; }
    public Guid? Preliminary { get; init; }
    public Guid? Template { get; init; }
    public string? Title { get; init; }
    public string? Kind { get; init; }
    public DateOnly? Day { get; init; }
    public string? Method { get; init; }
    public string? Participation { get; init; }
    public string? Conclusion { get; init; }
    public List<SstErgonomicFinding> Findings { get; init; } = [];
    public SstErgonomicPresentation? Presentation { get; init; }
}
public sealed record SstErgonomicFilter(string? Search = null, Guid? Employer = null, Guid? Site = null, Guid? Group = null, string? Kind = null,
    string? Status = null, DateOnly? From = null, DateOnly? To = null);
public sealed record SstErgonomicRow
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public string Title { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Employer { get; init; } = "";
    public string Site { get; init; } = "";
    public string Group { get; init; } = "";
    public string Professional { get; init; } = "";
    public DateOnly Day { get; init; }
    public string Status { get; init; } = "";
    public int Published { get; init; }
    public string Code => RecordCode.Format(Number, SstErgonomics.Prefix);
}
public sealed record SstErgonomicScope
{
    public Guid SiteId { get; init; }
    public Guid EmployerId { get; init; }
    public Guid GroupId { get; init; }
    public string Employer { get; init; } = "";
    public string Site { get; init; } = "";
    public string Group { get; init; } = "";
    public string Environment { get; init; } = "";
    public bool Active { get; init; }
}
public sealed record SstErgonomicPage(IReadOnlyList<SstErgonomicRow> Rows, bool HasNext, int Drafts, int Published, int Archived);
public sealed record SstErgonomicLayout(string? EnvironmentColor, int EnvironmentLine, string? CoverName, string? CoverHash);
public sealed record SstErgonomicReport(string Heading, string[] Lines, SstErgonomicFinding[] Findings)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SstErgonomicLayout? Layout { get; init; }

    public IEnumerable<ReportLine> StyledLines()
    {
        var color = ReportColor.Parse(Layout?.EnvironmentColor);
        return Lines.Select((line, index) => new ReportLine(line, index == Layout?.EnvironmentLine ? color : null));
    }
}
public sealed record SstErgonomicPreview(int Version, int Number, string Fingerprint, SstErgonomicReport Report)
{
    [JsonIgnore] public ReportCover? Cover { get; init; }
}
public sealed record SstErgonomicPublication(Guid Operation, int Version, string? Fingerprint, bool Confirmed);
public sealed record SstErgonomicRiskAction(Guid Finding, Guid? Risk, Guid Operation, int Revision);
public sealed record SstErgonomicRiskRow(Guid Finding, Guid Risk, string Code, string Hazard, bool Active, int Actions, int Open);
public sealed record SstErgonomicRiskOption(Guid Id, ushort Number, string Hazard, string Category)
{
    public string Code => RecordCode.Format(Number, "RI");
}
public sealed record SstErgonomicEdition(Guid Id, int Number, string Author, DateTimeOffset Created, Guid? ArchiveId);
public sealed record SstErgonomicDetail(SstErgonomicRow Row, SstErgonomicInput Input, SstErgonomicScope Scope, bool Active,
    IReadOnlyList<SstErgonomicEdition> Revisions, IReadOnlyList<SstErgonomicFinding> PublishedFindings, IReadOnlyList<SstErgonomicRiskRow> Risks,
    IReadOnlyList<SstErgonomicRiskOption> CompatibleRisks, bool MayPublish, string? CoverName);

public sealed class SstErgonomics(TonniDb db, Access access, AccessService audit, Product product, SstPrevention prevention, DocumentTemplates templates,
    SstArchive archive, FileVerification verifier)
{
    public const string Title = "Ergonomia e riscos psicossociais";
    public const string Prefix = "ER";
    public const string Aep = "Avaliação preliminar (AEP)";
    public const string Aet = "Análise ergonômica do trabalho (AET)";
    public const string Psychosocial = "Avaliação psicossocial";
    public const string Draft = "Rascunho";
    public const string Published = "Publicada";
    public const string Archived = "Arquivada";
    public const int MaxFindings = 30;
    public const string DefaultEnvironmentColor = "#D9EBF5";
    public static IReadOnlyList<string> Kinds { get; } = [Aep, Aet, Psychosocial];
    public static IReadOnlyList<string> Categories { get; } = ["Ergonômico", "Psicossocial"];
    public static IReadOnlyList<string> States { get; } = [Draft, Published, Archived];
    private const int Size = 25;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool Administrator => access.Unit.Administrator;
    public bool MayExport => access.Unit.Can(Permission.Reports);
    private IQueryable<T> Local<T>(DbSet<T> data) where T : class, IBranchRecord => data.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstErgonomicAssessment> Records => Local(db.SstErgonomicAssessments)
        .Where(row => Administrator || row.AuthorId == access.User.Id);
    private IQueryable<SstErgonomicRevision> Revisions(Guid record) => Local(db.SstErgonomicRevisions).Where(row => row.AssessmentId == record);

    public void Require()
    {
        if (product.Slug != "sst") throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    private IQueryable<SstErgonomicScope> Scopes => from exposureGroup in Local(db.SstGroups).AsNoTracking()
        join site in Local(db.SstEstablishments).AsNoTracking() on exposureGroup.EstablishmentId equals site.Id
        join local in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals local.Id
        join employer in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on local.ClientId equals employer.Id
        select new SstErgonomicScope { GroupId = exposureGroup.Id, SiteId = site.Id, EmployerId = local.Id, Employer = employer.Name,
            Site = site.Name, Group = exposureGroup.Name, Environment = exposureGroup.Environment, Active = exposureGroup.Active && site.Active && local.Active };

    public async Task<IReadOnlyList<SstErgonomicScope>> ScopeOptionsAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        return await Scopes.Where(row => row.Active || row.GroupId == selected).OrderBy(row => row.Employer).ThenBy(row => row.Site)
            .ThenBy(row => row.Group).ThenBy(row => row.GroupId).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstProfessionalChoice>> ProfessionalsAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        return await Local(db.SstProfessionals).AsNoTracking().Where(row => row.Active || row.Id == selected)
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new SstProfessionalChoice(row.Id, row.Name, row.ClientUnitId, row.Category, row.Credential)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstChoice>> PreliminariesAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        return await Records.AsNoTracking().Where(row => row.Active && row.Kind == Aep && row.Published > 0 || row.Id == selected)
            .OrderByDescending(row => row.Day).Select(row => new SstChoice(row.Id, row.Title, row.GroupId)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<DocumentOption>> TemplatesAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        if (!MayExport) return [];
        return await (from template in db.DocumentTemplates.AsNoTracking()
                      join revision in db.DocumentRevisions.AsNoTracking() on template.Id equals revision.TemplateId
                      where template.CompanyId == Company && revision.CompanyId == Company && template.Kind == "Relatório"
                          && (template.Active && template.Published == revision.Number || revision.Id == selected)
                      orderby revision.Name, revision.Number
                      select new DocumentOption(revision.Id, revision.Name, revision.Number, template.Active, template.Kind)).ToArrayAsync(ct);
    }

    private IQueryable<SstErgonomicRow> Rows(SstErgonomicFilter filter)
    {
        if (filter.Kind is { Length: > 0 } kind && !Kinds.Contains(kind)) throw new InvalidData("Escolha um tipo de avaliação válido.");
        if (filter.Status is { Length: > 0 } status && !States.Contains(status)) throw new InvalidData("Escolha uma situação válida.");
        if (filter.From > filter.To) throw new InvalidData("Confira a ordem das datas no período.");
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var number = RecordCode.Parse(term, Prefix);
        var rows = from record in Records.AsNoTracking()
                   join scope in Scopes on record.GroupId equals scope.GroupId
                   join person in Local(db.SstProfessionals).AsNoTracking() on record.ProfessionalId equals person.Id
                   where (!filter.Employer.HasValue || scope.EmployerId == filter.Employer) && (!filter.Site.HasValue || scope.SiteId == filter.Site)
                       && (!filter.Group.HasValue || record.GroupId == filter.Group)
                       && (filter.Kind == null || filter.Kind == "" || record.Kind == filter.Kind)
                       && (!filter.From.HasValue || record.Day >= filter.From) && (!filter.To.HasValue || record.Day <= filter.To)
                       && (term == "" || (number != null ? record.Number == number : record.Title.Contains(term) || scope.Employer.Contains(term)
                           || scope.Site.Contains(term) || scope.Group.Contains(term) || scope.Environment.Contains(term) || person.Name.Contains(term)))
                   select new SstErgonomicRow { Id = record.Id, Number = record.Number, Title = record.Title, Kind = record.Kind,
                       Employer = scope.Employer, Site = scope.Site, Group = scope.Group, Professional = person.Name, Day = record.Day,
                       Status = !record.Active ? Archived : record.Draft ? Draft : Published, Published = record.Published };
        if (!string.IsNullOrEmpty(filter.Status)) rows = rows.Where(row => row.Status == filter.Status);
        return rows.OrderByDescending(row => row.Day).ThenByDescending(row => row.Number);
    }

    public async Task<SstErgonomicPage> ListAsync(SstErgonomicFilter filter, int page, CancellationToken ct)
    {
        Require();
        var rows = Rows(filter);
        var counts = await CountsAsync(filter, ct);
        var window = await rows.Skip((Math.Clamp(page, 1, 5000) - 1) * Size).Take(Size + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.ergonomia_listar", ct);
        return new(window.Take(Size).ToArray(), window.Length > Size, counts.Draft, counts.Published, counts.Archived);
    }

    private async Task<(int Draft, int Published, int Archived)> CountsAsync(SstErgonomicFilter filter, CancellationToken ct)
    {
        var counts = await Rows(filter with { Status = null }).GroupBy(row => row.Status)
            .Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(row => row.Key, row => row.Count, ct);
        return (counts.GetValueOrDefault(Draft), counts.GetValueOrDefault(Published), counts.GetValueOrDefault(Archived));
    }

    public async Task<SstErgonomicDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var record = await FindAsync(id, ct);
        var scope = await FindScopeAsync(record.GroupId, false, ct);
        var professional = await Local(db.SstProfessionals).AsNoTracking().Where(row => row.Id == record.ProfessionalId).Select(row => row.Name).SingleAsync(ct);
        var edition = await Revisions(id).AsNoTracking().Where(row => row.Number == record.Published).Select(row => row.Snapshot).SingleOrDefaultAsync(ct);
        var published = edition is null ? [] : ReadReport(edition).Findings;
        var revisions = await (from revision in Revisions(id).AsNoTracking()
                               join source in Local(db.SstErgonomicArchiveLinks).AsNoTracking() on revision.Id equals source.RevisionId into archives
                               from source in archives.DefaultIfEmpty()
                               orderby revision.Number descending
                               select new SstErgonomicEdition(revision.Id, revision.Number, revision.Author, revision.Created,
                                   source == null ? null : source.ArchiveDocumentId)).ToArrayAsync(ct);
        var actions = prevention.VisibleActions();
        var riskLinks = await (from link in Local(db.SstErgonomicRiskLinks).AsNoTracking()
                               join risk in Local(db.SstRisks).AsNoTracking() on link.RiskId equals risk.Id
                               where link.AssessmentId == id
                               select new { link.FindingId, Risk = risk,
                                   Actions = actions.Count(row => row.RiskId == risk.Id && row.Active),
                                   Open = actions.Count(row => row.RiskId == risk.Id && row.Active && row.Status != "Concluído") }).ToArrayAsync(ct);
        var riskChoices = record.Active && !record.Draft && published.Length != 0
            ? await Local(db.SstRisks).AsNoTracking().Where(row => row.GroupId == record.GroupId && row.Active && Categories.Contains(row.Category))
                .OrderBy(row => row.Hazard).ThenBy(row => row.Number).Select(row => new SstErgonomicRiskOption(row.Id, row.Number, row.Hazard, row.Category)).ToArrayAsync(ct) : [];
        await AuditAsync(id, "sst.ergonomia_consultar", ct);
        var row = new SstErgonomicRow { Id = id, Number = record.Number, Title = record.Title, Kind = record.Kind, Employer = scope.Employer,
            Site = scope.Site, Group = scope.Group, Professional = professional, Day = record.Day, Published = record.Published,
            Status = !record.Active ? Archived : record.Draft ? Draft : Published };
        return new(row, Input(record), scope, record.Active, revisions, published,
            riskLinks.Select(item => new SstErgonomicRiskRow(item.FindingId, item.Risk.Id, RecordCode.Format(item.Risk.Number, "RI"), item.Risk.Hazard,
                item.Risk.Active, item.Actions, item.Open)).ToArray(), riskChoices,
            Administrator && MayExport && record.Active && record.Draft, record.CoverName);
    }

    public Task<Guid> SaveAsync(Guid? id, SstErgonomicInput input, CancellationToken ct) => SaveAsync(id, input, null, ct);

    public async Task<Guid> SaveAsync(Guid? id, SstErgonomicInput input, Upload? cover, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Atualize o formulário e tente novamente.");
        if (id is null && await Records.AsNoTracking().Where(row => row.AuthorId == access.User.Id && row.OperationId == input.Operation)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid existing) return existing;
        var record = id is Guid recordId ? await FindAsync(recordId, ct) : new SstErgonomicAssessment { CompanyId = Company, BranchId = Branch,
            AuthorId = access.User.Id, OperationId = input.Operation };
        if (id.HasValue && record.Version != input.Version) throw new ConcurrentEdit();
        if (!record.Active) throw new InvalidData("Restaure a avaliação antes de editar.");
        if (input.Kind is not { } kind || !Kinds.Contains(kind)) throw new InvalidData("Escolha o tipo da avaliação.");
        if (input.Day is not DateOnly day || day > SstTrainings.Today || day < new DateOnly(1900, 1, 1)) throw new InvalidData("Informe a data da avaliação, até hoje.");
        var scope = await FindScopeAsync(input.Group, true, ct);
        if (id.HasValue && (record.GroupId != scope.GroupId || record.Kind != kind)) throw new InvalidData("O grupo e o tipo são definidos no cadastro.");
        var person = await FindProfessionalAsync(input.Professional, scope.EmployerId, day, ct);
        await CheckPreliminaryAsync(input.Preliminary, scope.GroupId, kind, day, ct);
        if (input.Template != record.TemplateRevisionId && (!MayExport || input.Template is Guid model
            && !(await TemplatesAsync(null, ct)).Any(row => row.Id == model))) throw new InvalidData("Selecione um modelo de relatório publicado.");

        var findings = ValidateFindings(input.Findings, kind);
        var linked = await Local(db.SstErgonomicRiskLinks).Where(row => row.AssessmentId == record.Id).Select(row => row.FindingId).ToArrayAsync(ct);
        var previous = ReadFindings(record.Findings);
        if (linked.Any(key => !findings.Any(finding => finding.Id == key && previous.Any(old => old.Id == key && old.Category == finding.Category && old.Hazard == finding.Hazard))))
            throw new InvalidData("Preserve o nome e a categoria dos fatores que já foram vinculados ao inventário.");
        var title = CompanyService.Text(input.Title, "Título", 150);
        var method = CompanyService.Text(input.Method, "Metodologia", 2000, false);
        var participation = CompanyService.Text(input.Participation, "Participação dos trabalhadores", 1500, false);
        var conclusion = CompanyService.Text(input.Conclusion, "Conclusão", 2000, false);
        await UpdatePresentationAsync(record, kind, input.Presentation, cover, ct);
        record.GroupId = scope.GroupId;
        record.EstablishmentId = scope.SiteId;
        record.Kind = kind;
        record.Day = day;
        record.Title = title;
        record.ProfessionalId = person.Id;
        record.PreliminaryId = input.Preliminary;
        record.TemplateRevisionId = input.Template;
        record.Method = method;
        record.Participation = participation;
        record.Conclusion = conclusion;
        record.Findings = JsonSerializer.Serialize(findings);
        record.Draft = true;
        if (id.HasValue) record.Version++;
        else
        {
            var highest = await Local(db.SstErgonomicAssessments).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0;
            if (highest >= ushort.MaxValue) throw new InvalidData("A numeração desta filial foi esgotada.");
            record.Number = (ushort)(highest + 1);
            db.SstErgonomicAssessments.Add(record);
        }
        await AuditAsync(record.Id, id.HasValue ? "sst.ergonomia_editar" : "sst.ergonomia_cadastrar", ct);
        return record.Id;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var record = await FindAsync(id, ct);
        if (record.Version != version) throw new ConcurrentEdit();
        if (record.Active == active) return;
        if (active) await FindScopeAsync(record.GroupId, true, ct);
        record.Active = active;
        record.Version++;
        await AuditAsync(id, active ? "sst.ergonomia_restaurar" : "sst.ergonomia_arquivar", ct);
    }

    public async Task<SstErgonomicPreview> PreviewAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var result = await PrepareAsync(await FindAsync(id, ct), ct);
        await AuditAsync(id, "sst.ergonomia_prever", ct);
        return result;
    }

    public async Task<Guid> PublishAsync(Guid id, SstErgonomicPublication input, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        access.Require(Permission.Reports);
        if (!input.Confirmed || input.Operation == Guid.Empty) throw new InvalidData("Confira e confirme a publicação.");
        await LockAsync(ct);
        var record = await FindAsync(id, ct);
        var prior = await Revisions(id).AsNoTracking().Where(row => row.OperationId == input.Operation)
            .Select(row => new { row.Id, row.Fingerprint }).SingleOrDefaultAsync(ct);
        if (prior is not null)
        {
            if (prior.Fingerprint is not null && prior.Fingerprint != input.Fingerprint)
                throw new ConcurrentEdit("A operação já foi usada em outra revisão.");
            return prior.Id;
        }
        if (record.Version != input.Version || !record.Draft) throw new ConcurrentEdit();
        var preview = await PrepareAsync(record, ct);
        if (input.Fingerprint != preview.Fingerprint) throw new ConcurrentEdit("A avaliação ou a origem mudou. Confira uma nova prévia.");
        if (record.Method.Length == 0 || record.Participation.Length == 0 || record.Conclusion.Length == 0)
            throw new InvalidData("Registre metodologia, participação dos trabalhadores e conclusão antes de publicar.");
        var edition = new SstErgonomicRevision { CompanyId = Company, BranchId = Branch, AssessmentId = id, Number = preview.Number,
            OperationId = input.Operation, Snapshot = JsonSerializer.Serialize(preview.Report), Fingerprint = preview.Fingerprint,
            Author = access.User.Name, Created = DateTimeOffset.UtcNow };
        if (record.Kind == Aep)
        {
            var lines = DocumentLines(preview.Report, preview.Number);
            edition.PdfContent = PdfReport.CreateStyled(preview.Report.Heading, lines, preview.Cover);
            edition.WordContent = WordReport.CreateStyled(preview.Report.Heading, lines, preview.Cover);
        }
        db.SstErgonomicRevisions.Add(edition);
        record.Published = edition.Number;
        record.Draft = false;
        record.Version++;
        await AuditAsync(edition.Id, "sst.ergonomia_publicar", ct);
        return edition.Id;
    }

    public async Task<Guid> LinkRiskAsync(Guid id, SstErgonomicRiskAction input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var record = await FindAsync(id, ct);
        if (!record.Active || record.Draft || record.Published != input.Revision || input.Revision < 1) throw new ConcurrentEdit("Abra a última revisão publicada.");
        await FindScopeAsync(record.GroupId, true, ct);
        var links = Local(db.SstErgonomicRiskLinks);
        var old = await links.AsNoTracking().SingleOrDefaultAsync(row => row.AssessmentId == id && row.FindingId == input.Finding, ct);
        if (old is not null)
        {
            if (input.Risk.HasValue && input.Risk != old.RiskId) throw new ConcurrentEdit("Este fator já tem um vínculo no inventário.");
            return old.RiskId;
        }
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação de vínculo.");
        var edition = await Revisions(id).AsNoTracking().SingleAsync(row => row.Number == input.Revision, ct);
        var finding = ReadReport(edition.Snapshot).Findings.SingleOrDefault(row => row.Id == input.Finding) ?? throw new MissingRecord();
        var operation = new Guid(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Assessment = id, Finding = finding.Id })).AsSpan(0, 16));
        var riskId = input.Risk ?? await prevention.SaveAsync(SstPrevention.Risks, null, new SstPreventionInput { Source = record.GroupId,
            Operation = operation, Name = finding.Hazard, Category = finding.Category, Exposure = finding.Exposure, Control = finding.Measure,
            Probability = finding.Probability, Severity = finding.Severity }, ct);
        if (!await Local(db.SstRisks).AnyAsync(row => row.Id == riskId && row.GroupId == record.GroupId && row.Active && row.Category == finding.Category, ct))
            throw new InvalidData("Escolha um risco ativo do mesmo grupo e da mesma categoria.");
        db.SstErgonomicRiskLinks.Add(new() { CompanyId = Company, BranchId = Branch, EstablishmentId = record.EstablishmentId, GroupId = record.GroupId,
            AssessmentId = id, FindingId = input.Finding, RiskId = riskId, Revision = input.Revision });
        await AuditAsync(id, "sst.ergonomia_vincular_risco", ct);
        return riskId;
    }

    public async Task<SstErgonomicFinding> ActionSuggestionAsync(Guid id, Guid risk, CancellationToken ct)
    {
        Require();
        var record = await FindAsync(id, ct);
        if (!record.Active || record.Published == 0) throw new MissingRecord();
        var link = await Local(db.SstErgonomicRiskLinks).AsNoTracking().Where(row => row.AssessmentId == id && row.RiskId == risk)
            .OrderByDescending(row => row.Revision).ThenBy(row => row.FindingId).FirstOrDefaultAsync(ct) ?? throw new MissingRecord();
        var snapshot = await Revisions(id).AsNoTracking().Where(row => row.Number == record.Published).Select(row => row.Snapshot).SingleAsync(ct);
        var result = ReadReport(snapshot).Findings.SingleOrDefault(row => row.Id == link.FindingId) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.ergonomia_consultar", ct);
        return result;
    }

    public async Task<SstPreventionFile> ExportAsync(Guid id, int? revision, bool word, CancellationToken ct, string? fingerprint = null)
    {
        Require();
        access.Require(Permission.Reports);
        var record = await FindAsync(id, ct);
        var code = RecordCode.Format(record.Number, Prefix);
        var name = revision is null ? $"{code}-previa" : $"{code}-revisao-{revision}";
        byte[] content;
        if (revision is int number)
        {
            var issued = await Revisions(id).AsNoTracking().Where(row => row.Number == number)
                .Select(row => new { Content = word ? row.WordContent : row.PdfContent, row.Snapshot })
                .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
            content = issued.Content ?? RenderDocument(ReadReport(issued.Snapshot), revision, word, null);
        }
        else
        {
            var preview = await PrepareAsync(record, ct);
            if (fingerprint is not null && fingerprint != preview.Fingerprint)
                throw new ConcurrentEdit("A avaliação ou a origem mudou. Confira uma nova prévia.");
            content = RenderDocument(preview.Report, null, word, preview.Cover is { } cover ? cover with { Preview = true } : null);
        }
        await AuditAsync(id, "sst.ergonomia_exportar", ct);
        return word ? new(content, $"{name}.docx", WordReport.MediaType) : new(content, $"{name}.pdf");
    }

    public async Task<Guid> RegisterArchiveAsync(Guid id, int revision, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        archive.Require();
        await LockAsync(ct);
        var record = await FindAsync(id, ct);
        if (record.Kind != Aep) throw new InvalidData("O registro da revisão no Arquivo Digital está disponível para a AEP.");
        var published = await (from edition in Revisions(id).AsNoTracking()
                               join link in Local(db.SstErgonomicArchiveLinks).AsNoTracking() on edition.Id equals link.RevisionId into links
                               from link in links.DefaultIfEmpty()
                               where edition.Number == revision
                               select new { edition.Id, edition.PdfContent, edition.Snapshot, ArchiveId = link == null ? (Guid?)null : link.ArchiveDocumentId })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (published.ArchiveId is Guid previous) return previous;
        var scope = await FindScopeAsync(record.GroupId, false, ct);
        var pdf = published.PdfContent ?? RenderDocument(ReadReport(published.Snapshot), revision, false, null);
        var code = RecordCode.Format(record.Number, Prefix);
        var source = new SstErgonomicArchiveLink { CompanyId = Company, BranchId = Branch, RevisionId = published.Id,
            ArchiveDocumentId = Guid.NewGuid() };
        await using var stream = new MemoryStream(pdf, writable: false);
        return await archive.PublishErgonomicAsync(source, new(published.Id, scope.EmployerId, scope.SiteId, null,
            $"{code} · AEP institucional · Revisão {revision}", "Laudo", null, null), new($"{code}-revisao-{revision}.pdf", stream, pdf.Length), ct);
    }

    private static IEnumerable<ReportLine> DocumentLines(SstErgonomicReport report, int? revision) =>
        report.StyledLines().Prepend(new(revision is int number ? $"Revisão publicada {number}" : "Prévia para conferência"));

    private static byte[] RenderDocument(SstErgonomicReport report, int? revision, bool word, ReportCover? cover) =>
        word ? WordReport.CreateStyled(report.Heading, DocumentLines(report, revision), cover)
            : PdfReport.CreateStyled(report.Heading, DocumentLines(report, revision), cover);

    public async Task<SstPreventionFile> DashboardPdfAsync(SstErgonomicFilter filter, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var rows = await Rows(filter).ToArrayAsync(ct);
        var counts = await CountsAsync(filter, ct);
        var lines = new[] { $"{access.Unit.Company} · {access.Unit.Branch}", $"Rascunhos {counts.Draft} · Publicadas {counts.Published} · Arquivadas {counts.Archived}",
            $"Avaliações no recorte: {rows.Length}", "" }.Concat(rows.Select(row => $"{row.Code} · {row.Day:dd/MM/yyyy} · {row.Kind} · {row.Title} · {row.Employer} · {row.Site} · {row.Group} · {row.Status}"));
        await AuditAsync(Branch, "sst.ergonomia_exportar", ct);
        return new(PdfReport.Create(Title, lines), "avaliacoes-de-ergonomia.pdf");
    }

    private async Task<SstErgonomicPreview> PrepareAsync(SstErgonomicAssessment record, CancellationToken ct)
    {
        if (!record.Active) throw new InvalidData("Restaure a avaliação antes de gerar a prévia.");
        var scope = await FindScopeAsync(record.GroupId, true, ct);
        var person = await FindProfessionalAsync(record.ProfessionalId, scope.EmployerId, record.Day, ct);
        var preliminary = await CheckPreliminaryAsync(record.PreliminaryId, record.GroupId, record.Kind, record.Day, ct);
        var template = record.TemplateRevisionId is Guid templateId ? await templates.PublishedAsync(templateId, ct) ?? throw new MissingRecord() : null;
        var code = RecordCode.Format(record.Number, Prefix);
        var findings = ReadFindings(record.Findings);
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"{code} · {record.Kind}", record.Title,
            $"Empregador: {scope.Employer}", $"Estabelecimento: {scope.Site}", $"Grupo e ambiente: {scope.Group} · {scope.Environment}",
            $"Data: {record.Day:dd/MM/yyyy}", $"Responsável técnico: {person.Name} · {person.Credential}", "", "Metodologia", record.Method,
            "Participação dos trabalhadores", record.Participation, "Fatores avaliados" };
        var environmentLine = 5;
        if (preliminary is not null) lines.Insert(8, $"Avaliação preliminar de origem: {RecordCode.Format(preliminary.Number, Prefix)} · revisão {preliminary.Published}");
        if (record.Kind == Psychosocial)
        {
            var evidence = await SstQuestionnaires.EvidenceLinesAsync(db, record, ct);
            if (evidence.Length != 0) lines.InsertRange(lines.Count - 1, ["Resultados coletivos dos questionários", .. evidence, ""]);
        }
        if (findings.Length == 0) lines.Add("Nenhum fator registrado no recorte.");
        foreach (var finding in findings)
        {
            lines.Add($"{finding.Category} · {finding.Hazard}");
            lines.Add($"Exposição: {finding.Exposure}");
            lines.Add($"Classificação: {SstPrevention.RiskLevel(finding.Probability, finding.Severity) ?? "Avaliação qualitativa"}");
            if (!string.IsNullOrEmpty(finding.Measure)) lines.Add($"Ação sugerida: {finding.Measure}");
        }
        if (record.Kind == Aep) lines.AddRange(await InventoryLinesAsync(record.GroupId, ct));
        lines.AddRange(["", "Conclusão", record.Conclusion]);
        var heading = record.Kind;
        if (template is not null)
        {
            var rendered = DocumentTemplates.Render(new(template.Name, template.Heading, template.Body), new Dictionary<string, string>
            { ["segmento"] = product.Name, ["empresa"] = access.Unit.Company, ["filial"] = access.Unit.Branch, ["cliente"] = scope.Employer,
                ["ordem"] = record.Title, ["protocolo"] = code, ["conclusao"] = record.Conclusion, ["etapa"] = record.Kind, ["emissao"] = $"{record.Day:dd/MM/yyyy}" });
            heading = rendered.Heading;
            lines.InsertRange(2, [$"Modelo {template.Name} · revisão {template.Number}", rendered.Body]);
            environmentLine += 2;
        }
        ReportCover? cover = null;
        string? coverHash = null;
        if (record.CoverName is not null)
        {
            if (record.CoverJpeg is not { Length: > 0 } jpeg || record.CoverWidth is not > 0 || record.CoverHeight is not > 0)
                throw new InvalidData("Atualize a imagem da capa antes de emitir a AEP.");
            cover = new("AEP institucional", "Avaliação Ergonômica Preliminar", null, new(jpeg, record.CoverWidth.Value, record.CoverHeight.Value));
            coverHash = Convert.ToHexString(SHA256.HashData(jpeg));
        }
        var report = new SstErgonomicReport(heading, lines.ToArray(), findings)
        {
            Layout = record.EnvironmentColor is null && cover is null ? null : new(record.EnvironmentColor, environmentLine, record.CoverName, coverHash)
        };
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { record.Id, record.Version, report })));
        return new(record.Version, record.Published + 1, fingerprint, report) { Cover = cover };
    }

    private async Task<IReadOnlyList<string>> InventoryLinesAsync(Guid group, CancellationToken ct)
    {
        var risks = await Local(db.SstRisks).AsNoTracking().Where(row => row.GroupId == group && row.Active && Categories.Contains(row.Category))
            .OrderBy(row => row.Number).Select(row => new { row.Number, row.Hazard, row.Category, row.Exposure, row.Probability, row.Severity, row.MatrixBand, row.Control })
            .ToArrayAsync(ct);
        List<string> lines = ["", "Inventário ergonômico e psicossocial do grupo"];
        if (risks.Length == 0) lines.Add("Nenhum risco ergonômico ou psicossocial ativo no inventário deste grupo.");
        foreach (var risk in risks)
        {
            lines.Add($"{RecordCode.Format(risk.Number, "RI")} · {risk.Category} · {risk.Hazard}");
            if (risk.Exposure.Length > 0) lines.Add($"Exposição: {risk.Exposure}");
            if (risk.Control.Length > 0) lines.Add($"Controle: {risk.Control}");
            lines.Add($"Classificação: {SstPrevention.AssessedRiskLevel(risk.Probability, risk.Severity, risk.MatrixBand) ?? "Avaliação qualitativa"}");
        }
        return lines;
    }

    private async Task UpdatePresentationAsync(SstErgonomicAssessment record, string kind, SstErgonomicPresentation? options, Upload? cover,
        CancellationToken ct)
    {
        if (kind != Aep && (options is not null || cover is not null))
            throw new InvalidData("As opções de apresentação institucional pertencem à AEP.");
        if (cover is not null && options?.RemoveCover == true) throw new InvalidData("Escolha substituir a capa ou removê-la.");
        var color = options is null ? record.EnvironmentColor : SstReportPresentation.NormalizeColor(options.EnvironmentColor, "Cor do ambiente");
        if (cover is not null)
        {
            var file = await SstReportPresentation.ReadCoverAsync(cover, verifier, ct);
            record.CoverName = file.Name;
            record.CoverJpeg = file.Image.Jpeg;
            record.CoverWidth = file.Image.Width;
            record.CoverHeight = file.Image.Height;
        }
        else if (options?.RemoveCover == true)
        {
            record.CoverName = null;
            record.CoverJpeg = null;
            record.CoverWidth = record.CoverHeight = null;
        }
        record.EnvironmentColor = color;
    }

    private async Task<SstErgonomicAssessment?> CheckPreliminaryAsync(Guid? id, Guid group, string kind, DateOnly day, CancellationToken ct)
    {
        if (!id.HasValue) return null;
        if (kind != Aet) throw new InvalidData("Vincule uma avaliação preliminar somente à análise ergonômica.");
        return await Records.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.Kind == Aep && row.GroupId == group
            && row.Active && row.Published > 0 && row.Day <= day, ct) ?? throw new InvalidData("Escolha uma avaliação preliminar publicada do mesmo grupo e com data compatível.");
    }

    private async Task<SstProfessional> FindProfessionalAsync(Guid? id, Guid employer, DateOnly day, CancellationToken ct) => await Local(db.SstProfessionals)
        .AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.Active && (row.ClientUnitId == null || row.ClientUnitId == employer)
            && (!row.ExpiresOn.HasValue || row.ExpiresOn >= day), ct) ?? throw new InvalidData("Escolha um responsável ativo com credencial válida na data e no empregador da avaliação.");

    private async Task<SstErgonomicScope> FindScopeAsync(Guid? group, bool active, CancellationToken ct) => await Scopes
        .SingleOrDefaultAsync(row => row.GroupId == group && (!active || row.Active), ct) ?? throw new InvalidData("Escolha um grupo ativo da filial.");

    private static SstErgonomicFinding[] ValidateFindings(IReadOnlyList<SstErgonomicFinding>? input, string kind)
    {
        if (input is null || input.Count > MaxFindings) throw new InvalidData($"Registre até {MaxFindings} fatores por avaliação.");
        var findings = input.Where(row => !string.IsNullOrWhiteSpace(row.Hazard) || !string.IsNullOrWhiteSpace(row.Exposure)
            || !string.IsNullOrWhiteSpace(row.Measure) || row.Probability.HasValue || row.Severity.HasValue).Select(row =>
        {
            var category = row.Category;
            if (category is null || !Categories.Contains(category) || kind == Psychosocial && category != "Psicossocial")
                throw new InvalidData("Escolha uma categoria compatível com o tipo da avaliação.");
            if (row.Probability.HasValue != row.Severity.HasValue || row.Probability is < 1 or > 3 || row.Severity is < 1 or > 3)
                throw new InvalidData("Informe a probabilidade e a gravidade juntas ou deixe ambas vazias.");
            return row with { Id = row.Id.GetValueOrDefault() == Guid.Empty ? Guid.NewGuid() : row.Id, Hazard = CompanyService.Text(row.Hazard, "Fator", 150),
                Exposure = CompanyService.Text(row.Exposure, "Exposição", 1000), Measure = CompanyService.Text(row.Measure, "Ação sugerida", 1500, false) };
        }).ToArray();
        if (findings.GroupBy(row => row.Id).Any(group => group.Count() > 1)
            || findings.GroupBy(row => $"{row.Category}/{row.Hazard}", StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new InvalidData("Registre cada fator uma única vez por categoria.");
        return findings;
    }

    private async Task<SstErgonomicAssessment> FindAsync(Guid id, CancellationToken ct) =>
        await Records.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private static SstErgonomicInput Input(SstErgonomicAssessment item) => new() { Version = item.Version, Group = item.GroupId, Professional = item.ProfessionalId,
        Preliminary = item.PreliminaryId, Template = item.TemplateRevisionId, Title = item.Title, Kind = item.Kind, Day = item.Day, Method = item.Method,
        Participation = item.Participation, Conclusion = item.Conclusion, Findings = ReadFindings(item.Findings).ToList(),
        Presentation = item.Kind == Aep ? new() { EnvironmentColor = item.EnvironmentColor } : null };
    private static SstErgonomicFinding[] ReadFindings(string value) => JsonSerializer.Deserialize<SstErgonomicFinding[]>(value) ?? [];
    private static SstErgonomicReport ReadReport(string value) => JsonSerializer.Deserialize<SstErgonomicReport>(value) ?? throw new MissingRecord();
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
