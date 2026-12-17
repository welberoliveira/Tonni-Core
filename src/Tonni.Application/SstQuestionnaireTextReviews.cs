using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstQuestionnaireReviewFilter(Guid? Assessment = null, Guid? Site = null, Guid? Employer = null, Guid? Group = null,
    Guid? Questionnaire = null, string? Status = null, string? Category = null);
public sealed record SstQuestionnaireReviewInput(int Version, int? Weight);
public sealed record SstQuestionnaireReviewRow(Guid Id, Guid QuestionnaireId, string Questionnaire, string Establishment, string Question,
    string? Category, string? Severity, string Text, int? Weight, DateTimeOffset? ReviewedAt, int Version);
public sealed record SstQuestionnaireReviews(IReadOnlyList<SstQuestionnaireReviewRow> Rows, IReadOnlyList<SstQuestionnaireRow> Questionnaires,
    int Pending, int Reviewed, bool HasNext)
{
    public int Total => Pending + Reviewed;
    public int Progress => Total == 0 ? 0 : (int)Math.Round(100m * Reviewed / Total, MidpointRounding.AwayFromZero);
}

public sealed partial class SstQuestionnaires
{
    public const string ReviewPath = Path + "/respostas";
    public const string ReviewTitle = "Avaliar respostas descritivas";
    public const string PendingReview = "pendentes";
    public const string Reviewed = "avaliadas";
    public const int MaxDescriptiveLength = 1500;

    private sealed record TextTotals(Guid SurveyId, int Position, int Submitted, int Reviewed, int WeightSum);
    private sealed record ReviewBucket(SurveyRow Survey, SstQuestionnaireRule Rule, TextTotals Totals);

    private IQueryable<SstQuestionnaireText> Texts => Local(db.SstQuestionnaireTexts);

    internal static IDataProtector TextProtector(IDataProtectionProvider provider, SstQuestionnaireText row) =>
        provider.CreateProtector("Tonni.SST.Psicossocial.Texto.v1", row.CompanyId.ToString("D"), row.BranchId.ToString("D"),
            row.QuestionnaireId.ToString("D"), row.Id.ToString("D"));

    public async Task<SstQuestionnaireReviews> ReviewListAsync(SstQuestionnaireReviewFilter filter, int page, CancellationToken ct)
    {
        Require();
        if (!string.IsNullOrEmpty(filter.Status) && filter.Status is not (PendingReview or Reviewed))
            throw new InvalidData("Escolha uma situação válida de revisão.");
        var category = ValidateItem(filter.Category, Categories, "Escolha uma categoria válida.");
        if (filter.Assessment is null) return new([], [], 0, 0, false);

        var surveys = await Rows.Where(row => row.Item.Status == Closed && row.Item.AssessmentId == filter.Assessment
                && row.Item.QuestionRules != null && (!filter.Site.HasValue || row.Item.EstablishmentId == filter.Site)
                && (!filter.Employer.HasValue || row.EmployerId == filter.Employer) && (!filter.Group.HasValue || row.Item.GroupId == filter.Group))
            .OrderByDescending(row => row.Item.EndedAt).ThenByDescending(row => row.Item.Number)
            .Take(MaxClimateSurveys + 1).ToArrayAsync(ct);
        if (surveys.Length > MaxClimateSurveys)
            throw new InvalidData("Selecione um estabelecimento ou grupo com até 100 coletas encerradas nesta avaliação.");
        var questionnaireOptions = surveys.Where(row => QuestionRulesOf(row.Item).Any(rule => rule.Kind == Descriptive)).ToArray();
        var selected = questionnaireOptions.Where(row => !filter.Questionnaire.HasValue || row.Item.Id == filter.Questionnaire).ToArray();
        var totals = await TextTotalsAsync(db, Company, Branch, selected.Select(record => record.Item), ct);
        var eligible = new List<ReviewBucket>();
        foreach (var record in selected)
        {
            var rules = QuestionRulesOf(record.Item);
            foreach (var item in totals[record.Item.Id].OrderBy(total => total.Position))
            {
                if (item.Submitted < record.Item.Minimum || item.Position < 0 || item.Position >= rules.Length) continue;
                var rule = rules[item.Position];
                if (rule.Kind == Descriptive && (category is null || category == rule.Category)) eligible.Add(new(record, rule, item));
            }
        }

        var totalsPending = eligible.Sum(item => item.Totals.Submitted - item.Totals.Reviewed);
        var totalsReviewed = eligible.Sum(item => item.Totals.Reviewed);
        var skip = (Math.Clamp(page, 1, 100_000) - 1) * PageSize;
        var matching = filter.Status switch { PendingReview => totalsPending, Reviewed => totalsReviewed, _ => totalsPending + totalsReviewed };
        var list = new List<SstQuestionnaireReviewRow>();
        foreach (var item in eligible)
        {
            if (list.Count == PageSize) break;
            var visible = item.Totals;
            var quantity = filter.Status switch { PendingReview => visible.Submitted - visible.Reviewed, Reviewed => visible.Reviewed, _ => visible.Submitted };
            if (skip >= quantity) { skip -= quantity; continue; }
            var query = Texts.AsNoTracking().Where(row => row.QuestionnaireId == visible.SurveyId && row.Position == visible.Position);
            if (filter.Status == PendingReview) query = query.Where(row => !row.Weight.HasValue);
            if (filter.Status == Reviewed) query = query.Where(row => row.Weight.HasValue);
            var slice = await query.OrderBy(row => row.Id).Skip(skip).Take(PageSize - list.Count).ToArrayAsync(ct);
            skip = 0;
            foreach (var answer in slice)
            {
                list.Add(new(answer.Id, answer.QuestionnaireId, item.Survey.Item.Title, item.Survey.Site, item.Rule.Question,
                    item.Rule.Category, item.Rule.Severity, UnprotectText(answer), answer.Weight, answer.ReviewedAt, answer.Version));
                audit.Log(answer.Id, "sst.psicossocial_ler_texto");
            }
        }
        await LogAsync(Branch, "sst.psicossocial_listar_textos", ct);
        var hasNext = Math.Clamp(page, 1, 100_000) * PageSize < matching;
        return new(list, questionnaireOptions.Select(row => row.Display()).ToArray(), totalsPending, totalsReviewed, hasNext);
    }

    public async Task ReviewTextAsync(Guid id, SstQuestionnaireReviewInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await Texts.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var survey = await FindAsync(row.QuestionnaireId, ct);
        var rules = QuestionRulesOf(survey);
        if (survey.Status != Closed || row.Position < 0 || row.Position >= rules.Length || rules[row.Position].Kind != Descriptive
            || await Texts.CountAsync(answer => answer.QuestionnaireId == survey.Id && answer.Position == row.Position, ct) < survey.Minimum)
            throw new MissingRecord();
        if (input.Version != row.Version) throw new ConcurrentEdit();
        if (input.Weight is not int weight || weight is < -MaxWeight or > MaxWeight)
            throw new InvalidData("Informe um peso inteiro de −10 a 10 para avaliar a resposta.");
        if (row.Weight == weight) return;
        row.Weight = weight;
        row.ReviewedAt = DateTimeOffset.UtcNow;
        row.Version++;
        await LogAsync(id, "sst.psicossocial_avaliar_texto", ct);
    }

    private string UnprotectText(SstQuestionnaireText row)
    {
        try { return TextProtector(protection, row).Unprotect(row.ProtectedText); }
        catch (CryptographicException) { throw new ExternalUnavailable("A leitura exige as chaves originais da coleta."); }
    }

    private static async Task<ILookup<Guid, TextTotals>> TextTotalsAsync(TonniDb db, Guid company, Guid branch,
        IEnumerable<SstQuestionnaire> surveys, CancellationToken ct)
    {
        var ids = surveys.Where(row => row.Status == Closed && row.Responses >= row.Minimum && row.QuestionRules is not null)
            .Select(row => row.Id).ToArray();
        if (ids.Length == 0) return Array.Empty<TextTotals>().ToLookup(row => row.SurveyId);
        var totals = await db.SstQuestionnaireTexts.AsNoTracking()
            .Where(row => row.CompanyId == company && row.BranchId == branch && ids.Contains(row.QuestionnaireId))
            .GroupBy(row => new { row.QuestionnaireId, row.Position })
            .Select(rows => new TextTotals(rows.Key.QuestionnaireId, rows.Key.Position, rows.Count(),
                rows.Count(row => row.Weight.HasValue), rows.Sum(row => row.Weight ?? 0))).ToArrayAsync(ct);
        return totals.ToLookup(row => row.SurveyId);
    }
}
