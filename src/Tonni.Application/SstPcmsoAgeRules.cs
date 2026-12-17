using System.Text.Json.Serialization;

namespace Tonni.Application;

public sealed record SstPcmsoAgeBand(int MinimumAge, int MaximumAge, int Months)
{
    [JsonIgnore] public string Description => $"{MinimumAge} a {MaximumAge} anos: {Months} meses";
}

public sealed partial class SstPcmso
{
    public const int AgeBandLimit = 6;
    public const int MaximumProtocolAge = 120;

    private static SstPcmsoAgeBand[]? NormalizeAgeBands(SstPcmsoProtocol rule)
    {
        if (rule.AgeBands is not { Length: > 0 } bands) return null;
        if (rule.Kind != SstExams.Periodic || bands.Length > AgeBandLimit || bands.Any(band =>
            band is null || band.MinimumAge < 0 || band.MaximumAge > MaximumProtocolAge ||
            band.MinimumAge > band.MaximumAge || band.Months is < 1 or > 120))
            throw new InvalidData($"Use até {AgeBandLimit} faixas em exames periódicos, com idades de 0 a {MaximumProtocolAge} anos e intervalos de 1 a 120 meses.");

        var ordered = bands.OrderBy(band => band.MinimumAge).ToArray();
        for (var i = 1; i < ordered.Length; i++)
            if (ordered[i].MinimumAge <= ordered[i - 1].MaximumAge)
                throw new InvalidData("As faixas de idade do mesmo protocolo não podem se sobrepor.");
        return ordered;
    }

    private static (bool Applicable, DateOnly? Due) PeriodicDeadline(SstPcmsoProtocol rule, DateOnly? birthDate, DateOnly? last, DateOnly day)
    {
        if (rule.AgeBands is not { Length: > 0 } bands)
            return (true, last.HasValue && rule.IntervalMonths is int standardMonths ? last.Value.AddMonths(standardMonths) : null);
        if (birthDate is not DateOnly birth || birth > day) return (false, null);

        int? Interval(DateOnly date)
        {
            var age = date.Year - birth.Year;
            if (birth.AddYears(age) > date) age--;
            return bands.FirstOrDefault(band => age >= band.MinimumAge && age <= band.MaximumAge)?.Months ?? rule.IntervalMonths;
        }

        var current = Interval(day);
        if (last is not DateOnly since || since < birth) return (current.HasValue, null);
        var boundaries = bands.SelectMany(band => new[] { birth.AddYears(band.MinimumAge), birth.AddYears(band.MaximumAge + 1) })
            .Where(boundary => boundary > since).Append(since).Distinct().Order().ToArray();
        for (var i = 0; i < boundaries.Length; i++)
        {
            var starts = boundaries[i];
            if (Interval(starts) is not int months) continue;
            var due = since.AddMonths(months);
            if (due < starts) due = starts;
            if (i + 1 < boundaries.Length && due >= boundaries[i + 1]) continue;
            return (current.HasValue || due <= day, due);
        }
        return (current.HasValue, null);
    }
}
