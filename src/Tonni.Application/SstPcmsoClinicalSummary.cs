using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoComplementaryRow(string Procedure, string Role, int Normal, int Altered, int Unclassified)
{
    public int Performed => Normal + Altered + Unclassified;
    public decimal? AlteredPercent => SstPcmsoClinicalPeriod.Rate(Normal, Altered);
}

public sealed record SstPcmsoClinicalPeriod(DateOnly From, DateOnly To, int Clinical, int UnknownNature,
    IReadOnlyList<SstPcmsoComplementaryRow> Complementary, IReadOnlyList<SstPcmsoCatCount> Cats, SstPcmsoDiseaseStatistics? Diseases)
{
    public int ComplementaryCount => Complementary.Sum(row => row.Performed);
    public int Normal => Complementary.Sum(row => row.Normal);
    public int Altered => Complementary.Sum(row => row.Altered);
    public int Unclassified => Complementary.Sum(row => row.Unclassified);
    public int CatCount => Cats.Sum(row => row.Count);
    public decimal? AlteredPercent => Rate(Normal, Altered);
    public static string PercentText(decimal? value) => value.HasValue
        ? value.Value.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR")) + "%" : "—";
    internal static decimal? Rate(int normal, int altered) => normal + altered == 0 ? null : Math.Round(100m * altered / (normal + altered), 1);
}

public sealed record SstPcmsoClinicalSummary(SstPcmsoClinicalPeriod Current, SstPcmsoClinicalPeriod? Previous);

public sealed partial class SstPcmso
{
    private async Task<SstPcmsoClinicalSummary> ClinicalSummaryAsync(Guid id, IQueryable<SstExam> linked,
        DateOnly from, DateOnly to, SstPcmsoClinicalPeriod? issuedPrior, CancellationToken ct)
    {
        var program = await FindAsync(id, false, ct);
        var through = to <= SstTrainings.Today ? to : SstTrainings.Today;
        var current = await ClinicalPeriodAsync(program, linked, from, to, through, ct);
        var priorThrough = through.Year > 1000 ? through.AddYears(-1) : through;
        var previous = issuedPrior ?? (from.Year > 1000
            ? await ClinicalPeriodAsync(program, linked, from.AddYears(-1), to.AddYears(-1), priorThrough, ct) : null);
        await LogAsync(id, "sst.pcmso_relatorio_clinico_consultar", null, ct);
        return new(current, previous);
    }

    private async Task<SstPcmsoClinicalPeriod> ClinicalPeriodAsync(SstPcmsoProgram program, IQueryable<SstExam> linked,
        DateOnly from, DateOnly to, DateOnly clinicalThrough, CancellationToken ct)
    {
        var exams = linked.Where(row => row.Status == SstExams.Performed && (row.PerformedOn ?? row.Day) >= from && (row.PerformedOn ?? row.Day) <= to);
        var latest = Local(SstExams.LatestClassifications(db)).AsNoTracking();
        var counts = await (from exam in exams
                            join result in latest on exam.Id equals result.ExamId into revisions
                            from result in revisions.DefaultIfEmpty()
                            group result by new { result.Nature, result.Procedure, exam.Role } into rows
                            select new { rows.Key.Nature, rows.Key.Procedure, rows.Key.Role, Count = rows.Count(),
                                Normal = rows.Count(row => row.Outcome == SstExams.NormalOutcome),
                                Altered = rows.Count(row => row.Outcome == SstExams.AbnormalOutcome) }).ToArrayAsync(ct);
        var clinical = counts.Where(row => row.Nature == SstExams.ClinicalExam).Sum(row => row.Count);
        var unknown = counts.Where(row => row.Nature is not (SstExams.ClinicalExam or SstExams.ComplementaryExam)).Sum(row => row.Count);
        var complementary = counts.Where(row => row.Nature == SstExams.ComplementaryExam).OrderBy(row => row.Procedure).ThenBy(row => row.Role)
            .Select(row => new SstPcmsoComplementaryRow(row.Procedure, row.Role.Length == 0 ? "Função não informada" : row.Role,
                row.Normal, row.Altered, row.Count - row.Normal - row.Altered)).ToArray();
        return new(from, to, clinical, unknown, complementary, await CatCountsAsync(program, from, to, ct),
            await DiseaseStatisticsAsync(program, from, clinicalThrough, ct));
    }

    private static void ClinicalLines(List<string> lines, string title, SstPcmsoClinicalPeriod period)
    {
        lines.AddRange(["", $"{title} · {period.From:dd/MM/yyyy} a {period.To:dd/MM/yyyy}",
            $"Clínicos realizados: {period.Clinical} · Complementares realizados: {period.ComplementaryCount} · Natureza não informada: {period.UnknownNature}",
            $"Complementares: {period.Normal} normais · {period.Altered} alterados · {period.Unclassified} sem classificação · {SstPcmsoClinicalPeriod.PercentText(period.AlteredPercent)} alterados",
            "O percentual usa os resultados classificados como normal ou alterado."]);
        lines.AddRange(period.Complementary.Select(row => $"{row.Procedure} · {row.Role}: {row.Performed} realizados · {row.Normal} normais · " +
            $"{row.Altered} alterados · {row.Unclassified} sem classificação · {SstPcmsoClinicalPeriod.PercentText(row.AlteredPercent)} alterados"));
        lines.AddRange(["", $"CATs oficiais registradas no período: {period.CatCount}", CatReportBasis]);
        lines.AddRange(period.Cats.Select(row => $"{row.Communication} · {row.Occurrence}" +
            (row.DiseaseCode.Length == 0 ? "" : $" · CID {row.DiseaseCode}") + $" · {row.Count}"));
        DiseaseLines(lines, period.Diseases);
    }
}
