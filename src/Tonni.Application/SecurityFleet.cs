using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SecurityFleet(TonniDb db, Access access, AccessService audit)
{
    private Guid CompanyId => access.CompanyId;
    private Guid BranchId => access.BranchId;
    private bool Administrator => access.Unit.Administrator;
    private bool Finance => Administrator && access.Unit.Can(Permission.Finance);
    private IQueryable<SecurityFleetVehicle> Vehicles => Local(db.SecurityFleetVehicles);
    private IQueryable<SecurityFleetUse> Uses => Local(db.SecurityFleetUses);
    private IQueryable<SecurityFleetServiceRecord> Services => Local(db.SecurityFleetServices);
    private IQueryable<WorkOrder> Orders => Local(db.Orders);
    private IQueryable<SecurityFleetUse> VisibleUses => Administrator ? Uses : Uses.Where(row => row.DriverId == access.User.Id);
    private IQueryable<T> Local<T>(IQueryable<T> query) where T : class, IBranchRecord =>
        query.Where(row => row.CompanyId == CompanyId && row.BranchId == BranchId);

    private void Require(bool admin = false)
    {
        if (db.ProductSlug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (admin) access.RequireAdmin();
    }

    public async Task<SecurityFleetState> StateAsync(CancellationToken ct)
    {
        Require();
        var company = await db.Companies.AsNoTracking().SingleOrDefaultAsync(row => row.Id == CompanyId, ct) ?? throw new MissingRecord();
        var subscribed = await SecuritySubscriptionRules.ActiveOn(
            db.SecuritySubscriptionRequests.AsNoTracking().Where(row => row.CompanyId == company.Id), SecuritySubscriptionRules.Today).AnyAsync(ct);
        return new(company.SecurityFleetEnabled, subscribed, company.Version, access.CanManageCompany, Administrator, Finance);
    }

    public async Task SetEnabledAsync(SecurityFleetConfiguration input, CancellationToken ct)
    {
        Require(true);
        if (!access.CanManageCompany) throw new AccessDenied();
        await WriteAsync(async () =>
        {
            var company = await db.Companies.SingleAsync(row => row.Id == CompanyId, ct);
            Version(company.Version, input.Version);
            if (company.SecurityFleetEnabled != input.Enabled)
            {
                company.SecurityFleetEnabled = input.Enabled;
                company.Version++;
                audit.Log(company.Id, input.Enabled ? "seguranca.frota_ativar" : "seguranca.frota_desativar");
            }
            return company.Id;
        }, ct, available: false);
    }

    public async Task<SecurityFleetDirectory> DirectoryAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        var state = await StateAsync(ct);
        page = Math.Clamp(page, 1, 4000);
        var query = Vehicles.AsNoTracking().Where(row => row.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = CompanyService.Text(search, "Busca", 100);
            var plate = term.Replace("-", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
            query = RecordCode.Parse(term, "VF") is ushort code ? query.Where(row => row.Number == code)
                : query.Where(row => row.Name.Contains(term) || row.Model.Contains(term) || (plate != "" && row.Plate.Contains(plate)));
        }
        var rows = await query.OrderBy(row => row.Name).ThenBy(row => row.Number).Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(state, rows.Take(PageSize).Select(VehicleRow).ToArray(), page, rows.Length > PageSize);
    }

    public async Task<SecurityFleetVehicleRow> VehicleAsync(Guid id, CancellationToken ct)
    {
        Require();
        return VehicleRow(await FindVehicleAsync(id, false, ct));
    }

    public async Task<SecurityFleetHistory> HistoryAsync(Guid id, DateOnly? from, DateOnly? to, int page, CancellationToken ct)
    {
        var state = await StateAsync(ct);
        if (from > to) throw new InvalidData("A data final deve ser igual ou posterior à inicial.");
        var vehicle = await FindVehicleAsync(id, false, ct);
        page = Math.Clamp(page, 1, 4000);
        var uses = VisibleUses.AsNoTracking().Where(row => row.VehicleId == id);
        var services = Services.AsNoTracking().Where(row => Administrator && row.VehicleId == id);
        if (from.HasValue)
        {
            uses = uses.Where(row => row.Day >= from.Value);
            services = services.Where(row => (row.CompletedOn ?? row.Day) >= from.Value);
        }
        if (to.HasValue)
        {
            uses = uses.Where(row => row.Day <= to.Value);
            services = services.Where(row => (row.CompletedOn ?? row.Day) <= to.Value);
        }

        var periodUses = await DescribeUsesAsync(uses, (page - 1) * PageSize, PageSize + 1, ct);
        var periodServices = await services.OrderByDescending(row => row.CompletedOn ?? row.Day).ThenByDescending(row => row.Number)
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        var km = await uses.Where(row => !row.Cancelled && row.FinalOdometer.HasValue).SumAsync(row => (long?)row.FinalOdometer - row.InitialOdometer, ct);
        var current = services.Where(row => !row.Cancelled);
        var liters = await current.SumAsync(row => row.Liters, ct);
        var cost = Finance ? await current.SumAsync(row => row.Cost, ct) ?? 0 : (decimal?)null;
        audit.Log(id, "seguranca.frota_consultar");
        await db.SaveChangesAsync(ct);
        return new(state, VehicleRow(vehicle), periodUses.Take(PageSize).ToArray(),
            periodServices.Take(PageSize).Select(row => ServiceRow(row, Finance, vehicle.Odometer, SecuritySubscriptionRules.Today)).ToArray(),
            km ?? 0, liters ?? 0, cost, page, periodUses.Length > PageSize || periodServices.Length > PageSize);
    }

    public Task<Guid> SaveVehicleAsync(Guid? id, SecurityFleetVehicleInput input, CancellationToken ct)
    {
        Require(true);
        return WriteAsync(async () =>
        {
            var plate = Plate(input.Plate);
            var name = CompanyService.Text(input.Name, "Identificação do veículo", 100);
            var model = CompanyService.Text(input.Model, "Modelo", 100, false);
            var note = Description(input.Note);
            if (id is null)
            {
                CheckOperation(input.OperationId);
                var initial = Reading(input.InitialOdometer);
                var previous = await Vehicles.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.OperationId, ct);
                if (previous is not null)
                {
                    if (previous.InitialOdometer != initial || previous.Plate != plate || previous.Name != name
                        || previous.Model != model || previous.Note != note) throw new ConcurrentEdit("O envio já foi usado com outros dados do veículo.");
                    return previous.Id;
                }
                await CheckPlateAsync(plate, null, ct);
                var vehicle = new SecurityFleetVehicle { CompanyId = CompanyId, BranchId = BranchId, OperationId = input.OperationId,
                    Number = await NextAsync(Vehicles.Select(row => (int?)row.Number), ct), Plate = plate, Name = name, Model = model,
                    Note = note, InitialOdometer = initial, Odometer = initial };
                db.SecurityFleetVehicles.Add(vehicle);
                audit.Log(vehicle.Id, "seguranca.frota_veiculo_cadastrar");
                return vehicle.Id;
            }
            var row = await FindVehicleAsync(id.Value, true, ct);
            Version(row.Version, input.Version);
            if (!row.Active) throw new InvalidData("Restaure o veículo antes de editar.");
            await CheckPlateAsync(plate, row.Id, ct);
            row.Plate = plate;
            row.Name = name;
            row.Model = model;
            row.Note = note;
            row.Version++;
            audit.Log(row.Id, "seguranca.frota_veiculo_editar");
            return row.Id;
        }, ct);
    }

    public Task<Guid> SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require(true);
        return WriteAsync(async () =>
        {
            var row = await FindVehicleAsync(id, true, ct);
            if (row.Active == active) return row.Id;
            Version(row.Version, version);
            if (!active && (await Uses.AnyAsync(use => use.VehicleId == id && !use.Cancelled && use.FinalOdometer == null, ct)
                || await Services.AnyAsync(service => service.VehicleId == id && !service.Cancelled
                    && service.Kind == Review && service.CompletedOn == null, ct)))
                throw new InvalidData("Encerre os usos abertos e resolva as revisões programadas antes de arquivar.");
            row.Active = active;
            row.Version++;
            audit.Log(row.Id, active ? "seguranca.frota_veiculo_restaurar" : "seguranca.frota_veiculo_arquivar");
            return row.Id;
        }, ct);
    }

    private async Task<T> WriteAsync<T>(Func<Task<T>> write, CancellationToken ct, bool available = true)
    {
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockCompanyAsync(db, CompanyId, ct) || !await DbScope.LockActiveBranchAsync(db, CompanyId, BranchId, ct))
            throw new MissingRecord();
        if (available && !(await StateAsync(ct)).Available)
            throw new InvalidData("Ative a Frota e confirme a vigência da assinatura para registrar novos dados.");
        var result = await write();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<SecurityFleetVehicle> FindVehicleAsync(Guid id, bool mutable, CancellationToken ct) =>
        await (mutable ? Vehicles : Vehicles.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task CheckPlateAsync(string plate, Guid? except, CancellationToken ct)
    {
        if (await db.SecurityFleetVehicles.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == CompanyId && row.Id != except && row.Plate == plate, ct))
            throw new InvalidData("Já existe um veículo com esta placa na empresa.");
    }

    private static async Task<ushort> NextAsync(IQueryable<int?> numbers, CancellationToken ct)
    {
        var number = await numbers.MaxAsync(ct) ?? 0;
        if (number >= ushort.MaxValue) throw new InvalidData("A numeração da Frota chegou ao limite desta filial.");
        return (ushort)(number + 1);
    }
}
