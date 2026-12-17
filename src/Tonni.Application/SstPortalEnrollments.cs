using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstPortal
{
    public async Task<SstPortalEnrollmentRow[]> EnrollmentsAsync(string? search, string? status, Guid? course, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var code = RecordCode.Parse(term, "MT");
        var rows = Local(db.SstPortalEnrollments).AsNoTracking();
        if (course.HasValue) rows = rows.Where(row => row.CourseId == course);
        rows = status switch
        {
            "Cursando" => rows.Where(row => row.CanceledAt == null && row.TheoryAt == null),
            "Falta a prática" => rows.Where(row => row.CanceledAt == null && row.TheoryAt != null && row.CompletedAt == null),
            "Concluída" => rows.Where(row => row.CompletedAt != null),
            "Cancelada" => rows.Where(row => row.CanceledAt != null),
            null or "" => rows,
            _ => throw new InvalidData("Selecione uma situação de matrícula válida.")
        };
        var entries = from row in rows
                      join revision in Local(db.SstPortalRevisions).AsNoTracking() on row.RevisionId equals revision.Id
                      select new { Row = row, Revision = revision };
        if (term.Length > 0) entries = code is ushort number ? entries.Where(item => item.Row.Number == number)
            : entries.Where(item => item.Row.Worker.Contains(term) || item.Row.Registration.Contains(term) || item.Revision.Title.Contains(term));
        var selected = await entries.OrderByDescending(item => item.Row.Number).Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        return selected.Select(item => EnrollmentRow(item.Row, item.Revision)).ToArray();
    }

    public async Task<SstPortalEnrollmentRow> EnrollmentAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindEnrollmentAsync(id, ct);
        return EnrollmentRow(row, await RevisionAsync(row, ct));
    }

    public async Task<SstPortalOption[]> PublishedAsync(CancellationToken ct)
    {
        Require();
        return await (from course in Local(db.SstPortalCourses)
                      join revision in Local(db.SstPortalRevisions) on new { course.Id, Number = course.PublishedRevision }
                          equals new { Id = revision.CourseId, revision.Number }
                      join site in Local(db.SstEstablishments) on course.EstablishmentId equals site.Id
                      join model in Local(db.SstTrainingCourses) on revision.CatalogId equals model.Id
                      join trainingGroup in Local(db.SstTrainingGroups) on model.GroupId equals trainingGroup.Id
                      join client in Local(db.ClientUnits) on site.ClientUnitId equals client.Id
                      where !course.Archived && site.Active && client.Active && model.Active && trainingGroup.Active
                      orderby site.Name, revision.Title, course.Id
                      select new SstPortalOption(course.Id, site.Name + " · " + revision.Title)).ToArrayAsync(ct);
    }

    public async Task<SstPortalOption[]> WorkersAsync(Guid courseId, CancellationToken ct)
    {
        Require();
        var revision = await LatestRevisionAsync(courseId, ct);
        return await EligibleWorkers(revision).Where(person => !db.SstPortalEnrollments.Any(row => row.CourseId == courseId && row.WorkerId == person.Id
                 && row.CompanyId == Company && row.BranchId == Branch && row.CanceledAt == null
                 && (row.CompletedAt == null || row.RevisionId == revision.Id)))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new SstPortalOption(row.Id, row.Name + " · " + row.Code)).ToArrayAsync(ct);
    }

    public async Task<SstPortalIssued> EnrollAsync(SstPortalEnrollInput input, CancellationToken ct)
    {
        Require();
        await using var tx = await BeginWriteAsync(ct);
        await LockAsync(ct);
        var operation = input.Operation is Guid key && key != Guid.Empty ? key : Guid.NewGuid();
        if (await Local(db.SstPortalEnrollments).SingleOrDefaultAsync(row => row.OperationId == operation, ct) is { } previous)
            return new(previous.Id, null);
        var revision = await LatestRevisionAsync(input.Course, ct);
        var person = await EligibleWorkers(revision).SingleOrDefaultAsync(worker => worker.Id == input.Worker, ct)
            ?? throw new InvalidData("Selecione um trabalhador ativo do estabelecimento e da função do curso, quando definida.");
        if (await Local(db.SstPortalEnrollments).AnyAsync(row => row.CourseId == input.Course && row.WorkerId == input.Worker
                && row.CanceledAt == null && (row.CompletedAt == null || row.RevisionId == revision.Id), ct))
            throw new InvalidData("Já existe uma matrícula para esse trabalhador. Consulte a lista de matrículas.");
        var row = new SstPortalEnrollment { CompanyId = Company, BranchId = Branch, EstablishmentId = revision.EstablishmentId,
            RevisionId = revision.Id, CourseId = input.Course, WorkerId = person.Id, Worker = person.Name, Registration = person.Code,
            CreatedAt = DateTimeOffset.UtcNow, CreatedBy = access.User.Id, OperationId = operation,
            Number = Next(await Local(db.SstPortalEnrollments).MaxAsync(item => (int?)item.Number, ct)) };
        var code = Issue(row, input.Days);
        db.SstPortalEnrollments.Add(row);
        audit.Log(row.Id, "sst.portal_matricular");
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return new(row.Id, code);
    }

    public async Task<SstPortalIssued> ReissueAsync(Guid id, int version, int days, CancellationToken ct)
    {
        Require();
        await using var tx = await BeginWriteAsync(ct);
        await LockAsync(ct);
        var row = await FindEnrollmentAsync(id, ct);
        CheckVersion(row.Version, version);
        if (row.CanceledAt.HasValue || !await SstPortalRules.ActiveWorkerAsync(db, row, ct))
            throw new InvalidData("A matrícula está indisponível para renovar o acesso.");
        var code = Issue(row, days);
        row.Version++;
        audit.Log(id, "sst.portal_renovar_codigo");
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return new(id, code);
    }

    public async Task CancelAsync(Guid id, int version, CancellationToken ct)
    {
        Require();
        await using var tx = await BeginWriteAsync(ct);
        await LockAsync(ct);
        var row = await FindEnrollmentAsync(id, ct);
        CheckVersion(row.Version, version);
        if (row.CanceledAt.HasValue) return;
        if (row.CompletedAt.HasValue) throw new InvalidData("O histórico de uma matrícula concluída é preservado.");
        row.CanceledAt = DateTimeOffset.UtcNow;
        row.CodeHash = null;
        row.Version++;
        audit.Log(id, "sst.portal_cancelar_matricula");
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
    }

    public async Task PracticeAsync(Guid id, int version, string? note, CancellationToken ct)
    {
        Require();
        await using var tx = await BeginWriteAsync(ct);
        await LockAsync(ct);
        var row = await FindEnrollmentAsync(id, ct);
        CheckVersion(row.Version, version);
        var revision = await RevisionAsync(row, ct);
        if (!revision.RequiresPractice || !row.TheoryAt.HasValue || row.CompletedAt.HasValue || row.CanceledAt.HasValue)
            throw new InvalidData("Confirme a prática de uma matrícula que aguarda essa etapa.");
        var author = CompanyService.Text(access.User.Name, "Responsável", 150);
        row.PracticeNote = CompanyService.Text(note, "Evidência ou observação da prática", 600);
        row.PracticeAt = DateTimeOffset.UtcNow;
        row.PracticeBy = author;
        await SstPortalRules.CompleteAsync(db, row, revision, access.User.Id, author, ct);
        row.Version++;
        audit.Log(id, "sst.portal_confirmar_pratica");
        audit.Log(row.TrainingId!.Value, "sst.treinamento_concluir_portal");
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
    }

    private async Task<SstPortalRevision> LatestRevisionAsync(Guid id, CancellationToken ct)
    {
        var course = await FindCourseAsync(id, ct);
        if (course.Archived || course.PublishedRevision == 0) throw new InvalidData("Selecione um curso publicado e ativo.");
        var revision = await Local(db.SstPortalRevisions).AsNoTracking().SingleAsync(row => row.CourseId == id && row.Number == course.PublishedRevision, ct);
        await ActiveModelAsync(revision.CatalogId, ct);
        return revision;
    }

    private IQueryable<CatalogItem> EligibleWorkers(SstPortalRevision revision) =>
        from worker in Local(db.SstWorkers)
        join person in Local(db.Catalog) on worker.Id equals person.Id
        where worker.EstablishmentId == revision.EstablishmentId && person.Active && (!revision.RoleId.HasValue || worker.RoleId == revision.RoleId)
        select person;

    private async Task<SstPortalEnrollment> FindEnrollmentAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstPortalEnrollments).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private Task<SstPortalRevision> RevisionAsync(SstPortalEnrollment row, CancellationToken ct) =>
        Local(db.SstPortalRevisions).AsNoTracking().SingleAsync(revision => revision.Id == row.RevisionId, ct);
    private static SstPortalEnrollmentRow EnrollmentRow(SstPortalEnrollment row, SstPortalRevision revision) =>
        new(row.Id, row.Number, row.WorkerId, row.Worker, row.Registration, revision.Title, revision.Number, ReadMaterial(revision.Material).Lessons.Length,
            row.LessonsDone, row.Attempts, row.LastScore, revision.RequiresPractice, row.CreatedAt, row.ExpiresAt, row.TheoryAt,
            row.PracticeAt, row.PracticeBy, row.PracticeNote, row.CompletedAt, row.CanceledAt, row.TrainingId, row.Version);

    private static string Issue(SstPortalEnrollment row, int days)
    {
        if (days is < 1 or > 365) throw new InvalidData("Informe validade de 1 a 365 dias.");
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        row.CodeHash = Hash(code);
        row.ExpiresAt = DateTimeOffset.UtcNow.AddDays(days);
        return code;
    }
}
