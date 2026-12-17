using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateEquipmentField(string? Name, string? Value);

public sealed record ClimateEquipmentProfile
{
    public DateOnly? WarrantyUntil { get; init; }
    public decimal? ReplacementEstimate { get; init; }
    public string? OperatingMode { get; init; }
    public string? Criticality { get; init; }
    public decimal? RatedCapacity { get; init; }
    public string? RatedUnit { get; init; }
    public string? AirFilter { get; init; }
    public string? Voltage { get; init; }
    public decimal? Current { get; init; }
    public string? Position { get; init; }
    public decimal? MinimumTemperature { get; init; }
    public decimal? MaximumTemperature { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ClimateEquipmentField>? AdditionalFields { get; init; }
}

public sealed partial class ClimateAssets
{
    public const string EquipmentPath = "equipamentos";
    private const string EquipmentPrefix = "EQ";
    public const int EquipmentFieldLimit = 12;
    public const int EquipmentFieldNameLength = 80;
    public const int EquipmentFieldValueLength = 240;
    public static IReadOnlyList<string> EquipmentOperatingModes { get; } = ["Padrão", "Desligamento imediato",
        "Recolhimento com controlador desligado", "Recolhimento com controlador ligado"];
    public static IReadOnlyList<string> EquipmentCriticalities { get; } = ["Alta", "Média", "Baixa"];
    public static IReadOnlyList<string> EquipmentRatedUnits { get; } = ["BTU/h", "TR", "kcal/h", "HP"];

    internal IQueryable<ClimateRow> EquipmentRows(bool includeEstimate = false)
    {
        var seeCosts = includeEstimate && access.Unit.Can(Permission.Finance);
        return from equipment in Local(db.ClimateEquipment).AsNoTracking()
               join catalog in Local(db.Catalog) on equipment.Id equals catalog.Id
               join room in Local(db.ClimateRooms) on equipment.RoomId equals room.Id
               join place in Local(db.ClimatePlaces) on room.PlaceId equals place.Id
               join link in Local(db.ClientUnits) on place.ClientUnitId equals link.Id
               join client in db.Clients on link.ClientId equals client.Id
               join model in Local(db.ClimateModels) on equipment.ModelId equals model.Id
               select new ClimateRow
               {
                   Id = equipment.Id, Name = catalog.Code + " · " + model.Name, Active = catalog.Active,
                   Context = client.Name + " · " + place.Name + " · " + room.Name, ClientUnitId = link.Id,
                   PlaceName = place.Name, RoomName = room.Name, ClientName = client.Name,
                   Form = new ClimateInput
                   {
                       ParentId = equipment.RoomId, PlaceId = place.Id, ModelId = equipment.ModelId, Name = model.Name, Code = catalog.Code,
                       ManufacturerId = model.ManufacturerId, Manufacturer = model.Manufacturer, EquipmentTypeId = model.EquipmentTypeId,
                       Kind = model.Kind, ModelCode = model.ModelCode,
                       Serial = equipment.Serial, Capacity = equipment.Capacity, Refrigerant = equipment.Refrigerant,
                       InstalledOn = equipment.InstalledOn, Notes = catalog.Detail, Version = catalog.Version,
                       Equipment = new ClimateEquipmentProfile
                       {
                           WarrantyUntil = equipment.WarrantyUntil, ReplacementEstimate = seeCosts ? equipment.ReplacementEstimate : null,
                           OperatingMode = equipment.OperatingMode, Criticality = equipment.Criticality, RatedCapacity = equipment.RatedCapacity,
                           RatedUnit = equipment.RatedUnit, AirFilter = equipment.AirFilter, Voltage = equipment.Voltage,
                           Current = equipment.Current, Position = equipment.Position, MinimumTemperature = equipment.MinimumTemperature,
                           MaximumTemperature = equipment.MaximumTemperature,
                           AdditionalFields = ReadEquipmentFields(equipment.AdditionalFieldsJson)
                       }
                   }
               };
    }

    public Task<ClimateAssetPage> EquipmentPageAsync(string? search, Guid? room, Guid? client, string status,
        int? size, int page, CancellationToken ct, bool clampPage = true)
    {
        Require(EquipmentPath);
        var rows = Rows(EquipmentPath);
        if (room.HasValue) rows = rows.Where(row => row.Form.ParentId == room);
        if (client.HasValue) rows = rows.Where(row => row.ClientUnitId == client);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
            rows = rows.Where(row => row.Name.Contains(term) || row.Context.Contains(term) || row.Form.Serial!.Contains(term)
                || row.Form.Manufacturer!.Contains(term) || row.Form.Kind!.Contains(term)
                || row.Form.ModelCode != null && row.Form.ModelCode.Contains(term));
        return DirectoryPageAsync(rows, status, size, page, ct, clampPage);
    }

    public async Task<IReadOnlyList<ClimateChoice>> EquipmentRoomsAsync(CancellationToken ct, bool activeOnly = false)
    {
        Require(EquipmentPath);
        var rooms = from room in Local(db.ClimateRooms).AsNoTracking()
                    join place in Local(db.ClimatePlaces) on room.PlaceId equals place.Id
                    join link in Local(db.ClientUnits) on place.ClientUnitId equals link.Id
                    join client in db.Clients on link.ClientId equals client.Id
                    where !activeOnly || room.Active && place.Active && link.Active
                    orderby client.Name, place.Name, room.Name, room.Id
                    select new ClimateChoice(room.Id, client.Name + " · " + place.Name + " · " + room.Name) { PlaceId = place.Id };
        return await rooms.ToListAsync(ct);
    }

    private async Task<(ushort Number, string Tag)> NextEquipmentTagAsync(CancellationToken ct)
    {
        var number = await Local(db.ClimateEquipment).MaxAsync(row => (int?)row.TagNumber, ct) ?? 0;
        var catalog = Local(db.Catalog).AsNoTracking();
        while (number < ushort.MaxValue)
        {
            var tag = RecordCode.Format((ushort)++number, EquipmentPrefix);
            if (!await catalog.AnyAsync(row => row.Code == tag, ct)) return ((ushort)number, tag);
        }
        throw new InvalidData("A numeração automática de equipamentos da filial foi esgotada. Informe a identificação.");
    }

    public async Task CheckEquipmentDraftAsync(Guid id, int version, bool linking, bool saving, CancellationToken ct)
    {
        Require(manage: true);
        if (saving) await LockAsync(ct);
        if (linking)
        {
            var legacy = await LegacyAsync(id, ct);
            if (legacy.Version != version) throw new ConcurrentEdit();
            return;
        }

        var current = await (from item in Local(db.Catalog).AsNoTracking()
                             join equipment in Local(db.ClimateEquipment).AsNoTracking() on item.Id equals equipment.Id
                             where item.Id == id
                             select new { item.Active, item.Version }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (!current.Active || current.Version != version) throw new ConcurrentEdit();
    }

    private ClimateEquipmentProfile NormalizeEquipmentProfile(ClimateEquipmentProfile profile, DateOnly? installedOn)
    {
        if (profile.WarrantyUntil is DateOnly warranty && (warranty.Year < 1000 || warranty < installedOn))
            throw new InvalidData("Confira a data da garantia. Ela deve ser igual ou posterior à instalação informada.");
        if (profile.ReplacementEstimate is decimal replacement)
        {
            access.Require(Permission.Finance);
            if (replacement is < 0 or > 9999999999.99m || replacement != decimal.Round(replacement, 2))
                throw new InvalidData("Confira o valor de reposição em reais, com até duas casas decimais.");
        }
        if (profile.OperatingMode is not null && !EquipmentOperatingModes.Contains(profile.OperatingMode))
            throw new InvalidData("Selecione um modo de funcionamento válido.");
        if (profile.Criticality is not null && !EquipmentCriticalities.Contains(profile.Criticality))
            throw new InvalidData("Selecione uma criticidade válida.");
        if (profile.RatedCapacity.HasValue != (profile.RatedUnit is not null)
            || profile.RatedUnit is not null && !EquipmentRatedUnits.Contains(profile.RatedUnit)
            || profile.RatedCapacity is decimal capacity && (capacity is <= 0 or > 10000000 || capacity != decimal.Round(capacity, 2)))
            throw new InvalidData("Informe a capacidade da plaqueta e sua unidade, com até duas casas decimais.");
        ValidateEquipmentTemperature(profile.MinimumTemperature, profile.MaximumTemperature);
        if (profile.Current is decimal current && (current is < 0 or > 100000 || current != decimal.Round(current, 2)))
            throw new InvalidData("Confira a corrente elétrica em ampères, com até duas casas decimais.");
        return profile with
        {
            AirFilter = OptionalEquipmentText(profile.AirFilter, "Tipo de filtro de ar", 100),
            Voltage = OptionalEquipmentText(profile.Voltage, "Tensão", 40),
            Position = OptionalEquipmentText(profile.Position, "Detalhe da localização", 300),
            AdditionalFields = NormalizeEquipmentFields(profile.AdditionalFields)
        };
    }

    private static ClimateEquipmentField[]? ReadEquipmentFields(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<ClimateEquipmentField[]>(json);

    private static IReadOnlyList<ClimateEquipmentField>? NormalizeEquipmentFields(IReadOnlyList<ClimateEquipmentField>? fields)
    {
        if (fields is null) return null;
        if (fields.Count > EquipmentFieldLimit)
            throw new InvalidData($"Informe até {EquipmentFieldLimit} campos técnicos adicionais.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ClimateEquipmentField>(fields.Count);
        foreach (var field in fields)
        {
            var name = CompanyService.Text(field?.Name, "Nome do campo técnico", EquipmentFieldNameLength).Normalize();
            var value = CompanyService.Text(field?.Value, "Valor do campo técnico", EquipmentFieldValueLength);
            if (name.Any(char.IsControl) || value.Any(char.IsControl))
                throw new InvalidData("Preencha o nome e o valor do campo técnico em uma linha.");
            if (!names.Add(name)) throw new InvalidData("Use nomes diferentes para os campos técnicos adicionais.");
            result.Add(new(name, value));
        }
        return result;
    }

    internal static void ValidateEquipmentTemperature(decimal? minimum, decimal? maximum)
    {
        if (!minimum.HasValue && !maximum.HasValue) return;
        if (minimum is not decimal low || maximum is not decimal high || low >= high)
            throw new InvalidData("Informe a temperatura mínima e uma máxima maior que a mínima.");
        CheckRoomTemperature(low);
        CheckRoomTemperature(high);
    }

    public static string EquipmentSpecification(int? capacity, decimal? minimum, decimal? maximum)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        return capacity is int btu ? $"{btu.ToString("N0", culture)} BTU/h" : minimum is decimal low && maximum is decimal high
            ? $"{low.ToString("0.##", culture)} a {high.ToString("0.##", culture)} °C" : "Capacidade ou faixa de temperatura a informar";
    }

    private static string? OptionalEquipmentText(string? value, string label, int length)
    {
        var text = CompanyService.Text(value, label, length, false);
        return text.Length > 0 ? text : null;
    }

    private void ApplyEquipmentProfile(ClimateEquipment equipment, ClimateEquipmentProfile profile)
    {
        equipment.WarrantyUntil = profile.WarrantyUntil;
        if (access.Unit.Can(Permission.Finance)) equipment.ReplacementEstimate = profile.ReplacementEstimate;
        equipment.OperatingMode = profile.OperatingMode;
        equipment.Criticality = profile.Criticality;
        equipment.RatedCapacity = profile.RatedCapacity;
        equipment.RatedUnit = profile.RatedUnit;
        equipment.AirFilter = profile.AirFilter;
        equipment.Voltage = profile.Voltage;
        equipment.Current = profile.Current;
        equipment.Position = profile.Position;
        equipment.MinimumTemperature = profile.MinimumTemperature;
        equipment.MaximumTemperature = profile.MaximumTemperature;
        if (profile.AdditionalFields is { } fields)
            equipment.AdditionalFieldsJson = fields.Count == 0 ? null : JsonSerializer.Serialize(fields);
    }
}
