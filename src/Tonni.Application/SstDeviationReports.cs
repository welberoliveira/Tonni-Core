using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstDeviationFilter(DateOnly? From = null, DateOnly? Through = null, Guid? Site = null, Guid? Auditor = null,
    Guid? Leader = null, string? Route = null, string? Employment = null, Guid? Contractor = null, Guid? Category = null,
    bool Unclassified = false, bool ExactCategory = false, Guid? PrincipalSite = null);
public sealed record SstDeviationCount(int Inspections, int Deviations)
{
    public decimal Rate => Inspections == 0 ? 0 : Math.Round(100m * Deviations / Inspections, 1);
}
public sealed record SstDeviationMonth(DateOnly Month, SstDeviationCount Count);
public sealed record SstDeviationGroup(Guid? Id, string Category, string? Subcategory, int Count, int[] Monthly);
public sealed record SstDeviationMetric(int Realized, int? Target)
{
    public decimal? Percent => Target > 0 ? Math.Round(100m * Realized / Target.Value, 1) : null;
}
public sealed record SstDeviationPerformance(DateOnly Month, Guid Person, string Name, Guid? LeaderId, string? Leader,
    string? PrincipalSite, string? Route, SstDeviationMetric Inspections, SstDeviationMetric Deviations);
public sealed record SstDeviationEntry
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public string Code => RecordCode.Format(Number, "IN");
    public DateOnly Day { get; init; }
    public string Site { get; init; } = "";
    public string Location { get; init; } = "";
    public Guid AuditorId { get; init; }
    public string Auditor { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Deviation { get; init; } = "";
    public Guid? CategoryId { get; init; }
    public string? Category { get; init; }
    public Guid? ParentId { get; init; }
    public string? Parent { get; init; }
    public string? Employment { get; init; }
    public string? Contractor { get; init; }
}
public sealed record SstDeviationReport(DateOnly From, DateOnly Through, SstDeviationCount Total, SstDeviationMonth[] Months,
    SstDeviationGroup[] Categories, SstDeviationPerformance[] Auditors, SstDeviationPerformance[] Leaders,
    SstDeviationEntry[] Entries, bool HasNext);
public sealed record SstDeviationReportOptions(SstChoice[] Auditors, SstChoice[] Leaders, string[] Routes);

public sealed class SstDeviationReports(TonniDb db, Access access, AccessService audit, SstInspections inspections, SstDeviationConfiguration configuration)
{
    public static readonly IReadOnlyList<string> Sections = ["tudo", "meses", "categorias", "auditores", "lideres", "registros"];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstDeviationGoalRow> Plans => configuration.GoalRows().Where(row => row.Record.Active
        && (access.Unit.Administrator || row.Record.AuditorId == access.User.Id));
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");
    public void Require()
    {
        inspections.Require();
        access.Require(Permission.Reports);
    }

    public async Task<SstDeviationReportOptions> OptionsAsync(CancellationToken ct)
    {
        Require();
        var plans = await Plans.Select(row => new { row.Record.LeaderId, row.Leader, row.Record.Route }).Distinct().ToArrayAsync(ct);
        var auditors = await (from member in Local(db.Memberships)
                              join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                              where access.Unit.Administrator || account.Id == access.User.Id
                              orderby account.Name
                              select new SstChoice(account.Id, account.Name, null)).ToArrayAsync(ct);
        return new(auditors, plans.Where(row => row.LeaderId.HasValue && row.Leader is not null).DistinctBy(row => row.LeaderId)
            .OrderBy(row => row.Leader).Select(row => new SstChoice(row.LeaderId!.Value, row.Leader!)).ToArray(),
            plans.Select(row => row.Route).Where(route => route.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray());
    }

    public async Task<SstDeviationReport> ReadAsync(SstDeviationFilter filter, int page, CancellationToken ct)
    {
        Require();
        var result = await CalculateAsync(filter, ct);
        var offset = (Math.Clamp(page, 1, 10000) - 1) * SstDeviationConfiguration.PageSize;
        await AuditAsync("sst.desvio_painel", ct);
        return result with { Entries = result.Entries.Skip(offset).Take(SstDeviationConfiguration.PageSize).ToArray(),
            HasNext = result.Entries.Length > offset + SstDeviationConfiguration.PageSize };
    }

    private async Task<SstDeviationReport> CalculateAsync(SstDeviationFilter filter, CancellationToken ct)
    {
        var today = SstTrainings.Today;
        var through = filter.Through ?? today;
        var from = filter.From ?? new DateOnly(through.Year, through.Month, 1);
        if (from.Year < 1000 || through.Year > 9998 || through < from)
            throw new InvalidData("Informe um período válido para consultar os desvios.");
        if (filter.Employment is not null && !SstStructure.EmploymentKinds.Contains(filter.Employment)
            || filter.Category.HasValue && filter.Unclassified)
            throw new InvalidData("Confira o vínculo observado e a categoria do desvio.");
        var route = CompanyService.Text(filter.Route, "Rota", 100, false);
        var plans = await Plans.Where(row => row.Record.Year >= from.Year && row.Record.Year <= through.Year
            && (filter.Auditor == null || row.Record.AuditorId == filter.Auditor)).ToArrayAsync(ct);
        var allPlans = plans.ToDictionary(row => (row.Record.AuditorId, row.Record.Year));
        bool SamePlan(SstDeviationGoalRow? plan) => (route.Length == 0 || string.Equals(route, plan?.Record.Route, StringComparison.OrdinalIgnoreCase))
            && (filter.Leader is null || plan?.Record.LeaderId == filter.Leader)
            && (filter.PrincipalSite is null || plan?.Record.EstablishmentId == filter.PrincipalSite);
        var records = inspections.Assigned.AsNoTracking().Where(row => row.Active && row.Completed.HasValue && row.Day >= from && row.Day <= through);
        if (filter.Site.HasValue) records = records.Where(row => row.EstablishmentId == filter.Site);
        if (filter.Auditor.HasValue) records = records.Where(row => row.ResponsibleId == filter.Auditor);
        if (filter.Employment is not null) records = records.Where(row => row.ObservedEmployment == filter.Employment);
        if (filter.Contractor.HasValue) records = records.Where(row => row.ObservedContractorId == filter.Contractor);
        if (filter.Unclassified) records = records.Where(row => row.Deviation != "" && row.DeviationCategoryId == null);
        var query = from row in records
                    join site in Local(db.SstEstablishments) on row.EstablishmentId equals site.Id
                    join category in Local(db.SstDeviationCategories) on row.DeviationCategoryId equals (Guid?)category.Id into categories
                    from category in categories.DefaultIfEmpty()
                    join parent in Local(db.SstDeviationCategories) on category.ParentId equals (Guid?)parent.Id into parents
                    from parent in parents.DefaultIfEmpty()
                    join contractor in Local(db.ClientUnits) on row.ObservedContractorId equals (Guid?)contractor.Id into contractors
                    from contractor in contractors.DefaultIfEmpty()
                    join client in db.Clients.AsNoTracking() on contractor.ClientId equals client.Id into clients
                    from client in clients.DefaultIfEmpty()
                    where filter.Category == null || row.DeviationCategoryId == filter.Category || !filter.ExactCategory && category.ParentId == filter.Category
                    orderby row.Day descending, row.Number descending
                    select new SstDeviationEntry { Id = row.Id, Number = row.Number, Day = row.Day!.Value, Site = site.Name,
                        Location = row.Location, AuditorId = row.ResponsibleId, Auditor = row.Responsible, Kind = row.Kind, Deviation = row.Deviation,
                        CategoryId = row.DeviationCategoryId, Category = category.Name, ParentId = category.ParentId, Parent = parent.Name,
                        Employment = row.ObservedEmployment, Contractor = client.Name };
        var actual = (await query.ToArrayAsync(ct)).Where(row => SamePlan(allPlans.GetValueOrDefault((row.AuditorId, row.Day.Year)))).ToArray();
        var calendar = actual.GroupBy(row => Month(row.Day)).ToDictionary(group => group.Key, Count);
        var matchingPlans = plans.Where(SamePlan).ToArray();
        var months = ReportMonths(from, through, matchingPlans, calendar.Keys);
        var entries = actual.Where(row => row.Deviation.Length > 0).ToArray();
        var grouped = entries.GroupBy(row => new { row.CategoryId, row.Category, row.Parent })
            .Select(group =>
            {
                var monthly = group.GroupBy(row => Month(row.Day)).ToDictionary(rows => rows.Key, rows => rows.Count());
                return new SstDeviationGroup(group.Key.CategoryId, group.Key.Parent ?? group.Key.Category ?? "Sem categoria",
                    group.Key.Parent is null ? null : group.Key.Category, group.Count(), months.Select(month => monthly.GetValueOrDefault(month)).ToArray());
            })
            .OrderBy(group => group.Category).ThenBy(group => group.Subcategory).ToArray();
        var auditors = Performance(actual, matchingPlans, months).ToArray();
        var leaders = auditors.Where(row => row.LeaderId.HasValue).GroupBy(row => new { row.Month, row.LeaderId, row.Leader })
            .Select(group => new SstDeviationPerformance(group.Key.Month, group.Key.LeaderId!.Value, group.Key.Leader ?? "",
                null, null, null, null, Sum(group.Select(row => row.Inspections)), Sum(group.Select(row => row.Deviations))))
            .OrderBy(row => row.Month).ThenBy(row => row.Name).ToArray();
        return new(from, through, Count(actual), months.Select(month => new SstDeviationMonth(month,
            calendar.GetValueOrDefault(month) ?? new(0, 0))).ToArray(), grouped, auditors, leaders, entries, false);
    }

    private static IEnumerable<SstDeviationPerformance> Performance(SstDeviationEntry[] actual, IEnumerable<SstDeviationGoalRow> plans, DateOnly[] months)
    {
        var groups = actual.GroupBy(row => (Month: Month(row.Day), AuditorId: row.AuditorId)).ToDictionary(group => group.Key);
        var indicators = new List<SstDeviationPerformance>();
        foreach (var plan in plans)
        {
            var inspections = SstDeviationGoalRow.Targets(plan.Record.InspectionTargets);
            var deviations = SstDeviationGoalRow.Targets(plan.Record.DeviationTargets);
            foreach (var month in months.Where(month => month.Year == plan.Record.Year))
            {
                var index = month.Month - 1;
                groups.Remove((month, plan.Record.AuditorId), out var rows);
                if (rows is null && inspections[index] is null && deviations[index] is null) continue;
                var count = Count(rows ?? Enumerable.Empty<SstDeviationEntry>());
                indicators.Add(new(month, plan.Record.AuditorId, plan.Auditor, plan.Record.LeaderId, plan.Leader, plan.Establishment, plan.Record.Route,
                    new(count.Inspections, inspections[index]), new(count.Deviations, deviations[index])));
            }
        }
        foreach (var group in groups.Values)
        {
            var count = Count(group);
            indicators.Add(new(group.Key.Month, group.Key.AuditorId, group.First().Auditor, null, null, null, null,
                new(count.Inspections, null), new(count.Deviations, null)));
        }
        return indicators.OrderBy(row => row.Month).ThenBy(row => row.Name).ThenBy(row => row.Person);
    }

    private static SstDeviationMetric Sum(IEnumerable<SstDeviationMetric> metrics)
    {
        var set = metrics.ToArray();
        var target = set.Sum(metric => metric.Target);
        return target > 0 ? new(set.Where(metric => metric.Target.HasValue).Sum(metric => metric.Realized), target)
            : new(set.Sum(metric => metric.Realized), null);
    }

    private static SstDeviationCount Count(IEnumerable<SstDeviationEntry> entries)
    {
        var inspections = 0;
        var deviations = 0;
        foreach (var row in entries)
        {
            inspections++;
            if (row.Deviation.Length > 0) deviations++;
        }
        return new(inspections, deviations);
    }

    private static DateOnly Month(DateOnly day) => new(day.Year, day.Month, 1);
    private static DateOnly[] ReportMonths(DateOnly from, DateOnly through, IEnumerable<SstDeviationGoalRow> plans, IEnumerable<DateOnly> actual)
    {
        var periodStart = Month(from);
        var periodEnd = Month(through);
        var count = (periodEnd.Year - periodStart.Year) * 12 + periodEnd.Month - periodStart.Month + 1;
        if (count <= 12) return Enumerable.Range(0, count).Select(periodStart.AddMonths).ToArray();
        var planned = plans.SelectMany(plan =>
        {
            var inspections = SstDeviationGoalRow.Targets(plan.Record.InspectionTargets);
            var deviations = SstDeviationGoalRow.Targets(plan.Record.DeviationTargets);
            return Enumerable.Range(0, 12).Where(month => inspections[month].HasValue || deviations[month].HasValue)
                .Select(month => new DateOnly(plan.Record.Year, month + 1, 1));
        });
        return actual.Concat(planned.Where(month => month >= periodStart && month <= periodEnd)).Distinct().Order().ToArray();
    }

    public async Task<SstPreventionFile> ExportAsync(SstDeviationFilter filter, string section, CancellationToken ct)
    {
        Require();
        if (!Sections.Contains(section)) throw new InvalidData("Selecione uma seção válida.");
        var report = await CalculateAsync(filter, ct);
        var csv = new StringBuilder();
        void Line(params string?[] cells) => csv.AppendJoin(';', cells.Select(Cell)).Append("\r\n");
        bool Include(string part) => section == "tudo" || part == section;
        string Number(int? value) => value?.ToString(Culture) ?? "";
        string Percent(decimal? value) => value?.ToString("0.0", Culture) ?? "";
        string Competence(DateOnly month) => month.ToString("MM/yyyy", Culture);
        Line("Controle de desvios", report.From.ToString("dd/MM/yyyy", Culture), report.Through.ToString("dd/MM/yyyy", Culture));
        if (Include("meses"))
        {
            Line("Competência", "Inspeções concluídas", "Desvios", "% com desvio");
            foreach (var row in report.Months) Line(Competence(row.Month), Number(row.Count.Inspections), Number(row.Count.Deviations), Percent(row.Count.Rate));
            Line("Total", Number(report.Total.Inspections), Number(report.Total.Deviations), Percent(report.Total.Rate));
            Line();
        }
        if (Include("categorias"))
        {
            Line(["Categoria", "Subcategoria", .. report.Months.Select(row => Competence(row.Month)), "Total"]);
            foreach (var row in report.Categories)
                Line([row.Category, row.Subcategory, .. row.Monthly.Select(count => Number(count)), Number(row.Count)]);
            Line();
        }
        foreach (var (name, title, rows) in new[] { ("auditores", "Auditor", report.Auditors), ("lideres", "Líder", report.Leaders) })
        {
            if (!Include(name)) continue;
            Line("Competência", title, "Líder do auditor", "Estabelecimento principal", "Rota", "Inspeções realizadas", "Meta de inspeções", "% da meta de inspeções",
                "Desvios registrados", "Meta de desvios", "% da meta de desvios");
            foreach (var row in rows) Line(Competence(row.Month), row.Name, row.Leader, row.PrincipalSite, row.Route,
                Number(row.Inspections.Realized), Number(row.Inspections.Target), Percent(row.Inspections.Percent),
                Number(row.Deviations.Realized), Number(row.Deviations.Target), Percent(row.Deviations.Percent));
            Line();
        }
        if (Include("registros"))
        {
            Line("Inspeção", "Data", "Estabelecimento", "Local", "Auditor", "Tipo de inspeção", "Vínculo observado", "Terceira", "Categoria", "Subcategoria", "Não conformidade");
            foreach (var row in report.Entries) Line(row.Code, row.Day.ToString("dd/MM/yyyy", Culture), row.Site, row.Location, row.Auditor,
                row.Kind, row.Employment, row.Contractor, row.Parent ?? row.Category, row.Parent is null ? null : row.Category, row.Deviation);
        }
        await AuditAsync("sst.desvio_exportar", ct);
        return new(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), $"controle-de-desvios-{section}.csv", "text/csv; charset=utf-8");
    }

    private static string Cell(string? value)
    {
        value ??= "";
        var leading = value.TrimStart();
        if (leading.Length > 0 && "=+-@".Contains(leading[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private async Task AuditAsync(string action, CancellationToken ct)
    {
        audit.Log(Branch, action);
        await db.SaveChangesAsync(ct);
    }
}
