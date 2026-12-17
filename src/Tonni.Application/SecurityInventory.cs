using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityPartInput(string Name, string Location, string? Supplier, Guid? SystemId, int? OpeningBalance = null,
    Guid? OpeningOrder = null, int Version = 0);
public sealed record SecurityMovementInput(string Kind, int Quantity, Guid? OrderId, string? Reason, Guid OperationId, int Version);
public sealed record StockMovementResult(Guid Id, int Balance, int Version, bool Repeated);
public sealed record SecurityPartRow
{
    public required SecurityPart Part { get; init; }
    public string? System { get; init; }
}
public sealed record SecurityMovementRow
{
    public required SecurityPartMovement Movement { get; init; }
    public required SecurityPart Part { get; init; }
    public Guid? OrderId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public ushort? OrderSequence { get; init; }
    public string? OrderNumber => OrderSequence.HasValue ? RecordCode.Format(OrderSequence.Value, RecordCode.OrderPrefix) : null;
    public string? Actor { get; init; }
}

public sealed class SecurityInventory(TonniDb db, Access access, AccessService audit, WorkService work, SecurityOperations security)
{
    public const string Arrival = "Entrada";
    public const string Issue = "Baixa";
    public const string Return = "Devolução";
    public const string Adjustment = "Ajuste";

    public void Require() => security.Require();

    private IQueryable<SecurityPart> Parts => db.SecurityParts.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);
    private IQueryable<SecurityPartMovement> Movements => db.SecurityPartMovements.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);
    private IQueryable<WorkOrder> Orders => db.Orders.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);

    private IQueryable<SecurityPartRow> Rows() => from part in Parts.AsNoTracking()
        join system in db.SecuritySystems.AsNoTracking() on part.SystemId equals system.Id into installations
        from system in installations.DefaultIfEmpty()
        select new SecurityPartRow { Part = part, System = system == null ? null : system.Name };

    public async Task<IReadOnlyList<SecurityPartRow>> ListAsync(string? search, bool archived, int offset, int count, CancellationToken ct)
    {
        Require();
        var rows = Rows().Where(item => item.Part.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var sequence = RecordCode.Parse(term, "PC").GetValueOrDefault();
            rows = rows.Where(item => item.Part.SequenceNumber == sequence || item.Part.Name.Contains(term) || item.Part.Location.Contains(term)
                || item.Part.Supplier.Contains(term) || (item.System != null && item.System.Contains(term)));
        }
        return await rows.OrderBy(item => item.Part.Name).ThenBy(item => item.Part.SequenceNumber).Skip(offset).Take(count).ToListAsync(ct);
    }

    public async Task<SecurityPartRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows().SingleOrDefaultAsync(item => item.Part.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, SecurityPartInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var part = id.HasValue ? await FindAsync(id.Value, ct) : new SecurityPart { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue) Check(part, input.Version);
        if (id.HasValue && (input.OpeningBalance.HasValue || input.OpeningOrder.HasValue))
            throw new InvalidData("Use uma movimentação para corrigir o saldo de uma peça cadastrada.");
        var opening = input.OpeningBalance ?? 0;
        if (opening is < 0 or > 1_000_000) throw new InvalidData("Informe um saldo inicial entre 0 e 1.000.000.");
        if (opening == 0 && input.OpeningOrder.HasValue) throw new InvalidData("Informe uma quantidade inicial para registrar a ordem de referência.");
        if (opening > 0) access.RequireAdmin();
        if (input.OpeningOrder.HasValue) await work.GetAsync(input.OpeningOrder.Value, false, ct);
        if (input.SystemId != part.SystemId)
        {
            part.SystemSiteId = null;
            if (input.SystemId.HasValue)
            {
                var linked = await security.SystemAsync(input.SystemId.Value, ct);
                if (!await DbScope.ActiveSecurityRecordAsync(db, part.CompanyId, part.BranchId, linked.System.Id, true, ct))
                    throw new InvalidData("Selecione um sistema em atividade para a peça.");
                part.SystemSiteId = linked.System.SiteId;
            }
            part.SystemId = input.SystemId;
        }
        part.Name = CompanyService.Text(input.Name, "Nome da peça", 150);
        part.Location = CompanyService.Text(input.Location, "Local de armazenamento", 150);
        part.Supplier = CompanyService.Text(input.Supplier, "Fornecedor", 150, false);
        if (id.HasValue) part.Version++;
        else
        {
            part.Balance = opening;
            db.SecurityParts.Add(part);
            if (opening > 0) db.SecurityPartMovements.Add(Entry(part, input.OpeningOrder, Guid.NewGuid(), "Saldo inicial", opening, "Abertura de estoque"));
        }
        audit.Log(part.Id, id.HasValue ? "seguranca.peca_editar" : "seguranca.peca_criar");
        await db.SaveChangesAsync(ct);
        return part.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var part = await FindAsync(id, ct);
        if (part.Version != version) throw new ConcurrentEdit();
        if (part.Active == active) return;
        if (!active && part.Balance != 0) throw new InvalidData("Registre a destinação das unidades restantes antes de arquivar a peça.");
        part.Active = active;
        part.Version++;
        audit.Log(id, active ? "seguranca.peca_restaurar" : "seguranca.peca_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<StockMovementResult> MoveAsync(Guid id, SecurityMovementInput input, CancellationToken ct)
    {
        Require();
        if (input.Kind is not (Arrival or Issue or Return or Adjustment)) throw new InvalidData("Selecione o tipo de movimentação.");
        if (input.Kind is Arrival or Adjustment) access.RequireAdmin();
        if (input.OperationId == Guid.Empty || input.Quantity is 0 or < -1_000_000 or > 1_000_000 || (input.Quantity < 0 && input.Kind != Adjustment))
            throw new InvalidData("Informe uma quantidade válida e identifique a movimentação.");
        if ((input.Kind is Issue or Return) && input.OrderId is null) throw new InvalidData("Selecione a ordem para a baixa ou devolução.");
        var reason = CompanyService.Text(input.Reason, "Motivo", 350);
        var delta = input.Kind == Issue ? -input.Quantity : input.Quantity;
        await LockAsync(ct);
        // Read the receipt after locking so retries also work when the request's existing MySQL snapshot is older.
        var replay = await DbScope.StockMovementReceiptAsync(db, access.CompanyId, access.BranchId, id, input.OperationId, ct);
        if (replay is not null)
        {
            if (replay.ActorId != access.User.Id || replay.Kind != input.Kind || replay.Quantity != delta || replay.OrderId != input.OrderId || replay.Reason != reason)
                throw new ConcurrentEdit("Identificador de movimentação já utilizado.");
            if (replay.OrderId.HasValue) await LockOrderAsync(replay.OrderId.Value, ct);
            return new StockMovementResult(replay.Id, replay.BalanceAfter, replay.PartVersion, true);
        }
        var part = await FindAsync(id, ct);
        Check(part, input.Version);
        if (input.OrderId is Guid orderId)
        {
            var open = await LockOrderAsync(orderId, ct);
            if (input.Kind == Issue && !open) throw new InvalidData("A baixa exige uma ordem aberta e ativa.");
            if (input.Kind == Return)
            {
                var removed = await Movements.Where(row => row.PartId == id && row.OrderId == orderId && (row.Kind == Issue || row.Kind == Return))
                    .SumAsync(row => (long)row.Quantity, ct);
                if (input.Quantity > -removed) throw new InvalidData("A devolução excede a quantidade baixada nesta ordem.");
            }
        }
        var nextBalance = (long)part.Balance + delta;
        if (nextBalance is < 0 or > int.MaxValue) throw new InvalidData("A quantidade solicitada está fora do saldo disponível.");
        part.Balance = (int)nextBalance;
        part.Version++;
        var movement = Entry(part, input.OrderId, input.OperationId, input.Kind, delta, reason);
        db.SecurityPartMovements.Add(movement);
        audit.Log(id, "seguranca.peca_movimentar");
        await db.SaveChangesAsync(ct);
        return new StockMovementResult(movement.Id, part.Balance, part.Version, false);
    }

    public async Task<IReadOnlyList<SecurityMovementRow>> HistoryAsync(Guid? part, Guid? order, int offset, int count, CancellationToken ct)
    {
        Require();
        if (part.HasValue) await GetAsync(part.Value, ct);
        if (order.HasValue) await work.GetAsync(order.Value, false, ct);
        var movements = Movements.AsNoTracking();
        if (part.HasValue) movements = movements.Where(row => row.PartId == part);
        if (order.HasValue) movements = movements.Where(row => row.OrderId == order);
        var query = from movement in movements
                    join item in Parts.AsNoTracking() on movement.PartId equals item.Id
                    join linked in Orders.AsNoTracking() on movement.OrderId equals linked.Id into workOrders
                    from linked in workOrders.DefaultIfEmpty()
                    join person in db.Accounts on movement.ActorId equals person.Id into actors
                    from person in actors.DefaultIfEmpty()
                    where access.Unit.Administrator || movement.OrderId == null || (linked != null && linked.AssignedId == access.User.Id)
                    orderby movement.Created descending, movement.Id
                    select new SecurityMovementRow { Movement = movement, Part = item, OrderId = linked == null ? null : linked.Id,
                        OrderSequence = linked == null ? null : linked.SequenceNumber, Actor = person == null ? null : person.Name };
        return await query.Skip(offset).Take(count).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SecurityOption>> OrderOptionsAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        var rows = await Orders.AsNoTracking().Where(row => (row.Id == selected || !row.Archived)
            && (access.Unit.Administrator || row.AssignedId == access.User.Id)).OrderByDescending(row => row.Created).ToListAsync(ct);
        return rows.Select(row => new SecurityOption(row.Id, row.Number + " · " + row.Title)).ToArray();
    }

    private SecurityPartMovement Entry(SecurityPart part, Guid? order, Guid operation, string kind, int quantity, string reason) => new()
    {
        CompanyId = part.CompanyId, BranchId = part.BranchId, PartId = part.Id, OrderId = order, OperationId = operation, ActorId = access.User.Id,
        Created = DateTimeOffset.UtcNow, Kind = kind, Quantity = quantity, BalanceAfter = part.Balance, PartVersion = part.Version, Reason = reason
    };

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<bool> LockOrderAsync(Guid order, CancellationToken ct) => await DbScope.LockStockOrderAsync(db, access.CompanyId, access.BranchId, order,
        access.User.Id, access.Unit.Administrator, ct) ?? throw new MissingRecord();

    private async Task<SecurityPart> FindAsync(Guid id, CancellationToken ct) => await Parts.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();

    private static void Check(SecurityPart part, int version)
    {
        if (part.Version != version) throw new ConcurrentEdit();
        if (!part.Active) throw new InvalidData("Restaure a peça antes de movimentá-la ou editá-la.");
    }
}
