using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record SstAbsenceMetric(string Label, int Count);
public sealed record SstAbsenceWorker(Guid Id, string Name, string Registration, int Days);
public sealed record SstAbsenceDashboard(DateOnly From, DateOnly To, int Certificates, int Workers, int CalendarDays, int AbsentToday,
    IReadOnlyList<SstAbsenceMetric> Months, IReadOnlyList<SstAbsenceMetric> Sectors, IReadOnlyList<SstAbsenceMetric> Codes,
    IReadOnlyList<SstAbsenceMetric> Groups, IReadOnlyList<SstAbsenceWorker> Ranking)
{
    public int WithoutClassification { get; init; }
    public int WorkersWithCertificate { get; init; }
    public SstWorkDayTotals? WorkDays { get; init; }
    public string? WorkDaysNote { get; init; }
    public SstAbsenceBreakdowns Breakdowns { get; init; } = new([], [], [], []);
    public decimal AverageDaysPerCertificate => Certificates > 0 ? decimal.Round((decimal)CalendarDays / Certificates, 1) : 0;
}

public sealed partial class SstCertificates
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public bool MayManageWorkDays => access.Unit.Administrator && access.Unit.Can(Tonni.Modules.Permission.Operations);
    public static IReadOnlyList<(string Key, string Label)> Periods { get; } =
        [("mes", "Último mês"), ("trimestre", "Últimos 3 meses"), ("semestre", "Últimos 6 meses"), ("doze", "Últimos 12 meses"),
         ("vinte-quatro", "Últimos 24 meses"), ("ano", "Este ano"), ("anterior", "Ano passado"), ("datas", "Escolher datas")];

    public async Task<SstAbsenceDashboard> DashboardAsync(SstCertificateFilter filter, string? period, bool export, CancellationToken ct)
    {
        Require();
        access.Require(Tonni.Modules.Permission.Reports);
        var today = SstTrainings.Today;
        var (start, end) = ResolvePeriod(period, filter.From, filter.To, today);
        var scoped = Filter(filter with { Status = Registered, From = null, To = null, Today = false });
        var periodRows = scoped.Where(row => row.StartsOn <= end && row.EndsOn >= start);
        var registered = await periodRows.CountAsync(ct);
        var withoutClassification = await periodRows.CountAsync(row => row.Classification == "", ct);
        var workersWithCertificate = await periodRows.Select(row => row.WorkerId).Distinct().CountAsync(ct);
        var rows = await periodRows.Where(row => row.CountsAsAbsence)
            .OrderByDescending(row => row.StartsOn).ThenByDescending(row => row.Number).Take(5001)
            .Select(row => new { row.WorkerId, row.Worker, row.Registration, row.Sector, row.StartsOn, row.EndsOn,
                row.Classification, row.ClassificationGroup, row.EstablishmentId, row.Establishment, row.Employer,
                row.OccupationalSnapshot }).ToArrayAsync(ct);
        if (rows.Length > 5000) throw new InvalidData("Reduza o período ou escolha um estabelecimento para consultar até 5.000 afastamentos.");
        var absentToday = await LeavesAt(scoped, today).Select(row => row.WorkerId).Distinct().CountAsync(ct);
        var note = !access.Unit.Administrator ? "A taxa consolidada requer acesso a todos os atestados da filial."
            : filter.Encounter.HasValue || !string.IsNullOrWhiteSpace(filter.Search)
                ? "Limpe a busca ou o filtro de atendimento para apurar os dias previstos da população selecionada." : null;
        var plan = note is null ? await SstWorkSchedules.ReadPlanAsync(db, access, filter, start, end < today ? end : today, ct) : null;
        var months = new Dictionary<DateOnly, int>();
        var sectors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var ranking = new List<SstAbsenceWorker>();
        var breakdowns = new AbsenceBreakdownCounter(plan is not null);
        foreach (var worker in rows.GroupBy(row => row.WorkerId))
        {
            // O documento com o início mais recente prevalece nas sobreposições.
            var days = new Dictionary<int, AbsenceDay>();
            foreach (var absence in worker)
            {
                var first = Math.Max(start.DayNumber, absence.StartsOn.DayNumber);
                var last = Math.Min(end.DayNumber, absence.EndsOn.DayNumber);
                var source = AbsenceDay.From(absence.EstablishmentId, absence.Establishment, absence.Employer, absence.Sector,
                    absence.Classification, ReadOccupation(absence.OccupationalSnapshot));
                for (var day = first; day <= last; day++) days.TryAdd(day, source);
            }
            var person = worker.First();
            ranking.Add(new(worker.Key, person.Worker, person.Registration, days.Count));
            foreach (var (day, source) in days)
            {
                breakdowns.Record(source, plan?.RecordAbsence(worker.Key, day));
                var date = DateOnly.FromDayNumber(day);
                var key = new DateOnly(date.Year, date.Month, 1);
                months[key] = months.GetValueOrDefault(key) + 1;
                var name = source.Sector.Length > 0 ? source.Sector : "Sem setor informado";
                sectors[name] = sectors.GetValueOrDefault(name) + 1;
            }
        }
        var firstMonth = new DateOnly(start.Year, start.Month, 1);
        var count = (end.Year - start.Year) * 12 + end.Month - start.Month + 1;
        var series = Enumerable.Range(0, count).Select(index => firstMonth.AddMonths(index))
            .Select(month => new SstAbsenceMetric(month.ToString("MMM/yyyy", Portuguese), months.GetValueOrDefault(month))).ToArray();
        var sectorRows = sectors.OrderByDescending(row => row.Value).ThenBy(row => row.Key).Select(row => new SstAbsenceMetric(row.Key, row.Value)).ToArray();
        var people = ranking.OrderByDescending(row => row.Days).ThenBy(row => row.Name).ThenBy(row => row.Id).ToArray();
        await AuditAsync(Branch, export ? "sst.absenteismo_exportar" : "sst.absenteismo_consultar", ct);
        return new(start, end, registered, people.Length, people.Sum(row => row.Days), absentToday, series, sectorRows,
            Frequency(rows.Select(row => row.Classification)), Frequency(rows.Select(row => row.ClassificationGroup)), people)
        {
            WithoutClassification = withoutClassification,
            WorkersWithCertificate = workersWithCertificate,
            WorkDays = plan?.Totals(),
            WorkDaysNote = note,
            Breakdowns = breakdowns.Read()
        };
    }

    private static SstAbsenceMetric[] Frequency(IEnumerable<string> values) => values.Where(value => value.Length > 0)
        .GroupBy(value => value, StringComparer.OrdinalIgnoreCase).Select(group => new SstAbsenceMetric(group.Key, group.Count()))
        .OrderByDescending(row => row.Count).ThenBy(row => row.Label).ToArray();

    internal static (DateOnly Start, DateOnly End) ResolvePeriod(string? period, DateOnly? from, DateOnly? to, DateOnly today)
    {
        var kind = string.IsNullOrEmpty(period) ? from.HasValue || to.HasValue ? "datas" : "mes" : period;
        var (start, end) = kind switch
        {
            "mes" => (today.AddMonths(-1).AddDays(1), today),
            "trimestre" => (today.AddMonths(-3).AddDays(1), today),
            "semestre" => (today.AddMonths(-6).AddDays(1), today),
            "doze" => (today.AddMonths(-12).AddDays(1), today),
            "vinte-quatro" => (today.AddMonths(-24).AddDays(1), today),
            "ano" => (new DateOnly(today.Year, 1, 1), today),
            "anterior" => (new DateOnly(today.Year - 1, 1, 1), new DateOnly(today.Year - 1, 12, 31)),
            "datas" when (from ?? to) is { } boundary =>
                (from ?? new DateOnly(boundary.Year, boundary.Month, 1), to ?? (boundary > today ? boundary : today)),
            _ => throw new InvalidData("Selecione um período ou informe uma data do painel.")
        };
        if (start.Year < 1000 || end == DateOnly.MaxValue || end < start || end.DayNumber - start.DayNumber >= 731)
            throw new InvalidData("Selecione um período de até 731 dias.");
        return (start, end);
    }
}
