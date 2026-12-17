using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCostCenterInput(Guid Operation, int Version, string? Name);
public sealed record ClimateCostCenterRow(Guid Id, string Name, bool Active, int Version)
{
    public string Label => Active ? Name : Name + " (arquivado)";
}
public sealed record ClimateCostCenterFilter(DateOnly? From, DateOnly? To, Guid? Center, int Page = 1);
public sealed record ClimateCostCenterResult(Guid? Id, string Center, decimal Receipts, decimal Payments, int Count)
{
    public decimal Net => Receipts - Payments;
}
public sealed record ClimateCostCenterMovement(Guid Id, string Code, Guid BillId, string BillCode, string Description, string Kind,
    Guid? CenterId, string Center, DateOnly Date, string Method, decimal Amount, Guid? ReversesId)
{
    public decimal Effect => Kind == ClimateBilling.Expense ? -Amount : Amount;
}
public sealed record ClimateCostCenterReport(DateOnly From, DateOnly To, Guid? Selected, int Page, int Pages,
    IReadOnlyList<ClimateCostCenterRow> Centers, IReadOnlyList<ClimateCostCenterResult> Results, IReadOnlyList<ClimateCostCenterMovement> Movements)
{
    public decimal Receipts => Results.Sum(row => row.Receipts);
    public decimal Payments => Results.Sum(row => row.Payments);
    public decimal Net => Receipts - Payments;
    public int Count => Results.Sum(row => row.Count);
}

public sealed class ClimateCostCenters(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/financeiro/centros-custo";
    public const string Title = "Centros de custo";
    public const string Unassigned = "Sem centro de custo";
    private const int PageSize = 25;
    private const int ExportLimit = 10000;
    private IQueryable<ClimateCostCenter> Local => InBranch(db, access.CompanyId, access.BranchId);
    public bool MayManage => ClimatePermissions.CanManageFinance(access.Unit);

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage && !MayManage) throw new AccessDenied();
    }

    public async Task<ClimateCostCenterRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Project(Local.Where(item => item.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await LogAsync(id, "clima.centro_custo_consultar", ct);
        return row;
    }

    public Task<ClimateCostCenterRow[]> EntryChoicesAsync(Guid? existing, CancellationToken ct)
    {
        Require(true);
        return ChoicesAsync(db, access.CompanyId, access.BranchId, false, existing, ct);
    }

    public async Task<ClimateCostCenterReport> ReportAsync(ClimateCostCenterFilter filter, bool export, CancellationToken ct)
    {
        Require();
        var today = ClimateBilling.Today;
        var from = filter.From ?? new DateOnly(today.Year, today.Month, 1);
        var to = filter.To ?? today;
        if (from.Year < 1000 || to < from) throw new InvalidData("Confira as datas de início e fim do período.");
        var centers = await ChoicesAsync(db, access.CompanyId, access.BranchId, true, null, ct);
        var names = centers.ToDictionary(row => row.Id, row => row.Label);
        if (filter.Center is Guid key && key != Guid.Empty && !names.ContainsKey(key)) throw new MissingRecord();

        var movements = Movements().Where(row => row.Date >= from && row.Date <= to);
        if (filter.Center.HasValue)
        {
            var center = Normalize(filter.Center);
            movements = movements.Where(row => row.CenterId == center);
        }
        var totals = await movements.GroupBy(row => row.CenterId).Select(rows => new
        {
            Center = rows.Key,
            Receipts = rows.Sum(row => row.Kind == ClimateBilling.Expense ? 0m : row.Amount),
            Payments = rows.Sum(row => row.Kind == ClimateBilling.Expense ? row.Amount : 0m),
            Count = rows.Count()
        }).ToArrayAsync(ct);
        var groups = totals.Select(row => new ClimateCostCenterResult(row.Center, row.Center is Guid id ? names[id] : Unassigned,
            row.Receipts, row.Payments, row.Count)).OrderBy(row => !row.Id.HasValue).ThenBy(row => row.Center).ThenBy(row => row.Id).ToArray();
        var count = groups.Sum(row => row.Count);
        if (export && count > ExportLimit) throw new InvalidData("Reduza o período para exportar até 10.000 movimentos.");
        var pages = Math.Clamp((count + PageSize - 1) / PageSize, 1, 10000);
        var page = Math.Clamp(filter.Page, 1, pages);
        var found = await movements.OrderByDescending(row => row.Date).ThenByDescending(row => row.Number)
            .Skip(export ? 0 : (page - 1) * PageSize).Take(export ? ExportLimit + 1 : PageSize).ToArrayAsync(ct);
        if (found.Length > ExportLimit) throw new InvalidData("Reduza o período para exportar até 10.000 movimentos.");
        var rows = found.Select(row => new ClimateCostCenterMovement(row.Id, RecordCode.Format(row.Number, ClimateBilling.MovementPrefix),
            row.BillId, RecordCode.Format(row.BillNumber, ClimateBilling.Prefix), row.Description, row.Kind, row.CenterId,
            row.CenterId.HasValue ? row.Center : Unassigned, row.Date, row.Method, row.Amount, row.ReversesId)).ToArray();

        await LogAsync(filter.Center.GetValueOrDefault(), export ? "clima.centro_custo_exportar" : "clima.centro_custo_resultado", ct);
        return new(from, to, filter.Center, page, pages, centers, groups, rows);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateCostCenterInput input, CancellationToken ct)
    {
        Require(true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro do centro de custo.");
        var name = CompanyService.Text(input.Name, "Nome do centro de custo", 120);
        if (string.Equals(name, Unassigned, StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Escolha um nome próprio para o centro de custo.");
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null)
        {
            if (row.Name == name) return key;
            throw new ConcurrentEdit("Este envio já foi usado para cadastrar outro centro de custo.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (await Local.AnyAsync(item => item.Id != key && item.Name == name, ct))
            throw new InvalidData("Já existe um centro de custo com esse nome na filial.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.ClimateCostCenters.Add(row);
        }
        else row.Version++;
        row.Name = name;
        await LogAsync(key, id.HasValue ? "clima.centro_custo_editar" : "clima.centro_custo_criar", ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await LogAsync(id, active ? "clima.centro_custo_restaurar" : "clima.centro_custo_arquivar", ct);
    }

    internal static Task<ClimateCostCenterRow[]> ChoicesAsync(TonniDb db, Guid company, Guid branch, bool archived, Guid? existing,
        CancellationToken ct) => Project(InBranch(db, company, branch).Where(row => archived || row.Active || row.Id == existing)).ToArrayAsync(ct);

    internal static Guid? Normalize(Guid? id) => id == Guid.Empty ? null : id;

    internal static async Task<(Guid? Id, string Name)> ResolveAsync(TonniDb db, Guid company, Guid branch, Guid? selected,
        Guid? previous, string? snapshot, string? legacy, CancellationToken ct)
    {
        if (selected == Guid.Empty) return (null, legacy ?? "");
        if (previous.HasValue && (!selected.HasValue || selected == previous)) return (previous, snapshot ?? "");
        if (selected is not Guid id) return (null, legacy ?? snapshot ?? "");
        var name = await InBranch(db, company, branch).AsNoTracking().Where(row => row.Id == id && row.Active)
            .Select(row => row.Name).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Selecione um centro de custo ativo desta filial.");
        return (id, name);
    }

    private IQueryable<Movement> Movements()
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        return from payment in db.ClimateSettlements.AsNoTracking()
               join bill in db.ClimateBills.AsNoTracking()
                   on new { payment.CompanyId, payment.BranchId, Id = payment.BillId } equals new { bill.CompanyId, bill.BranchId, bill.Id }
               where payment.CompanyId == company && payment.BranchId == branch
               select new Movement
               {
                   Id = payment.Id, Number = payment.SequenceNumber, BillId = bill.Id, BillNumber = bill.SequenceNumber,
                   Description = bill.Description, Kind = bill.Kind, CenterId = bill.CostCenterId, Center = bill.CostCenterName,
                   Date = payment.PaidOn, Method = payment.Method, Amount = payment.Amount, ReversesId = payment.ReversesId
               };
    }

    private static IQueryable<ClimateCostCenter> InBranch(TonniDb db, Guid company, Guid branch) =>
        db.ClimateCostCenters.Where(row => row.CompanyId == company && row.BranchId == branch);

    private static IQueryable<ClimateCostCenterRow> Project(IQueryable<ClimateCostCenter> query) =>
        query.AsNoTracking().OrderByDescending(row => row.Active).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateCostCenterRow(row.Id, row.Name, row.Active, row.Version));

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private sealed class Movement
    {
        public Guid Id { get; init; }
        public ushort Number { get; init; }
        public Guid BillId { get; init; }
        public ushort BillNumber { get; init; }
        public string Description { get; init; } = "";
        public string Kind { get; init; } = "";
        public Guid? CenterId { get; init; }
        public string Center { get; init; } = "";
        public DateOnly Date { get; init; }
        public string Method { get; init; } = "";
        public decimal Amount { get; init; }
        public Guid? ReversesId { get; init; }
    }
}
