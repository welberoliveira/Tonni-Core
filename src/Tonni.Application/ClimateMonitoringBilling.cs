using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateMonitoringBillingSettings(decimal MonthlyPointPrice = 0, string? PixKeyType = null, string? PixKey = null,
    string? Receiver = null, string? City = null)
{
    public ClimateMonitoringPlan[] Plans { get; init; } = [];
    public bool HasPrice => MonthlyPointPrice is > 0 && MonthlyPointPrice <= 9_999_999.99m && MonthlyPointPrice == decimal.Round(MonthlyPointPrice, 2);
}

public sealed record ClimateMonitoringBillingInput(Guid Operation, int Version, Guid Client, Guid Payer, Guid[]? Points,
    string? PlanCode = null, decimal? PlanAmount = null);
public sealed record ClimateMonitoringPlan(string Code, string Name, int PointLimit, decimal MonthlyAmount);
public sealed class ClimateMonitoringBillingPoint
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string Place { get; init; } = "";
}
public sealed record ClimateMonitoringBillingOptions(IReadOnlyList<ClimateChoice> Clients, IReadOnlyList<ClimateChoice> Payers,
    IReadOnlyList<ClimateMonitoringBillingPoint> Points, decimal? PointPrice)
{
    public IReadOnlyList<ClimateMonitoringPlan> Plans { get; init; } = [];
}
public sealed record ClimateMonitoringBillingRow(Guid Id, ushort Number, Guid ClientId, string Client, Guid PayerId, string Payer,
    int Points, decimal PointPrice, decimal Amount, string Status, int Version, DateOnly? FirstPeriod)
{
    public ClimateMonitoringPlan? Plan { get; init; }
    public string Code => RecordCode.Format(Number, ClimateMonitoringBilling.Prefix);
}
public sealed record ClimateMonitoringBillingPage(IReadOnlyList<ClimateMonitoringBillingRow> Rows, int Page, bool More);
public sealed record ClimateMonitoringInvoiceView(Guid Id, DateOnly Period, DateOnly DueOn, decimal Amount, string Receiver, string Status, DateTimeOffset? PaidAt);
public sealed record ClimateMonitoringBillingDetail(ClimateMonitoringBillingRow Subscription,
    IReadOnlyList<ClimateMonitoringBillingPoint> Points, IReadOnlyList<ClimateMonitoringInvoiceView> Invoices)
{
    public string? EmailNotice { get; init; }
    public string? WhatsAppNotice { get; init; }
}
public sealed record ClimateMonitoringBillingPortal(ClimateCustomerHeader Header, IReadOnlyList<ClimateMonitoringBillingDetail> Subscriptions);
public sealed record ClimateMonitoringPayment(ClimateMonitoringInvoiceView Invoice, string? Pix);

public sealed partial class ClimateMonitoringBilling(TonniDb db, Access access, AccessService audit, Product product,
    ClimateCustomerSpace space, IDataProtectionProvider protection, TimeProvider clock, ClimateMonitoringBillingSettings settings,
    ClimateMonitoringOfferNotices? notices = null)
{
    public const string Prefix = "CM";
    public const string Path = "/transferencia-cobranca";
    public const string Title = "Cobrança de monitoramento";
    public const string Pending = "Aguardando aceite";
    public const string Current = "Ativa";
    public const string Declined = "Recusada";
    public const string Closed = "Encerrada";
    private const int PageSize = 25;

    public static bool CanRead(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Finance);
    public bool MayManage => access.Unit.Can(Permission.Operations) && ClimatePermissions.CanManageFinance(access.Unit);

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (manage ? !MayManage : !CanRead(access.Unit)) throw new AccessDenied();
    }

    private IQueryable<T> Scoped<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);
    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        Scoped(rows, access.CompanyId, access.BranchId);

    public async Task<ClimateMonitoringBillingPage> ListAsync(string? q, int page, CancellationToken ct)
    {
        Require();
        var search = CompanyService.Text(q, "Busca", 120, false);
        var rows = Directory(access.CompanyId, access.BranchId);
        if (search.Length > 0)
        {
            var number = RecordCode.Parse(search, Prefix);
            rows = rows.Where(row => row.Client.Contains(search) || row.Payer.Contains(search) || row.Number == number);
        }
        page = Math.Clamp(page, 1, 10000);
        var found = await rows.OrderByDescending(row => row.Number).Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(found.Take(PageSize).Select(row => row.View()).ToArray(), page, found.Length > PageSize);
    }

    public async Task<ClimateMonitoringBillingDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Directory(access.CompanyId, access.BranchId).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var detail = await DetailsAsync(access.CompanyId, access.BranchId, row, ct);
        if (notices is null) return detail;
        var states = await notices.ReadAsync(access.CompanyId, access.BranchId, row.OfferEmailJobId, row.OfferWhatsAppJobId, ct);
        return detail with { EmailNotice = states.Email, WhatsAppNotice = states.WhatsApp };
    }

    public async Task<ClimateMonitoringBillingOptions> OptionsAsync(Guid? client, Guid? current, CancellationToken ct)
    {
        Require(manage: true);
        var clients = await (from unit in Local(db.ClientUnits).AsNoTracking()
                             join person in db.Clients.AsNoTracking() on unit.ClientId equals person.Id
                             where unit.Active orderby person.Name, unit.Id select new ClimateChoice(unit.Id, person.Name)).ToArrayAsync(ct);
        if (!client.HasValue) return new(clients, [], [], settings.HasPrice ? settings.MonthlyPointPrice : null) { Plans = Plans() };
        if (clients.All(row => row.Id != client)) throw new MissingRecord();
        var payers = await Local(db.ClimateCustomerAccesses).AsNoTracking().Where(row => row.ClientUnitId == client
                && row.RevokedAt == null && row.ActivatedAt != null && row.PlaceId == null)
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateChoice(row.Id, row.Name + " · " + row.Email)).ToArrayAsync(ct);
        var points = await AvailablePoints(access.CompanyId, access.BranchId, client.Value, current)
            .OrderBy(row => row.Place).ThenBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
        var offer = current is Guid key ? await Local(db.ClimateMonitoringSubscriptions).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == key && row.ClientUnitId == client, ct) : null;
        return new(clients, payers, points, settings.HasPrice ? settings.MonthlyPointPrice : null) { Plans = Plans(SavedPlan(offer)) };
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateMonitoringBillingInput input, CancellationToken ct)
    {
        Require(manage: true);
        await using var transaction = await BeginAsync(ct);
        await LockAsync(access.CompanyId, access.BranchId, ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty || input.Client == Guid.Empty || input.Payer == Guid.Empty)
            throw new InvalidData("Selecione o cliente, o responsável e os pontos monitorados.");
        var points = (input.Points ?? []).Distinct().Order().ToArray();
        if (points.Length is < 1 or > 100 || points.Contains(Guid.Empty)) throw new InvalidData("Selecione de 1 a 100 pontos monitorados.");
        var row = await Local(db.ClimateMonitoringSubscriptions).SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && id.HasValue && (row.Version != input.Version || row.AcceptedAt.HasValue || row.EndedAt.HasValue))
            throw new ConcurrentEdit("A proposta mudou ou já foi respondida. Abra a ficha atual.");
        if (row is not null && row.ClientUnitId != input.Client) throw new InvalidData("O cliente é definido ao iniciar a proposta.");

        var oldPoints = row is null ? [] : await Local(db.ClimateMonitoringSubscriptionPoints).Where(item => item.SubscriptionId == key).ToArrayAsync(ct);
        if (row is not null && !id.HasValue)
        {
            if (row.PayerAccessId == input.Payer && row.PlanCode == input.PlanCode &&
                (input.PlanAmount is null || row.MonthlyAmount == input.PlanAmount) &&
                oldPoints.Select(item => item.SensorId).Order().SequenceEqual(points)) return key;
            throw new ConcurrentEdit("Este envio de proposta já foi usado.");
        }
        var plan = OfferPlan(row, input, points.Length);
        var payer = await Local(db.ClimateCustomerAccesses).AsNoTracking().SingleOrDefaultAsync(item => item.Id == input.Payer &&
            item.ClientUnitId == input.Client && item.PlaceId == null && item.ActivatedAt != null && item.RevokedAt == null, ct);
        if (payer is null || !await Local(db.ClientUnits).AnyAsync(item => item.Id == input.Client && item.Active, ct))
            throw new InvalidData("Selecione um usuário ativo com acesso completo ao Espaço do Cliente.");
        var sources = await AvailablePoints(access.CompanyId, access.BranchId, input.Client, key)
            .Where(item => points.Contains(item.Id)).ToArrayAsync(ct);
        if (sources.Length != points.Length) throw new InvalidData("Confira os pontos ativos deste cliente que estão livres para uma proposta.");
        var price = plan is null ? row?.PointPrice ?? settings.MonthlyPointPrice : 0m;
        if (row is null)
        {
            var last = await Local(db.ClimateMonitoringSubscriptions).MaxAsync(item => (ushort?)item.Number, ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A sequência de cobranças atingiu o limite nesta filial.");
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, ClientUnitId = input.Client,
                Number = (ushort)(last + 1) };
            db.ClimateMonitoringSubscriptions.Add(row);
        }
        else row.Version++;
        row.AuthorId = access.User.Id;
        row.PayerAccessId = input.Payer;
        row.PointCount = sources.Length;
        row.PointPrice = price;
        row.PlanCode = plan?.Code;
        row.PlanName = plan?.Name;
        row.PlanPointLimit = plan?.PointLimit;
        row.MonthlyAmount = plan?.MonthlyAmount ?? sources.Length * price;
        row.OfferedAt = clock.GetUtcNow();
        if (notices is not null) await notices.QueueAsync(row, payer, ct);

        db.ClimateMonitoringSubscriptionPoints.RemoveRange(oldPoints.Where(item => !points.Contains(item.SensorId)));
        var existing = oldPoints.ToDictionary(item => item.SensorId);
        foreach (var source in sources)
        {
            if (existing.TryGetValue(source.Id, out var point) && point.Name == source.Name && point.Place == source.Place) continue;
            if (point is null)
            {
                point = new() { CompanyId = row.CompanyId, BranchId = row.BranchId, SubscriptionId = key, SensorId = source.Id };
                db.ClimateMonitoringSubscriptionPoints.Add(point);
            }
            point.Name = source.Name;
            point.Place = source.Place;
        }
        audit.Log(key, id.HasValue ? "clima.monitoramento_cobranca_editar" : "clima.monitoramento_cobranca_propor");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return key;
    }

    public async Task CloseAsync(Guid id, int version, CancellationToken ct)
    {
        Require(manage: true);
        await using var transaction = await BeginAsync(ct);
        await LockAsync(access.CompanyId, access.BranchId, ct);
        var row = await Local(db.ClimateMonitoringSubscriptions).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        Close(row, version, Closed);
        audit.Log(id, "clima.monitoramento_cobranca_encerrar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private void Close(ClimateMonitoringSubscription row, int version, string reason)
    {
        if (row.Version != version || row.EndedAt.HasValue) throw new ConcurrentEdit();
        row.EndedAt = clock.GetUtcNow();
        row.EndReason = reason;
        row.Version++;
    }

    private IQueryable<DirectoryRow> Directory(Guid company, Guid branch) =>
        from row in Scoped(db.ClimateMonitoringSubscriptions, company, branch).AsNoTracking()
        join unit in Scoped(db.ClientUnits, company, branch).AsNoTracking() on row.ClientUnitId equals unit.Id
        join person in db.Clients.IgnoreQueryFilters().AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId } equals new { person.CompanyId, person.Id }
        join payer in Scoped(db.ClimateCustomerAccesses, company, branch).AsNoTracking() on row.PayerAccessId equals payer.Id
        select new DirectoryRow
        {
            Id = row.Id, Number = row.Number, ClientId = row.ClientUnitId, Client = person.Name, PayerId = payer.Id, Payer = payer.Name,
            Points = row.PointCount, PointPrice = row.PointPrice, Amount = row.MonthlyAmount,
            PlanCode = row.PlanCode, PlanName = row.PlanName, PlanPointLimit = row.PlanPointLimit,
            OfferEmailJobId = row.OfferEmailJobId, OfferWhatsAppJobId = row.OfferWhatsAppJobId,
            Status = row.EndedAt != null ? row.EndReason! : row.AcceptedAt != null ? Current : Pending, Version = row.Version, FirstPeriod = row.FirstPeriod
        };

    private IQueryable<ClimateMonitoringBillingPoint> AvailablePoints(Guid company, Guid branch, Guid client, Guid? keep)
    {
        var occupied = from point in Scoped(db.ClimateMonitoringSubscriptionPoints, company, branch)
                       join row in Scoped(db.ClimateMonitoringSubscriptions, company, branch) on point.SubscriptionId equals row.Id
                       where row.EndedAt == null && row.Id != keep select point.SensorId;
        return MonitoringPoints(db, company, branch, client).Where(row => !occupied.Contains(row.Id));
    }

    internal static IQueryable<ClimateMonitoringBillingPoint> MonitoringPoints(TonniDb db, Guid company, Guid branch, Guid client) =>
        from sensor in db.ClimateSensors.IgnoreQueryFilters().AsNoTracking()
        join room in db.ClimateRooms.IgnoreQueryFilters().AsNoTracking() on new { sensor.CompanyId, sensor.BranchId, Id = sensor.RoomId }
            equals new { room.CompanyId, room.BranchId, room.Id }
        join place in db.ClimatePlaces.IgnoreQueryFilters().AsNoTracking() on new { room.CompanyId, room.BranchId, Id = room.PlaceId }
            equals new { place.CompanyId, place.BranchId, Id = (Guid?)place.Id }
        where sensor.CompanyId == company && sensor.BranchId == branch && place.ClientUnitId == client
           && place.Active && room.Active && sensor.Active
           && (sensor.Connection == ClimateMonitoring.Controller || sensor.Connection == ClimateMonitoring.Sitrad)
        select new ClimateMonitoringBillingPoint { Id = sensor.Id, Name = sensor.Name, Place = place.Name };

    private async Task<ClimateMonitoringBillingDetail> DetailsAsync(Guid company, Guid branch, DirectoryRow row, CancellationToken ct)
    {
        var points = await Scoped(db.ClimateMonitoringSubscriptionPoints, company, branch).AsNoTracking().Where(item => item.SubscriptionId == row.Id)
            .OrderBy(item => item.Place).ThenBy(item => item.Name).ThenBy(item => item.SensorId)
.Select(item => new ClimateMonitoringBillingPoint { Id = item.SensorId, Name = item.Name, Place = item.Place }).ToArrayAsync(ct);
        var invoices = await Scoped(db.ClimateMonitoringInvoices, company, branch).AsNoTracking().Where(item => item.SubscriptionId == row.Id)
            .OrderByDescending(item => item.Period).Take(24).ToArrayAsync(ct);
        return new(row.View(), points, invoices.Select(item => ClimateMonitoringInvoices.View(item, clock.GetUtcNow())).ToArray());
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginAsync(CancellationToken ct) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;

    private async Task LockAsync(Guid company, Guid branch, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)) throw new MissingRecord();
    }

    private sealed class DirectoryRow
    {
        public Guid Id { get; init; }
        public ushort Number { get; init; }
        public Guid ClientId { get; init; }
        public string Client { get; init; } = "";
        public Guid PayerId { get; init; }
        public string Payer { get; init; } = "";
        public int Points { get; init; }
        public decimal PointPrice { get; init; }
        public decimal Amount { get; init; }
        public string? PlanCode { get; init; }
        public string? PlanName { get; init; }
        public int? PlanPointLimit { get; init; }
        public Guid? OfferEmailJobId { get; init; }
        public Guid? OfferWhatsAppJobId { get; init; }
        public string Status { get; init; } = "";
        public int Version { get; init; }
        public DateOnly? FirstPeriod { get; init; }

        public ClimateMonitoringBillingRow View() => new(Id, Number, ClientId, Client, PayerId, Payer, Points, PointPrice, Amount, Status, Version, FirstPeriod)
        {
            Plan = PlanCode is { } code && PlanName is { } name && PlanPointLimit is int limit ? new(code, name, limit, Amount) : null
        };
    }
}
