using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarPremiseInput(Guid Operation, Guid Unit, string? Name, decimal? MonthlyUsage, decimal? Tariff,
    DateOnly? ReferenceFrom, DateOnly? ReferenceUntil, DateOnly? TariffDay, decimal? TargetPercent, int Version = 0);
public sealed record SolarPremiseValues(string Name, decimal MonthlyUsage, decimal Tariff, DateOnly ReferenceFrom, DateOnly ReferenceUntil,
    DateOnly TariffDay, decimal TargetPercent)
{
    public decimal TargetUsage => decimal.Round(MonthlyUsage * TargetPercent / 100, 3);
    public decimal EnergyCost => decimal.Round(MonthlyUsage * Tariff, 2);
}
public sealed class SolarPremiseView
{
    public required SolarPremise Record { get; init; }
    public string UnitCode { get; init; } = "";
    public string UnitName { get; init; } = "";
    public string Client { get; init; } = "";
    public string? BillName { get; init; }
    public string Code => RecordCode.Format(Record.Number, "PM");
    public string Status => !Record.Active ? "Arquivada" : Record.Confirmed.HasValue ? "Conferida" : "Em revisão";
    public SolarPremiseValues Values => SolarSales.Values(Record);
}

public sealed partial class SolarSales
{
    private IQueryable<SolarPremiseView> Premises()
    {
        var files = Local(db.SolarReferenceBills).AsNoTracking();
        return from premise in Local(db.SolarPremises).AsNoTracking()
               join unit in Units() on premise.UnitId equals unit.Id
               select new SolarPremiseView
               {
                   Record = premise, UnitCode = unit.Code, UnitName = unit.Name, Client = unit.Client ?? "",
                   BillName = files.Where(file => file.PremiseId == premise.Id).OrderByDescending(file => file.Uploaded).ThenByDescending(file => file.Id)
                       .Select(file => file.Name).FirstOrDefault()
               };
    }

    public async Task<SolarPage<SolarPremiseView>> ListPremisesAsync(Guid? unit, string? search, string? status, int page, CancellationToken ct)
    {
        Require(financial: true);
        if (unit.HasValue) await ReadUnitAsync(unit.Value, ct);
        var rows = Premises().Where(row => row.Record.Active == (status != "arquivada"));
        if (unit.HasValue) rows = rows.Where(row => row.Record.UnitId == unit);
        if (status == "conferida") rows = rows.Where(row => row.Record.Confirmed != null);
        if (status == "revisao") rows = rows.Where(row => row.Record.Confirmed == null);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, "PM");
            rows = rows.Where(row => row.Record.Number == sequence || row.Record.Name.Contains(term) || row.UnitCode.Contains(term) || row.Client.Contains(term));
        }
        return await PageAsync(rows.OrderByDescending(row => row.Record.Number), page, ct);
    }

    public async Task<SolarPremiseView> ReadPremiseAsync(Guid id, CancellationToken ct)
    {
        Require(financial: true);
        return await Premises().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<SolarPremiseView>> ConfirmedPremisesAsync(Guid unit, CancellationToken ct)
    {
        Require(financial: true);
        return await Premises().Where(row => row.Record.UnitId == unit && row.Record.Active && row.Record.Confirmed != null)
            .OrderByDescending(row => row.Record.Confirmed).ThenByDescending(row => row.Record.Number).Take(100).ToListAsync(ct);
    }

    public async Task<SolarPremiseValues> PreviewPremiseAsync(SolarPremiseInput input, CancellationToken ct)
    {
        Require(financial: true);
        await ActiveUnitAsync(input.Unit, ct);
        var first = Date(input.ReferenceFrom, "o início do período");
        var last = Date(input.ReferenceUntil, "o fim do período");
        var tariffDay = Date(input.TariffDay, "a data da tarifa");
        if (first > last || last.DayNumber - first.DayNumber > 730 || last > Today || tariffDay > Today)
            throw new InvalidData("Confira o período medido de até dois anos e a data da tarifa.");
        return new(CompanyService.Text(input.Name, "Nome do cenário", 120), Number(input.MonthlyUsage, 0.001m, 999999999m, 3, "consumo médio em kWh"),
            Number(input.Tariff, 0.00001m, 99999m, 5, "tarifa por kWh"), first, last, tariffDay,
            Number(input.TargetPercent, 0.01m, 100m, 2, "a meta de compensação"));
    }

    public async Task<Guid> SavePremiseAsync(Guid? id, SolarPremiseInput input, SolarFileInput? file, CancellationToken ct)
    {
        await LockAsync(ct, financial: true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Informe um identificador da operação.");
        var values = await PreviewPremiseAsync(input, ct);
        var previous = await Local(db.SolarPremises).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && previous is null) throw new MissingRecord();
        var fingerprint = Hash(new { input.Unit, values, file?.Name, Digest = file is null ? null : Hash(file.Content) });
        if (previous is not null && !id.HasValue)
        {
            if (previous.CreateHash == fingerprint) return key;
            throw new ConcurrentEdit("O identificador do cenário já está em uso.");
        }
        if (previous is not null && previous.Version != input.Version) throw new ConcurrentEdit();
        if (previous is not null && (!previous.Active || previous.UnitId != input.Unit))
            throw new InvalidData("Use o cenário ativo e mantenha a unidade consumidora original.");
        var bill = await VerifyBillAsync(file, input.Unit, key, ct);
        var row = previous ?? new SolarPremise { Id = key, CompanyId = Company, BranchId = Branch, UnitId = input.Unit, CreateHash = fingerprint };
        if (previous is null) db.SolarPremises.Add(row);
        else row.Version++;
        row.Name = values.Name;
        row.MonthlyUsage = values.MonthlyUsage;
        row.Tariff = values.Tariff;
        row.TargetPercent = values.TargetPercent;
        row.ReferenceFrom = values.ReferenceFrom;
        row.ReferenceUntil = values.ReferenceUntil;
        row.TariffDay = values.TariffDay;
        row.Confirmed = null;
        row.Updated = DateTimeOffset.UtcNow;
        if (bill is not null) db.SolarReferenceBills.Add(bill);
        audit.Log(key, id.HasValue ? "solar.premissa_editar" : "solar.premissa_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetPremiseStateAsync(Guid id, int version, string action, CancellationToken ct)
    {
        await LockAsync(ct, financial: true);
        var row = await Local(db.SolarPremises).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (action == "conferir" && row.Active)
        {
            await ActiveUnitAsync(row.UnitId, ct);
            if (row.Confirmed.HasValue) return;
            row.Confirmed = DateTimeOffset.UtcNow;
        }
        else if (action is "arquivar" or "restaurar")
        {
            var active = action == "restaurar";
            if (row.Active == active) return;
            if (active) await ActiveUnitAsync(row.UnitId, ct);
            row.Active = active;
            row.Confirmed = null;
        }
        else throw new InvalidData("Selecione uma ação válida para o cenário de consumo.");
        row.Version++;
        row.Updated = DateTimeOffset.UtcNow;
        audit.Log(id, "solar.premissa_" + action);
        await db.SaveChangesAsync(ct);
    }

    internal static SolarPremiseValues Values(SolarPremise row) =>
        new(row.Name, row.MonthlyUsage, row.Tariff, row.ReferenceFrom, row.ReferenceUntil, row.TariffDay, row.TargetPercent);

    private async Task<SolarPremiseSnapshot> ConfirmedSnapshotAsync(Guid unit, Guid premise, CancellationToken ct)
    {
        Require(financial: true);
        var row = await Local(db.SolarPremises).AsNoTracking().SingleOrDefaultAsync(item => item.Id == premise && item.UnitId == unit
            && item.Active && item.Confirmed != null, ct) ?? throw new InvalidData("Escolha um cenário conferido da mesma unidade consumidora.");
        return new(row.Id, RecordCode.Format(row.Number, "PM"), row.Version, Values(row));
    }
}
