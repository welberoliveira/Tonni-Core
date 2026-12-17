namespace Tonni.Application;

public sealed record SstAbsenceBreakdownRow(Guid? Id, string Label, string? Context, int CalendarDays,
    int? WorkDaysLost, int? DaysWithoutSchedule);

public sealed record SstAbsenceBreakdowns(IReadOnlyList<SstAbsenceBreakdownRow> Establishments, IReadOnlyList<SstAbsenceBreakdownRow> Roles,
    IReadOnlyList<SstAbsenceBreakdownRow> ExposureGroups, IReadOnlyList<SstAbsenceBreakdownRow> PrimaryCodes)
{
    public IEnumerable<(string Category, IReadOnlyList<SstAbsenceBreakdownRow> Rows)> Sections()
    {
        yield return ("estabelecimento", Establishments);
        yield return ("função", Roles);
        yield return ("GHE", ExposureGroups);
        yield return ("CID principal", PrimaryCodes);
    }
}

public sealed partial class SstCertificates
{
    private readonly record struct BreakdownKey(Guid? Id, string Label, string? Context = null);
    private readonly record struct BreakdownCount(int Days, int Lost, int WithoutSchedule);

    private sealed record AbsenceDay(string Sector, BreakdownKey Site, BreakdownKey Role, IReadOnlyList<BreakdownKey> ExposureGroups,
        BreakdownKey Classification)
    {
        public static AbsenceDay From(Guid siteId, string site, string employer, string sector, string classification, SstCertificateOccupation? occupation)
        {
            static string? Context(params string[] bits) => string.Join(" · ", bits.Where(text => !string.IsNullOrWhiteSpace(text))) is { Length: > 0 } text ? text : null;
            var siteName = string.IsNullOrWhiteSpace(site) ? "Estabelecimento não informado" : site;
            var siteContext = Context(siteName, employer);
            var role = occupation is null ? new BreakdownKey(null, "Função não registrada no atestado")
                : new BreakdownKey(occupation.RoleId, occupation.Role, Context(sector, siteName, employer));
            BreakdownKey[] groups = occupation switch
            {
                null => [new(null, "GHE não registrado no atestado")],
                { Groups.Count: 0 } => [new(null, "Sem GHE vinculado")],
                _ => occupation.Groups.DistinctBy(group => group.Id)
                    .Select(group => new BreakdownKey(group.Id, $"{group.Code} · {group.Name}", siteContext)).ToArray()
            };
            return new(sector, new(siteId, siteName, Context(employer)), role, groups,
                new(null, string.IsNullOrWhiteSpace(classification) ? "Sem CID informado" : classification));
        }
    }

    private sealed class AbsenceBreakdownCounter(bool hasSchedule)
    {
        private readonly Dictionary<BreakdownKey, BreakdownCount> sites = [];
        private readonly Dictionary<BreakdownKey, BreakdownCount> roles = [];
        private readonly Dictionary<BreakdownKey, BreakdownCount> groups = [];
        private readonly Dictionary<BreakdownKey, BreakdownCount> classifications = [];

        public void Record(AbsenceDay source, SstWorkDayStatus? schedule)
        {
            Add(sites, source.Site, schedule);
            Add(roles, source.Role, schedule);
            Add(classifications, source.Classification, schedule);
            foreach (var group in source.ExposureGroups) Add(groups, group, schedule);
        }

        public SstAbsenceBreakdowns Read() => new(Rows(sites), Rows(roles), Rows(groups), Rows(classifications));

        private SstAbsenceBreakdownRow[] Rows(Dictionary<BreakdownKey, BreakdownCount> values) => values
            .OrderByDescending(item => item.Value.Days).ThenBy(item => item.Key.Label, StringComparer.Create(Portuguese, true))
            .ThenBy(item => item.Key.Context, StringComparer.Create(Portuguese, true)).ThenBy(item => item.Key.Id)
            .Select(item => new SstAbsenceBreakdownRow(item.Key.Id, item.Key.Label, item.Key.Context, item.Value.Days,
                hasSchedule ? item.Value.Lost : null, hasSchedule ? item.Value.WithoutSchedule : null)).ToArray();

        private static void Add(Dictionary<BreakdownKey, BreakdownCount> values, BreakdownKey key, SstWorkDayStatus? schedule)
        {
            var before = values.GetValueOrDefault(key);
            values[key] = new(before.Days + 1, before.Lost + (schedule == SstWorkDayStatus.Planned ? 1 : 0),
                before.WithoutSchedule + (schedule == SstWorkDayStatus.WithoutSchedule ? 1 : 0));
        }
    }
}
