using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopSealTrace(string Number, string Status, DateOnly Date, string StockCode, string Batch, string Serial,
    string Equipment, Guid OrderId, string OrderNumber, string Actor);

public sealed partial class WorkService
{
    public const string AppliedSeal = "Aplicado";
    public const string MaintainedSeal = "Mantido";

    private static string SealKey(Guid asset, string field) => $"selo_{asset:N}_{field}";

    private static Stage WithWorkshopSeals(Stage stage, IReadOnlyList<WorkshopItem> items)
    {
        if (stage.Key != "selos" || items.Count == 0) return stage;
        Field[] Fields(WorkshopItem item)
        {
            var group = "Extintor " + item.Serial;
            return
            [
                new(SealKey(item.AssetId, "situacao"), "Situação do selo", "select", true, [AppliedSeal, MaintainedSeal], Group: group),
                new(SealKey(item.AssetId, "numero"), "Identificador do selo", "text", Required: false, Group: group),
                new(SealKey(item.AssetId, "material"), "Código do lote no estoque", "text", Required: false, Group: group),
                new(SealKey(item.AssetId, "data"), "Data da aplicação ou conferência", "date", true, Group: group)
            ];
        }
        return stage with
        {
            Fields = [.. stage.Fields.Select(field => field.Key == "selo" ? field with { Calculated = true } : field), .. items.SelectMany(Fields)]
        };
    }

    private static string NormalizeSealNumber(string? number)
    {
        var value = CompanyService.Text(number, "Identificador do selo", 80).ToUpperInvariant();
        if (!value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '.' or '/' or '_'))
            throw new InvalidData("Use letras, números, ponto, barra, hífen ou sublinhado no identificador do selo.");
        return value;
    }

    private static void SummarizeWorkshopSeals(Dictionary<string, string?> values, IReadOnlyList<WorkshopItem> items)
    {
        values["selo"] = items.Count == 1 && values.GetValueOrDefault(SealKey(items[0].AssetId, "numero")) is { Length: > 0 } number
            ? number : "Registro individual por número de série";
    }

    private async Task<List<WorkshopSeal>> PrepareWorkshopSealsAsync(WorkOrder order, IReadOnlyList<WorkshopItem> items,
        IReadOnlyDictionary<string, string> values, WorkEvent? entry, CancellationToken ct)
    {
        if (items.Count == 0) return [];
        var receipt = await WorkshopReceipts(order).AsNoTracking().SingleAsync(ct);
        var services = await IncludeWorkshopServicesAsync(order, items.ToList(), ct);
        var applied = new HashSet<string>(StringComparer.Ordinal);
        var lots = new Dictionary<string, WorkshopMaterial>(StringComparer.Ordinal);
        var records = new List<WorkshopSeal>();
        foreach (var item in services)
        {
            string Key(string field) => SealKey(item.AssetId, field);
            var date = WorkshopDate(values[Key("data")]);
            var serviceDate = item.Service?.PerformedOn ?? receipt.BatchedOn ?? receipt.ReceivedOn;
            if (date < serviceDate)
                throw new InvalidData($"Extintor {item.Serial}. A data do selo deve ser igual ou posterior à data do serviço.");
            var record = new WorkshopSeal { CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id,
                AssetId = item.AssetId, RegisteredOn = date, EventId = entry?.Id ?? Guid.Empty };

            if (values[Key("situacao")] == MaintainedSeal)
            {
                if (item.Service?.Kind != NoIntervention)
                    throw new InvalidData($"Extintor {item.Serial}. O selo pode ser mantido quando o serviço foi registrado sem intervenção.");
                if (values.ContainsKey(Key("numero")) || values.ContainsKey(Key("material")))
                    throw new InvalidData($"Extintor {item.Serial}. Deixe o identificador e o código do lote vazios para manter o selo registrado.");
                var previous = await (from seal in db.WorkshopSeals.AsNoTracking()
                                      join prior in db.WorkEvents.AsNoTracking() on seal.EventId equals prior.Id
                                      where seal.CompanyId == order.CompanyId && seal.BranchId == order.BranchId
                                          && seal.AssetId == item.AssetId && seal.OrderId != order.Id
                                      orderby prior.Created descending, prior.ResultVersion descending
                                      select seal).FirstOrDefaultAsync(ct);
                if (previous is null || date < previous.RegisteredOn)
                    throw new InvalidData($"Extintor {item.Serial}. É necessário um selo anterior registrado com data compatível.");
                record.Number = previous.Number;
                record.MaterialId = previous.MaterialId;
            }
            else
            {
                var number = NormalizeSealNumber(values.GetValueOrDefault(Key("numero")));
                if (!applied.Add(number)) throw new InvalidData("Use uma identificação de selo diferente em cada extintor.");
                if (await db.WorkshopSeals.AsNoTracking().IgnoreQueryFilters().AnyAsync(seal => seal.CompanyId == order.CompanyId
                    && seal.AppliedNumber == number, ct)) throw new ConcurrentEdit($"Selo {number} já vinculado nesta empresa.");
                var code = WorkshopInventory.Code(values.GetValueOrDefault(Key("material")));
                if (!lots.TryGetValue(code, out var lot))
                {
                    var found = entry is not null
                        ? await DbScope.WorkshopMaterialForUpdateAsync(db, order.CompanyId, order.BranchId, null, code, ct)
                        : await db.WorkshopMaterials.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == order.CompanyId
                            && row.BranchId == order.BranchId && row.Code == code, ct);
                    if (found is not { Active: true, Category: "Selo" })
                        throw new InvalidData($"Lote {code}. Selecione um lote de selos ativo nesta filial.");
                    lots.Add(code, lot = found);
                }
                record.Number = number;
                record.AppliedNumber = number;
                record.MaterialId = lot.Id;
            }
            records.Add(record);
        }
        foreach (var (code, lot) in lots)
        {
            var count = records.Count(row => row.MaterialId == lot.Id && row.AppliedNumber is not null);
            if (count > lot.Balance || lot.Balance != decimal.Truncate(lot.Balance))
                throw new InvalidData($"Lote {code}. Confira o saldo de unidades inteiras antes de aplicar os selos.");
            if (entry is null) continue;
            foreach (var seal in records.Where(row => row.MaterialId == lot.Id && row.AppliedNumber is not null))
            {
                var movement = WorkshopInventory.RecordMovement(lot, Guid.NewGuid(), entry.ActorId, "Aplicação de selo", -1, $"Selo {seal.Number}");
                movement.OrderId = seal.OrderId;
                movement.AssetId = seal.AssetId;
                movement.EventId = entry.Id;
                db.WorkshopMaterialMovements.Add(movement);
            }
        }
        return records;
    }

    private async Task StoreWorkshopSealsAsync(WorkOrder order, WorkEvent entry, IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        if (!values.Keys.Any(key => key.StartsWith("selo_", StringComparison.Ordinal))) return;
        if (!await DbScope.LockActiveBranchAsync(db, order.CompanyId, order.BranchId, ct)) throw new MissingRecord();
        var seals = await PrepareWorkshopSealsAsync(order, await WorkshopItemListAsync(order, ct), values, entry, ct);
        db.WorkshopSeals.AddRange(seals);
        security.Log(order.Id, "oficina.selos_registrar");
    }

    private sealed record SealRow
    {
        public required WorkshopSeal Seal { get; init; }
        public required string Code { get; init; }
        public required string Batch { get; init; }
        public required string Serial { get; init; }
        public required string Equipment { get; init; }
        public ushort Sequence { get; init; }
        public required string Actor { get; init; }
    }

    private IQueryable<SealRow> SealRows() => from seal in db.WorkshopSeals.AsNoTracking()
        where seal.CompanyId == access.CompanyId && seal.BranchId == access.BranchId
        join order in Visible().AsNoTracking() on seal.OrderId equals order.Id
        join item in db.ExtinguisherReceiptItems.AsNoTracking() on new { seal.CompanyId, seal.BranchId, seal.OrderId, seal.AssetId }
            equals new { item.CompanyId, item.BranchId, item.OrderId, item.AssetId }
        join material in db.WorkshopMaterials.AsNoTracking() on seal.MaterialId equals material.Id
        join entry in db.WorkEvents.AsNoTracking() on seal.EventId equals entry.Id
        join person in db.Accounts.AsNoTracking() on entry.ActorId equals person.Id
        select new SealRow { Seal = seal, Code = material.Code, Batch = material.Batch, Serial = item.Serial,
            Equipment = item.Description, Sequence = order.SequenceNumber, Actor = person.Name };

    private static WorkshopSealTrace Trace(SealRow row) => new(row.Seal.Number, row.Seal.AppliedNumber is null ? MaintainedSeal : AppliedSeal,
        row.Seal.RegisteredOn, row.Code, row.Batch, row.Serial, row.Equipment, row.Seal.OrderId,
        RecordCode.Format(row.Sequence, RecordCode.OrderPrefix), row.Actor);

    public async Task<IReadOnlyList<WorkshopSealTrace>> SealsAsync(string? search, string? status, int page, int size, CancellationToken ct)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        var query = SealRows();
        var text = CompanyService.Text(search, "Busca", 150, false);
        if (text.Length > 0)
        {
            var sequential = RecordCode.Parse(text, RecordCode.OrderPrefix).GetValueOrDefault();
            query = query.Where(row => row.Seal.Number.Contains(text) || row.Batch.Contains(text) || row.Code.Contains(text)
                || row.Serial.Contains(text) || row.Sequence == sequential);
        }
        query = status switch
        {
            null or "" => query,
            AppliedSeal => query.Where(row => row.Seal.AppliedNumber != null),
            MaintainedSeal => query.Where(row => row.Seal.AppliedNumber == null),
            _ => throw new InvalidData("Selecione uma situação de selo válida.")
        };
        var limit = Math.Clamp(size, 1, 100);
        var rows = await query.OrderByDescending(row => row.Seal.RegisteredOn).ThenBy(row => row.Seal.Number)
            .ThenBy(row => row.Seal.OrderId).Skip((Math.Clamp(page, 1, 10000) - 1) * limit).Take(limit).ToListAsync(ct);
        return rows.Select(Trace).ToArray();
    }

    public async Task<IReadOnlyList<WorkshopSealTrace>> SealsForEventAsync(Guid order, Guid entry, CancellationToken ct)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        var rows = await SealRows().Where(row => row.Seal.OrderId == order && row.Seal.EventId == entry)
            .OrderBy(row => row.Serial).ToListAsync(ct);
        return rows.Select(Trace).ToArray();
    }

    private async Task<List<WorkshopItem>> IncludeWorkshopSealsAsync(WorkOrder order, List<WorkshopItem> items, CancellationToken ct)
    {
        var records = await SealRows().Where(row => row.Seal.OrderId == order.Id).ToListAsync(ct);
        var seals = records.ToDictionary(row => row.Seal.AssetId, Trace);
        return items.Select(item => item with { Seal = seals.GetValueOrDefault(item.AssetId) }).ToList();
    }
}
