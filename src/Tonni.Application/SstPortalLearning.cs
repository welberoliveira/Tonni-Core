using System.Data;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPortalStudentQuestion(string Prompt, string[] Choices);
public sealed record SstPortalStudy(string Ticket, int Version, string Course, int Revision, string Worker, int PassScore,
    IReadOnlyList<SstPortalLesson> Lessons, IReadOnlyList<SstPortalStudentQuestion> Questions, int LessonsDone,
    int Attempts, int? LastScore, string Status, bool Passed, ushort? TrainingNumber);

public sealed class SstPortalLearning(TonniDb db, Product product, IDataProtectionProvider protection)
{
    private ITimeLimitedDataProtector Protector => protection.CreateProtector("Tonni.SST.PortalCursos.Aluno.v1").ToTimeLimitedDataProtector();

    public async Task<SstPortalStudy> OpenAsync(string? code, CancellationToken ct)
    {
        code = code?.Trim();
        if (code is not { Length: 48 } || !code.All(char.IsAsciiHexDigit)) throw Unavailable();
        var hash = SstPortal.Hash(code.ToUpperInvariant());
        var row = await FindAsync(hash, ct);
        return await StudyAsync(row, Protector.Protect(hash, TimeSpan.FromMinutes(30)), ct);
    }

    public async Task<SstPortalStudy> ReopenAsync(string? ticket, CancellationToken ct) =>
        await StudyAsync(await FindAsync(Unprotect(ticket), ct), ticket!, ct);

    public Task<SstPortalStudy> MarkLessonAsync(string? ticket, int version, int lesson, CancellationToken ct) =>
        ChangeAsync(ticket, version, lesson, null, ct);

    public Task<SstPortalStudy> GradeAsync(string? ticket, int version, IReadOnlyList<int> answers, CancellationToken ct) =>
        ChangeAsync(ticket, version, null, answers, ct);

    private async Task<SstPortalStudy> ChangeAsync(string? ticket, int version, int? lesson, IReadOnlyList<int>? answers, CancellationToken ct)
    {
        var hash = Unprotect(ticket);
        await using var tx = await SstPortalRules.BeginWriteAsync(db, ct);
        var previous = await FindAsync(hash, ct);
        if (!await DbScope.LockActiveBranchAsync(db, previous.CompanyId, previous.BranchId, ct)) throw Unavailable();
        var current = await FindAsync(hash, ct);
        if (current.Id != previous.Id || current.CompanyId != previous.CompanyId || current.BranchId != previous.BranchId) throw Unavailable();
        var row = await db.SstPortalEnrollments.IgnoreQueryFilters().SingleAsync(item => item.Id == current.Id
            && item.CompanyId == current.CompanyId && item.BranchId == current.BranchId, ct);
        var revision = await RevisionAsync(row, ct);
        var material = SstPortal.ReadMaterial(revision.Material);
        if (lesson is >= 0 && lesson < row.LessonsDone || row.TheoryAt.HasValue)
            return await StudyAsync(row, ticket!, ct);
        SstPortal.CheckVersion(row.Version, version);
        if (lesson.HasValue)
        {
            if (lesson.Value != row.LessonsDone || lesson.Value >= material.Lessons.Length)
                throw new InvalidData("Conclua as aulas na ordem em que aparecem.");
            row.LessonsDone++;
        }
        else
        {
            if (row.LessonsDone != material.Lessons.Length) throw new InvalidData("Conclua todas as aulas antes da avaliação.");
            var questions = material.Questions;
            if (answers?.Count != questions.Length || answers.Any(answer => answer is < 0 or > 2))
                throw new InvalidData("Escolha uma alternativa em cada questão.");
            var correct = questions.Where((question, index) => question.Answer == answers[index]).Count();
            row.Attempts++;
            row.LastScore = correct * 100 / questions.Length;
            if (row.LastScore >= revision.PassScore)
            {
                row.TheoryAt = DateTimeOffset.UtcNow;
                if (!revision.RequiresPractice) await SstPortalRules.CompleteAsync(db, row, revision, row.CreatedBy, "Portal de cursos", ct);
            }
        }
        row.Version++;
        await db.SaveChangesAsync(ct);
        var result = await StudyAsync(row, ticket!, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return result;
    }

    private async Task<SstPortalEnrollment> FindAsync(string hash, CancellationToken ct)
    {
        if (product.Slug != "sst") throw new MissingRecord();
        var now = DateTimeOffset.UtcNow;
        var row = await db.SstPortalEnrollments.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(item => item.CodeHash == hash
            && item.CanceledAt == null && item.ExpiresAt >= now, ct);
        if (row is null || !await SstPortalRules.ActiveWorkerAsync(db, row, ct)
            || !await db.Branches.IgnoreQueryFilters().AnyAsync(branch => branch.Id == row.BranchId && branch.CompanyId == row.CompanyId && branch.Active, ct))
            throw Unavailable();
        return row;
    }

    private Task<SstPortalRevision> RevisionAsync(SstPortalEnrollment row, CancellationToken ct) =>
        db.SstPortalRevisions.IgnoreQueryFilters().AsNoTracking().SingleAsync(revision => revision.Id == row.RevisionId
            && revision.CompanyId == row.CompanyId && revision.BranchId == row.BranchId && revision.EstablishmentId == row.EstablishmentId, ct);

    private async Task<SstPortalStudy> StudyAsync(SstPortalEnrollment row, string ticket, CancellationToken ct)
    {
        var revision = await RevisionAsync(row, ct);
        var material = SstPortal.ReadMaterial(revision.Material);
        var questions = row.TheoryAt is null && row.LessonsDone == material.Lessons.Length
            ? material.Questions.Select(question => new SstPortalStudentQuestion(question.Prompt, question.Choices)).ToArray() : [];
        ushort? trainingNumber = row.TrainingId.HasValue
            ? await db.SstTrainings.IgnoreQueryFilters().Where(item => item.Id == row.TrainingId && item.CompanyId == row.CompanyId
                && item.BranchId == row.BranchId && item.EstablishmentId == row.EstablishmentId).Select(item => (ushort?)item.Number).SingleAsync(ct)
            : null;
        return new(ticket, row.Version, revision.Title, revision.Number, row.Worker, revision.PassScore, material.Lessons, questions,
            row.LessonsDone, row.Attempts, row.LastScore, SstPortal.Status(row.CompletedAt, row.CanceledAt, row.TheoryAt),
            row.TheoryAt.HasValue, trainingNumber);
    }

    private string Unprotect(string? ticket)
    {
        if (ticket is not { Length: >= 20 and <= 750 }) throw Unavailable();
        try { return Protector.Unprotect(ticket); }
        catch (CryptographicException) { throw Unavailable(); }
    }
    private static InvalidData Unavailable() => new("O código de matrícula está indisponível. Solicite um novo acesso ao responsável.");
}

internal static class SstPortalRules
{
    internal static async Task<IDbContextTransaction?> BeginWriteAsync(TonniDb db, CancellationToken ct) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;

    private static IQueryable<SstEstablishment> ActiveSites(TonniDb db, SstPortalEnrollment row) =>
        db.SstEstablishments.IgnoreQueryFilters().Where(site => site.Id == row.EstablishmentId && site.CompanyId == row.CompanyId
            && site.BranchId == row.BranchId && site.Active && db.ClientUnits.IgnoreQueryFilters().Any(unit => unit.Id == site.ClientUnitId
                && unit.CompanyId == row.CompanyId && unit.BranchId == row.BranchId && unit.Active));

    internal static Task<bool> ActiveWorkerAsync(TonniDb db, SstPortalEnrollment row, CancellationToken ct)
    {
        var sites = ActiveSites(db, row);
        return (from worker in db.SstWorkers.IgnoreQueryFilters()
         join item in db.Catalog.IgnoreQueryFilters() on worker.Id equals item.Id
         where worker.Id == row.WorkerId && worker.EstablishmentId == row.EstablishmentId && worker.CompanyId == row.CompanyId
             && worker.BranchId == row.BranchId && item.CompanyId == row.CompanyId && item.BranchId == row.BranchId && item.Active
             && sites.Any()
         select item.Id).AnyAsync(ct);
    }

    internal static async Task CompleteAsync(TonniDb db, SstPortalEnrollment row, SstPortalRevision revision, Guid actor, string author, CancellationToken ct)
    {
        if (!await ActiveWorkerAsync(db, row, ct))
            throw new InvalidData("O trabalhador e o estabelecimento precisam estar ativos para concluir a matrícula.");
        var site = await ActiveSites(db, row).Select(item => item.Name).SingleAsync(ct);
        var training = new SstTraining
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, EstablishmentId = row.EstablishmentId, CourseId = revision.CatalogId,
            Establishment = site, OperationId = Guid.NewGuid(), ResponsibleId = actor, Responsible = author,
            Number = SstPortal.Next(await db.SstTrainings.IgnoreQueryFilters().Where(item => item.CompanyId == row.CompanyId && item.BranchId == row.BranchId)
                .MaxAsync(item => (int?)item.Number, ct)),
            Title = revision.Title, Acronym = revision.Acronym, Instructor = revision.Instructor, ClassName = "Portal de cursos",
            Curriculum = revision.Curriculum, Hours = revision.Hours, Day = SstTrainings.Today, Status = SstTrainings.Held,
            ClosedAt = DateTimeOffset.UtcNow, ClosedBy = author
        };
        if (revision.RenewalMonths.HasValue) training.ExpiresOn = training.Day.AddMonths(revision.RenewalMonths.Value);
        db.SstTrainings.Add(training);
        db.SstTrainingParticipants.Add(new()
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, EstablishmentId = row.EstablishmentId, TrainingId = training.Id,
            WorkerId = row.WorkerId, Worker = row.Worker, Registration = row.Registration, Present = true
        });
        row.TrainingId = training.Id;
        row.CompletedAt = training.ClosedAt;
    }
}
