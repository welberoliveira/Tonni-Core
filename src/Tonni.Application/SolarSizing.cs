using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarSizingInput(Guid Operation, Guid Order, string? Name, Guid Module, Guid Source, decimal? AvailableArea,
    int? ModuleCount, int Version = 0);
public sealed record SolarModuleSnapshot(Guid Id, string Code, int Version, string Name, string Manufacturer, string Model,
    decimal PowerWatts, decimal Area);
public sealed record SolarSizingSnapshot(Guid Unit, string UnitCode, string PremiseCode, int PremiseRevision, decimal MonthlyUsage,
    decimal TargetPercent, SolarModuleSnapshot Module, SolarResourceView Source, int RequiredModules, int AreaLimit,
    int ModuleCount, decimal AreaUsed, decimal PowerKwp, decimal AnnualKwh, decimal MonthlyKwh, decimal CoveredPercent);
public sealed record SolarSizingView(Guid Id, Guid Order, string OrderCode, string OrderTitle, ushort Number, int Version, string Name,
    decimal AvailableArea, int? Override, bool Active, bool Confirmed, bool Selected, SolarSizingSnapshot Snapshot)
{
    public string Code => RecordCode.Format(Number, "DM");
    public string Status => !Active ? "Arquivado" : Selected ? "Selecionado para a operação" : Confirmed ? "Conferido" : "Em revisão";
}
public sealed record SolarSizingOrigin(Guid Order, string Code, string Title, string UnitCode, string PremiseCode, int PremiseRevision,
    decimal MonthlyUsage, decimal TargetPercent, decimal? Tariff);
public sealed record SolarStageSizing(Guid Id, string Code, int Version, decimal PowerKwp, decimal AnnualKwh, string Source);

public sealed partial class SolarEngineering
{
    private IQueryable<WorkOrder> VisibleOrders => Within(db.Orders).AsNoTracking().Where(row => Manage || row.AssignedId == Actor);

    public async Task<IReadOnlyList<SolarEngineeringOption>> SizingOrdersAsync(CancellationToken ct)
    {
        Require();
        var orders = await (from order in VisibleOrders
                            join intake in Within(db.SolarOrderIntakes).AsNoTracking() on order.Id equals intake.OrderId
                            where !order.Archived && order.Closed == null && intake.PremiseId != null
                            orderby order.Created descending, order.SequenceNumber
                            select new { order.Id, order.Title, order.SequenceNumber }).ToListAsync(ct);
        return orders.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.SequenceNumber, "OP")} · {row.Title}")).ToArray();
    }

    public async Task<SolarSizingOrigin> ReadSizingOriginAsync(Guid id, CancellationToken ct)
    {
        Require();
        var order = await work.GetAsync(id, false, ct);
        var (intake, premise) = await SizingBasisAsync(id, ct);
        return new(id, order.Order.Number, order.Order.Title, intake.Code, premise.Code, premise.Version, premise.Values.MonthlyUsage,
            premise.Values.TargetPercent, Finance ? premise.Values.Tariff : null);
    }

    public async Task<SolarPage<SolarSizingView>> ListSizingAsync(Guid? order, string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        if (order.HasValue && !await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var rows = SizingRows().Where(row => row.Scenario.Active != archived);
        if (order.HasValue) rows = rows.Where(row => row.Scenario.OrderId == order);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0)
        {
            var number = RecordCode.Parse(term, "DM");
            rows = rows.Where(row => row.Scenario.Number == number || row.Scenario.Name.Contains(term) || row.Title.Contains(term));
        }
        var records = await PageAsync(rows.OrderByDescending(row => row.Scenario.Number), page, ct);
        return new(records.Rows.Select(row => View(row.Scenario, row.Title, row.OrderNumber)).ToArray(), records.More);
    }

    public async Task<SolarSizingView> ReadSizingAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await SizingRows().SingleOrDefaultAsync(item => item.Scenario.Id == id, ct) ?? throw new MissingRecord();
        return View(row.Scenario, row.Title, row.OrderNumber);
    }

    private sealed class SizingRow
    {
        public required SolarSizingScenario Scenario { get; init; }
        public string Title { get; init; } = "";
        public ushort OrderNumber { get; init; }
    }

    private IQueryable<SizingRow> SizingRows() =>
        from row in Within(db.SolarSizingScenarios).AsNoTracking()
        join order in VisibleOrders on row.OrderId equals order.Id
        select new SizingRow { Scenario = row, Title = order.Title, OrderNumber = order.SequenceNumber };

    public async Task<SolarSizingSnapshot> PreviewSizingAsync(Guid? id, SolarSizingInput input, CancellationToken ct)
    {
        Require();
        var normalized = SizingInputs(id, input);
        if (id is Guid key)
        {
            var existing = await ReadSizingAsync(key, ct);
            CheckVersion(existing.Version, normalized.Version);
            if (existing.Order != input.Order || !existing.Active || existing.Confirmed)
                throw new InvalidData("Edite um cenário em revisão e preserve a operação original.");
        }
        return await CalculateAsync(normalized, ct);
    }

    public async Task<Guid> SaveSizingAsync(Guid? id, SolarSizingInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var clean = SizingInputs(id, input);
        if (!await VisibleOrders.AnyAsync(row => row.Id == clean.Order, ct)) throw new MissingRecord();
        var visible = SizingRows().Where(row => row.Scenario.Id == clean.Operation);
        var original = await visible.SingleOrDefaultAsync(ct);
        if (id.HasValue && original is null) throw new MissingRecord();
        var hash = Fingerprint(clean);
        if (original is not null && !id.HasValue) return Replay(clean.Operation, hash, original.Scenario.CreateHash);
        if (original is not null)
        {
            CheckVersion(original.Scenario.Version, clean.Version);
            if (clean.Order != original.Scenario.OrderId || !original.Scenario.Active || original.Scenario.Confirmed.HasValue)
                throw new InvalidData("Edite um cenário em revisão e preserve a operação original.");
        }
        var result = await CalculateAsync(clean, ct);
        var row = original is null ? new SolarSizingScenario { Id = clean.Operation, CompanyId = Company, BranchId = Branch, OrderId = clean.Order,
            CreateHash = hash } : await Within(db.SolarSizingScenarios).SingleAsync(item => item.Id == clean.Operation, ct);
        if (original is null) db.SolarSizingScenarios.Add(row);
        else row.Version++;
        row.ModuleId = clean.Module;
        row.ResourceId = clean.Source;
        row.Name = clean.Name!;
        row.AvailableArea = clean.AvailableArea!.Value;
        row.ModuleCountOverride = clean.ModuleCount;
        row.Snapshot = JsonSerializer.Serialize(result);
        audit.Log(row.Id, id.HasValue ? "solar.dimensionamento_editar" : "solar.dimensionamento_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task UpdateSizingAsync(Guid id, int version, string action, CancellationToken ct)
    {
        await LockAsync(ct);
        var found = await ReadSizingAsync(id, ct);
        CheckVersion(found.Version, version);
        var row = await Within(db.SolarSizingScenarios).SingleAsync(item => item.Id == id, ct);
        switch (action)
        {
            case "conferir" when row.Active && !row.Confirmed.HasValue:
                var result = await CalculateAsync(new(row.Id, row.OrderId, row.Name, row.ModuleId, row.ResourceId, row.AvailableArea,
                    row.ModuleCountOverride, row.Version), ct);
                if (result != found.Snapshot) throw new ConcurrentEdit("O catálogo, a fonte ou as premissas mudaram. Edite e revise o cenário.");
                row.Confirmed = DateTimeOffset.UtcNow;
                break;
            case "selecionar" when row.Active && row.Confirmed.HasValue:
                if (row.Selected) return;
                if (!await CanSelectSizingAsync(row.OrderId, ct))
                    throw new InvalidData("Selecione o cenário quando a operação estiver aguardando o registro do dimensionamento.");
                var other = await Within(db.SolarSizingScenarios).SingleOrDefaultAsync(item => item.OrderId == row.OrderId && item.Selected, ct);
                if (other is not null)
                {
                    other.Selected = false;
                    other.Version++;
                    await db.SaveChangesAsync(ct);
                }
                await ClearComparisonSelectionAsync(row.OrderId, ct);
                row.Selected = true;
                break;
            case "arquivar" when row.Active && !row.Selected: row.Active = false; break;
            case "restaurar" when !row.Active: row.Active = true; break;
            default: throw new InvalidData("A ação não está disponível neste cenário.");
        }
        row.Version++;
        audit.Log(id, "solar.dimensionamento_" + action);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> CanSelectSizingAsync(Guid orderId, CancellationToken ct)
    {
        Require();
        var order = await work.GetAsync(orderId, false, ct);
        return !order.Order.Archived && order.Next?.Key == "dimensionamento" && order.CanAdvance
            && !order.History.Any(entry => entry.Stage == "dimensionamento" && !entry.Held);
    }

    private async Task<(SolarIntakeSnapshot Intake, SolarPremiseSnapshot Premise)> SizingBasisAsync(Guid order, CancellationToken ct)
    {
        var raw = await Within(db.SolarOrderIntakes).AsNoTracking().Where(row => row.OrderId == order)
            .Select(row => row.Snapshot).SingleOrDefaultAsync(ct);
        var intake = raw is null ? null : JsonSerializer.Deserialize<SolarIntakeSnapshot>(raw);
        return intake?.Premise is { } premise ? (intake, premise)
            : throw new InvalidData("Escolha uma operação com unidade consumidora e premissas conferidas.");
    }

    private async Task<SolarSizingSnapshot> CalculateAsync(SolarSizingInput input, CancellationToken ct)
    {
        var order = await work.GetAsync(input.Order, false, ct);
        if (order.Order.Archived || order.Order.Closed.HasValue) throw new InvalidData("Escolha uma operação ativa.");
        var (intake, premise) = await SizingBasisAsync(input.Order, ct);
        var found = await ReadItemAsync(input.Module, ct);
        if (!found.Active || found.Category != Module || found.PowerWatts is not decimal watts || found.Area is not decimal moduleArea)
            throw new InvalidData("Selecione um módulo ativo com potência e área cadastradas.");
        var module = new SolarModuleSnapshot(found.Id, found.Code, found.Version, found.Name, found.Manufacturer, found.Model, watts, moduleArea);
        var source = await ReadSourceAsync(input.Source, ct);
        if (!source.Active) throw new InvalidData("Selecione uma fonte de geração ativa.");
        var available = input.AvailableArea!.Value;
        var powerPerModule = watts / 1000;
        var outputPerModule = powerPerModule * source.Values.SpecificYield;
        var maximum = (int)Math.Min(Math.Floor(available / moduleArea), Math.Min(1_000_000m, Math.Floor(10_000 / powerPerModule)));
        if (maximum < 1) throw new InvalidData("A área disponível não comporta um módulo.");
        var monthly = premise.Values.MonthlyUsage;
        var requiredValue = Math.Ceiling(monthly * 12 * premise.Values.TargetPercent / 100 / outputPerModule);
        if (requiredValue > int.MaxValue) throw new InvalidData("A meta supera o intervalo de cálculo. Confira os dados de consumo, módulo e fonte.");
        var required = (int)requiredValue;
        var count = input.ModuleCount ?? Math.Min(required, maximum);
        if (count is <= 0 || count > maximum) throw new InvalidData($"Informe uma quantidade entre 1 e {maximum} módulos para este cenário.");
        var annual = count * outputPerModule;
        return new(intake.Unit, intake.Code, premise.Code, premise.Version, monthly, premise.Values.TargetPercent, module, source, required,
            maximum, count, count * moduleArea, decimal.Round(count * powerPerModule, 5), decimal.Round(annual, 2),
            decimal.Round(annual / 12, 2), decimal.Round(annual / 12 / monthly * 100, 2));
    }

    private static SolarSizingInput SizingInputs(Guid? id, SolarSizingInput input) => input with
    {
        Operation = Key(id ?? input.Operation),
        Name = CompanyService.Text(input.Name, "Nome do cenário", 120),
        AvailableArea = Measure(input.AvailableArea, .001m, 1_000_000m, 3, "a área disponível")
    };

    private static SolarSizingView View(SolarSizingScenario row, string order, ushort sequence) => new(row.Id, row.OrderId,
        RecordCode.Format(sequence, "OP"), order, row.Number, row.Version, row.Name, row.AvailableArea, row.ModuleCountOverride, row.Active,
        row.Confirmed.HasValue, row.Selected, JsonSerializer.Deserialize<SolarSizingSnapshot>(row.Snapshot)!);
}
