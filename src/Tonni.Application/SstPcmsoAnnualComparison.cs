using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoAnnualBaseline(Guid Id, ushort Number, DateOnly From, DateOnly To)
{
    public string Code => RecordCode.Format(Number, SstPcmsoAnnualIssuance.Prefix);
}

public sealed record SstPcmsoAnnualChange(string Label, decimal? Previous, decimal? Current, bool Proportion = false)
{
    public decimal? Delta => Current - Previous;
    public string Display(decimal? value) => Proportion
        ? SstPcmsoClinicalPeriod.PercentText(value) : value?.ToString("0", CultureInfo.GetCultureInfo("pt-BR")) ?? "—";
    public string DisplayChange() => Delta is { } delta
        ? delta.ToString("+#,0.#;-#,0.#;0", CultureInfo.GetCultureInfo("pt-BR")) + (Proportion ? " p.p." : "") : "—";
}

public sealed record SstPcmsoAnnualComparison(SstPcmsoAnnualBaseline Previous, IReadOnlyList<SstPcmsoAnnualChange> Rows);

public sealed partial class SstPcmso
{
    private sealed record PriorAnnual(SstPcmsoAnnualBaseline Edition, SstPcmsoAnnual Report);

    private async Task<PriorAnnual?> PreviousAnnualAsync(Guid program, DateOnly start, CancellationToken ct)
    {
        var previous = await Local(db.SstPcmsoAnnualIssues).AsNoTracking().Where(row => row.ProgramId == program && row.To < start)
            .OrderByDescending(row => row.To).ThenByDescending(row => row.Number)
            .Select(row => new { row.Id, row.Number, row.From, row.To, row.Snapshot }).FirstOrDefaultAsync(ct);
        if (previous is null) return null;
        var saved = JsonSerializer.Deserialize<SstPcmsoAnnual>(previous.Snapshot, Json)
            ?? throw new InvalidData("A emissão anterior está indisponível para comparação.");
        if (saved.ClinicalResults is null) throw new InvalidData("A emissão anterior está sem os totais clínicos.");
        return new(new(previous.Id, previous.Number, previous.From, previous.To), saved);
    }

    private static SstPcmsoAnnualComparison CompareAnnual(SstPcmsoAnnual report, SstPcmsoClinicalSummary clinical, PriorAnnual previous)
    {
        var prior = previous.Report.ClinicalResults!.Current;
        var current = clinical.Current;
        SstPcmsoAnnualChange[] changes =
        [
            new("Trabalhadores com exames", previous.Report.Workers, report.Workers),
            new("Exames clínicos realizados", prior.Clinical, current.Clinical),
            new("Exames complementares realizados", prior.ComplementaryCount, current.ComplementaryCount),
            new("Complementares alterados", prior.Altered, current.Altered),
            new("Percentual de complementares alterados", prior.AlteredPercent, current.AlteredPercent, true),
            new("CATs oficiais registradas", prior.CatCount, current.CatCount),
            new("Incidência acumulada", prior.Diseases?.Total.Incidence, current.Diseases?.Total.Incidence, true),
            new("Prevalência no último dia observado", prior.Diseases?.Total.Prevalence, current.Diseases?.Total.Prevalence, true)
        ];
        return new(previous.Edition, changes);
    }
}
