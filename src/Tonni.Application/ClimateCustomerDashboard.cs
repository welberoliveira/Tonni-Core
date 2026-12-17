using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCustomerLocation(Guid Id, string Name, string Address, int Equipment);
public sealed record ClimateCustomerAsset(string Code, string Model, string Place, string Room, int? Capacity,
    decimal? MinimumTemperature, decimal? MaximumTemperature, Guid Id);
public sealed record ClimateCustomerAlert(string Title, string Sensor, string Place, string Room, string Direction, decimal? Temperature,
    string Unit, DateTimeOffset Opened, DateTimeOffset? Ended, string Scenario = ClimateAlarmScenarios.Outside)
{
    public string Status => Ended.HasValue ? "Encerrado" : "Em aberto";
}
public sealed record ClimateCustomerPage<T>(IReadOnlyList<T> Rows, int Page, bool More);
public sealed record ClimateCustomerDashboard(ClimateCustomerHeader Header, string? Member, string Area, int Places, int Equipment, int OpenAlerts,
    IReadOnlyList<ClimateCustomerLocation> Locations, ClimateCustomerPage<ClimateCustomerAsset>? Assets, ClimateCustomerPage<ClimateCustomerAlert>? Alerts,
    Guid? Place, string? AlertStatus, bool CanReadBilling = false, ClimateCustomerEquipment? SelectedEquipment = null);

public sealed partial class ClimateCustomerSpace
{
    public const string Overview = "visao";
    public const string Locations = "locais";
    public const string Alerts = "alertas";
    public const string Members = "acessos";
    public const string OpenAlerts = "abertos";
    public const string ClosedAlerts = "encerrados";

    public async Task<ClimateCustomerDashboard> PreviewAsync(Guid client, string? area, Guid? place, string? status, int page, CancellationToken ct,
        Guid? equipment = null)
    {
        Require();
        await using var owned = equipment.HasValue ? await StartTransactionAsync(ct) : null;
        if (equipment.HasValue && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared: true))
            throw new MissingRecord();
        var header = await CustomerAsync(client, ct);
        var dashboard = await DashboardAsync(header, access.CompanyId, access.BranchId, null, null, area, place, status, page,
            equipment, access.Unit.Can(Permission.Finance), ct);
        if (dashboard.SelectedEquipment?.Spending is not null)
        {
            audit.Log(equipment!.Value, "clima.espaco_gastos_prever");
            await db.SaveChangesAsync(ct);
        }
        if (owned is not null) await owned.CommitAsync(ct);
        return dashboard;
    }

    public async Task<ClimateCustomerDashboard> ReadAsync(Guid client, string? token, string? area, Guid? place, string? status,
        int page, CancellationToken ct, Guid? equipment = null)
    {
        await using var owned = await StartTransactionAsync(ct);
        var (member, header) = await RequireSessionAsync(client, token, false, ct);
        var dashboard = await DashboardAsync(header, member.CompanyId, member.BranchId, member.Name, member.PlaceId, area, place, status, page,
            equipment, true, ct);
        PublicAudit(member, dashboard.SelectedEquipment?.Spending is not null
            ? "clima.espaco_gastos_consultar" : "clima.espaco_consultar_" + dashboard.Area);
        await db.SaveChangesAsync(ct);
        if (owned is not null) await owned.CommitAsync(ct);
        return dashboard;
    }

    internal async Task<(ClimateCustomerAccess Member, ClimateCustomerHeader Header)> RequireSessionAsync(
        Guid client, string? token, bool write, CancellationToken ct)
    {
        EnsureProduct();
        if (!DocumentShareTokens.IsCode(token)) throw new AccessDenied();
        var hash = DocumentShareTokens.Hash(token!);
        var candidate = await SessionRows(client, hash).AsNoTracking().Where(row => row.Expires > DateTimeOffset.UtcNow)
            .Select(row => new { row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct) ?? throw new AccessDenied();
        if (!await DbScope.LockActiveBranchAsync(db, candidate.CompanyId, candidate.BranchId, ct, shared: !write))
            throw new AccessDenied();
        var now = DateTimeOffset.UtcNow;
        var member = await (from session in SessionRows(client, hash).AsNoTracking()
                            join row in Scoped(db.ClimateCustomerAccesses, candidate.CompanyId, candidate.BranchId).AsNoTracking()
                                on new { session.CompanyId, session.BranchId, session.ClientUnitId, Id = session.AccessId }
                                equals new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }
                            where session.Expires > now && row.RevokedAt == null && row.ActivatedAt != null
                            select row).SingleOrDefaultAsync(ct) ?? throw new AccessDenied();
        if (!await AvailablePlaceAsync(member.CompanyId, member.BranchId, client, member.PlaceId, ct)) throw new AccessDenied();
        var header = await ReadCustomerAsync(member.CompanyId, member.BranchId, client, ct) ?? throw new AccessDenied();
        return (member, header);
    }

    private async Task<ClimateCustomerDashboard> DashboardAsync(ClimateCustomerHeader header, Guid company, Guid branch, string? member,
        Guid? allowedPlace, string? area, Guid? place, string? status, int page, Guid? selectedAsset, bool canReadSpending, CancellationToken ct)
    {
        var selectedArea = selectedAsset.HasValue ? Locations : area is Locations or Alerts ? area : Overview;
        var places = Scoped(db.ClimatePlaces, company, branch).AsNoTracking().Where(row =>
            row.ClientUnitId == header.ClientId && row.Active && (allowedPlace == null || row.Id == allowedPlace));
        if (place.HasValue && !await places.AnyAsync(row => row.Id == place, ct)) throw new MissingRecord();

        var rooms = from room in Scoped(db.ClimateRooms, company, branch).AsNoTracking()
                    join location in places on room.PlaceId equals location.Id
                    where room.Active select new { room.Id, PlaceId = location.Id, Place = location.Name, Room = room.Name };
        var assets = from equipment in Scoped(db.ClimateEquipment, company, branch).AsNoTracking()
                     join catalog in Scoped(db.Catalog, company, branch).AsNoTracking() on equipment.Id equals catalog.Id
                     join room in rooms on equipment.RoomId equals room.Id
                     join model in Scoped(db.ClimateModels, company, branch).AsNoTracking() on equipment.ModelId equals model.Id
                     where catalog.Active
                     select new { room.PlaceId, room.Place, room.Room, catalog.Code, Model = model.Name, equipment.Capacity, equipment.MinimumTemperature, equipment.MaximumTemperature, equipment.Id };
        var alarms = from alarm in Scoped(db.ClimateAlarms, company, branch).AsNoTracking()
                     join rule in Scoped(db.ClimateAlarmRules, company, branch).AsNoTracking() on alarm.RuleId equals rule.Id
                     join sensor in Scoped(db.ClimateSensors, company, branch).AsNoTracking() on rule.SensorId equals sensor.Id
                     join room in rooms on sensor.RoomId equals room.Id
                     where !alarm.Simulated
                     select new { room.PlaceId, room.Place, room.Room, Sensor = sensor.Name, alarm.RuleName, alarm.Direction, alarm.Unit,
                         alarm.Temperature, alarm.Triggered, alarm.Ended, alarm.Id, alarm.Scenario };
        var count = await places.CountAsync(ct);
        var equipmentCount = await assets.CountAsync(ct);
        var open = await alarms.CountAsync(row => row.Ended == null, ct);
        var locationRows = selectedArea == Overview ? [] : await places.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateCustomerLocation(row.Id, row.Name, row.Address, assets.Count(asset => asset.PlaceId == row.Id)))
            .ToListAsync(ct);
        ClimateCustomerPage<ClimateCustomerAsset>? assetPage = null;
        ClimateCustomerPage<ClimateCustomerAlert>? alertPage = null;
        ClimateCustomerEquipment? equipmentDetail = null;
        if (selectedArea == Locations)
        {
            var items = assets.Where(asset => (!place.HasValue || asset.PlaceId == place) &&
                    (!selectedAsset.HasValue || asset.Id == selectedAsset))
                .OrderBy(asset => asset.Place).ThenBy(asset => asset.Room).ThenBy(asset => asset.Code).ThenBy(asset => asset.Id)
                .Select(asset => new ClimateCustomerAsset(asset.Code, asset.Model, asset.Place, asset.Room, asset.Capacity,
                    asset.MinimumTemperature, asset.MaximumTemperature, asset.Id));
            if (selectedAsset is Guid id)
            {
                var item = await items.SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
                var spending = canReadSpending ? await ReadSpendingAsync(company, branch, header.ClientId, id, ct) : null;
                equipmentDetail = new(item, spending, PageNumber(page));
            }
            else assetPage = await ReadPageAsync(items, page, ct);
        }
        if (selectedArea == Alerts)
        {
            status = status is OpenAlerts or ClosedAlerts ? status : null;
            var items = alarms.Where(alarm => (!place.HasValue || alarm.PlaceId == place)
                && (status != OpenAlerts || alarm.Ended == null) && (status != ClosedAlerts || alarm.Ended != null))
                .OrderByDescending(alarm => alarm.Triggered).ThenBy(alarm => alarm.Id)
                .Select(alarm => new ClimateCustomerAlert(alarm.RuleName, alarm.Sensor, alarm.Place, alarm.Room, alarm.Direction,
                    alarm.Temperature, alarm.Unit, alarm.Triggered, alarm.Ended, alarm.Scenario));
            alertPage = await ReadPageAsync(items, page, ct);
        }
        return new(header, member, selectedArea, count, equipmentCount, open, locationRows, assetPage, alertPage, place, status,
            member is not null && allowedPlace is null, equipmentDetail);
    }

    private static async Task<ClimateCustomerPage<T>> ReadPageAsync<T>(IQueryable<T> query, int page, CancellationToken ct)
    {
        page = PageNumber(page);
        var rows = await query.Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(rows.Take(PageSize).ToArray(), page, rows.Length > PageSize);
    }
}
