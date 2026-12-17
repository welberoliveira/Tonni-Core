using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SecurityFleet
{
    public async Task<SecurityFleetServiceRow> ServiceAsync(Guid id, CancellationToken ct)
    {
        Require(true);
        var row = await Services.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var vehicle = await FindVehicleAsync(row.VehicleId, false, ct);
        audit.Log(id, "seguranca.frota_registro_consultar");
        await db.SaveChangesAsync(ct);
        return ServiceRow(row, Finance, vehicle.Odometer, SecuritySubscriptionRules.Today);
    }

    public async Task<SecurityFleetChoice[]> ServiceVehiclesAsync(CancellationToken ct)
    {
        Require(true);
        return await Vehicles.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Plate)
            .Select(row => new SecurityFleetChoice(row.Id, row.Name + " · " + row.Plate)).ToArrayAsync(ct);
    }

    public Task<Guid> SaveServiceAsync(Guid? id, SecurityFleetServiceInput input, CancellationToken ct)
    {
        Require(true);
        return WriteAsync(async () =>
        {
            var note = Description(input.Note, true);
            var kind = input.Kind ?? "";
            if (!Kinds.ContainsKey(kind)) throw new InvalidData("Selecione abastecimento, manutenção ou revisão programada.");
            var day = Date(input.Day, kind == Review ? "a revisão programada" : "o registro", future: kind == Review);
            var reading = kind == Review && input.Odometer is null ? (int?)null : Reading(input.Odometer);
            var liters = Liters(kind, input.Liters);
            if (kind == Review && input.Cost.HasValue)
                throw new InvalidData("Registre o valor da revisão ao confirmar sua realização.");
            var cost = Cost(input.Cost);
            if (id.HasValue)
            {
                var row = await FindServiceAsync(id.Value, ct);
                Version(row.Version, input.Version);
                if (row.Cancelled || row.CompletedOn.HasValue)
                    throw new InvalidData("O registro já foi cancelado ou concluído.");
                if (row.Kind != kind || row.VehicleId != input.VehicleId)
                    throw new InvalidData("O tipo e o veículo permanecem vinculados ao registro.");
                if (kind != Review && (row.Day != day || row.Odometer != reading))
                    throw new InvalidData("Para corrigir uma leitura já registrada, cancele o lançamento e faça um novo.");
                var vehicle = await FindVehicleAsync(row.VehicleId, false, ct);
                EnsureActive(vehicle);
                row.Note = note;
                row.Day = day;
                row.Odometer = reading;
                row.Liters = liters;
                if (Finance) row.Cost = cost;
                row.Version++;
                audit.Log(row.Id, "seguranca.frota_registro_editar");
                return row.Id;
            }
            CheckOperation(input.OperationId);
            var vehicleId = input.VehicleId ?? throw new InvalidData("Selecione o veículo.");
            var prior = await Services.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.OperationId, ct);
            if (prior is not null)
            {
                if (prior.Kind != kind || prior.VehicleId != vehicleId || prior.Day != day || prior.Odometer != reading
                    || prior.Note != note || prior.Liters != liters || (kind != Review && Finance && prior.Cost != cost))
                    throw new ConcurrentEdit("O envio já foi usado com outros dados do registro.");
                return prior.Id;
            }
            var target = await FindVehicleAsync(vehicleId, true, ct);
            EnsureActive(target);
            if (kind != Review) SetReading(target, day, reading!.Value);
            var entry = new SecurityFleetServiceRecord
            {
                CompanyId = CompanyId, BranchId = BranchId, VehicleId = vehicleId, OperationId = input.OperationId,
                Number = await NextAsync(Services.Select(row => (int?)row.Number), ct), Kind = kind, Day = day, Odometer = reading,
                Note = note, Liters = liters, Cost = cost
            };
            db.SecurityFleetServices.Add(entry);
            audit.Log(entry.Id, "seguranca.frota_registro_cadastrar");
            return entry.Id;
        }, ct);
    }

    public Task<Guid> CompleteReviewAsync(Guid id, SecurityFleetReviewClose input, CancellationToken ct)
    {
        Require(true);
        return WriteAsync(async () =>
        {
            var row = await FindServiceAsync(id, ct);
            var day = Date(input.Day, "a realização da revisão");
            var meter = Reading(input.Odometer);
            var note = Description(input.Note, true);
            var cost = Cost(input.Cost);
            if (row.Kind == Review && !row.Cancelled && row.CompletedOn == day && row.CompletedOdometer == meter
                && row.CompletionNote == note && (!Finance || row.Cost == cost)) return row.Id;
            Version(row.Version, input.Version);
            if (row.Kind != Review || row.Cancelled || row.CompletedOn.HasValue)
                throw new InvalidData("Selecione uma revisão programada em aberto.");
            var vehicle = await FindVehicleAsync(row.VehicleId, true, ct);
            EnsureActive(vehicle);
            SetReading(vehicle, day, meter);
            row.CompletedOn = day;
            row.CompletedOdometer = meter;
            row.CompletionNote = note;
            row.Cost = cost;
            row.Version++;
            audit.Log(row.Id, "seguranca.frota_revisao_concluir");
            return row.Id;
        }, ct, available: false);
    }

    public Task<Guid> CancelServiceAsync(Guid id, SecurityFleetVoid input, CancellationToken ct)
    {
        Require(true);
        return WriteAsync(async () =>
        {
            var row = await FindServiceAsync(id, ct);
            var reason = CompanyService.Text(input.Reason, "Motivo do cancelamento", 300);
            if (row.Cancelled && row.CancellationReason == reason) return row.Id;
            Version(row.Version, input.Version);
            if (row.Cancelled) throw new InvalidData("O registro já está cancelado.");
            if (row.Cost.HasValue && !Finance) throw new AccessDenied();
            row.Cancelled = true;
            row.CancellationReason = reason;
            row.Version++;
            await RefreshReadingAsync(await FindVehicleAsync(row.VehicleId, true, ct), null, id, ct);
            audit.Log(row.Id, "seguranca.frota_registro_cancelar");
            return row.Id;
        }, ct, available: false);
    }

    private async Task<SecurityFleetServiceRecord> FindServiceAsync(Guid id, CancellationToken ct) =>
        await Services.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static decimal? Liters(string kind, decimal? value)
    {
        if (kind == Fuel && (value is not > 0 or > 999_999_999.999m || value != decimal.Round(value.Value, 3)))
            throw new InvalidData("Informe a quantidade abastecida em litros com até três casas decimais.");
        if (kind != Fuel && value.HasValue) throw new InvalidData("Informe litros somente no abastecimento.");
        return value;
    }

    private decimal? Cost(decimal? value)
    {
        if (!value.HasValue) return null;
        if (!Finance) throw new AccessDenied();
        if (value is < 0 or > 9_999_999_999.99m || value != decimal.Round(value.Value, 2))
            throw new InvalidData("Informe o valor com até duas casas decimais.");
        return value;
    }
}
