using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestRecurringContract(Guid Order, string Code, string Title, string Client, string Contract, DateOnly StartedOn,
    int IntervalDays, int OrderVersion, PestRecurringClosure? Closure)
{
    public string Label => string.IsNullOrWhiteSpace(Contract) ? Code : Contract;
}

public sealed record PestRecurringDirectory(IReadOnlyList<PestRecurringContract> Rows, bool More);
public sealed record PestRecurringClosureInput(Guid Operation, DateOnly? Through, string? Reason);
public sealed record PestRecurringVisitChange(Guid Id, string Code, DateTimeOffset Starts, string Site);
public sealed record PestRecurringClosurePreview(Guid Order, DateOnly Through, string Reason,
    IReadOnlyList<PestRecurringVisitChange> Visits, string Fingerprint);

public sealed class PestRecurringContracts(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/contratos-recorrentes";
    public const string Title = "Contratos recorrentes";
    public const string Active = "ativos";
    public const string Ended = "encerrados";
    public const int PageSize = 25;

    public bool MayEnd => access.Unit.Administrator && access.Unit.Can(Permission.Operations);

    public static bool HasRecurringContract(WorkView view)
    {
        var entry = view.History.Where(row => row.Stage == "contratos" && !row.Held).MaxBy(row => row.ResultVersion);
        return entry is not null && PestBilling.RecurringInterval(WorkService.Parse(entry.Values)).HasValue;
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<WorkOrder> Orders => Local(db.Orders.AsNoTracking()).Where(row =>
        access.Unit.Administrator || row.AssignedId == access.User.Id);

    private void Require(bool write = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (write && !MayEnd) throw new AccessDenied();
    }

    public async Task<PestRecurringDirectory> ListAsync(string? search, string? state, int page, CancellationToken ct)
    {
        Require();
        if (!string.IsNullOrEmpty(state) && state is not (Active or Ended)) throw new InvalidData("Selecione a situação do contrato.");
        var term = CompanyService.Text(search, "Busca", 150, false);
        var number = RecordCode.Parse(term, RecordCode.OrderPrefix);
        var orders = number.HasValue ? Orders.Where(row => row.SequenceNumber == number) : Orders;
        var rows = await ReadScopedAsync(db, access.CompanyId, access.BranchId, orders, ct);
        var matching = rows.Where(row => (state == Ended ? row.Closure is not null : row.Closure is null)
            && (number.HasValue || row.Client.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                || row.Contract.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                || row.Title.Contains(term, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(row => row.Closure?.Through ?? row.StartedOn).ThenBy(row => row.Code, StringComparer.Ordinal)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArray();
        audit.Log(Guid.Empty, "dedet.recorrencia_listar");
        await db.SaveChangesAsync(ct);
        return new(matching.Take(PageSize).ToArray(), matching.Length > PageSize);
    }

    public async Task<PestRecurringContract> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await ReadContractAsync(id, ct);
        audit.Log(id, "dedet.recorrencia_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<PestRecurringClosurePreview> PreviewAsync(Guid order, PestRecurringClosureInput input, CancellationToken ct)
    {
        Require(true);
        var (contract, through, reason) = await CheckAsync(order, input, ct);
        var visits = await PlannedChangesAsync(contract, through, ct);
        return Describe(contract, input.Operation, through, reason, visits);
    }

    public async Task<Guid> EndAsync(Guid order, PestRecurringClosureInput input, string? fingerprint, CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var permissions = await Local(db.Memberships.AsNoTracking()).Where(row =>
                row.AccountId == access.User.Id && row.Active && row.Role == Roles.Administrator)
            .Select(row => row.Permissions).SingleOrDefaultAsync(ct);
        if (permissions?.Contains(Permission.Operations, StringComparer.Ordinal) != true) throw new AccessDenied();

        if (await Local(db.PestRecurringClosures.AsNoTracking()).SingleOrDefaultAsync(row => row.OrderId == order, ct) is { } prior)
        {
            if (prior.Id == input.Operation && prior.Through == input.Through && prior.Reason == input.Reason?.Trim()
                && prior.ActorId == access.User.Id) return prior.Id;
            throw new ConcurrentEdit("A recorrência deste contrato já foi encerrada.");
        }
        if (await Local(db.PestRecurringClosures.AsNoTracking()).AnyAsync(row => row.Id == input.Operation, ct))
            throw new ConcurrentEdit("Este envio já encerrou outro contrato.");

        var (contract, through, reason) = await CheckAsync(order, input, ct);
        var visits = await PlannedChangesAsync(contract, through, ct);
        var expected = Describe(contract, input.Operation, through, reason, visits);
        if (!string.Equals(expected.Fingerprint, fingerprint, StringComparison.Ordinal))
            throw new ConcurrentEdit("A conferência mudou. Revise as visitas antes de confirmar.");

        var now = DateTimeOffset.UtcNow;
        foreach (var row in visits)
        {
            row.Cancelled = now;
            row.Cancellation = $"Encerramento da recorrência do contrato {contract.Code} em {through:dd/MM/yyyy}.";
            row.Version++;
            audit.Log(row.Id, "dedet.visita_cancelar_recorrencia", detail: contract.Code);
        }
        db.PestRecurringClosures.Add(new()
        {
            Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId,
            OrderId = order, Through = through, Created = now, ActorId = access.User.Id, Actor = access.User.Name,
            Reason = reason, CancelledVisits = visits.Length
        });
        audit.Log(order, "dedet.recorrencia_encerrar", detail: through.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        await db.SaveChangesAsync(ct);
        return input.Operation;
    }

    private async Task<(PestRecurringContract Contract, DateOnly Through, string Reason)> CheckAsync(
        Guid order, PestRecurringClosureInput input, CancellationToken ct)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio de encerramento.");
        var contract = await ReadContractAsync(order, ct);
        if (contract.Closure is not null) throw new ConcurrentEdit("A recorrência deste contrato já foi encerrada.");
        if (input.Through is not DateOnly through || through < contract.StartedOn || through > PestMonitoring.Today)
            throw new InvalidData("Informe o último dia de vigência entre a confirmação do contrato e hoje.");
        return (contract, through, CompanyService.Text(input.Reason, "Motivo do encerramento", 350));
    }

    private async Task<PestVisit[]> PlannedChangesAsync(PestRecurringContract contract, DateOnly through, CancellationToken ct)
    {
        var cutoff = ClimateAgenda.At(through.AddDays(1), TimeOnly.MinValue);
        var after = Local(db.PestVisits).Where(row =>
            row.OrderId == contract.Order && row.Kind == PestVisits.Recurring && row.Cancelled == null && row.Starts >= cutoff);
        if (await after.AnyAsync(row => row.Completed != null, ct)
            || await Local(db.PestReceivableOrigins.AsNoTracking()).AnyAsync(row => row.OrderId == contract.Order
                && row.Period != null && row.ServedOn > through, ct))
            throw new InvalidData("Há atendimento ou cobrança depois da data informada. Confira o histórico e o último dia de vigência.");

        var pending = after.Where(row => row.Completed == null);
        var plannedRoutes = Local(db.PestRoutes.AsNoTracking()).Where(row => row.Status == PestRouting.Planned);
        var reserved = from stop in Local(db.PestRouteStops.AsNoTracking())
                       join route in plannedRoutes on stop.RouteId equals route.Id
                       where pending.Any(visit => visit.Id == stop.VisitId && visit.Starts == stop.Starts)
                       select stop;
        if (await reserved.AnyAsync(ct))
            throw new InvalidData("Retire as visitas futuras dos roteiros programados para encerrar a recorrência.");
        return await pending.OrderBy(row => row.Starts).ThenBy(row => row.Id).ToArrayAsync(ct);
    }

    private static PestRecurringClosurePreview Describe(PestRecurringContract contract, Guid operation, DateOnly day, string reason, PestVisit[] visits)
    {
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            contract.Order, contract.OrderVersion, operation, day, reason,
            Visits = visits.Select(row => new { row.Id, row.Version, row.Starts })
        })));
        return new(contract.Order, day, reason, visits.Select(row => new PestRecurringVisitChange(row.Id,
            RecordCode.Format(row.Number, PestVisits.Prefix), row.Starts, row.Site)).ToArray(), fingerprint);
    }

    private async Task<PestRecurringContract> ReadContractAsync(Guid id, CancellationToken ct) =>
        (await ReadScopedAsync(db, access.CompanyId, access.BranchId, Orders.Where(row => row.Id == id), ct)).SingleOrDefault()
            ?? throw new MissingRecord();

    internal static IQueryable<PestRecurringClosure> InBranch(TonniDb db, Guid company, Guid branch) =>
        db.PestRecurringClosures.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);

    internal static Task<DateOnly?> EndDateAsync(TonniDb db, Guid company, Guid branch, Guid order, CancellationToken ct) =>
        InBranch(db, company, branch).Where(row => row.OrderId == order).Select(row => (DateOnly?)row.Through).SingleOrDefaultAsync(ct);

    internal static async Task<PestRecurringContract[]> ReadScopedAsync(TonniDb db, Guid company, Guid branch,
        IQueryable<WorkOrder> orders, CancellationToken ct)
    {
        var stages = db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
            && row.Stage == "contratos" && !row.Held);
        var rows = await (from order in orders.Where(row => row.CompanyId == company && row.BranchId == branch)
                          join stage in stages on order.Id equals stage.OrderId
                          join unit in db.ClientUnits.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch)
                              on order.ClientUnitId equals unit.Id
                          join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                          join ending in InBranch(db, company, branch) on order.Id equals ending.OrderId into endings
                          from closure in endings.DefaultIfEmpty()
                          orderby stage.ResultVersion
                          select new { order.Id, order.Title, order.SequenceNumber, order.Version, Client = client.Name,
                              stage.Created, stage.Values, Closure = closure }).ToArrayAsync(ct);

        var result = new List<PestRecurringContract>();
        foreach (var group in rows.GroupBy(row => row.Id))
        {
            var snapshot = group.Last();
            var fields = WorkService.Parse(snapshot.Values);
            if (PestBilling.RecurringInterval(fields) is not int interval) continue;
            var first = group.First(row => PestBilling.RecurringInterval(WorkService.Parse(row.Values)).HasValue);
            result.Add(new(snapshot.Id, RecordCode.Format(snapshot.SequenceNumber, RecordCode.OrderPrefix), snapshot.Title,
                snapshot.Client, fields.GetValueOrDefault("contrato") ?? "", ClimateAgenda.LocalDay(first.Created), interval,
                snapshot.Version, snapshot.Closure));
        }
        return result.ToArray();
    }
}
