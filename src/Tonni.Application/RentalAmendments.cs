using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalAmendmentInput(Guid Operation, Guid Order, string? Kind, DateOnly? NewEnd, string? Reason, string? Extra, int Version = 0);
public sealed record RentalAmendmentContract(Guid Order, string Code, string Client, DateOnly Starts, DateOnly Ends);
public sealed record RentalAmendmentRow(Guid Id, string Code, RentalAmendmentContract Contract, string Kind, DateOnly PreviousEnd,
    DateOnly? NewEnd, string Status);
public sealed record RentalAmendmentPage(IReadOnlyList<RentalAmendmentRow> Rows, int Page, bool More);
public sealed record RentalAmendmentDetail(RentalAmendmentRow Row, string Reason, decimal? Extra, int Units, int Version,
    DateTimeOffset Created, DateTimeOffset? Applied, string? Author);
public sealed record RentalAmendmentPreview(RentalAmendmentContract Contract, string Kind, DateOnly? NewEnd, string? Problem, int Units,
    IReadOnlyList<RentalBookingConflict> Conflicts, decimal? Extra, decimal? RevisedTotal)
{
    public bool Ready => Problem is null && Conflicts.Count == 0;
}

public sealed class RentalAmendments(TonniDb db, Access access, AccessService audit, Product product, RentalBookings bookings)
{
    public const string Title = "Prorrogações e cancelamentos";
    public const string Extension = "prorrogacao";
    public const string Cancellation = "cancelamento";
    public const string Draft = "Rascunho";
    public const string Applied = "Confirmada";
    public const string Archived = "Arquivada";
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Applied, Archived];
    public static string Label(string kind) => kind == Extension ? "Prorrogação" : "Cancelamento";
    public bool CanManage => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    public bool CanExtend => CanManage && access.Unit.Can(Permission.Finance);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;

    private IQueryable<WorkOrder> Orders => db.Orders.Where(row => row.CompanyId == Company && row.BranchId == Branch
        && (access.Unit.Administrator || row.AssignedId == Actor));
    private IQueryable<RentalAmendment> Visible => db.RentalAmendments.Where(row => row.CompanyId == Company && row.BranchId == Branch
        && Orders.Any(order => order.Id == row.OrderId));
    private IQueryable<WorkEvent> Events => db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch && !row.Held);

    private sealed class ContractSource
    {
        public WorkOrder Order { get; init; } = null!;
        public RentalBooking Booking { get; init; } = null!;
        public string Client { get; init; } = "";
        public RentalAmendmentContract Describe() => new(Order.Id, Order.Number, Client, Booking.Starts, Booking.Ends);
    }

    private IQueryable<ContractSource> Contracts =>
        from order in Orders
        join booking in RentalBookings.Within(db, Company, Branch) on (Guid?)order.Id equals booking.OrderId
        join unit in db.ClientUnits on order.ClientUnitId equals unit.Id
        join client in db.Clients on unit.ClientId equals client.Id
        where booking.Confirmed != null && Events.Any(entry => entry.OrderId == order.Id && entry.Stage == "contratos")
        select new ContractSource { Order = order, Booking = booking, Client = client.Name };

    public void Require(bool manage = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private void RequireKind(string kind)
    {
        Require(manage: true);
        if (kind == Extension) access.Require(Permission.Finance);
        else if (kind != Cancellation) throw new InvalidData("Selecione um tipo de alteração.");
    }

    public async Task<IReadOnlyList<RentalAmendmentContract>> EligibleAsync(Guid? include, CancellationToken ct)
    {
        Require(manage: true);
        var rows = await Contracts.AsNoTracking().Where(row => row.Order.Id == include || !row.Order.Archived && row.Order.Closed == null
            && row.Booking.Cancelled == null).OrderByDescending(row => row.Order.SequenceNumber).ToListAsync(ct);
        return rows.Select(row => row.Describe()).ToArray();
    }

    private static string Code(ushort number) => RecordCode.Format(number, "AL");
    private static string State(RentalAmendment row) => row.Applied.HasValue ? Applied : row.Archived ? Archived : Draft;
    private static RentalAmendmentRow Describe(RentalAmendment row, ContractSource contract) =>
        new(row.Id, Code(row.Number), contract.Describe(), row.Kind, row.PreviousEnd, row.NewEnd, State(row));

    public async Task<RentalAmendmentPage> ListAsync(Guid? order, string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        if (order.HasValue && !await Orders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var amendments = Visible.AsNoTracking();
        if (order.HasValue) amendments = amendments.Where(row => row.OrderId == order);
        amendments = status switch
        {
            null or "" => amendments,
            Draft => amendments.Where(row => row.Applied == null && !row.Archived),
            Applied => amendments.Where(row => row.Applied != null),
            Archived => amendments.Where(row => row.Archived),
            _ => throw new InvalidData("Selecione uma situação disponível.")
        };
        var rows = from contract in Contracts.AsNoTracking()
                   join row in amendments on contract.Order.Id equals row.OrderId
                   select new { Contract = contract, Record = row };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0)
        {
            var number = RecordCode.Parse(term, "AL");
            var orderNumber = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Record.Number == number || row.Contract.Order.SequenceNumber == orderNumber
                || row.Contract.Client.Contains(term));
        }
        page = Math.Clamp(page, 1, 2200);
        var result = await rows.OrderByDescending(row => row.Record.Number).Skip((page - 1) * RentalAvailability.PageSize)
            .Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        return new(result.Take(RentalAvailability.PageSize).Select(row => Describe(row.Record, row.Contract)).ToArray(), page,
            result.Count > RentalAvailability.PageSize);
    }

    public async Task<RentalAmendmentDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var contract = await ContractAsync(row.OrderId, ct);
        if (row.BookingId != contract.Booking.Id) throw new MissingRecord();
        return new(Describe(row, contract), row.Reason, access.Unit.Can(Permission.Finance) && row.Kind == Extension ? row.Extra : null,
            row.Units, row.Version, row.Created, row.Applied, row.Author);
    }

    private async Task<ContractSource> ContractAsync(Guid order, CancellationToken ct) =>
        await Contracts.AsNoTracking().SingleOrDefaultAsync(row => row.Order.Id == order, ct) ?? throw new MissingRecord();

    private (string Reason, decimal Extra) Normalize(RentalAmendmentInput data)
    {
        RequireKind(data.Kind ?? "");
        if (data.Order == Guid.Empty) throw new InvalidData("Selecione um contrato registrado.");
        var reason = CompanyService.Text(data.Reason, "Motivo", 500);
        if (data.Kind == Extension)
        {
            if (data.NewEnd is not { Year: >= 2000 and <= 2100 }) throw new InvalidData("Informe a nova data entre 2000 e 2100.");
            return (reason, WaterPricing.Money(data.Extra, "Valor da prorrogação"));
        }
        if (data.NewEnd.HasValue || !string.IsNullOrWhiteSpace(data.Extra)) throw new InvalidData("Retire a nova data e o valor para cancelar.");
        return (reason, 0);
    }

    public async Task<RentalAmendmentPreview> PreviewDraftAsync(RentalAmendmentInput data, CancellationToken ct)
    {
        var (_, extra) = Normalize(data);
        return await PreviewAsync(await ContractAsync(data.Order, ct), data.Kind!, data.NewEnd, extra, ct);
    }

    public async Task<RentalAmendmentPreview> PreviewSavedAsync(Guid id, CancellationToken ct)
    {
        Require(manage: true);
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        RequireKind(row.Kind);
        var contract = await ContractAsync(row.OrderId, ct);
        CheckDraft(row, contract);
        return await PreviewAsync(contract, row.Kind, row.NewEnd, row.Extra, ct);
    }

    private static void CheckDraft(RentalAmendment row, ContractSource contract)
    {
        if (row.Applied.HasValue || row.Archived) throw new InvalidData("A alteração precisa estar em rascunho.");
        if (row.BookingId != contract.Booking.Id || row.PreviousEnd != contract.Booking.Ends)
            throw new ConcurrentEdit("O período do contrato mudou. Edite o rascunho e refaça a prévia.");
    }

    private IQueryable<Reservation> ActiveUnits(Guid order) => db.Reservations.Where(row => row.CompanyId == Company && row.BranchId == Branch
        && row.OrderId == order && row.Active);

    private async Task<RentalAmendmentPreview> PreviewAsync(ContractSource contract, string kind, DateOnly? newEnd, decimal extra, CancellationToken ct)
    {
        var order = contract.Order;
        var booking = contract.Booking;
        var extension = kind == Extension;
        RentalAmendmentPreview Blocked(string message) => new(contract.Describe(), kind, newEnd, message, 0, [], extension ? extra : null, null);
        if (order.Archived || order.Closed.HasValue || booking.Cancelled.HasValue) return Blocked("O contrato foi encerrado ou cancelado.");
        if (await db.WorkApprovals.AnyAsync(row => row.CompanyId == Company && row.BranchId == Branch && row.OrderId == order.Id && row.Approved == null, ct))
            return Blocked("Decida a aprovação pendente antes de alterar o contrato.");
        var stages = await Events.Where(row => row.OrderId == order.Id).Select(row => row.Stage).Distinct().ToArrayAsync(ct);
        if (stages.Any(stage => stage is "devolucoes" or "vistorias" or "receber"))
            return Blocked("A locação já iniciou a devolução ou o acerto. Continue pela operação.");
        if (!extension && stages.Contains("saidas")) return Blocked("Já houve retirada ou entrega. Registre a devolução na operação.");
        var units = await ActiveUnits(order.Id).AsNoTracking().ToArrayAsync(ct);
        if (units.Length == 0 || units.Any(row => row.Starts != booking.Starts || row.Ends != booking.Ends))
            return Blocked("Confira as unidades e o período da reserva vinculada antes de alterar o contrato.");
        if (!extension) return new(contract.Describe(), kind, null, null, units.Length, [], null, null);
        if (newEnd is not DateOnly end || end <= booking.Ends || end <= RentalAvailability.Today)
            return Blocked("A nova data precisa ser posterior à devolução prevista e à data de hoje.");
        var assets = units.Select(row => new RentalBookingAsset(null, row.Asset, "")).ToArray();
        var availability = await bookings.PreviewAsync(assets, booking.Ends, end, booking.Id, order.Id, ct);
        var currentExtra = await ExtraAsync(db, order, ct) ?? 0;
        var newExtra = Total(currentExtra, extra);
        var original = await OriginalAmountAsync(db, order, ct);
        var projected = original is not null ? Total(WaterPricing.Money(original, "Valor original"), newExtra) : (decimal?)null;
        return new(contract.Describe(), kind, end, null, units.Length, availability.Conflicts, extra, projected);
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalAmendmentInput data, CancellationToken ct)
    {
        var (reason, extra) = Normalize(data);
        var key = id ?? data.Operation;
        if (key == Guid.Empty) throw new InvalidData("Informe um identificador para a alteração.");
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(row => row.Id == key, ct);
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { data.Order, data.Kind, data.NewEnd, reason, extra })));
        if (id is null && row is not null)
            return row.CreateHash == hash ? key : throw new ConcurrentEdit("O identificador já foi usado.");
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null)
        {
            RequireKind(row.Kind);
            if (row.Version != data.Version) throw new ConcurrentEdit();
            if (row.Applied.HasValue || row.Archived || row.OrderId != data.Order) throw new InvalidData("Edite apenas um rascunho do mesmo contrato.");
        }
        var contract = await ContractAsync(data.Order, ct);
        var preview = await PreviewAsync(contract, data.Kind!, data.NewEnd, extra, ct);
        if (preview.Problem is not null) throw new InvalidData(preview.Problem);
        if (row is null)
        {
            if (await db.RentalAmendments.AnyAsync(item => item.Id == key, ct)) throw new ConcurrentEdit("O identificador já foi usado.");
            row = new RentalAmendment { Id = key, CompanyId = Company, BranchId = Branch, OrderId = contract.Order.Id,
                BookingId = contract.Booking.Id, Created = DateTimeOffset.UtcNow, CreateHash = hash };
            db.RentalAmendments.Add(row);
        }
        else row.Version++;
        row.Kind = data.Kind!;
        row.PreviousEnd = contract.Booking.Ends;
        row.NewEnd = data.NewEnd;
        row.Reason = reason;
        row.Extra = extra;
        audit.Log(key, id.HasValue ? "locacao.alteracao_editar" : "locacao.alteracao_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task ApplyAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        RequireKind(row.Kind);
        if (row.Applied.HasValue && row.Version - 1 == version) return;
        if (row.Version != version) throw new ConcurrentEdit();
        var contract = await ContractAsync(row.OrderId, ct);
        CheckDraft(row, contract);
        var preview = await PreviewAsync(contract, row.Kind, row.NewEnd, row.Extra, ct);
        if (preview.Problem is not null) throw new InvalidData(preview.Problem);
        if (preview.Conflicts.FirstOrDefault() is { } conflict) throw new ConcurrentEdit($"{conflict.Asset} · {conflict.Status}.");
        var order = await Orders.SingleAsync(item => item.Id == row.OrderId, ct);
        var booking = await RentalBookings.ForOrder(db, order).SingleAsync(item => item.Id == row.BookingId, ct);
        var units = await ActiveUnits(row.OrderId).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        if (row.Kind == Extension)
        {
            var end = row.NewEnd!.Value;
            booking.Ends = end;
            foreach (var item in units) item.Ends = end;
        }
        else
        {
            foreach (var item in units) item.Active = false;
            order.Archived = true;
            if (await RentalDeliveries.PlannedForOrder(db, order).SingleOrDefaultAsync(ct) is { } delivery)
            {
                RentalDeliveries.Cancel(delivery, row.Reason, audit);
                await RentalCalendar.EnqueueAsync(db, Company, Branch, delivery.Id, RentalCalendar.Delivery, ct);
            }
            booking.Cancelled = now;
            booking.CancelledBy = access.User.Name;
            booking.Reason = row.Reason;
        }
        booking.Version++;
        await RentalCalendar.EnqueueAsync(db, Company, Branch, booking.Id, RentalCalendar.Booking, ct);
        order.Version++;
        row.Units = units.Count;
        row.Applied = now;
        row.AppliedBy = Actor;
        row.Author = access.User.Name;
        row.Version++;
        audit.Log(id, row.Kind == Extension ? "locacao.contrato_prorrogar" : "locacao.contrato_cancelar", detail: row.Reason);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetArchivedAsync(Guid id, int version, bool archived, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        RequireKind(row.Kind);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Applied.HasValue) throw new InvalidData("Alterações confirmadas permanecem no histórico do contrato.");
        if (row.Archived == archived) return;
        row.Archived = archived;
        row.Version++;
        audit.Log(id, archived ? "locacao.alteracao_arquivar" : "locacao.alteracao_restaurar");
        await db.SaveChangesAsync(ct);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    internal static async Task<decimal?> ExtraAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        await db.RentalAmendments.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.Applied != null && row.Kind == Extension).GroupBy(row => row.OrderId)
            .Select(group => (decimal?)group.Sum(row => row.Extra)).SingleOrDefaultAsync(ct);

    internal static async Task<string?> OriginalAmountAsync(TonniDb db, WorkOrder order, CancellationToken ct)
    {
        var budget = await db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && !row.Held && row.Stage == "orcamentos").OrderByDescending(row => row.Created)
            .Select(row => row.Values).FirstOrDefaultAsync(ct);
        return budget is null ? null : WorkService.Parse(budget).GetValueOrDefault("valor");
    }

    internal static decimal Total(decimal original, decimal extra) => WaterPricing.Money((original + extra).ToString(CultureInfo.InvariantCulture),
        "Total do contrato com prorrogações");
}
