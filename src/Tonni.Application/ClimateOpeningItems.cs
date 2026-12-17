using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOpeningItemInput(string? Kind, Guid? Reference, string? Description, decimal Quantity, decimal? UnitPrice);
public sealed record ClimateOpeningItem(string Kind, Guid? Reference, string Description, string? Code, string? Unit, decimal Quantity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? UnitPrice)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? Total => UnitPrice is decimal price ? decimal.Round(price * Quantity, 2, MidpointRounding.AwayFromZero) : null;
}

public sealed record ClimateOpeningItemChoice(Guid Id, string Kind, string Code, string Name, string Unit, Guid? Client);
internal sealed record ClimateOpeningDetails(string? CustomerNotes, ClimateOpeningItem[] Items);

public static class ClimateOpeningItems
{
    public const int Limit = 20;
    internal const decimal MaxUnitPrice = 9_999_999.99m;
    public const string Service = "Serviço";
    public const string Product = "Produto";
    public const string Manual = "Manual";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static ClimateOpeningDetails Read(string? json) =>
        json is null ? new(null, []) : JsonSerializer.Deserialize<ClimateOpeningDetails>(json, Json) ?? new(null, []);

    internal static async Task<ClimateOpeningItemChoice[]> ChoicesAsync(TonniDb db, AllowedUnit unit, CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        if (!ClimatePermissions.CanManageFinance(unit)) return [];
        var services = await ClimateServiceCatalog.QuoteOptionsAsync(db, unit.CompanyId, unit.BranchId, ct);
        ClimateOpeningItemChoice[] products = [];
        if (ClimatePermissions.CanReadStock(unit))
        {
            var stock = await Parts(db, unit).Where(row => row.Active).AsNoTracking().OrderBy(row => row.Name)
                .Select(row => new { row.Id, row.SequenceNumber, row.Name, row.Unit, row.ClientUnitId }).ToArrayAsync(ct);
            products = stock.Select(row => new ClimateOpeningItemChoice(row.Id, Product,
                RecordCode.Format(row.SequenceNumber, ClimateInventory.Prefix), row.Name, row.Unit, row.ClientUnitId)).ToArray();
        }
        return [.. services.Select(row => new ClimateOpeningItemChoice(row.Id, Service, row.Code, row.Name, row.Unit, null)), .. products];
    }

    internal static async Task<string?> PrepareAsync(TonniDb db, AllowedUnit unit, ClimateOrderOpening opening,
        Guid client, Guid? equipment, ClimateOrderFields fields, CancellationToken ct)
    {
        if (fields.CustomerNotes is null && fields.Items is null) return opening.CommercialDetails;
        var current = Read(opening.CommercialDetails);
        var notes = fields.CustomerNotes is null ? current.CustomerNotes :
            CompanyService.Text(fields.CustomerNotes, "Observação visível ao cliente", 1500, false);
        var items = current.Items;
        if (fields.Items is { } requested)
        {
            if (!ClimatePermissions.CanManageFinance(unit)) throw new AccessDenied();
            if (requested.Length > Limit || requested.Any(item => item is null))
                throw new InvalidData("Inclua até vinte itens na ordem.");
            var catalogIds = requested.Where(item => item.Kind == Service && item.Reference.HasValue)
                .Select(item => item.Reference!.Value).Distinct().ToArray();
            var services = await ClimateServiceCatalog.InBranch(db, unit.CompanyId, unit.BranchId).AsNoTracking()
                .Where(row => row.Active && catalogIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
            var partIds = requested.Where(item => item.Kind == Product && item.Reference.HasValue)
                .Select(item => item.Reference!.Value).Distinct().ToArray();
            var parts = new Dictionary<Guid, ClimatePart>();
            if (partIds.Length > 0 && ClimatePermissions.CanReadStock(unit))
            {
                var model = equipment.HasValue ? await db.ClimateEquipment.AsNoTracking()
                    .Where(row => row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId && row.Id == equipment)
                    .Select(row => (Guid?)row.ModelId).SingleOrDefaultAsync(ct) : null;
                parts = await Parts(db, unit).AsNoTracking().Where(row => row.Active && partIds.Contains(row.Id)
                    && (row.ClientUnitId == null || row.ClientUnitId == client) && (row.ModelId == null || row.ModelId == model))
                    .ToDictionaryAsync(row => row.Id, ct);
            }

            items = requested.Select((input, index) =>
            {
                var kind = input.Kind;
                var retained = current.Items.FirstOrDefault(item => item.Reference == input.Reference && item.Kind == kind);
                ClimateOpeningItem item = kind switch
                {
                    Service or Product when input.Reference.HasValue && retained is not null =>
                        retained with { Quantity = input.Quantity, UnitPrice = input.UnitPrice },
                    Service when input.Reference is Guid id && services.TryGetValue(id, out var service) =>
                        new(Service, id, service.Name, RecordCode.Format(service.Number, ClimateServiceCatalog.Prefix), service.Unit, input.Quantity, input.UnitPrice),
                    Product when input.Reference is Guid id && parts.TryGetValue(id, out var part) =>
                        new(Product, id, part.Name, RecordCode.Format(part.SequenceNumber, ClimateInventory.Prefix), part.Unit, input.Quantity, input.UnitPrice),
                    Manual when input.Reference is null => new(Manual, null, CompanyService.Text(input.Description, $"Descrição do item {index + 1}", 240),
                        null, null, input.Quantity, input.UnitPrice),
                    _ => throw new InvalidData($"Item {index + 1}: escolha um produto ou serviço ativo e compatível, ou preencha um item manual.")
                };
                if (item.Kind == Product && item.Unit is { } unitName) ClimateInventory.ValidateQuantity(item.Quantity, unitName, 0.001m);
                var decimals = item.Kind == Product ? 3 : 2;
                if (item.Quantity is <= 0 or > 100_000m || decimal.Round(item.Quantity, decimals) != item.Quantity)
                    throw new InvalidData($"Item {index + 1}: confira a quantidade e a precisão permitida.");
                if (item.UnitPrice is decimal price && (price is < 0 or > MaxUnitPrice || decimal.Round(price, 2) != price)
                    || item.Total > 99_999_999.99m)
                    throw new InvalidData($"Item {index + 1}: confira o preço unitário e o total.");
                return item;
            }).ToArray();
            if (items.Sum(item => item.Total ?? 0m) > 99_999_999.99m) throw new InvalidData("Confira o valor total dos itens.");
        }
        return string.IsNullOrEmpty(notes) && items.Length == 0
            ? null : JsonSerializer.Serialize(new ClimateOpeningDetails(string.IsNullOrEmpty(notes) ? null : notes, items), Json);
    }

    private static IQueryable<ClimatePart> Parts(TonniDb db, AllowedUnit unit) =>
        db.ClimateParts.Where(row => row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId);
}
