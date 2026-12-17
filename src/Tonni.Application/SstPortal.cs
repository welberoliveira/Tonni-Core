using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPortalLesson(string Title, string? Text, string? Video);
public sealed record SstPortalQuestion(string Prompt, string[] Choices, int Answer);
public sealed record SstPortalMaterial(SstPortalLesson[] Lessons, SstPortalQuestion[] Questions);
public sealed record SstPortalCourseInput(Guid Catalog, string? Title, string? Instructor, int PassScore, bool RequiresPractice,
    SstPortalMaterial? Material, int Version = 0, Guid? Operation = null);
public sealed record SstPortalEnrollInput(Guid Course, Guid Worker, int Days = 30, Guid? Operation = null);
public sealed record SstPortalCourseRow(Guid Id, ushort Number, string Title, string Instructor, Guid Catalog, bool Archived,
    int PublishedRevision, bool UnpublishedChanges, int Version);
public sealed record SstPortalRevisionRow(int Number, string Title, decimal Hours, int PassScore, bool RequiresPractice, DateTimeOffset PublishedAt);
public sealed record SstPortalDraft(SstPortalCourseRow Course, SstPortalCourseInput Input, IReadOnlyList<SstPortalRevisionRow> Revisions);
public sealed record SstPortalOption(Guid Id, string Label);
public sealed record SstPortalEnrollmentRow(Guid Id, ushort Number, Guid WorkerId, string Worker, string Registration, string Course,
    int Revision, int LessonCount, int LessonsDone, int Attempts, int? LastScore, bool RequiresPractice, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, DateTimeOffset? TheoryAt, DateTimeOffset? PracticeAt, string? PracticeBy, string? PracticeNote,
    DateTimeOffset? CompletedAt, DateTimeOffset? CanceledAt, Guid? Training, int Version)
{
    public string Status => SstPortal.Status(CompletedAt, CanceledAt, TheoryAt);
}
public sealed record SstPortalIssued(Guid Id, string? Code);
public sealed record SstPortalTotals(int Published, int Studying, int Practice, int Completed);

public sealed partial class SstPortal(TonniDb db, Access access, AccessService audit, SstStructure structure)
{
    public const string Path = "/treinamentos/portal";
    public const string StudentPath = "/treinamentos/portal/aluno";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Statuses { get; } = ["Cursando", "Falta a prática", "Concluída", "Cancelada"];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public void Require()
    {
        structure.Require();
        access.RequireAdmin();
    }

    public async Task<SstPortalTotals> TotalsAsync(CancellationToken ct)
    {
        Require();
        var counts = await Local(db.SstPortalEnrollments).Where(row => row.CanceledAt == null)
            .GroupBy(row => new { Complete = row.CompletedAt.HasValue, Theory = row.TheoryAt.HasValue })
            .Select(group => new { group.Key.Complete, group.Key.Theory, Total = group.Count() }).ToListAsync(ct);
        var published = await Local(db.SstPortalCourses).CountAsync(row => !row.Archived && row.PublishedRevision > 0, ct);
        return new(published, counts.Where(row => !row.Theory).Sum(row => row.Total), counts.Where(row => row.Theory && !row.Complete).Sum(row => row.Total),
            counts.Where(row => row.Complete).Sum(row => row.Total));
    }

    public async Task<SstPortalCourseRow[]> CoursesAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var code = RecordCode.Parse(term, "CU");
        var query = Local(db.SstPortalCourses).AsNoTracking().Where(row => row.Archived == archived);
        if (term.Length != 0) query = code is ushort number ? query.Where(row => row.Number == number) : query.Where(row => row.Title.Contains(term));
        var rows = await query.OrderBy(row => row.Title).ThenBy(row => row.Id).Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        return rows.Select(ToRow).ToArray();
    }

    public async Task<SstPortalDraft> DraftAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindCourseAsync(id, ct);
        var revisions = await Local(db.SstPortalRevisions).Where(revision => revision.CourseId == id).OrderByDescending(revision => revision.Number)
            .Select(revision => new SstPortalRevisionRow(revision.Number, revision.Title, revision.Hours, revision.PassScore,
                revision.RequiresPractice, revision.PublishedAt)).ToArrayAsync(ct);
        return new(ToRow(row), new(row.CatalogId, row.Title, row.Instructor, row.PassScore, row.RequiresPractice, ReadMaterial(row.Material), row.Version), revisions);
    }

    public async Task<SstPortalOption[]> CatalogAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        return await (from model in Local(db.SstTrainingCourses)
                      join site in Local(db.SstEstablishments) on model.EstablishmentId equals site.Id
                      join trainingGroup in Local(db.SstTrainingGroups) on model.GroupId equals trainingGroup.Id
                      where (model.Active && site.Active && trainingGroup.Active) || model.Id == selected
                      orderby site.Name, model.Title, model.Id
                      select new SstPortalOption(model.Id, site.Name + " · " + model.Acronym + " · " + model.Title)).ToArrayAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, SstPortalCourseInput input, CancellationToken ct)
    {
        Require();
        await using var tx = await BeginWriteAsync(ct);
        await LockAsync(ct);
        var row = id.HasValue ? await FindCourseAsync(id.Value, ct) : null;
        var operation = input.Operation is Guid key && key != Guid.Empty ? key : Guid.NewGuid();
        if (row is null && await Local(db.SstPortalCourses).SingleOrDefaultAsync(item => item.OperationId == operation, ct) is { } previous)
            return previous.Id;
        if (row is not null)
        {
            CheckVersion(row.Version, input.Version);
            if (row.Archived) throw new InvalidData("Reative o curso para editar o rascunho.");
        }
        var model = (await ActiveModelAsync(input.Catalog, ct)).Model;
        if (row is not null && row.EstablishmentId != model.EstablishmentId)
            throw new InvalidData("O vínculo com o estabelecimento é definido no cadastro.");
        var material = JsonSerializer.Serialize(ValidateMaterial(input.Material));
        var title = CompanyService.Text(input.Title, "Título do curso", 150);
        var instructor = CompanyService.Text(input.Instructor, "Instrutor", 150);
        if (input.PassScore is < 1 or > 100) throw new InvalidData("Informe uma nota mínima entre 1% e 100%.");
        if (row is null)
        {
            row = new SstPortalCourse { CompanyId = Company, BranchId = Branch, EstablishmentId = model.EstablishmentId,
                OperationId = operation, Number = Next(await Local(db.SstPortalCourses).MaxAsync(item => (int?)item.Number, ct)) };
            db.SstPortalCourses.Add(row);
        }
        else
        {
            row.Draft++;
            row.Version++;
        }
        row.CatalogId = model.Id;
        row.Title = title;
        row.Instructor = instructor;
        row.PassScore = input.PassScore;
        row.RequiresPractice = input.RequiresPractice;
        row.Material = material;
        audit.Log(row.Id, "sst.portal_curso_salvar");
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return row.Id;
    }

    public async Task PublishAsync(Guid id, int version, CancellationToken ct)
    {
        Require();
        await using var tx = await BeginWriteAsync(ct);
        await LockAsync(ct);
        var row = await FindCourseAsync(id, ct);
        CheckVersion(row.Version, version);
        if (row.Archived) throw new InvalidData("Reative o curso antes de publicar.");
        if (row.PublishedDraft == row.Draft) return;
        var (model, group) = await ActiveModelAsync(row.CatalogId, ct);
        row.PublishedDraft = row.Draft;
        row.PublishedRevision++;
        row.Version++;
        db.SstPortalRevisions.Add(new()
        {
            CompanyId = Company, BranchId = Branch, EstablishmentId = row.EstablishmentId, CourseId = id, CatalogId = model.Id, RoleId = group.RoleId,
            Number = row.PublishedRevision, Title = row.Title, Instructor = row.Instructor, Acronym = model.Acronym, Curriculum = model.Curriculum,
            Hours = model.Hours, RenewalMonths = model.RenewalMonths, PassScore = row.PassScore, RequiresPractice = row.RequiresPractice, Material = row.Material,
            PublishedAt = DateTimeOffset.UtcNow, PublishedBy = access.User.Id
        });
        audit.Log(id, "sst.portal_curso_publicar");
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
    }

    public async Task ArchiveAsync(Guid id, int version, bool archived, CancellationToken ct)
    {
        Require();
        await using var tx = await BeginWriteAsync(ct);
        await LockAsync(ct);
        var row = await FindCourseAsync(id, ct);
        CheckVersion(row.Version, version);
        if (row.Archived == archived) return;
        if (!archived) await ActiveModelAsync(row.CatalogId, ct);
        row.Archived = archived;
        row.Version++;
        audit.Log(id, archived ? "sst.portal_curso_arquivar" : "sst.portal_curso_reativar");
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
    }

    private async Task<(SstTrainingCourse Model, SstTrainingGroup Group)> ActiveModelAsync(Guid id, CancellationToken ct)
    {
        var model = await Local(db.SstTrainingCourses).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.Active, ct)
            ?? throw new InvalidData("Selecione um modelo de treinamento ativo.");
        await structure.ActiveEstablishmentAsync(model.EstablishmentId, ct);
        var group = await Local(db.SstTrainingGroups).AsNoTracking().SingleOrDefaultAsync(row => row.Id == model.GroupId && row.Active, ct)
            ?? throw new InvalidData("Ative o grupo do modelo no catálogo de treinamentos.");
        return (model, group);
    }

    private Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginWriteAsync(CancellationToken ct) => SstPortalRules.BeginWriteAsync(db, ct);
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
    private async Task<SstPortalCourse> FindCourseAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstPortalCourses).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private static SstPortalCourseRow ToRow(SstPortalCourse row) => new(row.Id, row.Number, row.Title, row.Instructor, row.CatalogId,
        row.Archived, row.PublishedRevision, row.PublishedDraft != row.Draft, row.Version);
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    internal static void CheckVersion(int actual, int expected) { if (actual != expected) throw new ConcurrentEdit(); }
    internal static ushort Next(int? maximum) => maximum is >= ushort.MaxValue
        ? throw new InvalidData("A sequência de registros chegou ao limite.") : (ushort)((maximum ?? 0) + 1);
    internal static SstPortalMaterial ReadMaterial(string json) => JsonSerializer.Deserialize<SstPortalMaterial>(json)
        ?? throw new InvalidOperationException("Conteúdo do curso indisponível.");
    internal static string Status(DateTimeOffset? completed, DateTimeOffset? canceled, DateTimeOffset? theory) =>
        canceled.HasValue ? Statuses[3] : completed.HasValue ? Statuses[2] : theory.HasValue ? Statuses[1] : Statuses[0];
    internal static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code)));

    private static SstPortalMaterial ValidateMaterial(SstPortalMaterial? material)
    {
        if (material?.Lessons is not { Length: >= 1 and <= 20 } || material.Questions is not { Length: >= 1 and <= 20 })
            throw new InvalidData("Informe de 1 a 20 aulas e de 1 a 20 questões.");
        var lessons = material.Lessons.Select(lesson =>
        {
            if (lesson is null) throw new InvalidData("Confira as aulas do curso.");
            var text = CompanyService.Text(lesson.Text, "Texto da aula", 4000, false);
            var video = CompanyService.Text(lesson.Video, "Endereço do vídeo", 500, false);
            if (video.Length > 0 && (!Uri.TryCreate(video, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || video.Any(char.IsWhiteSpace) || video.Contains('\\') || uri.UserInfo.Length > 0))
                throw new InvalidData("Informe um endereço HTTPS válido para o vídeo.");
            if (text.Length == 0 && video.Length == 0) throw new InvalidData("Inclua texto ou vídeo em todas as aulas.");
            return new SstPortalLesson(CompanyService.Text(lesson.Title, "Título da aula", 150), text, video);
        }).ToArray();
        var questions = material.Questions.Select(question =>
        {
            if (question?.Choices is not { Length: 3 } || question.Answer is < 0 or > 2)
                throw new InvalidData("Informe três alternativas e marque a resposta correta de cada questão.");
            var choices = question.Choices.Select(choice => CompanyService.Text(choice, "Alternativa", 300)).ToArray();
            if (choices.Distinct(StringComparer.OrdinalIgnoreCase).Count() != choices.Length)
                throw new InvalidData("Informe alternativas diferentes em cada questão.");
            return new SstPortalQuestion(CompanyService.Text(question.Prompt, "Enunciado", 500), choices, question.Answer);
        }).ToArray();
        return new(lessons, questions);
    }
}
