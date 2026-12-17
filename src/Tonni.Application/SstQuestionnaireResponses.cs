using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstQuestionnaireAnswerForm(string Title, string Ticket, string[] Questions, string[][] Options);

public sealed class SstQuestionnaireResponses(TonniDb db, Product product, IDataProtectionProvider protection)
{
    public async Task<SstQuestionnaireAnswerForm> OpenAsync(Guid id, string? code, CancellationToken ct)
    {
        code = code?.Trim();
        if (code is not { Length: 32 } || !code.All(char.IsAsciiHexDigit)) throw Unavailable();
        var survey = await FindOpenAsync(id, ct);
        var hash = SstQuestionnaires.TokenHash(code.ToUpperInvariant());
        if (!await ValidPasses(survey, hash).AnyAsync(ct)) throw Unavailable();
        return Form(survey, TicketProtector(id).Protect(hash, TimeSpan.FromMinutes(30)));
    }

    public async Task<SstQuestionnaireAnswerForm> ReopenFormAsync(Guid id, string? ticket, CancellationToken ct)
    {
        var hash = UnprotectTicket(id, ticket);
        var survey = await FindOpenAsync(id, ct);
        if (!await ValidPasses(survey, hash).AnyAsync(ct)) throw Unavailable();
        return Form(survey, ticket!);
    }

    public Task RecordAsync(Guid id, string? ticket, IReadOnlyList<int> answers, CancellationToken ct) =>
        RecordAsync(id, ticket, answers, new Dictionary<int, string?>(), ct);

    public async Task RecordAsync(Guid id, string? ticket, IReadOnlyList<int> answers, IReadOnlyDictionary<int, string?> texts, CancellationToken ct)
    {
        var hash = UnprotectTicket(id, ticket);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var scope = await FindOpenAsync(id, ct);
        if (!await DbScope.LockActiveBranchAsync(db, scope.CompanyId, scope.BranchId, ct)) throw Unavailable();
        await FindOpenAsync(id, ct);
        var row = await db.SstQuestionnaires.IgnoreQueryFilters().SingleAsync(survey => survey.Id == id
            && survey.CompanyId == scope.CompanyId && survey.BranchId == scope.BranchId, ct);
        var pass = await ValidPasses(row, hash).SingleOrDefaultAsync(ct) ?? throw Unavailable();
        var counts = SstQuestionnaires.CountsOf(row);
        if (answers.Count != counts.Length || answers.Where((answer, index) => counts[index].Length == 0
                ? answer != -1 : answer < 0 || answer >= counts[index].Length).Any()
            || texts.Keys.Any(position => position < 0 || position >= counts.Length || counts[position].Length != 0))
            throw new InvalidData("Confira as respostas. Nas perguntas de escolha, use uma das opções disponíveis.");

        var descriptions = new List<SstQuestionnaireText>();
        foreach (var (position, value) in texts)
        {
            var content = CompanyService.Text(value, "Resposta descritiva", SstQuestionnaires.MaxDescriptiveLength, false);
            if (content.Length == 0) continue;
            var description = new SstQuestionnaireText
            {
                QuestionnaireId = row.Id, CompanyId = row.CompanyId, BranchId = row.BranchId, Position = position
            };
            description.ProtectedText = SstQuestionnaires.TextProtector(protection, description).Protect(content);
            descriptions.Add(description);
        }
        for (var index = 0; index < answers.Count; index++)
            if (counts[index].Length > 0) counts[index][answers[index]]++;
        db.SstQuestionnaireTexts.AddRange(descriptions);
        row.Counts = JsonSerializer.Serialize(counts);
        row.Responses++;
        pass.Used = true;
        pass.ProtectedCode = null;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private static SstQuestionnaireAnswerForm Form(SstQuestionnaire survey, string ticket)
    {
        var rules = SstQuestionnaires.QuestionRulesOf(survey);
        return new(survey.Title, ticket, rules.Select(rule => rule.Question).ToArray(), rules.Select(rule => rule.DisplayOptions()).ToArray());
    }

    private async Task<SstQuestionnaire> FindOpenAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "sst") throw new MissingRecord();
        var today = SstTrainings.Today;
        return await db.SstQuestionnaires.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id
            && row.Status == SstQuestionnaires.Open && row.Deadline >= today
            && db.Branches.IgnoreQueryFilters().Any(branch => branch.Id == row.BranchId && branch.CompanyId == row.CompanyId && branch.Active)
            && db.SstErgonomicAssessments.IgnoreQueryFilters().Any(assessment => assessment.Id == row.AssessmentId && assessment.CompanyId == row.CompanyId
                && assessment.BranchId == row.BranchId && assessment.EstablishmentId == row.EstablishmentId && assessment.Active)
            && db.SstGroups.IgnoreQueryFilters().Any(group => group.Id == row.GroupId && group.CompanyId == row.CompanyId && group.BranchId == row.BranchId
                && group.EstablishmentId == row.EstablishmentId && group.Active)
            && db.SstEstablishments.IgnoreQueryFilters().Any(site => site.Id == row.EstablishmentId && site.CompanyId == row.CompanyId
                && site.BranchId == row.BranchId && site.Active && db.ClientUnits.IgnoreQueryFilters().Any(unit => unit.Id == site.ClientUnitId
                    && unit.CompanyId == row.CompanyId && unit.BranchId == row.BranchId && unit.Active)), ct) ?? throw Unavailable();
    }

    private IQueryable<SstQuestionnairePass> ValidPasses(SstQuestionnaire row, string hash) => db.SstQuestionnairePasses.IgnoreQueryFilters()
        .Where(pass => pass.QuestionnaireId == row.Id && pass.CompanyId == row.CompanyId && pass.BranchId == row.BranchId && pass.TokenHash == hash && !pass.Used);

    private ITimeLimitedDataProtector TicketProtector(Guid id) => protection.CreateProtector("Tonni.SST.Psicossocial.Resposta.v1", id.ToString("D"))
        .ToTimeLimitedDataProtector();

    private string UnprotectTicket(Guid id, string? ticket)
    {
        if (ticket is not { Length: >= 20 and <= 750 }) throw Unavailable();
        try { return TicketProtector(id).Unprotect(ticket); }
        catch (CryptographicException) { throw Unavailable(); }
    }

    private static InvalidData Unavailable() => new("O código está indisponível ou a coleta está fechada.");
}
