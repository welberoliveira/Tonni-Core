using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstExamClassificationInput(int Version, string? Nature, string? Procedure, string? Outcome);
public sealed record SstExamClassificationView(int Version, string Nature, string Procedure, string? Outcome,
    DateTimeOffset? Updated, string? Author);

public sealed partial class SstExams
{
    public const string ClinicalExam = "Clínico";
    public const string ComplementaryExam = "Complementar";
    public const string UnknownNature = "Não informada";
    public const string NormalOutcome = "Normal";
    public const string AbnormalOutcome = "Alterado";

    internal static IQueryable<SstExamClassification> LatestClassifications(TonniDb db) => db.SstExamClassifications.Where(row =>
        !db.SstExamClassifications.Any(newer => newer.CompanyId == row.CompanyId && newer.BranchId == row.BranchId
            && newer.ExamId == row.ExamId && newer.ExamVersion > row.ExamVersion));

    public async Task<SstExamClassificationView> ClassificationAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Clinical);
        var row = await Visible.AsNoTracking().Where(exam => exam.Id == id).Select(exam => new { exam.Version, exam.Status }).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        CheckCompleted(row.Status);
        var latest = await (from classification in Classifications().AsNoTracking()
                            join author in db.Accounts.AsNoTracking() on classification.AuthorId equals author.Id
                            where classification.ExamId == id
                            orderby classification.ExamVersion descending
                            select new SstExamClassificationView(row.Version, classification.Nature,
                                classification.Procedure, classification.Outcome, classification.Created, author.Name)).FirstOrDefaultAsync(ct);
        audit.Log(id, "sst.exame_classificacao_consultar");
        await db.SaveChangesAsync(ct);
        return latest ?? new(row.Version, UnknownNature, "", null, null, null);
    }

    public async Task ClassifyAsync(Guid id, SstExamClassificationInput input, CancellationToken ct)
    {
        Require();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct);
        var row = await FindAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        CheckCompleted(row.Status);
        var nature = input.Nature;
        if (nature is not (ClinicalExam or ComplementaryExam or UnknownNature))
            throw new InvalidData("Selecione a natureza do exame realizado.");
        if (nature == ClinicalExam && row.Kind == Audiometry)
            throw new InvalidData("Registre a audiometria como complementar ou deixe a natureza não informada.");
        var procedure = nature == ComplementaryExam ? CompanyService.Text(input.Procedure, "Tipo de exame complementar", 150) : "";
        if (procedure.Any(char.IsControl)) throw new InvalidData("Informe o tipo de exame em uma linha.");
        var outcome = nature == ComplementaryExam && !string.IsNullOrWhiteSpace(input.Outcome) ? input.Outcome : null;
        if (outcome is not (null or NormalOutcome or AbnormalOutcome))
            throw new InvalidData("Selecione um resultado válido para o exame complementar.");
        var current = await Classifications().AsNoTracking().Where(item => item.ExamId == id).OrderByDescending(item => item.ExamVersion)
            .Select(item => new { item.Nature, item.Procedure, item.Outcome }).FirstOrDefaultAsync(ct);
        if ((current?.Nature ?? UnknownNature) == nature && (current?.Procedure ?? "") == procedure && current?.Outcome == outcome) return;

        row.Version++;
        db.SstExamClassifications.Add(new SstExamClassification { CompanyId = Company, BranchId = Branch, ExamId = id,
            AuthorId = Actor, Nature = nature, Procedure = procedure, Outcome = outcome, ExamVersion = row.Version, Created = DateTimeOffset.UtcNow });
        audit.Log(id, "sst.exame_classificacao_registrar");
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<SstExamClassification> Classifications() => db.SstExamClassifications.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private static void CheckCompleted(string status)
    {
        if (status != Performed) throw new InvalidData("Registre a realização antes de classificar o exame.");
    }
}
