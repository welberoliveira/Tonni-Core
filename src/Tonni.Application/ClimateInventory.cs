using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimatePartInput(Guid Operation, string? Name, string Location, string? Unit, string? Supplier, Guid? Client,
    Guid? Model, decimal? UnitCost, decimal? Opening = null, Guid? OpeningOrder = null, int Version = 0,
    Guid? ProductSource = null, int? SourceVersion = null, string? OpeningNote = null);
public sealed record ClimateStockInput(Guid Operation, string Kind, decimal Quantity, string? Reason, int Version, Guid? ReturnOf = null);
public sealed record ClimatePartView(Guid Id, ushort Sequence, string Name, string Location, string Unit, string Supplier, Guid? ClientId,
    string? Client, Guid? ModelId, string? Model, decimal Balance, decimal? UnitCost, int Version, bool Active)
{
    public Guid? ProductSourceId { get; init; }
    public string Code => RecordCode.Format(Sequence, ClimateInventory.Prefix);
}
public sealed record ClimateMovementView(Guid Id, Guid PartId, ushort PartSequence, string Part, string Unit, string Kind, decimal Quantity,
    decimal Balance, decimal? UnitCost, string Note, DateTimeOffset Created, string Actor, Guid? OrderId, ushort? OrderSequence, Guid? ReturnOf)
{
    public string Location { get; init; } = "";
    public bool LocationRecorded { get; init; }
    public string Code => RecordCode.Format(PartSequence, ClimateInventory.Prefix);
    public string? Number => OrderSequence is ushort sequence ? RecordCode.Format(sequence, RecordCode.OrderPrefix) : null;
}
public sealed record ClimateConsumptionPreview(string Code, string Part, string Unit, string Location, decimal Requested, decimal Balance)
{
    public bool Available => Requested <= Balance;
}

public sealed partial class ClimateInventory(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Prefix = "PC";
    public const string UsageField = "pecas_estoque";
    public const string Usage = "Baixa em ordem";
    public const string ManualWithdrawal = "Saída avulsa";
    public const int PageSize = 25;
    private const decimal MaxQuantity = 1_000_000m;
    public static IReadOnlyList<string> Units { get; } = ["un", "m", "kg", "L", "kit"];
    public static IReadOnlyList<string> ManualKinds { get; } = ["Entrada", ManualWithdrawal, "Ajuste", "Devolução da ordem"];
    public bool MayRead => ClimatePermissions.CanReadStock(access.Unit);
    public bool MayWithdraw => ClimatePermissions.CanWithdrawStock(access.Unit);
    public bool Manage => ClimatePermissions.CanManageStock(access.Unit);
    public bool Finance => access.Unit.Can(Permission.Finance);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!(manage ? Manage : MayRead)) throw new AccessDenied();
    }

    public void RequireWithdrawal()
    {
        Require();
        if (!MayWithdraw) throw new AccessDenied();
    }

    public void RequireMovement(string? kind)
    {
        if (kind == ManualWithdrawal) RequireWithdrawal();
        else Require(manage: true);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord => Scope(rows, Company, Branch);
    private static IQueryable<T> Scope<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == company && row.BranchId == branch);
    private IQueryable<WorkOrder> Orders() => Local(db.Orders).Where(row => access.Unit.Administrator || row.AssignedId == access.User.Id);

    private sealed record PartRow
    {
        public required ClimatePart Part { get; init; }
        public string? Client { get; init; }
        public string? Model { get; init; }
    }

    private IQueryable<PartRow> Parts(IQueryable<ClimatePart>? source = null)
    {
        var clients = from unit in Local(db.ClientUnits) join client in db.Clients on unit.ClientId equals client.Id
                      select new { unit.Id, client.Name };
        return from part in (source ?? Local(db.ClimateParts)).AsNoTracking()
               join client in clients on part.ClientUnitId equals client.Id into customers
               from client in customers.DefaultIfEmpty()
               join model in Local(db.ClimateModels) on part.ModelId equals model.Id into models
               from model in models.DefaultIfEmpty()
               select new PartRow { Part = part, Client = client == null ? null : client.Name, Model = model == null ? null : model.Name };
    }

    private ClimatePartView View(PartRow source)
    {
        var row = source.Part;
        return new(row.Id, row.SequenceNumber, row.Name, row.Location, row.Unit, row.Supplier, row.ClientUnitId, source.Client,
            row.ModelId, source.Model, row.Balance, Finance ? row.UnitCost : null, row.Version, row.Active) { ProductSourceId = row.ProductSourceId };
    }

    public async Task<IReadOnlyList<ClimatePartView>> ListAsync(string? search, Guid? client, Guid? orderId, bool archived, int page, CancellationToken ct)
    {
        Require();
        await CheckClientAsync(client, ct);
        var parts = Local(db.ClimateParts).Where(row => row.Active != archived);
        if (client.HasValue) parts = parts.Where(row => row.ClientUnitId == client);
        if (orderId.HasValue)
        {
            var order = await OrderAsync(orderId.Value, ct);
            var model = await ModelForOrderAsync(db, order, ct);
            parts = parts.Where(row => (row.ClientUnitId == null || row.ClientUnitId == order.ClientUnitId) && (row.ModelId == null || row.ModelId == model));
        }
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, Prefix);
            parts = parts.Where(row => row.SequenceNumber == sequence || row.Name.Contains(term) || row.Location.Contains(term) || row.Supplier.Contains(term));
        }
        var ordered = client.HasValue ? Parts(parts).OrderBy(row => row.Part.Location).ThenBy(row => row.Part.Name)
            : Parts(parts).OrderBy(row => row.Part.Name);
        var rows = await ordered.ThenBy(row => row.Part.SequenceNumber).Skip(Offset(page)).Take(PageSize + 1).ToListAsync(ct);
        audit.Log(client ?? orderId ?? Branch, "clima.peca_listar");
        await db.SaveChangesAsync(ct);
        return rows.Select(View).ToArray();
    }

    public async Task<ClimatePartView> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Parts().SingleOrDefaultAsync(row => row.Part.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "clima.peca_consultar");
        await db.SaveChangesAsync(ct);
        return View(row);
    }

    public async Task<IReadOnlyList<ClimateChoice>> ModelsAsync(CancellationToken ct)
    {
        Require(true);
        return await Local(db.ClimateModels).Where(row => row.Active).OrderBy(row => row.Name)
            .Select(row => new ClimateChoice(row.Id, row.Name)).ToListAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimatePartInput input, CancellationToken ct)
    {
        Require(true);
        if (input.Operation == Guid.Empty) throw new InvalidData("Reabra o formulário para registrar a peça.");
        ValidateUnitCost(input.UnitCost);
        if (input.ProductSource is Guid source)
        {
            if (id.HasValue) throw new InvalidData("O produto de origem é definido no cadastro.");
            return await SaveCustomerProductAsync(source, input, ct);
        }
        var unit = input.Unit;
        if (input.SourceVersion.HasValue || unit is null || !Units.Contains(unit)) throw new InvalidData("Selecione a unidade da peça.");
        var name = CompanyService.Text(input.Name, "Nome da peça", 150);
        var location = CompanyService.Text(input.Location, "Local de armazenamento", 150);
        var supplier = CompanyService.Text(input.Supplier, "Fornecedor", 150, false);
        var initial = input.Opening ?? 0;
        var note = OpeningNote(input.OpeningNote, initial);
        ValidateQuantity(initial, unit, 0);
        if (id.HasValue && note != DefaultOpeningNote) throw new InvalidData("A observação de abertura faz parte do histórico do estoque.");
        if (id.HasValue && (input.Opening.HasValue || input.OpeningOrder.HasValue) || initial == 0 && input.OpeningOrder.HasValue)
            throw new InvalidData("A referência de abertura exige saldo inicial. Use movimentações para alterar o saldo.");
        await LockAsync(ct);
        if (id is null && await Local(db.ClimateStockMovements).AnyAsync(item => item.Id == input.Operation, ct))
            throw new ConcurrentEdit("O identificador já foi utilizado em outra movimentação.");
        var key = id ?? input.Operation;
        var row = await Local(db.ClimateParts).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (!id.HasValue && row is not null)
        {
            var movement = await Local(db.ClimateStockMovements).AsNoTracking().SingleOrDefaultAsync(item => item.PartId == key && item.Kind == "Saldo inicial", ct);
            if (row.Name == name && row.Location == location && row.Supplier == supplier && row.Unit == input.Unit &&
                row.ClientUnitId == input.Client && row.ModelId == input.Model && row.UnitCost == input.UnitCost &&
                (movement?.Quantity ?? 0) == initial && movement?.OrderId == input.OpeningOrder &&
                (movement?.Note ?? DefaultOpeningNote) == note) return key;
            throw new ConcurrentEdit("O identificador já foi utilizado em outro cadastro.");
        }
        if (row is not null)
        {
            Check(row, input.Version);
            if (row.ClientUnitId != input.Client || row.ModelId != input.Model || row.Unit != input.Unit)
                throw new InvalidData("Cliente, compatibilidade e unidade identificam o estoque. Crie outro cadastro para alterar esses vínculos.");
            if (row.ClientUnitId is Guid customer && row.Location != location &&
                await CustomerPositions(row.ProductSourceId ?? row.Id, customer, location).AnyAsync(item => item.Id != row.Id, ct))
                throw new InvalidData("Já existe uma posição deste produto no local indicado.");
            row.Version++;
        }
        else
        {
            if (input.Client.HasValue && !await DbScope.ActiveClientAsync(db, Company, Branch, input.Client.Value, ct))
                throw new InvalidData("Selecione um cliente ativo da filial.");
            if (input.Model.HasValue && !await Local(db.ClimateModels).AnyAsync(item => item.Id == input.Model && item.Active, ct))
                throw new InvalidData("Selecione um modelo ativo da filial.");
            row = new ClimatePart { Id = key, CompanyId = Company, BranchId = Branch, ClientUnitId = input.Client, ModelId = input.Model,
                Unit = unit, Location = location, Balance = initial, UnitCost = input.UnitCost };
            if (input.OpeningOrder is Guid origin)
            {
                var order = await OrderAsync(origin, ct);
                EnsureCompatible(row, order.ClientUnitId, await ModelForOrderAsync(db, order, ct));
            }
            db.ClimateParts.Add(row);
            if (initial > 0) db.ClimateStockMovements.Add(Entry(row, Guid.NewGuid(), access.User.Id, "Saldo inicial", initial, note, input.OpeningOrder));
        }
        row.Name = name;
        row.Location = location;
        row.Supplier = supplier;
        if (Finance) row.UnitCost = input.UnitCost;
        audit.Log(row.Id, id.HasValue ? "clima.peca_editar" : "clima.peca_criar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await PartAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (!active && row.Balance != 0) throw new InvalidData("Registre a destinação do saldo antes de arquivar a peça.");
        row.Active = active;
        row.Version++;
        audit.Log(row.Id, active ? "clima.peca_restaurar" : "clima.peca_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public Task<Guid> MoveAsync(Guid id, ClimateStockInput input, CancellationToken ct) => MoveAsync(id, input, null, ct);

    private async Task<Guid> MoveAsync(Guid id, ClimateStockInput input, CustomerWithdrawal? withdrawal, CancellationToken ct)
    {
        RequireMovement(input.Kind);
        var isReturn = input.Kind == ManualKinds[3];
        if (input.Operation == Guid.Empty || !ManualKinds.Contains(input.Kind) || input.Quantity == 0 || isReturn != input.ReturnOf.HasValue)
            throw new InvalidData("Confira o tipo, a quantidade e a referência da movimentação.");
        var note = CompanyService.Text(input.Reason, withdrawal is null ? "Motivo" : "Observação", 350, withdrawal is null);
        var delta = input.Kind == ManualWithdrawal ? -input.Quantity : input.Quantity;
        await LockAsync(ct);
        var row = await PartAsync(id, ct);
        if (withdrawal is not null && row.ClientUnitId != withdrawal.Client) throw new MissingRecord();
        ValidateQuantity(input.Quantity, row.Unit, input.Kind == "Ajuste" ? -MaxQuantity : 0);
        var movements = Local(db.ClimateStockMovements);
        var replay = await movements.AsNoTracking().SingleOrDefaultAsync(item => item.Id == input.Operation, ct);
        if (replay is not null)
        {
            if (replay.PartId == id && replay.ActorId == access.User.Id && replay.Kind == input.Kind &&
                replay.Quantity == delta && replay.Note == note && replay.ReturnOf == input.ReturnOf
                && replay.WithdrawalRequestHash == withdrawal?.Hash && replay.RegistrationRequestHash is null) return replay.Id;
            throw new ConcurrentEdit("O identificador já foi utilizado em outra movimentação.");
        }
        Check(row, input.Version);
        if (withdrawal is not null && !string.Equals(row.Location, withdrawal.Location, StringComparison.Ordinal))
            throw new ConcurrentEdit("Confira o local cadastrado para a peça antes de registrar a baixa.");
        ClimateStockMovement? source = null;
        if (isReturn)
        {
            source = await movements.AsNoTracking().SingleOrDefaultAsync(item => item.Id == input.ReturnOf && item.PartId == id && item.Kind == Usage, ct)
                ?? throw new MissingRecord();
            var returned = await movements.Where(item => item.ReturnOf == source.Id).SumAsync(item => item.Quantity, ct);
            if (delta > -source.Quantity - returned) throw new InvalidData("A devolução excede a quantidade que ainda pode voltar ao estoque.");
        }
        Balance(row, delta);
        var movement = Entry(row, input.Operation, access.User.Id, input.Kind, delta, note, source?.OrderId);
        if (withdrawal is not null)
        {
            movement.WithdrawalRequestHash = withdrawal.Hash;
            if (withdrawal.UnitCost.HasValue) movement.UnitCost = withdrawal.UnitCost;
        }
        if (source is not null)
        {
            movement.UnitCost = source.UnitCost;
            movement.ReturnOf = source.Id;
        }
        db.ClimateStockMovements.Add(movement);
        audit.Log(row.Id, "clima.peca_movimentar");
        await db.SaveChangesAsync(ct);
        return movement.Id;
    }

    public async Task<IReadOnlyList<ClimateMovementView>> HistoryAsync(Guid? piece, Guid? order, int page, CancellationToken ct, Guid? client = null)
    {
        Require();
        if (piece.HasValue && !await Local(db.ClimateParts).AnyAsync(row => row.Id == piece, ct)) throw new MissingRecord();
        if (order.HasValue) await OrderAsync(order.Value, ct);
        await CheckClientAsync(client, ct);
        var finance = Finance;
        var canReadOrders = ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
        var administrator = access.Unit.Administrator;
        var user = access.User.Id;
        var records = Local(db.ClimateStockMovements).AsNoTracking();
        if (piece.HasValue) records = records.Where(row => row.PartId == piece);
        if (order.HasValue) records = records.Where(row => row.OrderId == order);
        var parts = Local(db.ClimateParts);
        if (client.HasValue) parts = parts.Where(row => row.ClientUnitId == client);
        var history = await (from row in records
            join stock in parts on row.PartId equals stock.Id
            join linked in Local(db.Orders) on row.OrderId equals linked.Id into orders
            from linked in orders.DefaultIfEmpty()
            join actor in db.Accounts on row.ActorId equals actor.Id
            where row.OrderId == null || canReadOrders && (administrator || linked != null && linked.AssignedId == user)
            orderby row.Created descending, row.Id
            select new ClimateMovementView(row.Id, stock.Id, stock.SequenceNumber, stock.Name, stock.Unit, row.Kind, row.Quantity, row.BalanceAfter,
                finance ? row.UnitCost : null, row.Note, row.Created, actor.Name, row.OrderId, linked == null ? null : linked.SequenceNumber, row.ReturnOf)
            { Location = row.LocationSnapshot ?? stock.Location, LocationRecorded = row.LocationSnapshot != null })
            .Skip(Offset(page)).Take(PageSize + 1).ToListAsync(ct);
        audit.Log(piece ?? order ?? client ?? Branch, "clima.peca_historico");
        await db.SaveChangesAsync(ct);
        return history;
    }

    private async Task CheckClientAsync(Guid? client, CancellationToken ct)
    {
        if (client.HasValue && !await Local(db.ClientUnits).AnyAsync(row => row.Id == client, ct)) throw new MissingRecord();
    }

    public async Task<IReadOnlyList<ClimateConsumptionPreview>> PreviewAsync(Guid orderId, string? text, CancellationToken ct)
    {
        Require();
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        ClimatePermissions.RequireStockConsumption(access.Unit);
        var order = await OrderAsync(orderId, ct);
        if (order.Archived || order.Closed.HasValue) throw new InvalidData("A prévia exige uma ordem aberta e ativa.");
        var lines = Parse(text);
        var items = await ReadUsageAsync(db, order, lines, false, ct);
        return items.Select(item => new ClimateConsumptionPreview(Code(item.Part), item.Part.Name, item.Part.Unit, item.Part.Location,
            item.Quantity, item.Part.Balance)).ToArray();
    }

    internal static async Task ConsumeAsync(TonniDb db, WorkOrder order, WorkEvent entry, string? text, CancellationToken ct)
    {
        var lines = Parse(text);
        if (lines.Count == 0) return;
        if (!await DbScope.LockActiveBranchAsync(db, order.CompanyId, order.BranchId, ct)) throw new MissingRecord();
        var items = await ReadUsageAsync(db, order, lines, true, ct);
        foreach (var item in items)
        {
            Balance(item.Part, -item.Quantity);
            var receipt = Entry(item.Part, Guid.NewGuid(), entry.ActorId, Usage, -item.Quantity, "Consumo na execução da manutenção", order.Id);
            receipt.EventId = entry.Id;
            db.ClimateStockMovements.Add(receipt);
        }
    }

    internal static async Task<ClimateRepairPart[]> PrepareRepairPartsAsync(TonniDb db, Guid company, Guid branch,
        Guid client, Guid model, ClimateRepairPartInput[]? supplied, CancellationToken ct)
    {
        var input = supplied ?? [];
        if (input.Length > ClimateRecordedRepair.PartLimit || input.Any(part => part is null))
            throw new InvalidData("Informe até 20 peças no conserto.");
        var parts = new List<ClimateRepairPart>();
        var stock = new Dictionary<ushort, decimal>();
        foreach (var line in input)
        {
            if (line.Quantity is null && string.IsNullOrWhiteSpace(line.Name) && string.IsNullOrWhiteSpace(line.StockCode)) continue;
            if (line.Quantity is not decimal quantity || quantity <= 0) throw new InvalidData("Informe a quantidade de cada peça.");
            var code = CompanyService.Text(line.StockCode, "Código da peça", 15, false);
            if (code.Length == 0)
            {
                var unit = string.IsNullOrWhiteSpace(line.Unit) ? "un" : line.Unit.Trim();
                if (!Units.Contains(unit)) throw new InvalidData("Selecione uma unidade válida para a peça.");
                ValidateQuantity(quantity, unit, 0);
                parts.Add(new(CompanyService.Text(line.Name, "Descrição da peça", 150), quantity, unit, null));
                continue;
            }
            if (RecordCode.Parse(code, Prefix) is not ushort number || !stock.TryAdd(number, quantity))
                throw new InvalidData("Informe códigos de estoque válidos e distintos.");
            parts.Add(new("", quantity, "", RecordCode.Format(number, Prefix)));
        }
        var tracked = await ReadUsageAsync(db, company, branch, client, model, stock, false, ct);
        var available = tracked.ToDictionary(item => Code(item.Part), item => item.Part, StringComparer.Ordinal);
        return parts.Select(part =>
        {
            if (part.StockCode is not { } code) return part;
            var item = available[code];
            if (part.Quantity > item.Balance) throw new InvalidData($"Peça {code}. A quantidade excede o saldo disponível.");
            return part with { Name = item.Name, Unit = item.Unit };
        }).ToArray();
    }

    internal static void BindRepairUsage(Dictionary<string, string?> fields, ClimateRecordedRepair repair)
    {
        var usage = repair.StockUsage;
        var entered = fields.GetValueOrDefault(UsageField);
        if (!string.IsNullOrWhiteSpace(entered))
        {
            var expected = Parse(usage);
            var submitted = Parse(entered);
            if (expected.Count != submitted.Count || expected.Any(pair => submitted.GetValueOrDefault(pair.Key) != pair.Value))
                throw new InvalidData("O consumo de estoque vem das peças registradas no conserto.");
        }
        fields[UsageField] = usage;
    }

    private static Dictionary<ushort, decimal> Parse(string? text)
    {
        var items = new Dictionary<ushort, decimal>();
        if (text is { Length: > 3000 }) throw new InvalidData("A lista de peças admite até 3.000 caracteres.");
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = line.Split(':', StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || RecordCode.Parse(pair[0], Prefix) is not ushort sequence ||
                !decimal.TryParse(pair[1].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var qty) || qty <= 0)
                throw new InvalidData("Informe um código e uma quantidade por linha, por exemplo PC001: 2.");
            if (items.Count >= 20 || !items.TryAdd(sequence, qty)) throw new InvalidData("Informe até 20 códigos distintos de peças.");
        }
        return items;
    }

    private static async Task<(ClimatePart Part, decimal Quantity)[]> ReadUsageAsync(TonniDb db, WorkOrder order,
        Dictionary<ushort, decimal> lines, bool tracked, CancellationToken ct)
    {
        if (lines.Count == 0) return [];
        var model = await ModelForOrderAsync(db, order, ct);
        return await ReadUsageAsync(db, order.CompanyId, order.BranchId, order.ClientUnitId, model, lines, tracked, ct);
    }

    private static async Task<(ClimatePart Part, decimal Quantity)[]> ReadUsageAsync(TonniDb db, Guid company,
        Guid branch, Guid client, Guid? model, Dictionary<ushort, decimal> lines, bool tracked, CancellationToken ct)
    {
        if (lines.Count == 0) return [];
        var numbers = lines.Keys.ToArray();
        var rows = Scope(db.ClimateParts, company, branch).Where(item => numbers.Contains(item.SequenceNumber));
        var parts = await (tracked ? rows : rows.AsNoTracking()).ToDictionaryAsync(item => item.SequenceNumber, ct);
        var result = new List<(ClimatePart, decimal)>(lines.Count);
        foreach (var (number, qty) in lines)
        {
            if (!parts.TryGetValue(number, out var part) || !part.Active)
                throw new InvalidData($"Peça {RecordCode.Format(number, Prefix)}. Informe um código ativo desta filial.");
            EnsureCompatible(part, client, model);
            ValidateQuantity(qty, part.Unit, 0);
            if (tracked && qty > part.Balance) throw new InvalidData($"Peça {Code(part)}. A quantidade excede o saldo disponível.");
            result.Add((part, qty));
        }
        return result.ToArray();
    }

    private static Task<Guid?> ModelForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct) => (from link in Scope(db.ClimateOrderEquipment, order.CompanyId, order.BranchId)
        join equipment in Scope(db.ClimateEquipment, order.CompanyId, order.BranchId) on link.EquipmentId equals equipment.Id
        where link.OrderId == order.Id
        select (Guid?)equipment.ModelId).SingleOrDefaultAsync(ct);

    internal async Task<ClimatePart> EligiblePartAsync(WorkOrder order, Guid partId, CancellationToken ct)
    {
        Require();
        var part = await Local(db.ClimateParts).AsNoTracking().SingleOrDefaultAsync(row => row.Id == partId && row.Active, ct)
            ?? throw new InvalidData("Escolha uma peça ativa do estoque da filial.");
        EnsureCompatible(part, order.ClientUnitId, await ModelForOrderAsync(db, order, ct));
        return part;
    }

    private static void EnsureCompatible(ClimatePart part, Guid client, Guid? model)
    {
        if (part.ClientUnitId.HasValue && part.ClientUnitId != client)
            throw new InvalidData("A peça está armazenada no estoque de outro cliente.");
        if (part.ModelId.HasValue && part.ModelId != model)
            throw new InvalidData("A peça está vinculada a outro modelo de equipamento.");
    }

    internal static void ValidateQuantity(decimal quantity, string unit, decimal minimum)
    {
        if (quantity < minimum || quantity > MaxQuantity || quantity != decimal.Round(quantity, unit is "un" or "kit" ? 0 : 3))
            throw new InvalidData("Confira a faixa e as casas decimais aceitas pela unidade da peça.");
    }

    private static void Balance(ClimatePart row, decimal delta)
    {
        var next = row.Balance + delta;
        if (next is < 0 or > MaxQuantity) throw new InvalidData("A movimentação excede o saldo disponível ou o limite do estoque.");
        row.Balance = next;
        row.Version++;
    }

    private static ClimateStockMovement Entry(ClimatePart row, Guid id, Guid actor, string kind, decimal qty, string note, Guid? order) => new()
    {
        Id = id, CompanyId = row.CompanyId, BranchId = row.BranchId, PartId = row.Id, OrderId = order, ActorId = actor, Kind = kind,
        Quantity = qty, BalanceAfter = row.Balance, UnitCost = row.UnitCost, Note = note, LocationSnapshot = row.Location,
        Created = DateTimeOffset.UtcNow
    };

    private static string Code(ClimatePart row) => RecordCode.Format(row.SequenceNumber, Prefix);
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task<ClimatePart> PartAsync(Guid id, CancellationToken ct) =>
        await Local(db.ClimateParts).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<WorkOrder> OrderAsync(Guid id, CancellationToken ct)
    {
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersRead);
        return await Orders().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    private static void Check(ClimatePart row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure a peça antes de editar ou movimentar.");
    }
}
