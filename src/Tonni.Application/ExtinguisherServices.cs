using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopServiceSummary(string Kind, string? Work, DateOnly PerformedOn, string Actor,
    IReadOnlyList<WorkshopMaterialUse> Materials);
public sealed record WorkshopMaterialUse(string Code, string Batch, string Unit, decimal Quantity);
public sealed record WorkshopStockPreview(string Code, string Name, string Batch, string Unit, decimal Requested, decimal Balance)
{
    public bool Available => Requested <= Balance;
}

public sealed partial class WorkService
{
    private const string NoIntervention = WorkshopQuotes.NoIntervention;

    private static string ServiceKey(Guid asset, string key) => $"oficina_{asset:N}_{key}";

    private static Stage WithWorkshopService(Stage stage, IReadOnlyList<WorkshopItem> items)
    {
        if (stage.Key != "recargas" || items.Count == 0) return stage;
        var fields = stage.Fields.Select(field => field.Key is "servico" or "agente" or "massa"
            ? field with { Calculated = true } : field);
        return stage with { Fields = [.. fields, .. items.SelectMany(ServiceFields)] };
    }

    private static Field[] ServiceFields(WorkshopItem item)
    {
        var group = "Extintor " + item.Serial;
        Field F(string name, string label, string kind, bool required = false, string[]? choices = null) =>
            new(ServiceKey(item.AssetId, name), label, kind, required, choices, Group: group);
        return
        [
            F("tipo", "Resultado do serviço", "select", true, item.ApprovedService is string service ? [service] : WorkshopQuotes.Services.ToArray()),
            F("servico", "Trabalho executado", "text"),
            F("agente", "Agente extintor", "text"),
            F("massa", "Massa registrada em kg", "decimal"),
            F("data", "Data de conclusão", "date", true),
            F("materiais", "Materiais consumidos (código: quantidade)", "textarea"),
            F("observacoes", "Observações", "textarea")
        ];
    }

    private static void SummarizeWorkshopService(Dictionary<string, string?> values, IReadOnlyList<WorkshopItem> items)
    {
        string? Read(WorkshopItem item, string key) => values.GetValueOrDefault(ServiceKey(item.AssetId, key));
        var kinds = items.Select(item => Read(item, "tipo")).OfType<string>().Distinct();
        var agents = items.Select(item => Read(item, "agente")).Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().ToArray();
        values["servico"] = string.Join(" / ", kinds);
        values["agente"] = agents.Length switch { 0 => "Não se aplica", 1 => agents[0], _ => "Conforme equipamento" };
        var mass = items.Sum(item => decimal.TryParse(Read(item, "massa")?.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var quantity) && quantity <= WorkshopInventory.MaxBalance ? quantity : 0);
        values["massa"] = mass.ToString(CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, decimal> Materials(string? text)
    {
        var result = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = line.Split(':', StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || !decimal.TryParse(pair[1].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                out var quantity) || quantity <= 0)
                throw new InvalidData("Informe um material por linha no formato código: quantidade.");
            WorkshopInventory.ValidQuantity(quantity, 0, "Material");
            if (result.Count >= 12 || !result.TryAdd(WorkshopInventory.Code(pair[0]), quantity))
                throw new InvalidData("Informe até 12 códigos de material distintos por extintor.");
        }
        return result;
    }

    private async Task ValidateWorkshopServicesAsync(WorkOrder order, IReadOnlyList<WorkshopItem> items, Dictionary<string, string> values,
        CancellationToken ct)
    {
        var date = await WorkshopReceipts(order).Select(row => row.BatchedOn).SingleAsync(ct)
            ?? throw new InvalidData("Registre a entrada no lote antes de concluir os serviços.");
        var inspected = await IncludeWorkshopInspectionsAsync(order, items.ToList(), ct);
        foreach (var item in inspected)
        {
            string Key(string name) => ServiceKey(item.AssetId, name);
            var kind = values[Key("tipo")];
            var materials = Materials(values.GetValueOrDefault(Key("materiais")));
            if (WorkshopDate(values[Key("data")]) < date)
                throw new InvalidData($"Extintor {item.Serial}. A conclusão deve ocorrer na data de entrada no lote ou depois.");
            if (item.Inspection is null)
                throw new InvalidData($"Extintor {item.Serial}. Registre a inspeção antes de concluir o serviço.");
            if (kind == NoIntervention && (materials.Count > 0 || item.Inspection.Result != Approved))
                throw new InvalidData($"Extintor {item.Serial}. Use Sem intervenção somente com inspeção aprovada e sem consumo de materiais.");
            if (kind != NoIntervention && !values.ContainsKey(Key("servico")))
                throw new InvalidData($"Extintor {item.Serial}. Informe o trabalho executado.");
            if (values.GetValueOrDefault(Key("agente")) is { Length: > 100 })
                throw new InvalidData($"Extintor {item.Serial}. Informe um agente com até 100 caracteres.");
            var mass = values.TryGetValue(Key("massa"), out var raw) ? decimal.Parse(raw, CultureInfo.InvariantCulture) : (decimal?)null;
            if (mass.HasValue) WorkshopInventory.ValidQuantity(mass.Value, 0, "Massa registrada");
            if (kind == "Recarga" && (!values.ContainsKey(Key("agente")) || mass is null or <= 0))
                throw new InvalidData($"Extintor {item.Serial}. Informe o agente e a massa registrada na recarga.");
        }
    }

    private async Task StoreWorkshopServicesAsync(WorkOrder order, WorkEvent entry, IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        if (!values.Keys.Any(key => key.StartsWith("oficina_", StringComparison.Ordinal))) return;
        var items = await WorkshopItemListAsync(order, ct);
        var consumption = items.ToDictionary(item => item.AssetId, item => Materials(values.GetValueOrDefault(ServiceKey(item.AssetId, "materiais"))));
        var codes = consumption.Values.SelectMany(row => row.Keys).Distinct().Order(StringComparer.Ordinal).ToArray();
        var stock = new Dictionary<string, WorkshopMaterial>(StringComparer.Ordinal);
        if (codes.Length > 0)
        {
            if (!await DbScope.LockActiveBranchAsync(db, order.CompanyId, order.BranchId, ct)) throw new MissingRecord();
            foreach (var code in codes)
                stock[code] = await DbScope.WorkshopMaterialForUpdateAsync(db, order.CompanyId, order.BranchId, null, code, ct)
                    ?? throw new InvalidData($"Material {code}. Confira se o código existe no estoque desta filial.");
            foreach (var (code, row) in stock)
            {
                var requested = consumption.Values.Sum(use => use.GetValueOrDefault(code));
                if (row.Category == "Selo")
                    throw new InvalidData($"Material {code}. Registre o selo na etapa de rastreabilidade.");
                if (!row.Active || requested > row.Balance)
                    throw new InvalidData($"Material {code}. A quantidade total informada excede o saldo disponível ou o lote está arquivado.");
            }
        }
        foreach (var item in items)
        {
            string Key(string name) => ServiceKey(item.AssetId, name);
            db.WorkshopServices.Add(new WorkshopServiceItem { CompanyId = order.CompanyId, BranchId = order.BranchId,
                OrderId = order.Id, AssetId = item.AssetId, EventId = entry.Id, Kind = values[Key("tipo")], Work = values.GetValueOrDefault(Key("servico")),
                Agent = values.GetValueOrDefault(Key("agente")), Mass = values.TryGetValue(Key("massa"), out var mass)
                    ? decimal.Parse(mass, CultureInfo.InvariantCulture) : null, PerformedOn = WorkshopDate(values[Key("data")]), Notes = values.GetValueOrDefault(Key("observacoes")) });
            foreach (var (code, amount) in consumption[item.AssetId])
            {
                var material = stock[code];
                var movement = WorkshopInventory.RecordMovement(material, Guid.NewGuid(), entry.ActorId, "Baixa em serviço", -amount, "Consumo na ordem de oficina");
                movement.OrderId = order.Id;
                movement.AssetId = item.AssetId;
                movement.EventId = entry.Id;
                db.WorkshopMaterialMovements.Add(movement);
            }
        }
        security.Log(order.Id, "oficina.executar_servicos");
    }

    public async Task<IReadOnlyList<WorkshopStockPreview>> PreviewWorkshopUsageAsync(Guid id, IReadOnlyDictionary<string, string?> fields,
        CancellationToken ct)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        var view = await GetAsync(id, false, ct);
        if (view.Next?.Key != "recargas" || !view.CanAdvance) throw new AccessDenied();
        var requested = (await WorkshopItemListAsync(view.Order, ct)).SelectMany(item => Materials(fields.GetValueOrDefault(ServiceKey(item.AssetId, "materiais"))))
            .GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.Sum(item => item.Value));
        var codes = requested.Keys.ToArray();
        var rows = await db.WorkshopMaterials.AsNoTracking().Where(row => row.CompanyId == view.Order.CompanyId && row.BranchId == view.Order.BranchId
            && row.Active && row.Category != "Selo" && codes.Contains(row.Code)).ToDictionaryAsync(row => row.Code, ct);
        return requested.OrderBy(row => row.Key).Select(pair => rows.TryGetValue(pair.Key, out var found)
            ? new WorkshopStockPreview(found.Code, found.Name, found.Batch, found.Unit, pair.Value, found.Balance)
            : throw new InvalidData($"Material {pair.Key}. Informe o código ativo de uma peça ou consumível do estoque da filial.")).ToArray();
    }

    private async Task<List<WorkshopItem>> IncludeWorkshopServicesAsync(WorkOrder order, List<WorkshopItem> items, CancellationToken ct)
    {
        var entries = await (from service in db.WorkshopServices.AsNoTracking()
            join entry in db.WorkEvents.AsNoTracking() on service.EventId equals entry.Id
            join actor in db.Accounts.AsNoTracking() on entry.ActorId equals actor.Id
            where service.CompanyId == order.CompanyId && service.BranchId == order.BranchId && service.OrderId == order.Id
            orderby entry.ResultVersion descending
            select new { Service = service, Actor = actor.Name }).ToListAsync(ct);
        if (entries.Count == 0) return items;
        var byAsset = entries.DistinctBy(row => row.Service.AssetId).ToDictionary(row => row.Service.AssetId);
        var materials = await (from movement in db.WorkshopMaterialMovements.AsNoTracking()
            join material in db.WorkshopMaterials.AsNoTracking() on movement.MaterialId equals material.Id
            where movement.CompanyId == order.CompanyId && movement.BranchId == order.BranchId && movement.OrderId == order.Id
            select new { movement.AssetId, movement.EventId, material.Code, material.Batch, material.Unit, movement.Quantity }).ToListAsync(ct);
        var uses = materials.ToLookup(item => (item.AssetId, item.EventId));
        return items.Select(item => byAsset.TryGetValue(item.AssetId, out var found) ? item with
        {
            Service = new WorkshopServiceSummary(found.Service.Kind, found.Service.Work, found.Service.PerformedOn, found.Actor,
                uses[(found.Service.AssetId, found.Service.EventId)].OrderBy(row => row.Code)
                    .Select(row => new WorkshopMaterialUse(row.Code, row.Batch, row.Unit, -row.Quantity)).ToArray())
        } : item).ToList();
    }
}
