using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopInspection(Guid EventId, DateTimeOffset Registered, bool SealIntact, string Appearance, string Gauge,
    decimal? Pressure, string Result, DateOnly? NextReview, string? Note, string? PhotoName, string PhotoField);

public sealed partial class WorkService
{
    private const string Approved = "Aprovado";
    private const string ServiceRequired = "Manutenção indicada";
    private const string RechargeRequired = "Recarga indicada";
    private const string NeedsReview = "Requer revisão";
    private static readonly string[] InspectionResults = [Approved, ServiceRequired, RechargeRequired];
    private static readonly string[] InspectionConditions = ["Adequada", NeedsReview];

    private static string InspectionKey(Guid asset, string name) => $"inspecao_{asset:N}_{name}";

    private Task<List<WorkshopItem>> WorkshopItemListAsync(WorkOrder order, CancellationToken ct) => WorkshopItems(order).AsNoTracking()
        .OrderBy(row => row.Serial).Select(row => new WorkshopItem(row.Serial, row.Description, row.AssetId)).ToListAsync(ct);

    private static Stage WithWorkshopInspection(Stage stage, IReadOnlyList<WorkshopItem> items)
    {
        if (stage.Key != "inspecoes" || items.Count == 0) return stage;
        var fields = stage.Fields.Select(item => item.Key switch
        {
            "resultado" => item with { Calculated = true },
            "pressao" => item with { Calculated = true, Required = false },
            _ => item
        });
        return stage with { Fields = [.. fields, .. items.SelectMany(InspectionFields)] };
    }

    private static Field[] InspectionFields(WorkshopItem item)
    {
        var group = "Extintor " + item.Serial;
        Field FormField(string name, string label, string kind, bool required = true, string[]? choices = null, bool photo = false)
            => new(InspectionKey(item.AssetId, name), label, kind, required, choices, Group: group, ImageOnly: photo);
        return
        [
            FormField("lacre", "Lacre íntegro", "select", choices: ["Sim", "Não"]),
            FormField("visual", "Condição visual", "select", choices: InspectionConditions),
            FormField("manometro", "Condição do manômetro", "select", choices: [.. InspectionConditions, "Não se aplica"]),
            FormField("pressao", "Pressão medida", "decimal", false),
            FormField("resultado", "Resultado", "select", choices: InspectionResults),
            FormField("revisao", "Próxima revisão", "date", false),
            FormField("foto", "Foto", "file", false, photo: true),
            FormField("observacoes", "Observações", "textarea", false)
        ];
    }

    private static void SummarizeWorkshopInspections(Dictionary<string, string?> values, IReadOnlyList<WorkshopItem> items)
    {
        var results = items.Select(item => values.GetValueOrDefault(InspectionKey(item.AssetId, "resultado"))).ToArray();
        values["resultado"] = results.Contains(RechargeRequired) ? RechargeRequired : results.Contains(ServiceRequired) ? ServiceRequired : Approved;
        values.Remove("pressao");
        if (items.Count == 1 && values.TryGetValue(InspectionKey(items[0].AssetId, "pressao"), out var pressure)) values["pressao"] = pressure;
    }

    private async Task ValidateWorkshopInspectionsAsync(WorkOrder order, IReadOnlyList<WorkshopItem> items,
        Dictionary<string, string> values, CancellationToken ct)
    {
        var batched = await WorkshopReceipts(order).Select(receipt => receipt.BatchedOn).SingleAsync(ct)
            ?? throw new InvalidData("Registre o lote de oficina antes de inspecionar os extintores.");
        foreach (var item in items)
        {
            var inspection = ReadWorkshopInspection(order, item.AssetId, values);
            if (inspection.Result == Approved && (!inspection.SealIntact || inspection.Appearance == NeedsReview || inspection.Gauge == NeedsReview))
                throw new InvalidData($"Extintor {item.Serial}. Registre manutenção ou recarga quando houver uma condição que exige revisão.");
            if (inspection.NextReview < batched)
                throw new InvalidData($"Extintor {item.Serial}. A próxima revisão deve ocorrer na data do lote ou depois.");
            if (inspection.Pressure is decimal pressure && (pressure < 0 || pressure != decimal.Round(pressure, 2)))
                throw new InvalidData($"Extintor {item.Serial}. Informe uma pressão não negativa, com até duas casas decimais.");
        }
    }

    private static ExtinguisherInspection ReadWorkshopInspection(WorkOrder order, Guid asset, IReadOnlyDictionary<string, string> values)
    {
        string Field(string key) => InspectionKey(asset, key);
        return new ExtinguisherInspection
        {
            CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id, AssetId = asset,
            SealIntact = values[Field("lacre")] == "Sim", Appearance = values[Field("visual")], Gauge = values[Field("manometro")],
            Result = values[Field("resultado")], NextReview = values.TryGetValue(Field("revisao"), out var review) ? WorkshopDate(review) : null,
            Pressure = values.TryGetValue(Field("pressao"), out var pressure) ? decimal.Parse(pressure, CultureInfo.InvariantCulture) : null,
            Note = values.GetValueOrDefault(Field("observacoes")), PhotoName = values.GetValueOrDefault(Field("foto"))
        };
    }

    private async Task StoreWorkshopInspectionsAsync(WorkOrder order, WorkEvent entry, Dictionary<string, string> values, CancellationToken ct)
    {
        if (!values.Keys.Any(key => key.StartsWith("inspecao_", StringComparison.Ordinal))) return;
        var assets = await WorkshopItems(order).Select(item => item.AssetId).ToListAsync(ct);
        foreach (var asset in assets)
        {
            var row = ReadWorkshopInspection(order, asset, values);
            row.EventId = entry.Id;
            db.ExtinguisherInspections.Add(row);
        }
        if (assets.Count > 0) security.Log(order.Id, "oficina.inspecionar_extintores");
    }

    private async Task<List<WorkshopItem>> IncludeWorkshopInspectionsAsync(WorkOrder order, List<WorkshopItem> items, CancellationToken ct)
    {
        var inspections = await (from item in db.ExtinguisherInspections.AsNoTracking()
            join entry in db.WorkEvents.AsNoTracking() on item.EventId equals entry.Id
            where item.CompanyId == order.CompanyId && item.BranchId == order.BranchId && item.OrderId == order.Id
            orderby entry.ResultVersion descending
            select new { Item = item, entry.Created }).ToListAsync(ct);
        var byAsset = inspections.DistinctBy(row => row.Item.AssetId).ToDictionary(row => row.Item.AssetId);
        return items.Select(item => byAsset.GetValueOrDefault(item.AssetId) is { } found ? item with { Inspection =
            new WorkshopInspection(found.Item.EventId, found.Created, found.Item.SealIntact, found.Item.Appearance, found.Item.Gauge,
                found.Item.Pressure, found.Item.Result, found.Item.NextReview, found.Item.Note, found.Item.PhotoName, InspectionKey(item.AssetId, "foto")) }
            : item).ToList();
    }
}
