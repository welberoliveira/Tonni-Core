using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateInput
{
    public Guid? ParentId { get; init; }
    public Guid? PlaceId { get; init; }
    public Guid? ModelId { get; init; }
    public Guid? ManufacturerId { get; init; }
    public Guid? EquipmentTypeId { get; init; }
    public bool? Active { get; init; }
    public ClimateEquipmentTypeSettings? TypeSettings { get; init; }
    public string? Name { get; init; }
    public string? Address { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public ClimatePlaceProfile? Place { get; init; }
    public string? Contact { get; init; }
    public string? Kind { get; init; }
    public decimal? Area { get; init; }
    public int? Occupants { get; init; }
    public ClimateRoomProfile? Room { get; init; }
    public ClimateEquipmentProfile? Equipment { get; init; }
    public string? Manufacturer { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ModelCode { get; init; }
    public string? Code { get; init; }
    public string? Serial { get; init; }
    public int? Capacity { get; init; }
    public string? Refrigerant { get; init; }
    public DateOnly? InstalledOn { get; init; }
    public string? Notes { get; init; }
    public int Version { get; init; }
}

public sealed record ClimateRow
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string Context { get; init; } = "";
    public Guid? ClientUnitId { get; init; }
    public string? PlaceName { get; init; }
    public string? RoomName { get; init; }
    public string? ClientName { get; init; }
    public bool Active { get; init; }
    public bool Favorite { get; init; }
    public ClimateInput Form { get; init; } = new();
}
public sealed record ClimateChoice(Guid Id, string Label, int? Capacity = null, string? Refrigerant = null)
{
    public string? Manufacturer { get; init; }
    public string? EquipmentType { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? PlaceId { get; init; }
    public bool Favorite { get; init; }
}
public sealed record ClimateOrderLink(Guid Id, string Number, string Title, DateTimeOffset? Closed);
public sealed record ClimateEquipmentSnapshot(Guid EquipmentId, Guid ClientUnitId, string Client, Guid PlaceId, string Place, string Address,
    string LocalContact, Guid RoomId, string Room, string Usage, decimal? Area, int? Occupants, string PmocNotes, string Code, string Serial,
    string Model, string Manufacturer, string Kind, int? Capacity, string Refrigerant, DateOnly? InstalledOn)
{
    public decimal? MinimumTemperature { get; init; }
    public decimal? MaximumTemperature { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ModelCode { get; init; }
}

public sealed partial class ClimateAssets(TonniDb db, Access access, AccessService audit, Product product)
{
    public static IReadOnlyList<string> RoomUses { get; } = ["Clínica", "Escritório", "Loja", "Farmácia", "Açougue", "Restaurante",
        "Consultório", "Sala de cirurgia", "Academia", "Armazenagem", "Serviços", "Outro"];
    public const int ModelCodeLimit = 64;
    public static IReadOnlyList<string> Resources { get; } = ["locais", "ambientes", "modelos-equipamentos", "equipamentos", Manufacturers, EquipmentTypes];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord => rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public void Require(string? resource = null, bool manage = false)
    {
        if (product.Slug != "climatizacao" || (resource is not null && !Resources.Contains(resource))) throw new MissingRecord();
        ClimatePermissions.RequireAssets(access.Unit, manage);
    }

    private IQueryable<ClimateRow> Rows(string resource) => resource switch
    {
        "locais" => from place in Local(db.ClimatePlaces).AsNoTracking()
                    join link in Local(db.ClientUnits) on place.ClientUnitId equals link.Id
                    join client in db.Clients on link.ClientId equals client.Id
                    select new ClimateRow { Id = place.Id, Name = place.Name, Context = client.Name, Active = place.Active, Form = new ClimateInput
                        { ParentId = place.ClientUnitId, Name = place.Name, Address = place.Address, Contact = place.Contact,
                            City = place.City, State = place.State, Notes = place.AccessNotes, Version = place.Version, Active = place.Active,
                            Place = new ClimatePlaceProfile { PostalCode = place.PostalCode, Street = place.Street, Number = place.Number,
                                Complement = place.Complement, District = place.District, Phone = place.Phone, PreventiveMode = place.PreventiveMode,
                                Observation = place.Observation } } },
        "ambientes" => from room in Local(db.ClimateRooms).AsNoTracking()
                       join location in Local(db.ClimatePlaces) on room.PlaceId equals (Guid?)location.Id into locations
                       from place in locations.DefaultIfEmpty()
                       join unit in Local(db.ClientUnits) on place.ClientUnitId equals unit.Id into units
                       from link in units.DefaultIfEmpty()
                       join companyClient in db.Clients on link.ClientId equals companyClient.Id into clients
                       from client in clients.DefaultIfEmpty()
                       where room.PlaceId == null || place != null && link != null && client != null
                       select new ClimateRow { Id = room.Id, Name = room.Name, Context = place == null ? "Sem local" : client!.Name + " · " + place.Name,
                           Active = room.Active, ClientUnitId = place == null ? null : place.ClientUnitId, PlaceName = place == null ? null : place.Name,
                           Form = new ClimateInput { ParentId = room.PlaceId, Name = room.Name, Kind = room.Usage, Area = room.Area,
                               Occupants = room.Occupants, Notes = room.PmocNotes, Version = room.Version, Active = room.Active,
                               Room = new ClimateRoomProfile { Type = room.RoomType, FixedOccupants = room.FixedOccupants, FloatingOccupants = room.FloatingOccupants,
                                   OutsideAir = room.OutsideAir, TargetTemperature = room.TargetTemperature, MinimumTemperature = room.MinimumTemperature,
                                   MaximumTemperature = room.MaximumTemperature, TargetHumidity = room.TargetHumidity } } },
        "modelos-equipamentos" => ModelRows(Local(db.ClimateModels).AsNoTracking()),
        Manufacturers or EquipmentTypes => References(resource).AsNoTracking().Select(row => new ClimateRow { Id = row.Id,
            Name = row.Name, Active = row.Active, Form = new ClimateInput
            {
                Name = row.Name, Notes = row.Notes, Version = row.Version, Active = row.Active,
                TypeSettings = row.Category == ClimateReference.EquipmentType
                    ? new(row.IncludesInPmoc, row.AutomaticallySuggestPlan, row.SuggestedMaintenancePlanId) : null
            } }),
        _ => EquipmentRows()
    };

    public async Task<IReadOnlyList<ClimateRow>> ListAsync(string resource, string? search, bool archived, Guid? parent, int page, CancellationToken ct,
        string? referenceStatus = null, int? referenceSize = null, Guid? roomClient = null, string? roomType = null)
    {
        if (resource == EquipmentPath)
            return (await EquipmentPageAsync(search, parent, roomClient, referenceStatus ?? (archived ? "Inativos" : "Ativos"),
                referenceSize, page, ct, clampPage: false)).Rows;
        if (resource == "ambientes")
            return (await RoomPageAsync(search, parent, roomClient, roomType, referenceStatus ?? (archived ? "Inativos" : "Ativos"),
                referenceSize, page, ct, clampPage: false)).Rows;
        if (resource == "locais")
            return (await LocationPageAsync(search, parent, referenceStatus ?? (archived ? "Inativos" : "Ativos"),
                referenceSize, page, ct, clampPage: false)).Rows;
        if (resource == "modelos-equipamentos")
            return (await ModelsPageAsync(new(Search: search, Reference: parent, Status: referenceStatus ?? (archived ? "Arquivados" : "Ativos"),
                Size: referenceSize, Page: page), ct, clampPage: false)).Rows;
        Require(resource);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var size = referenceSize ?? 25;
        if (!ReferencePageSizes.Contains(size) || referenceStatus is not null && !ReferenceStatuses.Contains(referenceStatus))
            throw new InvalidData("Confira a situação e a quantidade de registros por página.");
        var rows = Rows(resource);
        if (referenceStatus != "Todos")
        {
            var inactive = referenceStatus is null ? archived : referenceStatus == "Arquivados";
            rows = rows.Where(row => row.Active != inactive);
        }
        if (term.Length > 0) rows = rows.Where(row => row.Name.Contains(term));
        return await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size).ToListAsync(ct);
    }

    public async Task<ClimateRow> GetAsync(string resource, Guid id, CancellationToken ct)
    {
        Require(resource);
        var rows = resource == EquipmentPath ? EquipmentRows(includeEstimate: true) : Rows(resource);
        var record = await rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (record.Form.Equipment?.ReplacementEstimate is not null)
        {
            audit.Log(id, "clima.equipamento.consultar_reposicao");
            await db.SaveChangesAsync(ct);
        }
        return record;
    }

    public async Task<(byte[] Content, string Name)> EquipmentPdfAsync(Guid id, CancellationToken ct)
    {
        Require(EquipmentPath);
        var equipment = await Rows(EquipmentPath).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var form = equipment.Form;
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", "", equipment.Name,
            $"Identificação: {form.Code}", $"Situação: {(equipment.Active ? "Ativo" : "Inativo")}",
            $"Cliente: {equipment.ClientName}", $"Local: {equipment.PlaceName}", $"Ambiente: {equipment.RoomName}",
            $"Tipo: {form.Kind}", $"Fabricante: {form.Manufacturer}", EquipmentSpecification(form.Capacity, form.Equipment?.MinimumTemperature, form.Equipment?.MaximumTemperature) };
        if (form.ModelCode is not null) lines.Add($"Código do modelo: {form.ModelCode}");
        if (!string.IsNullOrWhiteSpace(form.Serial)) lines.Add($"Número de série: {form.Serial}");
        if (!string.IsNullOrWhiteSpace(form.Refrigerant)) lines.Add($"Fluido refrigerante: {form.Refrigerant}");
        if (form.InstalledOn.HasValue) lines.Add($"Instalação: {form.InstalledOn:dd/MM/yyyy}");
        if (!string.IsNullOrWhiteSpace(form.Notes)) lines.Add($"Observações: {form.Notes}");
        if (form.Equipment?.AdditionalFields is { Count: > 0 } fields)
        {
            lines.Add("Dados técnicos adicionais");
            lines.AddRange(fields.Select(field => $"{field.Name}: {field.Value}"));
        }
        var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, Company, ct);
        audit.Log(id, "clima.equipamento_exportar_ficha");
        await db.SaveChangesAsync(ct);
        return (PdfReport.Create("Ficha de equipamento", lines, brand: identity.Brand), "ficha-equipamento.pdf");
    }

    public async Task<IReadOnlyList<ClimateRow>> LabelsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        Require();
        if (ids.Count is < 1 or > 25 || ids.Contains(Guid.Empty))
            throw new InvalidData("Selecione de 1 a 25 equipamentos para etiquetar.");
        var rows = await Rows("equipamentos").Where(row => row.Active && ids.Contains(row.Id))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(ct);
        if (rows.Count != ids.Count) throw new MissingRecord();
        foreach (var row in rows) audit.Log(row.Id, "clima.etiqueta_gerar");
        await db.SaveChangesAsync(ct);
        return rows;
    }

    public async Task<Guid> ResolveLabelAsync(Guid? id, string? code, CancellationToken ct)
    {
        Require();
        var rows = Rows("equipamentos");
        if (id.HasValue) rows = rows.Where(row => row.Id == id);
        else
        {
            var normalized = CompanyService.Text(code, "Código do equipamento", 150).ToUpperInvariant();
            rows = rows.Where(row => row.Form.Code == normalized);
        }
        var found = await rows.Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(found, "clima.etiqueta_consultar");
        await db.SaveChangesAsync(ct);
        return found;
    }

    public async Task<IReadOnlyList<ClimateChoice>> ParentsAsync(string resource, CancellationToken ct)
    {
        Require(resource);
        return resource switch
        {
            "locais" => await LocationClientsAsync(ct, activeOnly: true),
            "ambientes" => await RoomPlacesAsync(ct, activeOnly: true),
            EquipmentPath => await EquipmentRoomsAsync(ct, activeOnly: true),
            _ => []
        };
    }

    public async Task<IReadOnlyList<ClimateChoice>> ModelsAsync(CancellationToken ct)
    {
        Require();
        return await ModelChoices(Local(db.ClimateModels).AsNoTracking().Where(row => row.Active)
            .OrderBy(row => row.Manufacturer).ThenBy(row => row.Name)).ToListAsync(ct);
    }

    private IQueryable<ClimateChoice> ModelChoices(IQueryable<ClimateModel> models)
    {
        var favorites = MyModelFavorites();
        return models.Select(row => new ClimateChoice(row.Id,
            row.Manufacturer + " · " + row.Name + (row.ModelCode == null ? "" : " · " + row.ModelCode), row.Capacity, row.Refrigerant)
        {
            Manufacturer = row.Manufacturer, EquipmentType = row.Kind,
            Favorite = favorites.Any(favorite => favorite.ModelId == row.Id)
        });
    }

    public Task<Guid> SaveAsync(string resource, Guid? id, ClimateInput input, CancellationToken ct) => SaveAsync(resource, id, input, false, ct);

    internal Task<Guid> SaveInitialEquipmentAsync(ClimateInput input, CancellationToken ct, bool allowUnknownCapacity = false) =>
        SaveAsync(EquipmentPath, null, input, true, ct, allowUnknownCapacity);

    private async Task<Guid> SaveAsync(string resource, Guid? id, ClimateInput input, bool automaticPatrimony, CancellationToken ct, bool allowUnknownCapacity = false)
    {
        Require(resource, manage: true);
        var allocateTag = resource == EquipmentPath && !id.HasValue && string.IsNullOrWhiteSpace(input.Code);
        var resolveGeneralRoom = resource == EquipmentPath && !input.ParentId.HasValue && input.PlaceId.HasValue;
        await using var transaction = (resource is "ambientes" or "modelos-equipamentos" || IsModelReference(resource) || allocateTag || resolveGeneralRoom) && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var saved = resource switch
        {
            "locais" => await SavePlaceAsync(id, input, ct),
            "ambientes" => await SaveRoomAsync(id, input, ct),
            "modelos-equipamentos" => await SaveModelAsync(id, input, ct),
            Manufacturers or EquipmentTypes => await SaveReferenceAsync(resource, id, input, ct),
            _ => await SaveEquipmentAsync(id, input, automaticPatrimony, ct, allowUnknownCapacity)
        };
        audit.Log(saved, id.HasValue ? "clima.editar." + resource : "clima.criar." + resource);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return saved;
    }

    private async Task<Guid> SavePlaceAsync(Guid? id, ClimateInput input, CancellationToken ct)
    {
        if (input.ParentId is not Guid client) throw new InvalidData("Escolha um cliente ativo da filial.");
        var row = id is Guid key ? await Local(db.ClimatePlaces).SingleOrDefaultAsync(item => item.Id == key, ct) ?? throw new MissingRecord()
            : new ClimatePlace { CompanyId = Company, BranchId = Branch, ClientUnitId = client };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (row.ClientUnitId != client) throw new InvalidData("O cliente é definido ao cadastrar o local.");
        var active = input.Active ?? row.Active;
        if ((!id.HasValue || active) && !await DbScope.ActiveClientAsync(db, Company, Branch, client, ct))
            throw new InvalidData("Escolha um cliente ativo da filial.");
        if (row.Active && !active && id.HasValue) await RequirePlaceCanArchiveAsync(row.Id, ct);

        var name = CompanyService.Text(input.Name, "Nome do local", 150);
        if (await Local(db.ClimatePlaces).AnyAsync(item => item.ClientUnitId == client && item.Name == name && item.Id != row.Id, ct))
            throw new InvalidData("Já existe um local com esse nome neste cliente.");
        var address = CompanyService.Text(input.Address, "Endereço local", 300, false);
        var city = input.City is null ? row.City : CompanyService.Text(input.City, "Município", CityLimit, false);
        var state = input.State is null ? row.State : CompanyService.Text(input.State, "UF", 2, false).ToUpperInvariant();
        if (state is { Length: > 0 } && !BrazilianStates.Codes.Contains(state)) throw new InvalidData("Selecione uma UF válida.");
        var contact = CompanyService.Text(input.Contact, "Responsável no local", 150, false);
        var notes = CompanyService.Text(input.Notes, "Dados de acesso", 1000, false);
        if (input.Place is { } profile)
        {
            var details = ClimatePlaceProfile.Normalize(profile);
            row.PostalCode = details.PostalCode;
            row.Street = details.Street;
            row.Number = details.Number;
            row.Complement = details.Complement;
            row.District = details.District;
            row.Phone = details.Phone;
            row.PreventiveMode = details.PreventiveMode;
            row.Observation = details.Observation;
            if (details.HasAddress) address = details.AddressText(city, state);
        }
        if (id.HasValue)
        {
            row.Version++;
            if (row.Active != active) audit.Log(row.Id, (active ? "clima.restaurar." : "clima.arquivar.") + "locais");
        }
        else db.ClimatePlaces.Add(row);
        row.Name = name;
        row.Address = address;
        row.City = EmptyToNull(city);
        row.State = EmptyToNull(state);
        row.Contact = contact;
        row.AccessNotes = notes;
        row.Active = active;
        return row.Id;
    }

    private async Task<Guid> SaveRoomAsync(Guid? id, ClimateInput input, CancellationToken ct)
    {
        var row = id is Guid key ? await Local(db.ClimateRooms).SingleOrDefaultAsync(item => item.Id == key, ct) ?? throw new MissingRecord()
            : new ClimateRoom { CompanyId = Company, BranchId = Branch };
        if (id.HasValue)
        {
            Check(row.Active, row.Version, input.Version);
            if (row.PlaceId.HasValue && row.PlaceId != input.ParentId) throw new InvalidData("O local já foi definido para este ambiente.");
        }
        if (input.ParentId.HasValue) await ActivePlaceAsync(input.ParentId, ct);
        if (!RoomUses.Contains(input.Kind)) throw new InvalidData("Selecione o uso do ambiente.");
        if (input.Area is decimal area && (area is <= 0 or > 99999999.99m || area != decimal.Round(area, 2)) || input.Occupants is < 0 or > 1000000)
            throw new InvalidData("Confira a área positiva e a ocupação simultânea.");
        var name = CompanyService.Text(input.Name, "Nome do ambiente", 150);
        if (await Local(db.ClimateRooms).AnyAsync(item => item.PlaceId == input.ParentId && item.Name == name && item.Id != row.Id, ct))
            throw new ConcurrentEdit(input.ParentId.HasValue ? "Já existe um ambiente com esse nome neste local."
                : "Já existe um ambiente sem local com esse nome nesta filial.");

        var active = input.Active ?? row.Active;
        if (id.HasValue && row.Active && !active) await ValidateRoomStatusAsync([row], false, ct);
        var notes = CompanyService.Text(input.Notes, "Dados do PMOC", 1000, false);
        if (input.Room is { } profile) SaveRoomProfile(row, profile);
        if (id.HasValue) row.Version++;
        else db.ClimateRooms.Add(row);
        row.PlaceId = input.ParentId;
        row.Active = active;
        row.Name = name;
        row.Usage = input.Kind!;
        row.Area = input.Area;
        row.Occupants = row.FixedOccupants.HasValue || row.FloatingOccupants.HasValue
            ? (row.FixedOccupants ?? 0) + (row.FloatingOccupants ?? 0) : input.Occupants;
        row.PmocNotes = notes;
        return row.Id;
    }

    private async Task<Guid> SaveModelAsync(Guid? id, ClimateInput input, CancellationToken ct)
    {
        if (input.Capacity is <= 0 or > 10000000)
            throw new InvalidData("Confira a capacidade do modelo.");
        var row = id is Guid key ? await Local(db.ClimateModels).SingleOrDefaultAsync(item => item.Id == key, ct) ?? throw new MissingRecord()
            : new ClimateModel { CompanyId = Company, BranchId = Branch };
        if (id.HasValue) Check(row.Active, row.Version, input.Version);
        var name = CompanyService.Text(input.Name, "Nome comercial do modelo", 150);
        var modelCode = input.ModelCode is null ? row.ModelCode
            : AppearanceService.SingleLine(input.ModelCode, "Código do modelo", ModelCodeLimit, required: false);
        if (modelCode?.Length == 0) modelCode = null;
        var refrigerant = CompanyService.Text(input.Refrigerant, "Refrigerante", 50, false);
        var notes = CompanyService.Text(input.Notes, "Dados técnicos", 1000, false);
        var manufacturer = await ResolveReferenceAsync(Manufacturers, input.ManufacturerId, input.Manufacturer, ct);
        var type = await ResolveReferenceAsync(EquipmentTypes, input.EquipmentTypeId, input.Kind, ct);
        if (await Local(db.ClimateModels).AnyAsync(item => item.Id != row.Id && item.Manufacturer == manufacturer.Name && item.Name == name, ct))
            throw new ConcurrentEdit("Já existe um modelo com esse nome para o fabricante na filial.");
        if (modelCode is not null && await Local(db.ClimateModels).AnyAsync(item => item.Id != row.Id
            && item.ManufacturerId == manufacturer.Id && item.ModelCode == modelCode, ct))
            throw new ConcurrentEdit("Já existe um modelo com esse código para o fabricante na filial.");
        AddReferenceIfNew(manufacturer, Manufacturers);
        AddReferenceIfNew(type, EquipmentTypes);
        row.Name = name;
        row.ModelCode = modelCode;
        row.ManufacturerId = manufacturer.Id;
        row.Manufacturer = manufacturer.Name;
        row.EquipmentTypeId = type.Id;
        row.Kind = type.Name;
        row.Capacity = input.Capacity;
        row.Refrigerant = refrigerant;
        row.TechnicalNotes = notes;
        if (id.HasValue) row.Version++;
        else db.ClimateModels.Add(row);
        return row.Id;
    }

    private async Task<Guid> SaveEquipmentAsync(Guid? id, ClimateInput input, bool automaticPatrimony, CancellationToken ct, bool allowUnknownCapacity)
    {
        var rooms = Local(db.ClimateRooms).AsNoTracking();
        ClimateRoom? newRoom = null;
        ClimateRoom room;
        if (input.ParentId is Guid roomId)
        {
            room = await rooms.SingleOrDefaultAsync(row => row.Id == roomId && row.Active, ct)
                ?? throw new InvalidData("Escolha um ambiente ativo da filial.");
            if (room.PlaceId is not Guid linkedPlace) throw new InvalidData("Vincule o ambiente a um local ativo antes de cadastrar equipamentos.");
            if (input.PlaceId.HasValue && linkedPlace != input.PlaceId)
                throw new InvalidData("Escolha um ambiente do local selecionado.");
            await ActivePlaceAsync(linkedPlace, ct);
        }
        else
        {
            var place = await ActivePlaceAsync(input.PlaceId, ct);
            var general = await rooms.SingleOrDefaultAsync(row => row.PlaceId == place.Id && row.Name == "Geral", ct);
            if (general is { Active: false })
                throw new InvalidData("O ambiente Geral está arquivado neste local. Reative-o ou escolha outro ambiente.");
            room = general ?? (newRoom = new ClimateRoom
            {
                CompanyId = Company, BranchId = Branch, PlaceId = place.Id, Name = "Geral", Usage = "Outro"
            });
        }
        var model = await Local(db.ClimateModels).AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.ModelId && row.Active, ct)
            ?? throw new InvalidData("Escolha um modelo ativo da filial.");
        var equipment = id.HasValue ? await Local(db.ClimateEquipment).SingleOrDefaultAsync(row => row.Id == id, ct) : null;
        var profile = input.Equipment is null ? null : NormalizeEquipmentProfile(input.Equipment, input.InstalledOn);
        var minimum = profile is null ? equipment?.MinimumTemperature : profile.MinimumTemperature;
        var capacity = input.Capacity ?? (minimum is null ? model.Capacity : null);
        if (capacity is <= 0 or > 10000000 || (!allowUnknownCapacity && capacity is null && minimum is null))
            throw new InvalidData("Informe a capacidade do equipamento ou uma faixa de temperatura.");
        if (input.InstalledOn?.Year < 1000 || input.InstalledOn > WorkshopPayables.Today)
            throw new InvalidData("Informe uma data de instalação até hoje.");
        var notes = CompanyService.Text(input.Notes, "Observações", 300, false);
        var refrigerant = CompanyService.Text(input.Refrigerant, "Refrigerante", 50, false);
        var generated = !id.HasValue && string.IsNullOrWhiteSpace(input.Code) ? await NextEquipmentTagAsync(ct) : ((ushort Number, string Tag)?)null;
        var code = generated?.Tag ?? CompanyService.Text(input.Code, "Código do equipamento", 150).ToUpperInvariant();
        var serial = automaticPatrimony && string.IsNullOrWhiteSpace(input.Serial) && generated is { } tag
            ? tag.Tag : CompanyService.Text(input.Serial, "Série ou patrimônio", 100).ToUpperInvariant();
        var catalog = id.HasValue ? await Local(db.Catalog).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord()
            : new CatalogItem { CompanyId = Company, BranchId = Branch, Code = code };
        if (profile is null && equipment?.WarrantyUntil < input.InstalledOn)
            throw new InvalidData("Confira a data da garantia. Ela deve ser igual ou posterior à instalação informada.");
        if (id.HasValue)
        {
            Check(catalog.Active, catalog.Version, input.Version);
            if (!catalog.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) throw new InvalidData("Conserve o código original do equipamento.");
            if (equipment is not null && (equipment.RoomId != room.Id || equipment.ModelId != model.Id || equipment.Serial != serial)
                && await HasOpenOrderAsync(db, Company, Branch, equipment.Id, ct))
                throw new InvalidData("Conclua as ordens vinculadas antes de transferir, reclassificar ou trocar a identificação do equipamento.");
            if (equipment is not null && equipment.RoomId != room.Id)
                await ClimatePlans.RequireNoPlansAsync(db, Company, Branch, catalog.Id, ct);
            catalog.Version++;
        }
        else db.Catalog.Add(catalog);
        if (equipment is null)
        {
            equipment = new ClimateEquipment { Id = catalog.Id, CompanyId = Company, BranchId = Branch, TagNumber = generated?.Number };
            db.ClimateEquipment.Add(equipment);
        }
        catalog.Name = model.Name;
        catalog.Detail = notes;
        equipment.RoomId = room.Id;
        equipment.ModelId = model.Id;
        equipment.Serial = serial;
        equipment.Capacity = capacity;
        equipment.Refrigerant = refrigerant.Length == 0 ? model.Refrigerant : refrigerant;
        equipment.InstalledOn = input.InstalledOn;
        if (profile is not null) ApplyEquipmentProfile(equipment, profile);
        if (newRoom is not null)
        {
            db.ClimateRooms.Add(newRoom);
            audit.Log(newRoom.Id, "clima.criar.ambientes");
        }
        return catalog.Id;
    }

    public async Task<CatalogRow> LegacyAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Local(db.Catalog).AsNoTracking().Where(row => row.Id == id && row.Active && !Local(db.ClimateEquipment).Any(item => item.Id == row.Id))
            .Select(row => new CatalogRow { Id = row.Id, Code = row.Code, Name = row.Name, Detail = row.Detail, Active = row.Active, Version = row.Version })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public Task<bool> HasProfileAsync(Guid id, CancellationToken ct)
    {
        Require();
        return Local(db.ClimateEquipment).AsNoTracking().AnyAsync(row => row.Id == id, ct);
    }

    public async Task<IReadOnlyList<ClimateOrderLink>> RecentOrdersAsync(Guid equipmentId, CancellationToken ct)
    {
        Require();
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersRead);
        var user = access.User.Id;
        var admin = access.Unit.Administrator;
        var rows = await (from link in Local(db.ClimateOrderEquipment).AsNoTracking()
                          join order in Local(db.Orders).AsNoTracking() on link.OrderId equals order.Id
                          where link.EquipmentId == equipmentId && (admin || order.AssignedId == user)
                          orderby order.Created descending, order.Id
                          select new { order.Id, order.SequenceNumber, order.Title, order.Closed })
            .Take(25).ToListAsync(ct);
        return rows.Select(row => new ClimateOrderLink(row.Id, RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix), row.Title, row.Closed)).ToArray();
    }

    public async Task SetActiveAsync(string resource, Guid id, bool active, int version, CancellationToken ct)
    {
        Require(resource, manage: true);
        await LockAsync(ct);
        switch (resource)
        {
            case "locais":
                var place = await Local(db.ClimatePlaces).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
                if (active && !await DbScope.ActiveClientAsync(db, Company, Branch, place.ClientUnitId, ct))
                    throw new InvalidData("Restaure o cliente da filial primeiro.");
                if (place.Version != version) throw new ConcurrentEdit();
                if (!active && place.Active) await RequirePlaceCanArchiveAsync(id, ct);
                place.Active = active; place.Version++;
                break;
            case "ambientes":
                var room = await Local(db.ClimateRooms).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
                await ValidateRoomStatusAsync([room], active, ct);
                if (room.Version != version) throw new ConcurrentEdit();
                room.Active = active; room.Version++;
                break;
            case "modelos-equipamentos":
                var model = await Local(db.ClimateModels).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
                if (!active && await ActiveEquipment().AnyAsync(row => row.ModelId == id, ct)) throw new InvalidData("O modelo ainda tem equipamentos ativos.");
                if (model.Version != version) throw new ConcurrentEdit();
                if (active && await HasArchivedReferenceAsync(model, ct))
                    throw new InvalidData("Restaure o fabricante e o tipo do modelo primeiro.");
                model.Active = active; model.Version++;
                break;
            case Manufacturers:
            case EquipmentTypes:
                await SetReferenceActiveAsync(resource, id, active, version, ct);
                break;
            default:
                var asset = await Local(db.ClimateEquipment).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
                var catalog = await Local(db.Catalog).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
                if (catalog.Version != version) throw new ConcurrentEdit();
                if (!active && await HasOpenOrderAsync(db, Company, Branch, id, ct)) throw new InvalidData("Conclua as ordens vinculadas ao equipamento.");
                if (!active) await ClimatePlans.RequireNoPlansAsync(db, Company, Branch, id, ct);
                if (active && !await Local(db.ClimateModels).AnyAsync(row => row.Id == asset.ModelId && row.Active, ct))
                    throw new InvalidData("Restaure o modelo do equipamento primeiro.");
                if (active)
                {
                    var parent = await Local(db.ClimateRooms).AsNoTracking().SingleOrDefaultAsync(row => row.Id == asset.RoomId && row.Active, ct)
                        ?? throw new InvalidData("Restaure o ambiente do equipamento primeiro.");
                    await ActivePlaceAsync(parent.PlaceId, ct);
                }
                catalog.Active = active; catalog.Version++;
                break;
        }
        audit.Log(id, (active ? "clima.restaurar." : "clima.arquivar.") + resource);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<ClimateEquipment> ActiveEquipment() =>
        from equipment in Local(db.ClimateEquipment) join catalog in Local(db.Catalog) on equipment.Id equals catalog.Id
        where catalog.Active select equipment;

    private IQueryable<ClimatePlace> ActivePlaces() => Local(db.ClimatePlaces).AsNoTracking().Where(row => row.Active
        && Local(db.ClientUnits).Any(link => link.Id == row.ClientUnitId && link.Active));

    private async Task<ClimatePlace> ActivePlaceAsync(Guid? id, CancellationToken ct) =>
        await ActivePlaces().SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? throw new InvalidData("Escolha um local ativo com cliente ativo na filial.");

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static void Check(bool active, int version, int expected)
    {
        if (expected != version) throw new ConcurrentEdit();
        if (!active) throw new InvalidData("Restaure o registro antes de editar.");
    }

    public Task<ClimateEquipmentSnapshot> SnapshotAsync(Guid equipmentId, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        return FindSnapshotAsync(db, Company, Branch, equipmentId, ct);
    }

    internal static async Task<ClimateEquipmentSnapshot> FindSnapshotAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct) =>
        await (from equipment in db.ClimateEquipment.AsNoTracking()
            join catalog in db.Catalog.AsNoTracking() on equipment.Id equals catalog.Id
            join room in db.ClimateRooms.AsNoTracking() on equipment.RoomId equals room.Id
            join place in db.ClimatePlaces.AsNoTracking() on room.PlaceId equals place.Id
            join model in db.ClimateModels.AsNoTracking() on equipment.ModelId equals model.Id
            join link in db.ClientUnits.AsNoTracking() on place.ClientUnitId equals link.Id
            join client in db.Clients.AsNoTracking() on link.ClientId equals client.Id
            where equipment.Id == id && equipment.CompanyId == company && equipment.BranchId == branch
                && catalog.Active && room.Active && place.Active && model.Active && link.Active
            select new ClimateEquipmentSnapshot(equipment.Id, link.Id, client.Name, place.Id, place.Name, place.Address, place.Contact,
                room.Id, room.Name, room.Usage, room.Area, room.Occupants, room.PmocNotes, catalog.Code, equipment.Serial,
                model.Name, model.Manufacturer, model.Kind, equipment.Capacity, equipment.Refrigerant, equipment.InstalledOn)
            { MinimumTemperature = equipment.MinimumTemperature, MaximumTemperature = equipment.MaximumTemperature, ModelCode = model.ModelCode }).SingleOrDefaultAsync(ct)
        ?? throw new MissingRecord();

    public static Task<bool> HasOpenOrderAsync(TonniDb db, Guid company, Guid branch, Guid equipment, CancellationToken ct) =>
        (from link in db.ClimateOrderEquipment.AsNoTracking() join order in db.Orders.AsNoTracking() on link.OrderId equals order.Id
         where link.CompanyId == company && link.BranchId == branch && link.EquipmentId == equipment && order.Closed == null && !order.Archived select order.Id).AnyAsync(ct);

    public static async Task<ClimateEquipmentSnapshot?> OrderEquipmentAsync(TonniDb db, Guid company, Guid branch, Guid order, CancellationToken ct)
    {
        var json = await db.ClimateOrderEquipment.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order)
            .Select(row => row.Snapshot).SingleOrDefaultAsync(ct);
        return json is null ? null : JsonSerializer.Deserialize<ClimateEquipmentSnapshot>(json);
    }
}
