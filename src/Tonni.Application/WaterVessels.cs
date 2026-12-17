using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record VesselChoice(Guid Id, string Name);
public sealed record VesselTypeInput(string? Name, Guid[]? Products, int Version = 0);
public sealed record VesselTypeView(WaterVesselType Type, IReadOnlyList<Guid> Products);
public sealed record VesselMovementInput(Guid Operation, Guid Client, Guid Type, Guid? Order, string? Kind, int Quantity, string? Condition,
    string? Confirmation = null);
public sealed record VesselOrderSource(Guid Id, string Code, Guid Client, Guid? Type);
public sealed record VesselBalance(Guid Client, string ClientName, Guid Type, string TypeName, long Pending, long Loaned);
public sealed record VesselPreview(string Client, string Type, string Kind, int Quantity, long Before, long After, string Signature);
public sealed record VesselMovementView(WaterVesselMovement Movement, string ClientName, string TypeName, string Actor, string? OrderCode,
    string? LoanCode)
{
    public string Code => RecordCode.Format(Movement.SequenceNumber, WaterVessels.Prefix);
}
public sealed record VesselLedger(IReadOnlyList<VesselMovementView> Items, bool More);

public sealed class WaterVessels(TonniDb db, Access access, AccessService audit, WaterInventory inventory)
{
    public const string Prefix = "VS";
    public const string Exchange = "Troca";
    public const string Pending = "Casco pendente";
    public const string Return = "Retorno";
    public const string Loan = "Comodato";
    public const string TypeKey = "__tipo_vasilhame";
    public const string TypeLabel = "tipo_vasilhame";
    public static IReadOnlyList<string> ManualKinds { get; } = [Exchange, Pending, Return];
    public static IReadOnlyList<string> Kinds { get; } = [Exchange, Pending, Return, Loan];
    public bool MayManage => inventory.MayAdjust;
    public bool MayOpenLoan => MayManage && access.Unit.Can(Permission.Finance);

    private IQueryable<WaterVesselType> Types => inventory.Local(db.WaterVesselTypes);
    private IQueryable<WaterVesselMovement> Movements => inventory.Local(db.WaterVesselMovements);
    private IQueryable<WaterVesselProduct> Links => inventory.Local(db.WaterVesselProducts);
    private IQueryable<WorkOrder> Orders => inventory.Local(db.Orders).Where(row => access.Unit.Administrator || row.AssignedId == access.User.Id);
    private IQueryable<ClientUnit> Units => inventory.Local(db.ClientUnits);

    public async Task<IReadOnlyList<VesselChoice>> ClientsAsync(CancellationToken ct)
    {
        inventory.Require(manage: true);
        return await (from unit in Units.AsNoTracking()
                      join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                      orderby client.Name, unit.Id
                      select new VesselChoice(unit.Id, client.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<VesselChoice>> TypesAsync(CancellationToken ct)
    {
        inventory.Require();
        return await Types.AsNoTracking().OrderBy(row => row.Name).Select(row => new VesselChoice(row.Id, row.Name)).ToArrayAsync(ct);
    }

    public async Task<VesselTypeView> TypeAsync(Guid id, CancellationToken ct)
    {
        inventory.Require();
        var type = await FindTypeAsync(id, ct);
        var links = await Links.AsNoTracking().Where(row => row.TypeId == id).Select(row => row.ProductId).ToArrayAsync(ct);
        return new(type, links);
    }

    public async Task<Guid> SaveTypeAsync(Guid? id, VesselTypeInput input, CancellationToken ct)
    {
        await inventory.LockAsync(ct);
        var name = CompanyService.Text(input.Name, "Tipo de vasilhame", 120);
        var products = (input.Products ?? []).Distinct().ToArray();
        var stock = inventory.Local(db.Stock);
        if (await stock.CountAsync(row => products.Contains(row.Id), ct) != products.Length)
            throw new InvalidData("Selecione apenas produtos desta filial.");
        var type = id.HasValue ? await Types.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord()
            : new WaterVesselType { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue && type.Version != input.Version) throw new ConcurrentEdit();
        if (await Types.AnyAsync(row => row.Id != type.Id && row.Name == name, ct))
            throw new ConcurrentEdit("Já existe um tipo com esse nome na filial.");
        if (await Links.AnyAsync(row => products.Contains(row.ProductId) && row.TypeId != type.Id, ct))
            throw new InvalidData("Um produto selecionado já está vinculado a outro tipo. Retire o vínculo anterior primeiro.");
        var current = await Links.Where(row => row.TypeId == type.Id).ToArrayAsync(ct);
        db.WaterVesselProducts.RemoveRange(current.Where(row => !products.Contains(row.ProductId)));
        db.WaterVesselProducts.AddRange(products.Except(current.Select(row => row.ProductId))
            .Select(key => new WaterVesselProduct { CompanyId = access.CompanyId, BranchId = access.BranchId, ProductId = key, TypeId = type.Id }));
        type.Name = name;
        if (id.HasValue) type.Version++;
        else db.WaterVesselTypes.Add(type);
        audit.Log(type.Id, id.HasValue ? "agua.vasilhame_tipo_editar" : "agua.vasilhame_tipo_criar");
        await db.SaveChangesAsync(ct);
        return type.Id;
    }

    public async Task<IReadOnlyList<VesselBalance>> BalancesAsync(Guid? client, Guid? type, int page, CancellationToken ct)
    {
        inventory.Require(manage: true);
        var query = Movements.AsNoTracking();
        if (client.HasValue) query = query.Where(row => row.ClientUnitId == client);
        if (type.HasValue) query = query.Where(row => row.TypeId == type);
        var groups = from movement in query
                     group movement by new { movement.ClientUnitId, movement.TypeId } into groupRows
                     select new { groupRows.Key.ClientUnitId, groupRows.Key.TypeId, Pending = groupRows.Sum(row => (long)row.PendingDelta),
                         Loaned = groupRows.Sum(row => (long)row.LoanDelta) };
        return await (from balance in groups
                      join unit in Units.AsNoTracking() on balance.ClientUnitId equals unit.Id
                      join customer in db.Clients.AsNoTracking() on unit.ClientId equals customer.Id
                      join kind in Types.AsNoTracking() on balance.TypeId equals kind.Id
                      where balance.Pending != 0 || balance.Loaned != 0
                      orderby customer.Name, kind.Name, unit.Id, kind.Id
                      select new VesselBalance(unit.Id, customer.Name, kind.Id, kind.Name, balance.Pending, balance.Loaned))
            .Skip(Offset(page)).Take(WaterInventory.PageSize).ToArrayAsync(ct);
    }

    public async Task<VesselLedger> LedgerAsync(Guid? id, Guid? client, Guid? order, Guid? loan, Guid? type, string? kind, int page, CancellationToken ct)
    {
        inventory.Require();
        if (order.HasValue && !await Orders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        if (loan.HasValue && !MayOpenLoan) throw new AccessDenied();
        if (loan.HasValue && !await inventory.Local(db.WaterVesselLoans).AnyAsync(row => row.Id == loan, ct)) throw new MissingRecord();
        if (kind is { Length: > 0 } && !Kinds.Contains(kind)) throw new InvalidData("Selecione um tipo de movimento válido.");
        var entries = Movements.AsNoTracking();
        if (!MayManage) entries = entries.Where(row => Orders.Any(record => record.Id == row.OrderId));
        if (id.HasValue) entries = entries.Where(row => row.Id == id);
        if (client.HasValue) entries = entries.Where(row => row.ClientUnitId == client);
        if (order.HasValue) entries = entries.Where(row => row.OrderId == order);
        if (loan.HasValue) entries = entries.Where(row => row.LoanId == loan);
        if (type.HasValue) entries = entries.Where(row => row.TypeId == type);
        if (kind is { Length: > 0 }) entries = entries.Where(row => row.Kind == kind);
        var rows = await (from row in entries
                          join unit in Units.AsNoTracking() on row.ClientUnitId equals unit.Id
                          join customer in db.Clients.AsNoTracking() on unit.ClientId equals customer.Id
                          join vessel in Types.AsNoTracking() on row.TypeId equals vessel.Id
                          join operatorAccount in db.Accounts.AsNoTracking() on row.ActorId equals operatorAccount.Id into actors
                          from actor in actors.DefaultIfEmpty()
                          join item in Orders.AsNoTracking() on row.OrderId equals item.Id into orders
                          from source in orders.DefaultIfEmpty()
                          join contract in inventory.Local(db.WaterVesselLoans).AsNoTracking() on row.LoanId equals contract.Id into loans
                          from contract in loans.DefaultIfEmpty()
                          orderby row.Recorded descending, row.SequenceNumber descending
                          select new { row, Customer = customer.Name, Type = vessel.Name, Actor = actor == null ? "" : actor.Name,
                              source, contract })
            .Skip(Offset(page)).Take(WaterInventory.PageSize + 1).ToListAsync(ct);
        return new(rows.Take(WaterInventory.PageSize).Select(item =>
        {
            if (!MayOpenLoan) item.row.LoanId = null;
            return new VesselMovementView(item.row, item.Customer, item.Type, item.Actor, item.source?.Number,
                MayOpenLoan && item.contract is not null ? RecordCode.Format(item.contract.SequenceNumber, WaterLoans.Prefix) : null);
        }).ToArray(), rows.Count > WaterInventory.PageSize);
    }

    public async Task<VesselPreview> PreviewAsync(VesselMovementInput input, CancellationToken ct)
    {
        inventory.Require(manage: true);
        return (await PrepareAsync(input, ct)).Preview;
    }

    public async Task<VesselOrderSource> OrderSourceAsync(Guid id, CancellationToken ct)
    {
        inventory.Require(manage: true);
        var order = await Orders.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var selection = await inventory.Local(db.WorkEvents).AsNoTracking()
            .Where(row => row.OrderId == id && row.Stage == "produtos" && !row.Held)
            .OrderByDescending(row => row.ResultVersion).Select(row => row.Values).FirstOrDefaultAsync(ct);
        var type = selection is not null && Guid.TryParse(WorkService.Parse(selection).GetValueOrDefault(TypeKey), out var recorded) ? (Guid?)recorded : null;
        return new(id, order.Number, order.ClientUnitId, type);
    }

    public async Task<Guid> MoveAsync(VesselMovementInput input, CancellationToken ct)
    {
        await inventory.LockAsync(ct);
        var stamp = Stamp(input);
        if (await ReplayAsync(input.Operation, stamp, ct) is { } existing) return existing.Id;
        var plan = await PrepareAsync(input, ct);
        Confirm(input.Confirmation, plan.Preview.Signature);
        var move = Record(db, access.CompanyId, access.BranchId, input.Client, input.Type, plan.Preview.Kind, input.Quantity,
            plan.Delta, 0, plan.Condition, access.User.Id, input.Order, operation: input.Operation, stamp: stamp);
        audit.Log(move.Id, "agua.vasilhame_movimento");
        await db.SaveChangesAsync(ct);
        return move.Id;
    }

    private async Task<(VesselPreview Preview, int Delta, string Condition)> PrepareAsync(VesselMovementInput input, CancellationToken ct)
    {
        if (input.Operation == Guid.Empty || input.Quantity <= 0 || input.Kind is null || !ManualKinds.Contains(input.Kind))
            throw new InvalidData("Informe o tipo de movimento e uma quantidade positiva.");
        var customer = await ClientAsync(input.Client, input.Kind != Return, ct);
        var type = await FindTypeAsync(input.Type, ct);
        var condition = CompanyService.Text(input.Condition, "Condição", 300, false);
        var current = Movements.Where(row => row.ClientUnitId == input.Client && row.TypeId == input.Type);
        var balance = await current.SumAsync(row => (long?)row.PendingDelta, ct) ?? 0;
        var delta = input.Kind == Pending ? input.Quantity : input.Kind == Return ? -input.Quantity : 0;
        if (balance + delta < 0) throw new InvalidData("A devolução supera a quantidade de cascos pendentes deste cliente.");
        Guid? deliveredEvent = null;
        if (input.Order.HasValue)
        {
            var order = await Orders.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Order && row.ClientUnitId == input.Client, ct)
                ?? throw new InvalidData("Selecione um pedido deste cliente e desta filial.");
            var rows = await inventory.Local(db.WorkEvents).AsNoTracking().Where(row => row.OrderId == order.Id && !row.Held
                && (row.Stage == "entregas" || row.Stage == "produtos" || row.Stage == "pedidos")).OrderByDescending(row => row.ResultVersion).ToListAsync(ct);
            var delivery = rows.FirstOrDefault(row => row.Stage == "entregas") ?? throw new InvalidData("Registre a entrega do pedido primeiro.");
            deliveredEvent = delivery.Id;
            if (rows.FirstOrDefault(row => row.Stage == "produtos") is { } selection
                && Guid.TryParse(WorkService.Parse(selection.Values).GetValueOrDefault(TypeKey), out var recordedType) && recordedType != input.Type)
                throw new InvalidData("O tipo de vasilhame deve ser o preservado no pedido.");
            var linked = current.Where(row => row.OrderId == input.Order);
            if (input.Kind == Return)
            {
                if ((await linked.SumAsync(row => (long?)row.PendingDelta, ct) ?? 0) < input.Quantity)
                    throw new InvalidData("A devolução supera a quantidade pendente deste pedido.");
            }
            else
            {
                var request = rows.FirstOrDefault(row => row.Stage == "pedidos");
                if (request is not null && WorkService.Parse(request.Values).GetValueOrDefault("modalidade") is string mode
                    && mode != WaterOrderFields.Exchange)
                    throw new InvalidData("O pedido foi confirmado sem troca de vasilhames.");
                if (await linked.AnyAsync(row => row.EventId != null || row.Kind == input.Kind, ct))
                    throw new InvalidData("O pedido já tem esse registro de entrega. Use um retorno para quitar a pendência.");
                var processed = await linked.Where(row => row.Kind == Exchange || row.Kind == Pending).SumAsync(row => (long?)row.Quantity, ct) ?? 0;
                if (!int.TryParse(WorkService.Parse(delivery.Values).GetValueOrDefault("entregue"), out var units) || processed + input.Quantity > units)
                    throw new InvalidData("Os movimentos do pedido devem caber na quantidade entregue.");
            }
        }
        var signature = Hash(new { Input = Stamp(input), Balance = balance, Delivery = deliveredEvent });
        return (new(customer, type.Name, input.Kind, input.Quantity, balance, balance + delta, signature), delta, condition);
    }

    internal async Task<string> ClientAsync(Guid id, bool active, CancellationToken ct) =>
        await (from unit in Units.AsNoTracking()
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
               where unit.Id == id && (!active || unit.Active)
               select client.Name).SingleOrDefaultAsync(ct) ?? throw new InvalidData("Selecione um cliente da filial.");

    internal async Task<WaterVesselType> FindTypeAsync(Guid id, CancellationToken ct) =>
        await Types.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    internal async Task<WaterVesselMovement?> ReplayAsync(Guid operation, string stamp, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique o movimento.");
        var previous = await Movements.AsNoTracking().SingleOrDefaultAsync(row => row.ActorId == access.User.Id && row.Operation == operation, ct);
        if (previous is not null && previous.InputStamp != stamp) throw new ConcurrentEdit("Identificador já usado em outro movimento.");
        return previous;
    }

    internal static void Confirm(string? supplied, string expected)
    {
        if (string.IsNullOrEmpty(supplied)) throw new InvalidData("Calcule a prévia antes de confirmar.");
        if (supplied != expected) throw new ConcurrentEdit("Os dados ou o saldo mudaram. Calcule uma nova prévia.");
    }

    internal static string Hash<T>(T value) => AccessService.Hash(JsonSerializer.Serialize(value));
    internal static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * WaterInventory.PageSize;
    private static string Stamp(VesselMovementInput input) => Hash(input with { Confirmation = null, Condition = input.Condition?.Trim() });

    internal static WaterVesselMovement Record(TonniDb db, Guid company, Guid branch, Guid client, Guid type, string kind, int quantity,
        int pending, int loaned, string condition, Guid actor, Guid? order = null, Guid? step = null, Guid? loan = null,
        Guid? operation = null, string? stamp = null)
    {
        var row = new WaterVesselMovement { CompanyId = company, BranchId = branch, ClientUnitId = client, TypeId = type, Kind = kind,
            Quantity = quantity, PendingDelta = pending, LoanDelta = loaned, Condition = condition, ActorId = actor,
            OrderId = order, EventId = step, LoanId = loan, Operation = operation, InputStamp = stamp, Recorded = DateTimeOffset.UtcNow };
        db.WaterVesselMovements.Add(row);
        return row;
    }

    internal static async Task PreserveTypeAsync(TonniDb db, StockItem stock, Dictionary<string, string> values, CancellationToken ct)
    {
        var type = await (from link in db.WaterVesselProducts.AsNoTracking()
                          join kind in db.WaterVesselTypes.AsNoTracking() on link.TypeId equals kind.Id
                          where link.CompanyId == stock.CompanyId && link.BranchId == stock.BranchId && link.ProductId == stock.Id
                              && kind.CompanyId == stock.CompanyId && kind.BranchId == stock.BranchId
                          select kind).SingleOrDefaultAsync(ct);
        if (type is null) return;
        values[TypeKey] = type.Id.ToString("D");
        values[TypeLabel] = type.Name;
    }

    internal static void RegisterDelivery(TonniDb db, WorkOrder order, Guid step, Guid actor, Dictionary<string, string> product,
        Dictionary<string, string> request, int delivered, int received)
    {
        if (!Guid.TryParse(product.GetValueOrDefault(TypeKey), out var type)) return;
        if (request.GetValueOrDefault("modalidade") != WaterOrderFields.Exchange)
        {
            if (received > 0) throw new InvalidData("Registre o retorno de cascos separadamente quando a venda não for com troca.");
            return;
        }
        if (received > delivered) throw new InvalidData("A troca deve caber na quantidade entregue. Registre outros retornos separadamente.");
        if (received > 0)
            Record(db, order.CompanyId, order.BranchId, order.ClientUnitId, type, Exchange, received, 0, 0, "", actor, order.Id, step);
        var missing = delivered - received;
        if (missing > 0)
            Record(db, order.CompanyId, order.BranchId, order.ClientUnitId, type, Pending, missing, missing, 0, "", actor, order.Id, step);
    }
}
