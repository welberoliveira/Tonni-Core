using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstRiskObservationInput
{
    public Guid Operation { get; init; }
    public Guid? Site { get; init; }
    public Guid? Worker { get; init; }
    public Guid? Risk { get; init; }
    public DateOnly? Day { get; init; }
    public string? Type { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public string? Measure { get; init; }
    public int Version { get; init; }
}

public sealed record SstRiskObservationFilter(string? Search = null, Guid? Site = null, Guid? Worker = null, Guid? Risk = null,
    string? Type = null, DateOnly? From = null, DateOnly? Through = null, bool Archived = false, bool NoWorker = false, bool NoRisk = false);
public sealed record SstRiskObservationView
{
    public required SstRiskObservation Record { get; init; }
    public string Code => RecordCode.Format(Record.Number, "IF");
    public string Site { get; init; } = "";
    public string Employer { get; init; } = "";
    public string Author { get; init; } = "";
    public string? Worker { get; init; }
    public string? Risk { get; init; }
    public ushort? RiskNumber { get; init; }
    public string? RiskLabel => RiskNumber is ushort number ? $"{RecordCode.Format(number, "RI")} · {Risk}" : null;
    public SstRiskObservationInput Input(Guid operation) => new()
    {
        Operation = operation, Site = Record.EstablishmentId, Worker = Record.WorkerId, Risk = Record.RiskId, Day = Record.Day,
        Type = Record.Type, Title = Record.Title, Description = Record.Description, Measure = Record.Measure, Version = Record.Version
    };
}
public sealed record SstRiskObservationResults(IReadOnlyList<SstRiskObservationView> Rows, bool HasNext);
public sealed record SstRiskObservationType(string Type, int Count);
public sealed record SstRiskObservationCount(Guid? Id, string Label, int Count);
public sealed record SstRiskObservationDashboard(int Total, SstRiskObservationType[] Types, SstRiskObservationCount[] Risks, SstRiskObservationCount[] Workers);
public sealed record SstRiskObservationPeriod(DateOnly From, DateOnly Through);

public sealed class SstRiskObservations(TonniDb db, Access access, AccessService audit, SstStructure structure)
{
    public const string Path = "/informes-de-risco";
    public const string Title = "Informes de condição de risco";
    public const string DashboardTitle = "Painel de informes de risco";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Types { get; } = ["Condição de risco", "Comportamento inseguro", "Quase acidente"];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool Administrator => access.Unit.Administrator;
    public bool MayReport => access.Unit.Can(Permission.Reports);
    public bool MayEdit(SstRiskObservationView row) => row.Record.Active && (Administrator || row.Record.AuthorId == access.User.Id);

    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstRiskObservation> LocalRecords => Local(db.SstRiskObservations);
    private IQueryable<SstRiskObservation> Visible => LocalRecords.Where(row => Administrator || row.AuthorId == access.User.Id);

    public void Require() => structure.Require();
    public void RequireReport()
    {
        Require();
        access.Require(Permission.Reports);
    }

    public static SstRiskObservationPeriod Period(DateOnly? from, DateOnly? through)
    {
        var end = through ?? SstTrainings.Today;
        var start = from ?? DateOnly.FromDayNumber(Math.Max(new DateOnly(1000, 1, 1).DayNumber, end.DayNumber - 59));
        if (start.Year < 1000 || end < start) throw new InvalidData("Informe um período válido para consultar os informes.");
        return new(start, end);
    }

    public async Task<IReadOnlyList<SstChoice>> RiskChoicesAsync(bool activeOnly, Guid? include, CancellationToken ct)
    {
        Require();
        var risk = await (from row in Local(db.SstRisks).AsNoTracking()
                          join exposure in Local(db.SstGroups).AsNoTracking() on row.GroupId equals exposure.Id
                          where !activeOnly || row.Id == include || row.Active && exposure.Active
                          orderby row.Hazard, row.Number
                          select new { row.Id, row.Number, row.Hazard, row.EstablishmentId, Group = exposure.Name }).ToArrayAsync(ct);
        return risk.Select(row => new SstChoice(row.Id, $"{RecordCode.Format(row.Number, "RI")} · {row.Hazard} · {row.Group}", row.EstablishmentId)).ToArray();
    }

    private IQueryable<SstRiskObservationView> Rows() =>
        from row in Visible.AsNoTracking()
        join site in Local(db.SstEstablishments).AsNoTracking() on row.EstablishmentId equals site.Id
        join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
        join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
        join account in db.Accounts.AsNoTracking() on row.AuthorId equals account.Id
        join worker in Local(db.Catalog).AsNoTracking() on row.WorkerId equals (Guid?)worker.Id into workers
        from worker in workers.DefaultIfEmpty()
        join risk in Local(db.SstRisks).AsNoTracking() on row.RiskId equals (Guid?)risk.Id into risks
        from risk in risks.DefaultIfEmpty()
        select new SstRiskObservationView { Record = row, Site = site.Name, Employer = client.Name, Author = account.Name,
            Worker = worker.Name, Risk = risk.Hazard, RiskNumber = (ushort?)risk.Number };

    private IQueryable<SstRiskObservationView> Filtered(SstRiskObservationFilter filter)
    {
        var period = Period(filter.From, filter.Through);
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (filter.Type is { Length: > 0 } type && !Types.Contains(type) || filter.NoRisk && filter.Risk.HasValue
            || filter.NoWorker && filter.Worker.HasValue)
            throw new InvalidData("Confira o tipo, o trabalhador e o risco selecionados.");
        var rows = Rows().Where(row => row.Record.Active != filter.Archived && row.Record.Day >= period.From && row.Record.Day <= period.Through);
        if (filter.Site.HasValue) rows = rows.Where(row => row.Record.EstablishmentId == filter.Site);
        if (filter.Worker.HasValue || filter.NoWorker) rows = rows.Where(row => row.Record.WorkerId == filter.Worker);
        if (filter.Risk.HasValue || filter.NoRisk) rows = rows.Where(row => row.Record.RiskId == filter.Risk);
        if (filter.Type is { Length: > 0 }) rows = rows.Where(row => row.Record.Type == filter.Type);
        if (term.Length > 0)
            rows = RecordCode.Parse(term, "IF") is ushort number ? rows.Where(row => row.Record.Number == number)
                : rows.Where(row => row.Record.Title.Contains(term) || row.Record.Description.Contains(term) || row.Site.Contains(term)
                    || row.Worker != null && row.Worker.Contains(term) || row.Risk != null && row.Risk.Contains(term));
        return rows;
    }

    public async Task<SstRiskObservationResults> ListAsync(SstRiskObservationFilter filter, int page, CancellationToken ct)
    {
        Require();
        var rows = await Ordered(Filtered(filter)).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.informe_risco_listar", ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<SstRiskObservationView> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Rows().SingleOrDefaultAsync(item => item.Record.Id == id, ct) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.informe_risco_consultar", ct);
        return row;
    }

    public async Task<SstRiskObservationDashboard> DashboardAsync(SstRiskObservationFilter filter, CancellationToken ct)
    {
        RequireReport();
        var grouped = await Filtered(filter)
            .GroupBy(row => new { row.Record.Type, row.Record.RiskId, row.Risk, row.RiskNumber, row.Record.WorkerId, row.Worker })
            .Select(rows => new { rows.Key, Count = rows.Count() }).ToArrayAsync(ct);
        var types = grouped.GroupBy(row => row.Key.Type).Select(rows => new SstRiskObservationType(rows.Key, rows.Sum(row => row.Count)))
            .OrderByDescending(row => row.Count).ThenBy(row => row.Type).ToArray();
        var risks = grouped.GroupBy(row => new { row.Key.RiskId, row.Key.Risk, row.Key.RiskNumber })
            .Select(rows => new SstRiskObservationCount(rows.Key.RiskId,
                rows.Key.RiskNumber is ushort number ? $"{RecordCode.Format(number, "RI")} · {rows.Key.Risk}" : "Risco não vinculado",
                rows.Sum(row => row.Count))).OrderByDescending(row => row.Count).ThenBy(row => row.Label).ThenBy(row => row.Id).ToArray();
        var workers = grouped.GroupBy(row => new { row.Key.WorkerId, row.Key.Worker })
            .Select(rows => new SstRiskObservationCount(rows.Key.WorkerId, rows.Key.Worker ?? "Trabalhador não identificado", rows.Sum(row => row.Count)))
            .OrderByDescending(row => row.Count).ThenBy(row => row.Label).ThenBy(row => row.Id).ToArray();
        await AuditAsync(Branch, "sst.informe_risco_painel", ct);
        return new(grouped.Sum(row => row.Count), types, risks, workers);
    }

    public async Task<SstRiskObservationView[]> ExportAsync(SstRiskObservationFilter filter, CancellationToken ct)
    {
        RequireReport();
        var rows = await Ordered(Filtered(filter)).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.informe_risco_exportar", ct);
        return rows;
    }

    public async Task<Guid> SaveAsync(Guid? id, SstRiskObservationInput input, CancellationToken ct)
    {
        Require();
        if (!id.HasValue && input.Operation == Guid.Empty)
            throw new InvalidData("Atualize o formulário para obter um identificador de gravação.");
        if (input.Day is not DateOnly day || day.Year < 1000 || day > SstTrainings.Today)
            throw new InvalidData("Informe a data da ocorrência, até hoje.");
        if (input.Type is not { } type || !Types.Contains(type))
            throw new InvalidData("Selecione o tipo de informe.");
        var title = CompanyService.Text(input.Title, "Título do informe", 150);
        var description = CompanyService.Text(input.Description, "Condição observada", 1500);
        var measure = CompanyService.Text(input.Measure, "Medida imediata", 1000, false);
        await LockAsync(ct);
        if (!id.HasValue && await LocalRecords.AsNoTracking().SingleOrDefaultAsync(row => row.AuthorId == access.User.Id
            && row.OperationId == input.Operation, ct) is { } prior)
        {
            if (prior.EstablishmentId == input.Site && prior.WorkerId == input.Worker && prior.RiskId == input.Risk
                && prior.Day == day && prior.Type == type && prior.Title == title && prior.Description == description && prior.Measure == measure)
                return prior.Id;
            throw new ConcurrentEdit("O identificador de cadastro já foi utilizado com outros dados.");
        }
        var row = id.HasValue ? await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord()
            : new SstRiskObservation { CompanyId = Company, BranchId = Branch, AuthorId = access.User.Id,
                OperationId = input.Operation, Created = DateTimeOffset.UtcNow };
        if (id.HasValue)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active) throw new InvalidData("Restaure o informe antes de editá-lo.");
            if (row.EstablishmentId != input.Site) throw new InvalidData("Mantenha o estabelecimento definido no cadastro.");
        }
        var site = await structure.ActiveEstablishmentAsync(input.Site, ct);
        if (input.Worker is Guid worker && worker != row.WorkerId && !await (from person in Local(db.SstWorkers)
            join item in Local(db.Catalog) on person.Id equals item.Id
            where person.Id == worker && person.EstablishmentId == site.Id && item.Active
            select person.Id).AnyAsync(ct))
            throw new InvalidData("Selecione um trabalhador ativo do estabelecimento.");
        if (input.Risk is Guid risk && risk != row.RiskId && !await Local(db.SstRisks).AnyAsync(record => record.Id == risk
            && record.Active && record.EstablishmentId == site.Id && Local(db.SstGroups).Any(group => group.Id == record.GroupId && group.Active), ct))
            throw new InvalidData("Selecione um risco ativo do estabelecimento.");
        row.EstablishmentId = site.Id;
        row.WorkerId = input.Worker;
        row.RiskId = input.Risk;
        row.Day = day;
        row.Type = type;
        row.Title = title;
        row.Description = description;
        row.Measure = measure;
        if (id.HasValue) row.Version++;
        else
        {
            var last = await LocalRecords.Select(item => (int?)item.Number).MaxAsync(ct) ?? 0;
            if (last >= ushort.MaxValue) throw new InvalidData("A numeração de informes da filial atingiu o limite.");
            row.Number = (ushort)(last + 1);
            db.SstRiskObservations.Add(row);
        }
        await AuditAsync(row.Id, id.HasValue ? "sst.informe_risco_editar" : "sst.informe_risco_cadastrar", ct);
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active) await structure.ActiveEstablishmentAsync(row.EstablishmentId, ct);
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.informe_risco_restaurar" : "sst.informe_risco_arquivar", ct);
    }

    private static IQueryable<SstRiskObservationView> Ordered(IQueryable<SstRiskObservationView> rows) =>
        rows.OrderByDescending(row => row.Record.Day).ThenByDescending(row => row.Record.Number);

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
