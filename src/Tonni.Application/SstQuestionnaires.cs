using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstQuestionnaireDraft(Guid Operation, int Version, Guid? Assessment, string? Title, DateOnly? Deadline, int Minimum, string[]? Questions,
    int[]? Weights = null);
public sealed record SstQuestionnaireStatus(int Version, string? Status);
public sealed record SstQuestionnaireBatch(Guid Operation, int Version, int Quantity);
public sealed record SstQuestionnaireEvidence(int Version, int AssessmentVersion, bool Include);
public sealed record SstQuestionnaireSelection(Guid Id, int Version);
public sealed record SstQuestionnaireReport(SstQuestionnaireRow Survey, SstQuestionnaireResult[] Results);
public sealed record SstQuestionnaireClimateFilter(Guid? Assessment = null, Guid? Site = null, Guid? Employer = null, Guid? Group = null, string? Period = null);
public sealed record SstQuestionnaireClimateReport(DateOnly From, DateOnly To, IReadOnlyList<SstQuestionnaireReport> Surveys)
{
    public int WithResults => Surveys.Count(survey => survey.Results.Any(result => result.IsDisclosed));
    public int EligibleQuestions => Surveys.Sum(survey => survey.Results.Count(result => result.IsDisclosed));
}
public sealed record SstQuestionnaireAssessment(Guid Id, ushort Number, string Title, Guid SiteId, string Site, string Employer)
{
    public Guid EmployerId { get; init; }
    public Guid GroupId { get; init; }
    public string Group { get; init; } = "";
}
public sealed record SstQuestionnaireRow(Guid Id, ushort Number, Guid Assessment, string AssessmentTitle, Guid SiteId, string Site,
    string Employer, string Title, DateOnly Deadline, string Status, bool InReport, int Responses, int Version)
{
    public string Code => RecordCode.Format(Number, "PQ");
    public string Group { get; init; } = "";
    public DateTimeOffset? OpenedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
}
public sealed record SstQuestionnaireResult(string Question, IReadOnlyList<int>? Counts, decimal? Score = null)
{
    public string Kind { get; init; } = SstQuestionnaires.Scale;
    public string? Category { get; init; }
    public string? Severity { get; init; }
    public IReadOnlyList<string> OptionLabels { get; init; } = SstQuestionnaires.Choices;
    public int? ReviewedCount { get; init; }
    public bool IsDisclosed => Counts is not null || ReviewedCount.HasValue;
    public IEnumerable<string> Distribution() => ReviewedCount is int reviewed ? [$"{reviewed} respostas revisadas"]
        : Counts is null ? [] : OptionLabels.Zip(Counts, (label, count) => $"{label} {count}");
}
public sealed record SstQuestionnaireDetail(SstQuestionnaireRow Row, int Minimum, int Issued, IReadOnlyList<string> Questions,
    IReadOnlyList<SstQuestionnaireResult> Results, bool MayInclude, int AssessmentVersion, IReadOnlyList<SstQuestionnaireBatchRow> Batches)
{
    public IReadOnlyList<int> Weights { get; init; } = SstQuestionnaires.DefaultWeights;
    public bool HasQuestionRules { get; init; }
    public bool HasTextQuestions { get; init; }
}
public sealed record SstQuestionnaireBatchRow(Guid Operation, int Quantity, int Unused);
public sealed record SstQuestionnairePage(IReadOnlyList<SstQuestionnaireRow> Rows, bool HasNext);

public sealed partial class SstQuestionnaires(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection)
{
    public const string Title = "Questionários psicossociais";
    public const string Path = "/psicossocial/questionarios";
    public const string ClimatePath = Path + "/relatorios";
    public const string ClimateTitle = "Relatório de clima organizacional";
    public const string AnswerPath = "/responder-questionario";
    public const string Draft = "Rascunho";
    public const string Open = "Em coleta";
    public const string Closed = "Encerrado";
    public const string Canceled = "Cancelado";
    public const int PageSize = 25;
    public const int MinResponses = 5;
    public const int MaxQuestions = 20;
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Open, Closed, Canceled];
    public static IReadOnlyList<string> Choices { get; } = ["Nunca", "Raramente", "Às vezes", "Frequentemente", "Sempre", Abstain];
    public static IReadOnlyList<int> DefaultWeights { get; } = Array.AsReadOnly(new[] { 0, 1, 2, 3, 4 });
    public static IReadOnlyList<(string Value, string Label)> ClimatePeriods { get; } =
        [("30", "Últimos 30 dias"), ("60", "Últimos 60 dias"), ("90", "Últimos 90 dias"), ("ano", "Último ano")];
    private const int MaxClimateSurveys = 100;
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord => rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstQuestionnaire> Surveys => Local(db.SstQuestionnaires);
    private IQueryable<SstErgonomicAssessment> Assessments => Local(db.SstErgonomicAssessments).Where(row => row.Kind == SstErgonomics.Psychosocial);
    private IQueryable<SstQuestionnairePass> Passes(Guid survey) => Local(db.SstQuestionnairePasses).Where(row => row.QuestionnaireId == survey);
    private IQueryable<SurveyRow> Rows =>
        from item in Surveys.AsNoTracking()
        join assessment in Assessments.AsNoTracking() on item.AssessmentId equals assessment.Id
        join site in Local(db.SstEstablishments).AsNoTracking() on item.EstablishmentId equals site.Id
        join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
        join exposureGroup in Local(db.SstGroups).AsNoTracking() on item.GroupId equals exposureGroup.Id
        join employer in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on unit.ClientId equals employer.Id
        select new SurveyRow { Item = item, Assessment = assessment, Site = site.Name, EmployerId = unit.Id, Employer = employer.Name, Group = exposureGroup.Name };

    private sealed class SurveyRow
    {
        public required SstQuestionnaire Item { get; init; }
        public required SstErgonomicAssessment Assessment { get; init; }
        public required string Site { get; init; }
        public Guid EmployerId { get; init; }
        public required string Employer { get; init; }
        public required string Group { get; init; }

        public SstQuestionnaireRow Display() => new(Item.Id, Item.Number, Item.AssessmentId, Assessment.Title, Item.EstablishmentId, Site, Employer,
            Item.Title, Item.Deadline, Item.Status, Item.InReport, Item.Responses, Item.Version)
            { Group = Group, OpenedAt = Item.OpenedAt, EndedAt = Item.EndedAt };
    }

    public static bool CanUse(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Reports);

    public void Require()
    {
        if (product.Slug != "sst") throw new MissingRecord();
        if (!CanUse(access.Unit)) throw new AccessDenied();
    }

    public async Task<SstQuestionnairePage> ListAsync(string? search, Guid? assessment, Guid? site, string? status, int page, CancellationToken ct,
        Guid? employer = null, Guid? group = null)
    {
        Require();
        if (status is { Length: > 0 } && !Statuses.Contains(status)) throw new InvalidData("Escolha uma situação de coleta.");
        var term = CompanyService.Text(search, "Busca", 150, false);
        var number = RecordCode.Parse(term, "PQ");
        var query = Rows.Where(row => (!assessment.HasValue || row.Item.AssessmentId == assessment) && (!site.HasValue || row.Item.EstablishmentId == site)
            && (!employer.HasValue || row.EmployerId == employer) && (!group.HasValue || row.Item.GroupId == group)
            && (string.IsNullOrEmpty(status) || row.Item.Status == status));
        if (term.Length > 0) query = query.Where(row => row.Item.Number == number || row.Item.Title.Contains(term) || row.Assessment.Title.Contains(term)
            || row.Site.Contains(term) || row.Employer.Contains(term));
        var rows = await query.OrderByDescending(row => row.Item.Number).Skip((Math.Clamp(page, 1, 5000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        await LogAsync(Branch, "sst.psicossocial_listar", ct);
        return new(rows.Take(PageSize).Select(row => row.Display()).ToArray(), rows.Length > PageSize);
    }

    public async Task<SstQuestionnaireAssessment[]> AssessmentOptionsAsync(bool draftsOnly, CancellationToken ct)
    {
        Require();
        return await (from assessment in Assessments.AsNoTracking()
                      join site in Local(db.SstEstablishments).AsNoTracking() on assessment.EstablishmentId equals site.Id
                      join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
                      join exposureGroup in Local(db.SstGroups).AsNoTracking() on assessment.GroupId equals exposureGroup.Id
                      join employer in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on unit.ClientId equals employer.Id
                      where !draftsOnly || assessment.Active && assessment.Draft && site.Active && unit.Active && exposureGroup.Active
                      orderby employer.Name, site.Name, assessment.Title, assessment.Id
                      select new SstQuestionnaireAssessment(assessment.Id, assessment.Number, assessment.Title, site.Id, site.Name, employer.Name)
                          { EmployerId = unit.Id, GroupId = exposureGroup.Id, Group = exposureGroup.Name }).ToArrayAsync(ct);
    }

    public async Task<SstQuestionnaireDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var record = await Rows.SingleOrDefaultAsync(row => row.Item.Id == id, ct) ?? throw new MissingRecord();
        var item = record.Item;
        var totals = await TextTotalsAsync(db, Company, Branch, [item], ct);
        var results = ResultsFor(item, totals[id]);
        var batches = await Passes(id).AsNoTracking().GroupBy(row => row.Batch).Select(rows => new SstQuestionnaireBatchRow(rows.Key,
            rows.Count(), rows.Count(row => !row.Used && row.ProtectedCode != null))).ToArrayAsync(ct);
        await LogAsync(id, "sst.psicossocial_consultar", ct);
        return new(record.Display(), item.Minimum, item.Issued, QuestionsOf(item), results,
            record.Assessment.Active && record.Assessment.Draft && results.Any(row => row.IsDisclosed), record.Assessment.Version, batches)
            { Weights = WeightsOf(item), HasQuestionRules = item.QuestionRules is not null,
                HasTextQuestions = QuestionRulesOf(item).Any(rule => rule.Kind == Descriptive) };
    }

    public async Task<Guid> SaveAsync(Guid? id, SstQuestionnaireDraft input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Atualize o formulário antes de salvar.");
        if (id is null && await Surveys.AsNoTracking().Where(row => row.OperationId == input.Operation).Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct) is Guid saved) return saved;
        var row = id is Guid existing ? await FindAsync(existing, ct) : new SstQuestionnaire { CompanyId = Company, BranchId = Branch,
            OperationId = input.Operation, Status = Draft };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Status != Draft || id.HasValue && input.Assessment != row.AssessmentId) throw new InvalidData("Edite apenas rascunhos da mesma avaliação.");
        var assessment = await Assessments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == input.Assessment && item.Active && item.Draft, ct)
            ?? throw new InvalidData("Escolha uma avaliação psicossocial em rascunho desta filial.");
        await CheckSiteAsync(assessment, ct);
        var title = CompanyService.Text(input.Title, "Título", 150);
        var questions = ValidateQuestions(input.Questions);
        if (input.Deadline is not DateOnly date || date < SstTrainings.Today || date > SstTrainings.Today.AddYears(1))
            throw new InvalidData("Informe o fim da coleta entre hoje e um ano à frente.");
        if (input.Minimum is < MinResponses or > 100) throw new InvalidData("Informe um mínimo de 5 a 100 respostas.");
        if (input.Weights is { } weights)
        {
            if (weights.Length != DefaultWeights.Count || weights.Any(weight => weight is < 0 or > 10))
                throw new InvalidData("Informe um peso inteiro de 0 a 10 para cada uma das cinco opções de frequência.");
            row.Weights = JsonSerializer.Serialize(weights);
        }
        if (id.HasValue) row.Version++;
        else
        {
            var next = await Surveys.Select(item => (int?)item.Number).MaxAsync(ct) ?? 0;
            if (next >= ushort.MaxValue) throw new InvalidData("A numeração desta filial foi esgotada.");
            row.Number = (ushort)(next + 1);
            db.SstQuestionnaires.Add(row);
        }
        row.AssessmentId = assessment.Id;
        row.EstablishmentId = assessment.EstablishmentId;
        row.GroupId = assessment.GroupId;
        row.Title = title;
        row.Deadline = date;
        row.Minimum = input.Minimum;
        row.Questions = JsonSerializer.Serialize(questions);
        RetainQuestionRules(row, questions);
        ResetCounts(row);
        await LogAsync(row.Id, id.HasValue ? "sst.psicossocial_editar" : "sst.psicossocial_cadastrar", ct);
        return row.Id;
    }

    public async Task ChangeStatusAsync(Guid id, SstQuestionnaireStatus input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Status == input.Status) return;
        if (row.Version != input.Version) throw new ConcurrentEdit();
        var action = (row.Status, input.Status) switch
        {
            (Draft, Open) => "sst.psicossocial_publicar",
            (Open, Closed) => "sst.psicossocial_encerrar",
            (Draft or Open, Canceled) => "sst.psicossocial_cancelar",
            _ => throw new InvalidData("A coleta não pode passar para essa situação.")
        };
        if (input.Status == Open)
        {
            if (row.Deadline < SstTrainings.Today) throw new InvalidData("Atualize o fim da coleta antes de publicar.");
            var assessment = await Assessments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == row.AssessmentId && item.Active && item.Draft, ct)
                ?? throw new InvalidData("A avaliação vinculada precisa estar em rascunho.");
            await CheckSiteAsync(assessment, ct);
            row.OpenedAt = DateTimeOffset.UtcNow;
            row.Status = Open;
            row.Version++;
            await LogAsync(id, action, ct);
        }
        else await FinishAsync([row], input.Status!, action, ct);
    }

    public async Task CloseSelectedAsync(SstQuestionnaireSelection[]? selection, CancellationToken ct)
    {
        Require();
        var ids = SelectedIds(selection?.Select(row => row.Id).ToArray());
        await LockAsync(ct);
        var surveys = await Surveys.Where(row => ids.Contains(row.Id)).ToArrayAsync(ct);
        if (surveys.Length != ids.Length) throw new MissingRecord();
        var versions = selection!.ToDictionary(row => row.Id, row => row.Version);
        var close = surveys.Where(row => row.Status != Closed).ToArray();
        if (close.Any(row => row.Version != versions[row.Id])) throw new ConcurrentEdit();
        if (close.Any(row => row.Status != Open)) throw new InvalidData("Selecione apenas coletas abertas para encerrar.");
        if (close.Length > 0) await FinishAsync(close, Closed, "sst.psicossocial_encerrar", ct);
    }

    private async Task FinishAsync(SstQuestionnaire[] surveys, string status, string action, CancellationToken ct)
    {
        var ids = surveys.Select(row => row.Id).ToArray();
        await Local(db.SstQuestionnairePasses).Where(pass => ids.Contains(pass.QuestionnaireId) && pass.ProtectedCode != null)
            .ExecuteUpdateAsync(update => update.SetProperty(pass => pass.ProtectedCode, (string?)null), ct);
        if (status == Canceled)
            await Texts.Where(text => ids.Contains(text.QuestionnaireId)).ExecuteDeleteAsync(ct);
        var ended = DateTimeOffset.UtcNow;
        foreach (var row in surveys)
        {
            row.Status = status;
            row.EndedAt = ended;
            row.Version++;
            audit.Log(row.Id, action);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<string[]> IssueAsync(Guid id, SstQuestionnaireBatch input, CancellationToken ct)
    {
        Require();
        if (input.Operation == Guid.Empty || input.Quantity is < 1 or > 100) throw new InvalidData("Informe entre 1 e 100 códigos por lote.");
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        await RequireOpenAsync(row, ct);
        var batch = Passes(id).Where(item => item.Batch == input.Operation);
        if (await batch.AnyAsync(ct))
        {
            var previous = await ReadCodesAsync(row, input.Operation, ct);
            await LogAsync(id, "sst.psicossocial_baixar_codigos", ct);
            return previous;
        }
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Issued + input.Quantity > 10_000) throw new InvalidData("O questionário atingiu o limite de 10.000 códigos.");
        var codes = new string[input.Quantity];
        var protector = CodeProtector(protection, id, input.Operation);
        for (var index = 0; index < codes.Length; index++)
        {
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            db.SstQuestionnairePasses.Add(new() { CompanyId = Company, BranchId = Branch, QuestionnaireId = id, Batch = input.Operation,
                TokenHash = TokenHash(code), ProtectedCode = protector.Protect(code) });
            codes[index] = code;
        }
        row.Issued += input.Quantity;
        row.Version++;
        await LogAsync(id, "sst.psicossocial_codigos", ct);
        return codes.Order(StringComparer.Ordinal).ToArray();
    }

    public async Task<string[]> DownloadCodesAsync(Guid id, Guid batch, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        await RequireOpenAsync(row, ct);
        var codes = await ReadCodesAsync(row, batch, ct);
        await LogAsync(id, "sst.psicossocial_baixar_codigos", ct);
        return codes;
    }

    private async Task<string[]> ReadCodesAsync(SstQuestionnaire survey, Guid batch, CancellationToken ct)
    {
        var records = await Passes(survey.Id).AsNoTracking().Where(row => row.Batch == batch).OrderBy(row => row.Id)
            .Select(row => row.ProtectedCode).ToArrayAsync(ct);
        if (records.Length == 0) throw new MissingRecord();
        try { return records.OfType<string>().Select(CodeProtector(protection, survey.Id, batch).Unprotect).Order(StringComparer.Ordinal).ToArray(); }
        catch (CryptographicException) { throw new ExternalUnavailable("Os códigos do lote exigem as chaves originais de SST."); }
    }

    public async Task SetEvidenceAsync(Guid id, SstQuestionnaireEvidence input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.InReport == input.Include) return;
        var assessment = await Assessments.SingleAsync(item => item.Id == row.AssessmentId, ct);
        if (row.Version != input.Version || assessment.Version != input.AssessmentVersion) throw new ConcurrentEdit();
        var totals = await TextTotalsAsync(db, Company, Branch, [row], ct);
        if (!assessment.Active || !assessment.Draft || !ResultsFor(row, totals[id]).Any(item => item.IsDisclosed))
            throw new InvalidData("Use os resultados disponíveis de uma coleta encerrada em uma avaliação em rascunho.");
        row.InReport = input.Include;
        row.Version++;
        assessment.Version++;
        await LogAsync(id, input.Include ? "sst.psicossocial_vincular" : "sst.psicossocial_desvincular", ct);
    }

    public async Task<SstQuestionnaireResult[]> ExportAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, ct);
        var totals = await TextTotalsAsync(db, Company, Branch, [row], ct);
        var results = ResultsFor(row, totals[id]);
        if (!results.Any(item => item.IsDisclosed)) throw new InvalidData("Ainda não há resultados coletivos disponíveis.");
        await LogAsync(id, "sst.psicossocial_exportar", ct);
        return results;
    }

    public async Task<SstQuestionnaireReport[]> ExportSelectedAsync(Guid[]? selection, CancellationToken ct)
    {
        Require();
        var ids = SelectedIds(selection);
        var records = await Rows.Where(row => ids.Contains(row.Item.Id)).OrderBy(row => row.Item.Number).ToArrayAsync(ct);
        if (records.Length != ids.Length) throw new MissingRecord();
        var totals = await TextTotalsAsync(db, Company, Branch, records.Select(row => row.Item), ct);
        var reports = records.Select(row => new SstQuestionnaireReport(row.Display(), ResultsFor(row.Item, totals[row.Item.Id]))).ToArray();
        if (!reports.Any(report => report.Results.Any(result => result.IsDisclosed)))
            throw new InvalidData("A seleção ainda não tem resultados coletivos disponíveis.");
        foreach (var record in records) audit.Log(record.Item.Id, "sst.psicossocial_exportar");
        await db.SaveChangesAsync(ct);
        return reports;
    }

    public async Task<SstQuestionnaireClimateReport> ClimateReportAsync(SstQuestionnaireClimateFilter filter, bool export, CancellationToken ct)
    {
        Require();
        var to = SstTrainings.Today;
        var from = filter.Period switch
        {
            null or "" or "30" => to.AddDays(-29),
            "60" => to.AddDays(-59),
            "90" => to.AddDays(-89),
            "ano" => to.AddYears(-1).AddDays(1),
            _ => throw new InvalidData("Escolha um período válido para o relatório.")
        };
        var start = UtcStart(from);
        var end = UtcStart(to.AddDays(1));
        var records = await Rows.Where(row => row.Item.Status == Closed && row.Item.EndedAt >= start && row.Item.EndedAt < end
            && (!filter.Assessment.HasValue || row.Item.AssessmentId == filter.Assessment)
            && (!filter.Site.HasValue || row.Item.EstablishmentId == filter.Site)
            && (!filter.Employer.HasValue || row.EmployerId == filter.Employer)
            && (!filter.Group.HasValue || row.Item.GroupId == filter.Group))
            .OrderByDescending(row => row.Item.EndedAt).ThenByDescending(row => row.Item.Number)
            .Take(MaxClimateSurveys + 1).ToArrayAsync(ct);
        if (records.Length > MaxClimateSurveys)
            throw new InvalidData("Reduza o período ou selecione um grupo, estabelecimento ou avaliação para consultar até 100 coletas.");

        var totals = await TextTotalsAsync(db, Company, Branch, records.Select(row => row.Item), ct);
        await LogAsync(Branch, export ? "sst.psicossocial_exportar_clima" : "sst.psicossocial_consultar_clima", ct);
        return new(from, to, records.Select(row => new SstQuestionnaireReport(row.Display(), ResultsFor(row.Item, totals[row.Item.Id]))).ToArray());
    }

    private static DateTimeOffset UtcStart(DateOnly day) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), SaoPaulo));

    private static Guid[] SelectedIds(Guid[]? ids)
    {
        if (ids is not { Length: >= 1 and <= PageSize } || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new InvalidData($"Selecione de 1 a {PageSize} questionários diferentes.");
        return ids;
    }

    internal static async Task<string[]> EvidenceLinesAsync(TonniDb db, SstErgonomicAssessment assessment, CancellationToken ct)
    {
        var surveys = await db.SstQuestionnaires.AsNoTracking().Where(row => row.CompanyId == assessment.CompanyId && row.BranchId == assessment.BranchId
            && row.AssessmentId == assessment.Id && row.Status == Closed && row.InReport).OrderBy(row => row.Number).ToArrayAsync(ct);
        var totals = await TextTotalsAsync(db, assessment.CompanyId, assessment.BranchId, surveys, ct);
        return surveys.SelectMany(row => new[] { $"Questionário {RecordCode.Format(row.Number, "PQ")} · {row.Title} · {row.Responses} participações" }
            .Concat(ResultsFor(row, totals[row.Id]).Where(item => item.IsDisclosed).Select(item => string.Join(" · ", new[] { item.Question, item.Category, item.Severity }
                .Where(value => !string.IsNullOrEmpty(value)).Concat(item.Distribution()))
                + " · Pontuação média: " + item.Score?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"))))).ToArray();
    }

    internal static string[] QuestionsOf(SstQuestionnaire row) => JsonSerializer.Deserialize<string[]>(row.Questions) ?? [];
    internal static int[][] CountsOf(SstQuestionnaire row) => JsonSerializer.Deserialize<int[][]>(row.Counts) ?? [];
    private static IReadOnlyList<int> WeightsOf(SstQuestionnaire row) => row.Weights is null
        ? DefaultWeights : JsonSerializer.Deserialize<int[]>(row.Weights)!;
    internal static string TokenHash(string code) => IdentitySecurity.Hash(code);
    internal static IDataProtector CodeProtector(IDataProtectionProvider provider, Guid id, Guid batch) =>
        provider.CreateProtector("Tonni.SST.Psicossocial.Codigos.v1", id.ToString("D"), batch.ToString("D"));

    private static SstQuestionnaireResult[] ResultsFor(SstQuestionnaire row, IEnumerable<TextTotals> textTotals)
    {
        if (row.Status != Closed || row.Responses < row.Minimum) return [];
        var descriptions = textTotals.ToDictionary(item => item.Position);
        return QuestionRulesOf(row).Zip(CountsOf(row)).Select((pair, position) =>
        {
            var (rule, counts) = pair;
            var answered = counts.Take(rule.Options.Length).Sum();
            var description = descriptions.GetValueOrDefault(position);
            var textDisclosed = rule.Kind == Descriptive && description is not null
                && description.Reviewed >= row.Minimum && description.Reviewed == description.Submitted;
            decimal? score = null;
            if (textDisclosed) score = Math.Round((decimal)description!.WeightSum / description.Reviewed, 2, MidpointRounding.AwayFromZero);
            else if (answered >= row.Minimum)
                score = Math.Round(counts.Zip(rule.Options, (count, option) => (decimal)count * option.Weight).Sum() / answered, 2, MidpointRounding.AwayFromZero);
            return new SstQuestionnaireResult(rule.Question, answered >= row.Minimum ? counts : null, score)
            {
                Kind = rule.Kind, Category = rule.Category, Severity = rule.Severity, OptionLabels = rule.DisplayOptions(),
                ReviewedCount = textDisclosed ? description!.Reviewed : null
            };
        }).ToArray();
    }

    private static string[] ValidateQuestions(string[]? values)
    {
        if (values is null || values.Length is < 1 or > MaxQuestions) throw new InvalidData("Informe de 1 a 20 perguntas.");
        var questions = values.Select(value => CompanyService.Text(value, "Pergunta", 240)).ToArray();
        if (questions.Distinct(StringComparer.CurrentCultureIgnoreCase).Count() != questions.Length)
            throw new InvalidData("Informe perguntas diferentes.");
        return questions;
    }

    private async Task CheckSiteAsync(SstErgonomicAssessment assessment, CancellationToken ct)
    {
        if (!await Local(db.SstEstablishments).AnyAsync(site => site.Id == assessment.EstablishmentId && site.Active
            && Local(db.ClientUnits).Any(unit => unit.Id == site.ClientUnitId && unit.Active)
            && Local(db.SstGroups).Any(group => group.Id == assessment.GroupId && group.EstablishmentId == site.Id && group.Active), ct))
            throw new InvalidData("O empregador, o estabelecimento e o grupo da avaliação precisam estar ativos.");
    }

    private async Task RequireOpenAsync(SstQuestionnaire row, CancellationToken ct)
    {
        if (row.Status != Open || row.Deadline < SstTrainings.Today) throw new InvalidData("A coleta precisa estar aberta para distribuir códigos.");
        var assessment = await Assessments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == row.AssessmentId && item.Active, ct)
            ?? throw new InvalidData("A avaliação vinculada precisa estar ativa.");
        await CheckSiteAsync(assessment, ct);
    }

    private async Task<SstQuestionnaire> FindAsync(Guid id, CancellationToken ct) =>
        await Surveys.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
