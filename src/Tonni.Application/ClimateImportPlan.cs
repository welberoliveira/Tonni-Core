using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateAssetImports
{
    private sealed record ClientCandidate(Guid Id, string Name, string? TaxId, int Version, Guid? Unit, int? UnitVersion, bool Active);
    private sealed record EquipmentCandidate(CatalogItem Item, ClimateEquipment? Asset);
    private sealed record Snapshot(ClientCandidate[] Clients, ClimatePlace[] Places, ClimateRoom[] Rooms, ClimateModel[] Models,
        ClimateReference[] References, EquipmentCandidate[] Equipment, Guid? Client, ClimatePlace? Place, ClimateRoom? Room);

    private async Task<Planned[]> PlanAsync(ClimateImportContext context, ClimateImportLine[] lines, CancellationToken ct)
    {
        var existing = await SnapshotAsync(context, lines, ct);
        var draft = new Dictionary<string, Reference>(StringComparer.Ordinal);
        var duplicateCodes = lines.Where(row => !string.IsNullOrWhiteSpace(row.Code)).GroupBy(row => Key(row.Code!))
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        var results = new List<Planned>();
        foreach (var line in lines)
        {
            try
            {
                if (line.Error is not null) throw new InvalidData(line.Error);
                if (Empty(line.Client) && Empty(line.Document) && Empty(line.Place) && Empty(line.Room) && Empty(line.Code) && Empty(line.Model))
                    throw new InvalidData("Informe ao menos um cliente, local, ambiente, modelo ou código reconhecível.");
                if (!Empty(line.Code) && duplicateCodes.Contains(Key(line.Code!)))
                    throw new InvalidData("O código do equipamento aparece mais de uma vez no envio.");
                var client = Client(existing, line, draft);
                var place = Place(existing, line, client, draft);
                var room = Room(existing, line, place, draft);
                var model = Model(existing, line, draft);
                var equipment = Equipment(existing, line, room, model, draft);
                results.Add(new(line.Line, client, place, room, model, equipment, null));
            }
            catch (InvalidData error) { results.Add(new(line.Line, null, null, null, null, null, error.Message)); }
        }
        return results.ToArray();
    }

    private async Task<Snapshot> SnapshotAsync(ClimateImportContext context, ClimateImportLine[] lines, CancellationToken ct)
    {
        var fixedRoom = context.Room.HasValue
            ? await Local(db.ClimateRooms).AsNoTracking().SingleOrDefaultAsync(row => row.Id == context.Room && row.Active, ct)
                ?? throw new InvalidData("Escolha um ambiente ativo desta filial.")
            : null;
        if (fixedRoom is { PlaceId: null }) throw new InvalidData("Vincule o ambiente a um local ativo antes de importar equipamentos.");
        if (fixedRoom is not null && context.Place.HasValue && fixedRoom.PlaceId != context.Place)
            throw new InvalidData("O ambiente pertence a outro local.");
        var placeId = fixedRoom?.PlaceId ?? context.Place;
        var fixedPlace = placeId.HasValue
            ? await Local(db.ClimatePlaces).AsNoTracking().SingleOrDefaultAsync(row => row.Id == placeId && row.Active, ct)
                ?? throw new InvalidData("Escolha um local ativo desta filial.")
            : null;
        if (fixedPlace is not null && context.Client.HasValue && fixedPlace.ClientUnitId != context.Client)
            throw new InvalidData("O local pertence a outro cliente.");
        var client = fixedPlace?.ClientUnitId ?? context.Client;
        var names = Names(lines.Select(row => row.Client), 150);
        var documents = lines.Select(row => new string((row.Document ?? "").Where(char.IsAsciiDigit).ToArray()))
            .Where(value => value.Length is 11 or 14).Distinct().ToArray();
        var canManageClients = ClimatePermissions.CanManageClients(access.Unit);
        var clients = await (from entry in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company)
            join unit in Local(db.ClientUnits).AsNoTracking() on entry.Id equals unit.ClientId into units
            from unit in units.DefaultIfEmpty()
            where (canManageClients || unit != null) && (names.Contains(entry.Name) || entry.TaxId != null && documents.Contains(entry.TaxId)
                || client.HasValue && unit != null && unit.Id == client)
            select new ClientCandidate(entry.Id, entry.Name, entry.TaxId, entry.Version, unit == null ? null : unit.Id,
                unit == null ? null : unit.Version, unit != null && unit.Active)).ToArrayAsync(ct);
        if (client.HasValue && !clients.Any(row => row.Unit == client && row.Active)) throw new InvalidData("Escolha um cliente ativo desta filial.");
        var places = Names(lines.Select(row => row.Place), 150);
        var rooms = Names(lines.Select(row => row.Room), 150);
        var models = Names(lines.Select(row => row.Model), 150);
        var codes = Names(lines.Select(row => row.Code?.ToUpperInvariant()), 150);
        var placeMatches = await Local(db.ClimatePlaces).AsNoTracking().Where(row => places.Contains(row.Name)).ToArrayAsync(ct);
        var roomMatches = await Local(db.ClimateRooms).AsNoTracking().Where(row => rooms.Contains(row.Name)).ToArrayAsync(ct);
        var modelMatches = await Local(db.ClimateModels).AsNoTracking().Where(row => models.Contains(row.Name)).ToArrayAsync(ct);
        var manufacturers = Names(lines.Select(row => row.Manufacturer), 120);
        var kinds = Names(lines.Select(row => row.Kind), ClimateAssets.EquipmentTypeNameLimit);
        var references = await Local(db.ClimateReferences).AsNoTracking().Where(row =>
            row.Category == ClimateReference.Manufacturer && manufacturers.Contains(row.Name)
            || row.Category == ClimateReference.EquipmentType && kinds.Contains(row.Name)).ToArrayAsync(ct);
        var equipment = await (from item in Local(db.Catalog).AsNoTracking()
            join asset in Local(db.ClimateEquipment).AsNoTracking() on item.Id equals asset.Id into matches
            from asset in matches.DefaultIfEmpty()
            where codes.Contains(item.Code)
            select new EquipmentCandidate(item, asset)).ToArrayAsync(ct);
        return new(clients, placeMatches, roomMatches, modelMatches, references, equipment, client, fixedPlace, fixedRoom);
    }

    private Reference Client(Snapshot scope, ClimateImportLine line, Dictionary<string, Reference> draft)
    {
        if (!Empty(line.Document) && !ClimatePermissions.CanReadClients(access.Unit))
            throw new InvalidData("Escolha um cliente ativo da filial pelo nome ou pelo cadastro selecionado.");
        var document = CompanyService.TaxId(line.Document);
        var name = CompanyService.Text(line.Client, "Cliente", 150, !scope.Client.HasValue && document is null);
        var known = scope.Client.HasValue ? scope.Clients.Single(row => row.Unit == scope.Client) : Match(scope.Clients
            .Where(row => document is not null ? row.TaxId == document : Same(row.Name, name)), "Há mais de um cliente com esse nome. Informe o documento.");
        if (known is not null)
        {
            SameOrBlank(name, known.Name, "O nome informado diverge do cliente identificado.");
            if (document is not null && document != known.TaxId) throw new InvalidData("O documento informado diverge do cliente selecionado.");
            if (known.Unit.HasValue && !known.Active) throw new InvalidData("Restaure o cliente arquivado na filial antes de importar.");
            if (known.Unit is Guid unit)
                return new("cliente/" + unit, unit, known.UnitVersion!.Value, known.Name, Keep, new() { Version = known.Version });
            name = known.Name;
            document = known.TaxId;
        }
        if (name.Length == 0) throw new InvalidData("Informe o nome do cliente a cadastrar.");
        if (!ClimatePermissions.CanManageClients(access.Unit))
            throw new InvalidData("Escolha um cliente da filial. Para cadastrar ou vincular clientes, solicite a permissão de gestão de clientes.");
        var key = "cliente/" + (document ?? Key(name));
        if (draft.TryGetValue(key, out var repeated))
        {
            SameOrBlank(name, repeated.Label, "Há nomes diferentes para o mesmo documento no envio.");
            return repeated;
        }
        var address = CompanyService.Text(line.Address, "Endereço para o vínculo do cliente", 250);
        var contact = CompanyService.Text(line.Contact, "Contato", 150, false);
        return Remember(draft, new(key, null, known?.Version ?? 0, name, known is null ? Create : Link, Customer: new(name, document, address, contact, "")));
    }

    private static Reference? Place(Snapshot scope, ClimateImportLine line, Reference client, Dictionary<string, Reference> draft)
    {
        var name = CompanyService.Text(line.Place, "Nome do local", 150, false);
        if (scope.Place is null && name.Length == 0)
        {
            if (!Empty(line.Room) || !Empty(line.Code) || !Empty(line.Use) || !Empty(line.Area) || !Empty(line.AccessNotes))
                throw new InvalidData("Informe o local do ambiente ou equipamento.");
            return null;
        }
        var row = scope.Place ?? Match(scope.Places.Where(row => row.ClientUnitId == client.Id && Same(row.Name, name)),
            "Há mais de um local com esse nome. Abra a importação a partir do local.");
        var address = CompanyService.Text(line.Address, "Endereço", 300, row is null);
        var contact = CompanyService.Text(line.Contact, "Responsável no local", 150, false);
        var notes = CompanyService.Text(line.AccessNotes, "Dados de acesso", 1000, false);
        if (row is not null)
        {
            if (!row.Active) throw new InvalidData("Restaure o local arquivado antes de importar.");
            SameOrBlank(name, row.Name, "O local informado difere do selecionado.");
            SameOrBlank(address, row.Address, "O endereço diverge do local cadastrado. Confira a ficha individual.");
            SameOrBlank(contact, row.Contact, "O responsável diverge do local cadastrado. Confira a ficha individual.");
            SameOrBlank(notes, row.AccessNotes, "Os dados de acesso divergem do local cadastrado.");
            return new("local/" + row.Id, row.Id, row.Version, row.Name, Keep);
        }
        return Remember(draft, new("local/" + client.Key + "/" + Key(name), null, 0, name, Create, new()
        { Name = name, Address = address, Contact = contact, Notes = notes }));
    }

    private static Reference? Room(Snapshot scope, ClimateImportLine line, Reference? place, Dictionary<string, Reference> draft)
    {
        var name = CompanyService.Text(line.Room, "Nome do ambiente", 150, false);
        if (scope.Room is null && name.Length == 0)
        {
            if (!Empty(line.Code) || !Empty(line.Use) || !Empty(line.Area) || !Empty(line.Occupants) || !Empty(line.RoomNotes))
                throw new InvalidData("Informe o ambiente do equipamento ou dos dados do PMOC.");
            return null;
        }
        if (place is null) throw new InvalidData("Informe o local do ambiente.");
        var row = scope.Room ?? Match(scope.Rooms.Where(row => row.PlaceId == place.Id && Same(row.Name, name)),
            "Há mais de um ambiente com esse nome. Abra a importação a partir do ambiente.");
        var use = Option(line.Use, ClimateAssets.RoomUses, "Uso do ambiente", row is null);
        var area = ReadArea(line.Area);
        var occupants = Number(line.Occupants, "Ocupação", 0, 1_000_000);
        var notes = CompanyService.Text(line.RoomNotes, "Dados do PMOC", 1000, false);
        if (row is not null)
        {
            if (!row.Active) throw new InvalidData("Restaure o ambiente arquivado antes de importar.");
            SameOrBlank(name, row.Name, "O ambiente informado difere do selecionado.");
            SameOrBlank(use, row.Usage, "O uso diverge do ambiente cadastrado.");
            SameOrBlank(notes, row.PmocNotes, "Os dados do PMOC divergem do ambiente cadastrado.");
            if (area.HasValue && area != row.Area || occupants.HasValue && occupants != row.Occupants)
                throw new InvalidData("Área ou ocupação diverge do ambiente cadastrado.");
            return new("ambiente/" + row.Id, row.Id, row.Version, row.Name, Keep);
        }
        return Remember(draft, new("ambiente/" + place.Key + "/" + Key(name), null, 0, name, Create, new()
        { Name = name, Kind = use, Area = area, Occupants = occupants, Notes = notes }));
    }

    private static Reference? Model(Snapshot scope, ClimateImportLine line, Dictionary<string, Reference> draft)
    {
        if (Empty(line.Code) && Empty(line.Model) && Empty(line.Manufacturer) && Empty(line.Kind) && Empty(line.Capacity) && Empty(line.Refrigerant)) return null;
        var manufacturer = CompanyService.Text(line.Manufacturer, "Fabricante", 120);
        var name = CompanyService.Text(line.Model, "Modelo", 150);
        var label = manufacturer + " · " + name;
        var row = Match(scope.Models.Where(row => Same(row.Name, name) && Same(row.Manufacturer, manufacturer)),
            "Há mais de um modelo com esse fabricante e nome. Confira o catálogo de modelos.");
        var manufacturerReference = scope.References.FirstOrDefault(item => item.Category == ClimateReference.Manufacturer && Same(item.Name, manufacturer));
        var typeReference = scope.References.FirstOrDefault(item => item.Category == ClimateReference.EquipmentType && Same(item.Name, line.Kind ?? ""));
        if (manufacturerReference is { Active: false } || typeReference is { Active: false })
            throw new InvalidData("Restaure o fabricante ou o tipo arquivado antes de importar.");
        var kind = typeReference?.Name ?? Option(line.Kind, ClimateReference.DefaultTypes, "Tipo do modelo", row is null);
        var capacity = Capacity(line.Capacity);
        var refrigerant = CompanyService.Text(line.Refrigerant, "Refrigerante", 50, false);
        if (row is not null)
        {
            if (!row.Active) throw new InvalidData("Restaure o modelo arquivado antes de importar.");
            SameOrBlank(kind, row.Kind, "O tipo informado diverge do modelo cadastrado.");
            return new("modelo/" + row.Id, row.Id, row.Version, label, Keep, new() { Capacity = row.Capacity, Refrigerant = row.Refrigerant });
        }
        return Remember(draft, new("modelo/" + Key(manufacturer) + "/" + Key(name), null, 0, label, Create, new()
        {
            Name = name, Manufacturer = manufacturerReference?.Name ?? manufacturer, ManufacturerId = manufacturerReference?.Id,
            EquipmentTypeId = typeReference?.Id, Kind = kind, Capacity = capacity, Refrigerant = refrigerant
        }));
    }

    private static Reference? Equipment(Snapshot scope, ClimateImportLine line, Reference? room, Reference? model, Dictionary<string, Reference> draft)
    {
        if (Empty(line.Code) && Empty(line.Serial) && Empty(line.Installation) && Empty(line.EquipmentNotes)) return null;
        if (room is null || model is null) throw new InvalidData("Informe o ambiente e o modelo do equipamento.");
        var code = CompanyService.Text(line.Code, "Código do equipamento", 150).ToUpperInvariant();
        var serial = CompanyService.Text(line.Serial, "Série ou patrimônio", 100).ToUpperInvariant();
        var capacity = Capacity(line.Capacity) ?? model.Input?.Capacity;
        if (!capacity.HasValue) throw new InvalidData("Informe a capacidade do equipamento em BTU/h.");
        var fluid = CompanyService.Text(line.Refrigerant, "Refrigerante", 50, false);
        if (fluid.Length == 0) fluid = model.Input?.Refrigerant ?? "";
        var installed = ImportSheet.Date(line.Installation?.Trim() ?? "", false, false);
        if (!Empty(line.Installation) && (installed is null || installed.Value.Year < 1000 || installed > WorkshopPayables.Today))
            throw new InvalidData("Informe a instalação com data válida até hoje.");
        var notes = CompanyService.Text(line.EquipmentNotes, "Observações do equipamento", 300, false);
        var known = Match(scope.Equipment.Where(item => Same(item.Item.Code, code)), "O código é ambíguo no cadastro.");
        if (known is not null)
        {
            if (!known.Item.Active) throw new InvalidData("Restaure o equipamento arquivado antes de importar.");
            if (known.Asset is { } registered)
            {
                if (registered.RoomId != room.Id || registered.ModelId != model.Id || !Same(serial, registered.Serial) ||
                    capacity != registered.Capacity || !Same(fluid, registered.Refrigerant) ||
                    installed.HasValue && installed != registered.InstalledOn || notes.Length > 0 && !Same(notes, known.Item.Detail))
                    throw new InvalidData("O código já tem dados diferentes. Confira a ficha do equipamento antes de importar.");
                return new("equipamento/" + known.Item.Id, known.Item.Id, known.Item.Version, known.Item.Code, Keep);
            }
            if (notes.Length == 0) notes = known.Item.Detail;
        }
        return Remember(draft, new("equipamento/" + Key(code), known?.Item.Id, known?.Item.Version ?? 0, code,
            known is null ? Create : Link, new() { Code = code, Serial = serial, Capacity = capacity, Refrigerant = fluid, InstalledOn = installed, Notes = notes }));
    }

    private static Reference Remember(Dictionary<string, Reference> draft, Reference row)
    {
        if (!draft.TryGetValue(row.Key, out var previous)) { draft.Add(row.Key, row); return row; }
        if (previous != row) throw new InvalidData("O envio traz dados diferentes para o mesmo cadastro. Padronize as linhas.");
        return previous;
    }
    private static T? Match<T>(IEnumerable<T> rows, string message) where T : class
    {
        var values = rows.Take(2).ToArray();
        return values.Length > 1 ? throw new InvalidData(message) : values.FirstOrDefault();
    }
    private static string[] Names(IEnumerable<string?> values, int maximum) => values.Select(value => value?.Trim() ?? "")
        .Where(value => value.Length > 0 && value.Length <= maximum).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    private static bool Empty(string? value) => string.IsNullOrWhiteSpace(value);
    private static string Key(string value) => ImportSheet.Key(value);
    private static bool Same(string left, string right) => Key(left) == Key(right);
    private static void SameOrBlank(string supplied, string current, string message)
    {
        if (supplied.Length > 0 && !Same(supplied, current)) throw new InvalidData(message);
    }
    private static string Option(string? input, IReadOnlyList<string> options, string label, bool required)
    {
        if (Empty(input) && !required) return "";
        return options.FirstOrDefault(value => Same(value, input ?? "")) ?? throw new InvalidData($"Confira {label.ToLowerInvariant()} no cadastro.");
    }
    private static int? Number(string? input, string label, int min, int max)
    {
        if (Empty(input)) return null;
        if (!int.TryParse(input!.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < min || number > max)
            throw new InvalidData($"{label}: informe um número inteiro de {min} a {max}.");
        return number;
    }
    private static int? Capacity(string? input)
    {
        if (Empty(input)) return null;
        var value = Regex.Replace(input!.Trim(), @"\s*BTU(?:\s*/\s*h)?\.?$", "", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)).Trim();
        if (value.EndsWith(" mil", StringComparison.OrdinalIgnoreCase) && Number(value[..^4], "Capacidade", 1, 10_000) is int thousands)
            return thousands * 1000;
        if (Regex.IsMatch(value, @"^\d{1,3}([., ]\d{3})+$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            value = string.Concat(value.Where(char.IsAsciiDigit));
        return Number(value, "Capacidade em BTU/h", 1, 10_000_000);
    }
    private static decimal? ReadArea(string? input)
    {
        if (Empty(input)) return null;
        var value = input!.Replace(',', '.').Trim();
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var area)
            || area is <= 0 or > 99999999.99m || area != decimal.Round(area, 2))
            throw new InvalidData("Informe a área positiva em m², com até duas casas decimais.");
        return area;
    }
}
