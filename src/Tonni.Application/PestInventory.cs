using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestLotInput(Guid? Product, string? Batch, string? Depot, string? Unit, string? Supplier,
    DateOnly? ExpiresOn, decimal? Opening, int Version = 0, Guid? Operation = null);
public sealed record PestLotView(PestStockLot Record, string Product)
{
    public string Code => RecordCode.Format(Record.Number, PestInventory.Prefix);
}
public sealed record PestStockPage(IReadOnlyList<PestLotView> Rows, bool HasNext);
public sealed record PestMoveInput(string? Kind, decimal? Quantity, string? Reason, int Version, Guid Operation);
public sealed record PestMovePreview(decimal Before, decimal Change, decimal After);
public sealed record PestMoveView(PestStockMovement Movement, string Author, string? Order);
public sealed record PestLotDocument(Guid Id, string Name, DateTimeOffset Created);
public sealed record PestLotDetail(PestLotView Item, IReadOnlyList<PestMoveView> History, IReadOnlyList<PestLotDocument> Files, bool HasMore);
public sealed record PestLotDownload(string Name, string Media, byte[] Bytes);

public sealed partial class PestInventory(TonniDb db, Access access, AccessService audit, Product product,
    WorkService work, IObjectStore storage, FileVerification verifier)
{
    private const decimal Maximum = 1_000_000m;
    public const string Prefix = "LT";
    public const string Entrance = "Entrada";
    public const string Exit = "Saída avulsa";
    public const string Count = "Ajuste de saldo";
    public const string Application = "Baixa em aplicação";
    public const int PageSize = 25;
    public static IReadOnlyList<string> ManualKinds { get; } = [Entrance, Exit, Count];
    public static IReadOnlyList<string> Units { get; } = ["un", "kg", "g", "L", "mL"];
    public bool MayManage => access.Unit.Administrator;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manage = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private static IQueryable<T> Scope<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == company && row.BranchId == branch);

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord => Scope(rows, Company, Branch);
    private IQueryable<PestStockLot> Lots => Local(db.PestStockLots);
    private IQueryable<PestStockMovement> Movements => Local(db.PestStockMovements);
    private IQueryable<PestLotFile> Files => Local(db.PestLotFiles);

    private sealed record LotSelection
    {
        public required PestStockLot Lot { get; init; }
        public required string Product { get; init; }
    }

    private IQueryable<LotSelection> SelectLots() => from lot in Lots.AsNoTracking()
        join item in Local(db.Catalog) on lot.ProductId equals item.Id
        select new LotSelection { Lot = lot, Product = item.Name };

    public Task<PestChoice[]> ProductsAsync(CancellationToken ct)
    {
        Require();
        return Local(db.Catalog).AsNoTracking().Where(item => item.Active).OrderBy(item => item.Name)
            .Select(item => new PestChoice(item.Id, $"{item.Code} · {item.Name}", null, null)).ToArrayAsync(ct);
    }

    public async Task<PestStockPage> ListAsync(string? search, Guid? productId, string? depot, bool archived, bool expired, int page,
        CancellationToken ct)
    {
        Require();
        var today = PestMonitoring.Today;
        var rows = SelectLots().Where(row => row.Lot.Active != archived);
        if (productId.HasValue) rows = rows.Where(row => row.Lot.ProductId == productId);
        var deposit = CompanyService.Text(depot, "Depósito", 120, false);
        if (deposit.Length > 0) rows = rows.Where(row => row.Lot.Depot.Contains(deposit));
        if (expired) rows = rows.Where(row => row.Lot.ExpiresOn < today);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, Prefix);
            rows = sequence.HasValue ? rows.Where(row => row.Lot.Number == sequence) :
                rows.Where(row => row.Lot.Batch.Contains(term) || row.Product.Contains(term) || row.Lot.Supplier.Contains(term));
        }
        var results = await rows.OrderBy(row => row.Product).ThenBy(row => row.Lot.Number)
            .Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        return new(results.Take(PageSize).Select(row => new PestLotView(row.Lot, row.Product)).ToArray(), results.Length > PageSize);
    }

    public async Task<PestLotDetail> DetailAsync(Guid id, int page, CancellationToken ct)
    {
        var lot = await GetAsync(id, ct);
        var records = Movements.AsNoTracking().Where(move => move.LotId == id);
        var orders = Local(db.Orders).AsNoTracking();
        if (!MayManage)
            records = records.Where(move => move.OrderId.HasValue && orders.Any(order => order.Id == move.OrderId && order.AssignedId == access.User.Id));
        var history = await (from move in records
                             join person in db.Accounts on move.ActorId equals person.Id
                             join order in orders on move.OrderId equals (Guid?)order.Id into sources
                             from order in sources.DefaultIfEmpty()
                             orderby move.Created descending, move.Id
                             select new PestMoveView(move, person.Name, order == null ? null : order.Number))
            .Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        var files = await Files.AsNoTracking().Where(row => row.LotId == id).OrderByDescending(row => row.Created)
            .Select(row => new PestLotDocument(row.Id, row.Name, row.Created)).ToArrayAsync(ct);
        return new(lot, history.Take(PageSize).ToArray(), files, history.Length > PageSize);
    }

    public async Task<PestLotView> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await SelectLots().SingleOrDefaultAsync(item => item.Lot.Id == id, ct) ?? throw new MissingRecord();
        return new(row.Lot, row.Product);
    }

    public async Task<Guid> SaveAsync(Guid? id, PestLotInput input, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var operation = input.Operation.GetValueOrDefault();
        if (!id.HasValue && operation == Guid.Empty) throw new InvalidData("Identifique a operação do cadastro.");
        if (!id.HasValue && await Lots.AsNoTracking().Where(lot => lot.OperationId == operation).Select(lot => (Guid?)lot.Id)
                .SingleOrDefaultAsync(ct) is Guid previous) return previous;
        if (input.Product is not Guid productId || !await Local(db.Catalog).AnyAsync(row => row.Id == productId && row.Active, ct))
            throw new InvalidData("Selecione um produto ativo do cadastro da filial.");
        if (!Units.Contains(input.Unit)) throw new InvalidData("Selecione a unidade de medida.");
        if (input.ExpiresOn is { Year: < 1000 }) throw new InvalidData("Informe uma data de validade válida.");
        var batch = CompanyService.Text(input.Batch, "Lote do produto", 80);
        var depot = CompanyService.Text(input.Depot, "Depósito", 120);
        var supplier = CompanyService.Text(input.Supplier, "Fornecedor", 150, false);
        var starting = input.Opening ?? 0;
        ValidateQuantity(starting, input.Unit!, allowZero: true);
        if (id.HasValue && input.Opening.HasValue) throw new InvalidData("Registre alterações de saldo em Movimentar lote.");
        var row = id.HasValue ? await LotAsync(id.Value, ct) : new PestStockLot
        {
            CompanyId = Company, BranchId = Branch, ProductId = productId, OperationId = operation, Unit = input.Unit!
        };
        if (id.HasValue)
        {
            CheckVersion(row, input.Version);
            if (row.ProductId != productId || row.Unit != input.Unit || row.Batch != batch || row.Depot != depot)
                throw new InvalidData("Produto, lote, depósito e unidade identificam o saldo e são definidos no cadastro.");
            row.Version++;
        }
        else
        {
            if (await Lots.AnyAsync(lot => lot.ProductId == productId && lot.Batch == batch && lot.Depot == depot, ct))
                throw new InvalidData("Já existe saldo cadastrado para este produto, lote e depósito.");
            var last = await Lots.Select(lot => (int?)lot.Number).MaxAsync(ct) ?? 0;
            if (last >= ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de protocolos de lote.");
            row.Number = (ushort)(last + 1);
            row.Batch = batch;
            row.Depot = depot;
            row.Balance = starting;
            db.PestStockLots.Add(row);
            if (starting > 0)
            {
                var name = await ProductNameAsync(row.ProductId, ct);
                db.PestStockMovements.Add(Movement(row, Guid.NewGuid(), access.User.Id, "Saldo inicial", name, starting, "Cadastro do lote"));
            }
        }
        row.ExpiresOn = input.ExpiresOn;
        row.Supplier = supplier;
        audit.Log(row.Id, id.HasValue ? "dedet.lote_editar" : "dedet.lote_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task<PestMovePreview> PreviewMoveAsync(Guid id, PestMoveInput input, CancellationToken ct)
    {
        Require(true);
        return Calculate((await GetAsync(id, ct)).Record, input);
    }

    public async Task<Guid> MoveAsync(Guid id, PestMoveInput input, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await LotAsync(id, ct);
        var reason = CompanyService.Text(input.Reason, "Motivo da movimentação", 400);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação da movimentação.");
        var existing = await Movements.AsNoTracking().SingleOrDefaultAsync(move => move.OperationId == input.Operation, ct);
        if (existing is not null)
        {
            var amount = existing.Kind == Count ? existing.Balance : Math.Abs(existing.Quantity);
            if (existing.ActorId == access.User.Id && existing.LotId == id && existing.Kind == input.Kind && amount == input.Quantity
                && existing.Reason == reason) return existing.Id;
            throw new ConcurrentEdit("O identificador já foi usado em outra movimentação.");
        }
        var calculation = Calculate(row, input);
        row.Balance = calculation.After;
        row.Version++;
        var name = await ProductNameAsync(row.ProductId, ct);
        var entry = Movement(row, input.Operation, access.User.Id, input.Kind!, name, calculation.Change, reason);
        db.PestStockMovements.Add(entry);
        audit.Log(id, "dedet.lote_movimentar", detail: entry.Kind);
        await db.SaveChangesAsync(ct);
        return entry.Id;
    }

    public async Task SetActiveAsync(Guid id, PestActivation input, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await LotAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Active == input.Active) return;
        if (!input.Active && row.Balance != 0) throw new InvalidData("Zere o saldo com uma movimentação registrada antes de arquivar.");
        if (input.Active && !await Local(db.Catalog).AnyAsync(item => item.Id == row.ProductId && item.Active, ct))
            throw new InvalidData("Restaure o produto antes de restaurar o lote.");
        row.Active = input.Active;
        row.Version++;
        audit.Log(id, "dedet.lote_situacao", detail: row.Active ? "Restaurado" : "Arquivado");
        await db.SaveChangesAsync(ct);
    }

    private static PestMovePreview Calculate(PestStockLot row, PestMoveInput input)
    {
        CheckVersion(row, input.Version);
        if (!ManualKinds.Contains(input.Kind) || !input.Quantity.HasValue) throw new InvalidData("Selecione o tipo e informe a quantidade.");
        var quantity = input.Quantity.Value;
        ValidateQuantity(quantity, row.Unit, input.Kind == Count);
        var change = input.Kind switch { Exit => -quantity, Count => quantity - row.Balance, _ => quantity };
        var next = row.Balance + change;
        ValidateQuantity(next, row.Unit, allowZero: true);
        if (change == 0) throw new InvalidData("O saldo informado já está registrado no lote.");
        return new(row.Balance, change, next);
    }

    private static void ValidateQuantity(decimal quantity, string unit, bool allowZero)
    {
        var decimals = unit == "un" ? 0 : 3;
        if (quantity < 0) throw new InvalidData("A quantidade excede o saldo disponível ou é negativa.");
        if ((!allowZero && quantity == 0) || quantity > Maximum || quantity != decimal.Round(quantity, decimals))
            throw new InvalidData(unit == "un" ? "Informe uma quantidade inteira dentro do limite do estoque." :
                "Informe uma quantidade dentro do limite do estoque e com até três casas decimais.");
    }

    private static void CheckVersion(PestStockLot row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o lote antes de alterar.");
    }

    private static PestStockMovement Movement(PestStockLot lot, Guid operation, Guid actor, string kind, string productName,
        decimal quantity, string reason) => new()
    {
        CompanyId = lot.CompanyId, BranchId = lot.BranchId, LotId = lot.Id, OperationId = operation, ActorId = actor,
        Kind = kind, Product = productName, Batch = lot.Batch, Depot = lot.Depot, Unit = lot.Unit,
        Quantity = quantity, Balance = lot.Balance, Reason = reason, Created = DateTimeOffset.UtcNow
    };

    private async Task<PestStockLot> LotAsync(Guid id, CancellationToken ct) =>
        await Lots.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private Task<string> ProductNameAsync(Guid id, CancellationToken ct) =>
        Local(db.Catalog).Where(row => row.Id == id).Select(row => row.Name).SingleAsync(ct);

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
}
