using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderPartInput(Guid Operation, Guid? PartId, string? Name, decimal Quantity, string? Unit, string? Note);
public sealed record ClimateOrderPartDecision(Guid Operation, int Version, string? Outcome, string? Note);
public sealed record ClimateOrderPartEntry(Guid Id, int Version, Guid? PartId, string Name, decimal Quantity, string Unit, string Note,
    string OpenedBy, DateTimeOffset Opened, string? Outcome, string? Resolution, string? ClosedBy, DateTimeOffset? Closed,
    decimal? Balance, bool StockActive)
{
    public bool Waiting => !Closed.HasValue;
    public bool CanRelease => Waiting && (!PartId.HasValue || StockActive && Balance >= Quantity);
}
public sealed record ClimateOrderPartChoice(Guid Id, string Code, string Name, string Unit, decimal Balance);
public sealed record ClimateOrderPartPage(Guid OrderId, string Number, string Title, bool Open, int Waiting, int Page, bool More,
    IReadOnlyList<ClimateOrderPartEntry> Rows);

public sealed class ClimateOrderParts(TonniDb db, Access access, AccessService audit, WorkService work, Product product, ClimateInventory inventory)
{
    public const string Received = "Disponível";
    public const string Cancelled = "Cancelada";
    public const string Title = "Peças da ordem";
    public const string Block = "Há peças pendentes. Registre a disponibilidade ou cancele a pendência antes de concluir esta etapa.";
    private const int PageSize = 30;
    public bool MayReadStock => inventory.MayRead;

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<ClimateOrderPartNeed> Needs(Guid order) => Local(db.ClimateOrderPartNeeds).Where(row => row.OrderId == order);

    private async Task<WorkOrder> OrderAsync(Guid id, bool tracked, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        var orders = work.Visible();
        return await (tracked ? orders : orders.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<ClimateOrderPartPage> ReadAsync(Guid order, int page, CancellationToken ct)
    {
        var record = await OrderAsync(order, false, ct);
        var canReadStock = MayReadStock;
        var rows = Needs(order).AsNoTracking();
        var waiting = await rows.CountAsync(row => row.Closed == null, ct);
        page = Math.Clamp(page, 1, 10000);
        var result = await (from need in rows
            join requester in db.Accounts.AsNoTracking() on need.OpenedBy equals requester.Id
            join closer in db.Accounts.AsNoTracking() on need.ClosedBy equals closer.Id into closers
            from closer in closers.DefaultIfEmpty()
            join part in Local(db.ClimateParts).AsNoTracking() on need.PartId equals part.Id into parts
            from part in parts.DefaultIfEmpty()
            orderby need.Closed.HasValue, need.Opened descending, need.Id
            select new ClimateOrderPartEntry(need.Id, need.Version, need.PartId, need.PartName, need.Quantity, need.Unit, need.Note,
                requester.Name, need.Opened, need.Outcome, need.Resolution, closer == null ? null : closer.Name, need.Closed,
                !canReadStock || part == null ? null : (decimal?)part.Balance, canReadStock && part != null && part.Active))
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(record.Id, record.Number, record.Title,
            !record.Archived && !record.Closed.HasValue && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit),
            waiting, page, result.Length > PageSize,
            result.Take(PageSize).ToArray());
    }

    public async Task<IReadOnlyList<ClimateOrderPartChoice>> OptionsAsync(Guid order, string? search, int page, CancellationToken ct)
    {
        await OrderAsync(order, false, ct);
        return (await inventory.ListAsync(search, null, order, false, page, ct))
            .Select(row => new ClimateOrderPartChoice(row.Id, row.Code, row.Name, row.Unit, row.Balance)).ToArray();
    }

    public async Task<Guid> OpenAsync(Guid order, ClimateOrderPartInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.PartId.HasValue) inventory.Require();
        var record = await OrderAsync(order, true, ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Reabra o formulário para registrar a pendência.");
        var note = CompanyService.Text(input.Note, "Motivo da pendência", 400);
        var name = input.PartId.HasValue ? "" : CompanyService.Text(input.Name, "Nome da peça", 150);
        var unit = input.Unit?.Trim() ?? "";
        var previous = await Local(db.ClimateOrderPartNeeds).AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (previous is not null)
        {
            var matches = previous.OrderId == order && previous.OpenedBy == access.User.Id && previous.PartId == input.PartId
                && previous.Quantity == input.Quantity && previous.Note == note && (previous.PartId.HasValue || previous.PartName == name && previous.Unit == unit);
            return matches ? previous.Id : throw new ConcurrentEdit("Este identificador de pendência já foi utilizado.");
        }
        CheckOpen(record);

        if (input.PartId is Guid partId)
        {
            var part = await inventory.EligiblePartAsync(record, partId, ct);
            name = part.Name;
            unit = part.Unit;
        }
        if (!ClimateInventory.Units.Contains(unit)) throw new InvalidData("Selecione a unidade da peça.");
        if (input.Quantity <= 0) throw new InvalidData("Informe uma quantidade positiva.");
        ClimateInventory.ValidateQuantity(input.Quantity, unit, 0);
        var duplicate = Needs(order).Where(row => row.Closed == null);
        duplicate = input.PartId.HasValue ? duplicate.Where(row => row.PartId == input.PartId)
            : duplicate.Where(row => row.PartId == null && row.PartName == name && row.Unit == unit);
        if (await duplicate.AnyAsync(ct))
            throw new InvalidData("Já existe uma pendência aberta para esta peça. Consulte a quantidade registrada.");

        db.ClimateOrderPartNeeds.Add(new() { Id = input.Operation, CompanyId = record.CompanyId, BranchId = record.BranchId, OrderId = order,
            PartId = input.PartId, PartName = name, Unit = unit, Quantity = input.Quantity, Note = note, OpenedBy = access.User.Id, Opened = DateTimeOffset.UtcNow });
        audit.Log(order, "clima.ordem_peca_pendente", detail: input.Operation.ToString("D"));
        await db.SaveChangesAsync(ct);
        return input.Operation;
    }

    public async Task CloseAsync(Guid order, Guid id, ClimateOrderPartDecision input, CancellationToken ct)
    {
        await LockAsync(ct);
        var record = await OrderAsync(order, true, ct);
        if (input.Operation == Guid.Empty || input.Outcome is not (Received or Cancelled)) throw new InvalidData("Selecione como resolver a pendência.");
        var note = CompanyService.Text(input.Note, "Motivo da resolução", 400);
        var row = await Needs(order).SingleOrDefaultAsync(need => need.Id == id, ct) ?? throw new MissingRecord();
        if (row.CloseOperationId == input.Operation && row.ClosedBy == access.User.Id && row.Outcome == input.Outcome && row.Resolution == note) return;
        if (row.Closed.HasValue || row.Version != input.Version) throw new ConcurrentEdit("A pendência foi alterada. Atualize a página.");
        CheckOpen(record);
        if (await Local(db.ClimateOrderPartNeeds).AnyAsync(candidate => candidate.CloseOperationId == input.Operation, ct))
            throw new ConcurrentEdit("Esta operação já resolveu outra pendência.");
        if (input.Outcome == Received && row.PartId is Guid partId)
        {
            var stock = await inventory.EligiblePartAsync(record, partId, ct);
            if (stock.Unit != row.Unit || stock.Balance < row.Quantity)
                throw new InvalidData("A unidade ou o saldo ainda impede a liberação. Confira a entrada no estoque.");
        }
        row.CloseOperationId = input.Operation;
        row.ClosedBy = access.User.Id;
        row.Closed = DateTimeOffset.UtcNow;
        row.Outcome = input.Outcome;
        row.Resolution = note;
        row.Version++;
        audit.Log(order, input.Outcome == Received ? "clima.ordem_peca_liberar" : "clima.ordem_peca_cancelar", detail: id.ToString("D"));
        await db.SaveChangesAsync(ct);
    }

    internal static Task<int> PendingAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        db.ClimateOrderPartNeeds.AsNoTracking().CountAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.Closed == null, ct);

    internal static bool Blocks(string? stage, int target, int stages) => stage == "ordens" || stage is not null && target == stages;

    private static void CheckOpen(WorkOrder order)
    {
        if (order.Archived || order.Closed.HasValue) throw new InvalidData("A ordem precisa estar ativa e em aberto.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
