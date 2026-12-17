using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoDiseaseStatistic(string Function, int AtRisk, int NewlyConfirmed, int FollowedAtEnd, int WithActiveDisease)
{
    public decimal? Incidence => SstPcmsoClinicalPeriod.Rate(AtRisk - NewlyConfirmed, NewlyConfirmed);
    public decimal? Prevalence => SstPcmsoClinicalPeriod.Rate(FollowedAtEnd - WithActiveDisease, WithActiveDisease);
}

public sealed record SstPcmsoDiseaseStatistics(DateOnly Through, SstPcmsoDiseaseStatistic Total, IReadOnlyList<SstPcmsoDiseaseStatistic> Functions,
    int? WorkersWithoutFollowup);

public sealed partial class SstPcmso
{
    public const string DiseaseIncidenceBasis = "Incidência acumulada: primeiros registros confirmados entre trabalhadores já acompanhados no início, sem diagnóstico ocupacional anterior registrado. A função é a do início do período.";
    public const string DiseasePrevalenceBasis = "Prevalência no encerramento: trabalhadores acompanhados no último dia observado com pelo menos um caso ativo, pela função nessa data.";

    private async Task<SstPcmsoDiseaseStatistics?> DiseaseStatisticsAsync(SstPcmsoProgram program, DateOnly start, DateOnly through, CancellationToken ct)
    {
        if (through < start) return null;
        var intervals = await (from entry in ScopedFollowup(program).AsNoTracking()
                               join role in Local(db.SstRoles).AsNoTracking() on entry.RoleId equals role.Id
                               where entry.Active && entry.From <= through && (entry.Through == null || entry.Through >= start)
                               select new { entry.WorkerId, entry.From, entry.Through, entry.RoleId, Function = role.Sector + " · " + role.Name })
            .ToArrayAsync(ct);
        var cases = await ScopedDiseases(program).Where(row => row.Active && row.ConfirmedOn <= through)
            .Select(row => new { row.WorkerId, row.ConfirmedOn, row.EndedOn }).ToArrayAsync(ct);
        var byWorker = intervals.ToLookup(row => row.WorkerId);
        var first = cases.GroupBy(row => row.WorkerId).ToDictionary(group => group.Key, group => group.Min(row => row.ConfirmedOn));
        var activeAtEnd = cases.Where(row => row.EndedOn == null || row.EndedOn > through).Select(row => row.WorkerId).ToHashSet();
        var roles = intervals.GroupBy(row => new { row.RoleId, row.Function }).OrderBy(group => group.Key.Function);
        var functions = roles.Select(role =>
        {
            var baseline = role.Where(row => row.From <= start && (row.Through == null || row.Through >= start))
                .Where(row => !first.TryGetValue(row.WorkerId, out var confirmation) || confirmation >= start).ToArray();
            var incident = baseline.Count(row => first.TryGetValue(row.WorkerId, out var confirmation)
                && byWorker[row.WorkerId].Any(interval => interval.From <= confirmation && (interval.Through == null || interval.Through >= confirmation)));
            var ending = role.Where(row => row.From <= through && (row.Through == null || row.Through >= through)).ToArray();
            return new SstPcmsoDiseaseStatistic(role.Key.Function, baseline.Length, incident, ending.Length,
                ending.Count(row => activeAtEnd.Contains(row.WorkerId)));
        }).ToArray();
        var total = new SstPcmsoDiseaseStatistic("Total do recorte", functions.Sum(row => row.AtRisk), functions.Sum(row => row.NewlyConfirmed),
            functions.Sum(row => row.FollowedAtEnd), functions.Sum(row => row.WithActiveDisease));
        int? uncovered = RestrictedScope(program) ? null : cases.Where(row => (row.EndedOn == null || row.EndedOn > start)
            && !byWorker[row.WorkerId].Any(interval => (interval.Through == null || interval.Through >= row.ConfirmedOn)
                && (row.EndedOn == null || interval.From < row.EndedOn))).Select(row => row.WorkerId).Distinct().Count();
        return new(through, total, functions, uncovered);
    }

    private static void DiseaseLines(List<string> lines, SstPcmsoDiseaseStatistics? statistics)
    {
        lines.AddRange(["", "Doenças relacionadas ao trabalho", DiseaseIncidenceBasis, DiseasePrevalenceBasis]);
        if (statistics is null)
        {
            lines.Add("O período de observação ainda não começou.");
            return;
        }
        lines.Add($"Último dia observado: {statistics.Through:dd/MM/yyyy}");
        if (statistics.WorkersWithoutFollowup is > 0)
            lines.Add($"Trabalhadores com caso registrado e sem acompanhamento coincidente: {statistics.WorkersWithoutFollowup}");
        lines.AddRange(statistics.Functions.Prepend(statistics.Total).Select(row =>
            $"{row.Function} · Incidência {SstPcmsoClinicalPeriod.PercentText(row.Incidence)} ({row.NewlyConfirmed}/{row.AtRisk}) · " +
            $"Prevalência {SstPcmsoClinicalPeriod.PercentText(row.Prevalence)} ({row.WithActiveDisease}/{row.FollowedAtEnd})"));
    }
}
