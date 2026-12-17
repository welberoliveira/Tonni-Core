using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateSitePmocData(string? Category, string? PropertyResponsible, string? PropertyRole, string? PropertyContact,
    string? TechnicalResponsible, string? ProfessionalRegistration, string? TechnicalReference, DateOnly StartsOn, DateOnly ValidUntil,
    string? EmergencyPlan, string? Notes, Guid[]? Equipment);
public sealed record ClimateSitePmocInput(Guid Operation, int Version, Guid Client, Guid Place, ClimateSitePmocData? Data);
public sealed record ClimateSitePmocChoice(Guid Id, string Label);
public sealed record ClimateSitePmocSite
{
    public Guid ClientId { get; init; }
    public Guid PlaceId { get; init; }
    public string Client { get; init; } = "";
    public string Place { get; init; } = "";
    public string Address { get; init; } = "";
    public string Contact { get; init; } = "";
}
public sealed record ClimateSitePmocAsset
{
    public Guid Id { get; init; }
    public Guid RoomId { get; init; }
    public string Code { get; init; } = "";
    public string Serial { get; init; } = "";
    public string Model { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ModelCode { get; init; }
    public string Manufacturer { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Room { get; init; } = "";
    public string Usage { get; init; } = "";
    public decimal? Area { get; init; }
    public int? Occupants { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ClimateRoomProfile? RoomProfile { get; init; }
    public int? Capacity { get; init; }
    public decimal? MinimumTemperature { get; init; }
    public decimal? MaximumTemperature { get; init; }
    public string Refrigerant { get; init; } = "";
    public string Notes { get; init; } = "";
}
public sealed record ClimateSitePmocListRow
{
    public Guid Id { get; init; }
    public Guid ClientId { get; init; }
    public Guid PlaceId { get; init; }
    public ushort Number { get; init; }
    public string Client { get; init; } = "";
    public string Place { get; init; } = "";
    public int Version { get; init; }
    public bool Archived { get; init; }
    public Guid? LatestEdition { get; init; }
    public int? Revision { get; init; }
    public DateTimeOffset? Issued { get; init; }
    public DateOnly? StartsOn { get; init; }
    public DateOnly? ValidUntil { get; init; }
    public DateTimeOffset? Revoked { get; init; }
    public string Code => RecordCode.Format(Number, ClimateSitePmocs.Prefix);
    public string Status => Archived ? ClimateSitePmocs.Archived : Revoked.HasValue ? ClimateSitePmocs.Revoked : !Issued.HasValue ? ClimateSitePmocs.Draft
        : StartsOn > ClimatePortal.Today ? ClimateSitePmocs.Scheduled : ValidUntil < ClimatePortal.Today ? ClimateSitePmocs.Expired : ClimateSitePmocs.Current;
}
public sealed record ClimateSitePmocPage(IReadOnlyList<ClimateSitePmocListRow> Rows, int Page, int Pages, int Total);
public sealed record ClimateLocationPmoc(Guid Id, string Status);

public sealed record ClimateSitePmocHistory(Guid Id, int Revision, DateTimeOffset Issued, string Author, DateOnly StartsOn, DateOnly ValidUntil,
    DateTimeOffset? Revoked, string? Reason);
public sealed record ClimateSitePmocDetail(ClimateSitePmocListRow Plan, ClimateSitePmocData Data, IReadOnlyList<ClimateSitePmocHistory> History,
    int Page, bool More);
public sealed record ClimateSitePmocConfirmation(Guid Operation, int Version, string? Digest);
public sealed record ClimateSitePmocPreview(int Version, string? Digest, IReadOnlyList<string> Lines, IReadOnlyList<string> Pending)
{
    public bool Ready => Digest is not null;
}
public sealed record ClimateSitePmocRevocation(int Version, string? Reason);

public sealed partial class ClimateSitePmocs(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/pmoc";
    public const string Title = "PMOC por local";
    public const string Prefix = "PC";
    public const string Draft = "Rascunho";
    public const string Current = "Vigente";
    public const string Scheduled = "Programado";
    public const string Expired = "Vencido";
    public const string Revoked = "Revogado";
    public const string Archived = "Arquivado";
    public const int MaxEquipment = 60;
    private const int PageSize = 25;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<string> States { get; } = [Draft, Current, Scheduled, Expired, Revoked, Archived];
    public static IReadOnlyList<string> Categories { get; } = ["Alimentos", "Saúde", "Farmácia e drogaria", "Indústria", "Creche",
        "Salão de beleza", "Petshop", "Teleatendimento", "Predial e comercial", "Outro"];
    public static IReadOnlyList<string> PropertyRoles { get; } = ["Proprietário", "Locatário", "Preposto"];

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool Manage => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    public static bool CanRead(AllowedUnit unit) => unit.Can(Permission.Operations) && (unit.Administrator || unit.Can(Permission.Reports));
    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!CanRead(access.Unit)) throw new AccessDenied();
        if (manage) access.RequireAdmin();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<ClimateSitePmoc> Records => Local(db.ClimateSitePmocs);
    private IQueryable<ClimateSitePmocEdition> Editions => Local(db.ClimateSitePmocEditions);

    public async Task<IReadOnlyList<ClimateSitePmocChoice>> ClientsAsync(string? search, Guid? selected, CancellationToken ct)
    {
        Require(true);
        var term = CompanyService.Text(search, "Busca do cliente", 150, false);
        var source = from unit in Local(db.ClientUnits).AsNoTracking()
                     join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                     where unit.Active && (term.Length == 0 || client.Name.Contains(term) || unit.Id == selected)
                     orderby unit.Id == selected descending, client.Name, unit.Id
                     select new ClimateSitePmocChoice(unit.Id, client.Name);
        return await source.Take(100).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateSitePmocChoice>> PlacesAsync(Guid client, Guid? selected, CancellationToken ct)
    {
        Require(true);
        return await LiveSites().Where(row => row.ClientId == client).OrderByDescending(row => row.PlaceId == selected)
            .ThenBy(row => row.Place).ThenBy(row => row.PlaceId).Take(100).Select(row => new ClimateSitePmocChoice(row.PlaceId, row.Place)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateSitePmocAsset>> EquipmentAsync(Guid client, Guid place, CancellationToken ct)
    {
        Require(true);
        await FindSiteAsync(client, place, ct);
        return await EquipmentAt(place, true).OrderBy(row => row.Room).ThenBy(row => row.Code).ThenBy(row => row.Id).ToArrayAsync(ct);
    }

    internal async Task<IReadOnlyList<ClimateSitePmocAsset>> SiteEquipmentAsync(Guid client, Guid place, CancellationToken ct)
    {
        Require(true);
        await FindSiteAsync(client, place, ct);
        return await EquipmentAt(place, false).OrderBy(row => row.Room).ThenBy(row => row.Code).ThenBy(row => row.Id).ToArrayAsync(ct);
    }

    public async Task<ClimateSitePmocSite> SiteAsync(Guid client, Guid place, CancellationToken ct)
    {
        Require(true);
        return await FindSiteAsync(client, place, ct);
    }

    public async Task<ClimateSitePmocPage> ListAsync(string? search, string? state, Guid? place, int page, CancellationToken ct)
    {
        Require();
        var rows = Directory();
        var text = CompanyService.Text(search, "Busca", 150, false);
        var number = RecordCode.Parse(text, Prefix);
        if (text.Length != 0) rows = rows.Where(row => row.Client.Contains(text) || row.Place.Contains(text) || row.Number == number);
        if (place.HasValue) rows = rows.Where(row => row.PlaceId == place);
        var day = ClimatePortal.Today;
        rows = state switch
        {
            Archived => rows.Where(row => row.Archived),
            Draft => rows.Where(row => !row.Archived && !row.Issued.HasValue),
            Revoked => rows.Where(row => !row.Archived && row.Revoked.HasValue),
            Current => rows.Where(row => !row.Archived && !row.Revoked.HasValue && row.StartsOn <= day && row.ValidUntil >= day),
            Scheduled => rows.Where(row => !row.Archived && !row.Revoked.HasValue && row.StartsOn > day),
            Expired => rows.Where(row => !row.Archived && !row.Revoked.HasValue && row.ValidUntil < day),
            _ => rows.Where(row => !row.Archived)
        };
        var count = await rows.CountAsync(ct);
        var pages = Math.Max(1, (count + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 1, pages);
        var result = await rows.OrderByDescending(row => row.Issued.HasValue).ThenByDescending(row => row.Issued)
            .ThenByDescending(row => row.Number).Skip((page - 1) * PageSize).Take(PageSize).ToArrayAsync(ct);
        return new(result, page, pages, count);
    }

    public async Task<ClimateSitePmocDetail> ReadAsync(Guid id, int page, CancellationToken ct)
    {
        Require();
        var record = await Records.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var plan = await Directory().SingleAsync(row => row.Id == id, ct);
        page = Math.Clamp(page, 1, 10000);
        var history = await Editions.AsNoTracking().Where(row => row.PmocId == id).OrderByDescending(row => row.Revision)
            .Skip((page - 1) * PageSize).Take(PageSize + 1).Select(row => new ClimateSitePmocHistory(row.Id, row.Revision, row.Issued,
                row.Author, row.StartsOn, row.ValidUntil, row.Revoked, row.RevocationReason)).ToArrayAsync(ct);
        await LogAsync(id, "clima.pmoc_local_consultar", ct);
        return new(plan, Decode(record), history.Take(PageSize).ToArray(), page, history.Length > PageSize);
    }

    public async Task<ClimateCompanyTechnical?> DefaultTechnicalAsync(CancellationToken ct)
    {
        Require(true);
        return await ClimateCompanyIdentity.ReadTechnicalAsync(db, Company, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateSitePmocInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Reabra o formulário de PMOC.");
        var row = await Records.SingleOrDefaultAsync(record => record.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (id.HasValue && row!.Version != input.Version) throw new ConcurrentEdit();
        if (row is not null && (row.PlaceId != input.Place || row.ClientUnitId != input.Client))
            throw new InvalidData("O cliente e o local são definidos no cadastro do PMOC.");
        if (row?.Archived.HasValue == true) throw new InvalidData("Restaure o PMOC para continuar.");
        var data = Normalize(input.Data);
        await FindSiteAsync(input.Client, input.Place, ct);
        await CheckEquipmentAsync(input.Place, data.Equipment!, ct);
        var encoded = JsonSerializer.Serialize(data, Json);
        var same = row is not null && encoded == JsonSerializer.Serialize(Decode(row), Json);
        if (row is not null && !id.HasValue)
        {
            if (same) return row.Id;
            throw new ConcurrentEdit("Este formulário de cadastro já foi utilizado.");
        }
        if (same) return key;
        if (row is null)
        {
            if (await Records.AnyAsync(record => record.PlaceId == input.Place, ct))
                throw new InvalidData("Este local já tem uma ficha de PMOC. Abra a ficha para preparar outra emissão.");
            var last = await Records.MaxAsync(record => (ushort?)record.Number, ct);
            if (last == ushort.MaxValue) throw new InvalidData("A sequência de PMOC atingiu o limite nesta filial.");
            row = new ClimateSitePmoc { Id = key, CompanyId = Company, BranchId = Branch, Number = (ushort)(last.GetValueOrDefault() + 1),
                ClientUnitId = input.Client, PlaceId = input.Place };
            db.ClimateSitePmocs.Add(row);
        }
        else row.Version++;
        row.Draft = encoded;
        row.Changed = DateTimeOffset.UtcNow;
        await LogAsync(key, id.HasValue ? "clima.pmoc_local_editar" : "clima.pmoc_local_cadastrar", ct);
        return key;
    }

    public async Task SetArchivedAsync(Guid id, int version, bool archive, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Records.SingleOrDefaultAsync(record => record.Id == id, ct) ?? throw new MissingRecord();
        if (version != row.Version) throw new ConcurrentEdit();
        if (archive == row.Archived.HasValue) return;
        if (!archive) await FindSiteAsync(row.ClientUnitId, row.PlaceId, ct);
        row.Archived = archive ? DateTimeOffset.UtcNow : null;
        row.Changed = DateTimeOffset.UtcNow;
        row.Version++;
        if (archive) await RevokePortalLinksAsync(Editions.Where(edition => edition.PmocId == id), row.Archived!.Value, ct);
        await LogAsync(id, archive ? "clima.pmoc_local_arquivar" : "clima.pmoc_local_restaurar", ct);
    }

    private IQueryable<ClimateSitePmocListRow> Directory()
    {
        var latest = from edition in Editions.AsNoTracking()
                     group edition by edition.PmocId into byPlan
                     select new { Id = byPlan.Key, Revision = byPlan.Max(edition => edition.Revision) };
        var editions = from edition in Editions.AsNoTracking()
                       join best in latest on new { Id = edition.PmocId, edition.Revision } equals new { best.Id, best.Revision }
                       select edition;
        return from plan in Records.AsNoTracking()
               join unit in Local(db.ClientUnits).AsNoTracking() on plan.ClientUnitId equals unit.Id
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
               join site in Local(db.ClimatePlaces).AsNoTracking() on plan.PlaceId equals site.Id
               join edition in editions on plan.Id equals edition.PmocId into matches
               from edition in matches.DefaultIfEmpty()
               select new ClimateSitePmocListRow
               {
                   Id = plan.Id, ClientId = plan.ClientUnitId, PlaceId = plan.PlaceId, Number = plan.Number, Client = client.Name,
                   Place = site.Name, Version = plan.Version, Archived = plan.Archived.HasValue,
                   LatestEdition = edition == null ? null : edition.Id, Revision = edition == null ? null : edition.Revision,
                   Issued = edition == null ? null : edition.Issued, StartsOn = edition == null ? null : edition.StartsOn,
                   ValidUntil = edition == null ? null : edition.ValidUntil, Revoked = edition == null ? null : edition.Revoked
               };
    }

    public async Task<IReadOnlyDictionary<Guid, ClimateLocationPmoc>> LocationStatusesAsync(IReadOnlyCollection<Guid> sites,
        CancellationToken ct)
    {
        Require();
        if (sites.Count == 0) return new Dictionary<Guid, ClimateLocationPmoc>();
        var plans = await Directory().Where(plan => sites.Contains(plan.PlaceId)).ToListAsync(ct);
        var priority = new[] { Current, Scheduled, Expired, Draft, Revoked, Archived };
        return plans.GroupBy(plan => plan.PlaceId).ToDictionary(group => group.Key, group =>
        {
            var best = group.OrderBy(plan => Array.IndexOf(priority, plan.Status)).ThenByDescending(plan => plan.Issued)
                .ThenByDescending(plan => plan.Number).First();
            return new ClimateLocationPmoc(best.Id, best.Status);
        });
    }

    private IQueryable<ClimateSitePmocSite> LiveSites() =>
        from place in Local(db.ClimatePlaces).AsNoTracking()
        join unit in Local(db.ClientUnits).AsNoTracking() on place.ClientUnitId equals unit.Id
        join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
        where place.Active && unit.Active
        select new ClimateSitePmocSite { ClientId = unit.Id, PlaceId = place.Id, Client = client.Name, Place = place.Name,
            Address = place.Address, Contact = place.Contact };

    private async Task<ClimateSitePmocSite> FindSiteAsync(Guid client, Guid place, CancellationToken ct) =>
        await LiveSites().SingleOrDefaultAsync(row => row.ClientId == client && row.PlaceId == place, ct)
        ?? throw new InvalidData("Selecione um local ativo do cliente nesta filial.");

    private IQueryable<ClimateSitePmocAsset> EquipmentAt(Guid place, bool pmocOnly) =>
        from equipment in Local(db.ClimateEquipment).AsNoTracking()
        join asset in Local(db.Catalog).AsNoTracking() on equipment.Id equals asset.Id
        join model in Local(db.ClimateModels).AsNoTracking() on equipment.ModelId equals model.Id
        join room in Local(db.ClimateRooms).AsNoTracking() on equipment.RoomId equals room.Id
        where room.PlaceId == place && room.Active && model.Active && asset.Active
            && (!pmocOnly || !Local(db.ClimateReferences).Any(type => type.Category == ClimateReference.EquipmentType && !type.IncludesInPmoc
                && (model.EquipmentTypeId == type.Id || model.EquipmentTypeId == null && model.Kind == type.Name)))
        select new ClimateSitePmocAsset { Id = equipment.Id, RoomId = room.Id, Code = asset.Code, Serial = equipment.Serial,
            Model = model.Name, ModelCode = model.ModelCode, Manufacturer = model.Manufacturer, Kind = model.Kind, Room = room.Name, Usage = room.Usage,
            Area = room.Area, Occupants = room.Occupants, Capacity = equipment.Capacity, MinimumTemperature = equipment.MinimumTemperature, MaximumTemperature = equipment.MaximumTemperature, Refrigerant = equipment.Refrigerant, Notes = room.PmocNotes,
            RoomProfile = room.RoomType != null || room.FixedOccupants != null || room.FloatingOccupants != null || room.OutsideAir != null
                || room.TargetTemperature != null || room.MinimumTemperature != null || room.MaximumTemperature != null || room.TargetHumidity != null
                ? new ClimateRoomProfile { Type = room.RoomType, FixedOccupants = room.FixedOccupants, FloatingOccupants = room.FloatingOccupants,
                    OutsideAir = room.OutsideAir, TargetTemperature = room.TargetTemperature, MinimumTemperature = room.MinimumTemperature,
                    MaximumTemperature = room.MaximumTemperature, TargetHumidity = room.TargetHumidity } : null };

    private async Task<ClimateSitePmocAsset[]> CheckEquipmentAsync(Guid place, Guid[] ids, CancellationToken ct)
    {
        var selection = await EquipmentAt(place, true).Where(row => ids.Contains(row.Id)).OrderBy(row => row.Room).ThenBy(row => row.Code)
            .ThenBy(row => row.Id).ToArrayAsync(ct);
        if (selection.Length != ids.Length) throw new InvalidData("O PMOC só pode incluir equipamentos ativos do local cujo tipo participa do PMOC.");
        return selection;
    }

    private static ClimateSitePmocData Normalize(ClimateSitePmocData? input)
    {
        if (input is null || !Categories.Contains(input.Category) || !PropertyRoles.Contains(input.PropertyRole))
            throw new InvalidData("Selecione a atividade do local e o vínculo do responsável pelo imóvel.");
        if (input.StartsOn.Year is < 2000 or > 2100 || input.ValidUntil.Year > 2100 || input.ValidUntil < input.StartsOn)
            throw new InvalidData("Informe o início e a validade do plano em ordem cronológica, entre 2000 e 2100.");
        var ids = (input.Equipment ?? []).Distinct().Order().ToArray();
        if (ids.Length is < 1 or > MaxEquipment || ids.Contains(Guid.Empty))
            throw new InvalidData($"Selecione de 1 a {MaxEquipment} equipamentos do local.");
        return input with { Equipment = ids,
            PropertyResponsible = CompanyService.Text(input.PropertyResponsible, "Responsável pelo imóvel", 150),
            PropertyContact = CompanyService.Text(input.PropertyContact, "Contato do responsável", 160, false),
            TechnicalResponsible = CompanyService.Text(input.TechnicalResponsible, "Responsável técnico", 150, false),
            ProfessionalRegistration = CompanyService.Text(input.ProfessionalRegistration, "Registro profissional", 100, false),
            TechnicalReference = CompanyService.Text(input.TechnicalReference, "Referência da responsabilidade técnica", 100, false),
            EmergencyPlan = CompanyService.Text(input.EmergencyPlan, "Orientações para falhas e emergências", 1800, false),
            Notes = CompanyService.Text(input.Notes, "Observações", 1100, false) };
    }

    private static ClimateSitePmocData Decode(ClimateSitePmoc row) =>
        JsonSerializer.Deserialize<ClimateSitePmocData>(row.Draft, Json) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid entity, string action, CancellationToken ct)
    {
        audit.Log(entity, action);
        await db.SaveChangesAsync(ct);
    }
}
