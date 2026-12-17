using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateInitialAddress(string? PostalCode, string? Street, string? Number, string? Complement,
    string? District, string? City, string? State);
public sealed record ClimateInitialEquipment(Guid? ModelId, string? Manufacturer, string? Type, string? Model,
    string? Room, int? Capacity, decimal? MinimumTemperature, decimal? MaximumTemperature, int Quantity = 1, string? Serial = null);
public sealed record ClimateInitialClientInput(Guid Operation, ClientInput Client, ClimateInitialAddress? Address,
    string? SiteName, string? SiteNote, ClimateInitialEquipment[]? Equipment);
public sealed record ClimateInitialEquipmentOverview(string Model, string Room, string Specification, int Quantity);
public sealed record ClimateInitialClientOverview(string Client, string Reference, string? Site, IReadOnlyList<ClimateInitialEquipmentOverview> Equipment,
    int EquipmentCount, int RoomCount, string Confirmation, string? PersonType = null, string? Phone = null,
    string? Notes = null, string? AlarmOrderMode = null, string? AlarmOrderAssignee = null);
public sealed record ClimateInitialClientConfirmation(ClimateInitialClientInput Input, string? Confirmation);
public sealed record ClimateInitialClientResult(Guid ClientId, Guid? SiteId, int EquipmentCount);

public sealed class ClimateClientRegistration(TonniDb db, Access access, AccessService audit, CompanyService clients,
    ClientDirectory directory, ClimateAssets assets, Product product, IDataProtectionProvider protection)
{
    public const int MaxLines = 10;
    public const int MaxEquipment = 30;
    private const string AuditAction = "clima.cliente_cadastro_inicial";
    private const string Savepoint = "cliente_clima_inicial";
    private static readonly StringComparer Names = CultureInfo.GetCultureInfo("pt-BR").CompareInfo.GetStringComparer(
        CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    private ITimeLimitedDataProtector Tickets => protection.CreateProtector("Tonni.Climatizacao.CadastroInicial.v1").ToTimeLimitedDataProtector();
    private sealed record Review(Guid Company, Guid Branch, Guid Actor, string InputHash, string PlanHash);
    private sealed record Receipt(string InputHash, ClimateInitialClientResult Result);
    internal sealed record EquipmentLine(ClimateInitialEquipment Input, int? ModelVersion, int? TypeVersion, int? ManufacturerVersion, string Label);
    private sealed record Plan(ClientInput Client, ClimateInitialAddress? Address, string Reference, string? Site, string SiteNote, EquipmentLine[] Equipment);

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private void Require(ClimateInitialClientInput input)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.RequireClients(product.Slug, manage: true);
        if (input is null || input.Operation == Guid.Empty || input.Client is null)
            throw new InvalidData("Informe os dados e o identificador do cadastro.");
    }

    public async Task<ClimateInitialClientOverview> PreviewAsync(ClimateInitialClientInput input, CancellationToken ct)
    {
        Require(input);
        var plan = await PlanAsync(input, ct);
        var ticket = new Review(access.CompanyId, access.BranchId, access.User.Id, Fingerprint(input), Fingerprint(plan));
        var equipment = plan.Equipment.Select(row => new ClimateInitialEquipmentOverview(row.Label, row.Input.Room!,
            ClimateAssets.EquipmentSpecification(row.Input.Capacity, row.Input.MinimumTemperature, row.Input.MaximumTemperature), row.Input.Quantity)).ToArray();
        var profile = plan.Client.ClimateProfile;
        var responsible = profile?.AlarmOrder?.Assignee is Guid id
            ? (await clients.ClimateAlarmOrderAssigneesAsync(ct)).SingleOrDefault(person => person.Id == id)?.Label
              ?? throw new InvalidData("Escolha um responsável ativo com permissão de Operações nesta filial.")
            : null;
        return new(plan.Client.Name, plan.Reference, plan.Site, equipment, equipment.Sum(row => row.Quantity),
            equipment.Select(row => row.Room).Distinct(Names).Count(), Tickets.Protect(JsonSerializer.Serialize(ticket), TimeSpan.FromMinutes(30)),
            profile?.PersonType, profile?.Phone, profile?.Notes, profile?.AlarmOrder?.Mode, responsible);
    }

    public async Task<ClimateInitialClientResult> SaveAsync(ClimateInitialClientConfirmation confirmed, CancellationToken ct)
    {
        var input = confirmed.Input;
        Require(input);
        var review = ReadReview(confirmed.Confirmation);
        if (review.Company != access.CompanyId || review.Branch != access.BranchId || review.Actor != access.User.Id) throw new MissingRecord();
        var inputHash = Fingerprint(input);
        if (review.InputHash != inputHash) throw new ConcurrentEdit("Os dados do cadastro mudaram. Confira novamente antes de salvar.");

        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var transaction = db.Database.CurrentTransaction!;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var previous = await Local(db.Audit).AsNoTracking().Where(row => row.EntityId == input.Operation && row.ActorId == access.User.Id &&
            row.Action == AuditAction).Select(row => row.Detail).SingleOrDefaultAsync(ct);
        if (previous is not null)
        {
            var receipt = JsonSerializer.Deserialize<Receipt>(previous) ?? throw new MissingRecord();
            if (receipt.InputHash == inputHash) return receipt.Result;
            throw new ConcurrentEdit("Este envio já registrou outro cadastro.");
        }
        var plan = await PlanAsync(input, ct);
        if (review.PlanHash != Fingerprint(plan)) throw new ConcurrentEdit("Os dados vinculados mudaram. Confira novamente antes de salvar.");

        if (own is null) await transaction.CreateSavepointAsync(Savepoint, ct);
        try
        {
            var result = await SavePlanAsync(plan, ct);
            audit.Log(input.Operation, AuditAction, detail: JsonSerializer.Serialize(new Receipt(inputHash, result)));
            await db.SaveChangesAsync(ct);
            if (own is null) await transaction.ReleaseSavepointAsync(Savepoint, ct);
            else await own.CommitAsync(ct);
            return result;
        }
        catch
        {
            if (own is null)
            {
                await transaction.RollbackToSavepointAsync(Savepoint, CancellationToken.None);
                await transaction.ReleaseSavepointAsync(Savepoint, CancellationToken.None);
            }
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task<ClimateInitialClientResult> SavePlanAsync(Plan plan, CancellationToken ct)
    {
        var client = await clients.AddClientAsync(plan.Client, ct, preserveExistingBranchDetails: true);
        if (plan.Site is { } siteName && await Local(db.ClimatePlaces).AnyAsync(row => row.ClientUnitId == client && row.Name == siteName, ct))
            throw new ConcurrentEdit("Já existe um local com esse nome neste cliente. Abra sua ficha para continuar.");
        if (plan.Address is { } address && !await Local(db.ClientAddresses).AnyAsync(row => row.ClientUnitId == client && row.Active &&
            row.PostalCode == address.PostalCode && row.Street == address.Street && row.Number == address.Number && row.Complement == address.Complement &&
            row.District == address.District && row.City == address.City && row.State == address.State, ct))
            await directory.SaveAddressAsync(null, new(client, plan.Site ?? "Endereço principal", address.PostalCode, address.Street, address.Number,
                address.District, address.City, address.State, Complement: address.Complement), ct);
        if (plan.Site is null) return new(client, null, 0);

        var site = await assets.SaveAsync("locais", null, new ClimateInput
        {
            ParentId = client, Name = plan.Site, Address = plan.Reference, City = plan.Address?.City, State = plan.Address?.State,
            Contact = plan.Client.Contact, Place = new()
            {
                PostalCode = plan.Address?.PostalCode, Street = plan.Address?.Street, Number = plan.Address?.Number,
                Complement = plan.Address?.Complement, District = plan.Address?.District, Observation = plan.SiteNote
            }
        }, ct);

        var created = await SaveEquipmentAsync(site, plan.Equipment, false, ct);
        return new(client, site, created.Length);
    }

    internal async Task<Guid[]> SaveEquipmentAsync(Guid site, EquipmentLine[] equipment, bool allowUnknownCapacity, CancellationToken ct)
    {
        var rooms = new Dictionary<string, Guid>(Names);
        var created = new List<Guid>();
        foreach (var line in equipment)
        {
            var item = line.Input;
            if (!rooms.TryGetValue(item.Room!, out var room))
            {
                var existing = await Local(db.ClimateRooms).AsNoTracking()
                    .SingleOrDefaultAsync(row => row.PlaceId == site && row.Name == item.Room, ct);
                if (existing is { Active: false }) throw new InvalidData($"Restaure o ambiente {existing.Name} ou informe outro ambiente.");
                room = existing?.Id ?? await assets.SaveAsync("ambientes", null, new() { ParentId = site, Name = item.Room, Kind = "Outro" }, ct);
                rooms.Add(item.Room!, room);
            }
            var model = item.ModelId ?? await ResolveNewModelAsync(item, ct);
            for (var position = 0; position < item.Quantity; position++)
            {
                created.Add(await assets.SaveInitialEquipmentAsync(new()
                {
                    ParentId = room, ModelId = model, Capacity = item.Capacity, Serial = item.Serial,
                    Equipment = new() { MinimumTemperature = item.MinimumTemperature, MaximumTemperature = item.MaximumTemperature }
                }, ct, allowUnknownCapacity));
            }
        }
        return created.ToArray();
    }

    private async Task<Guid> ResolveNewModelAsync(ClimateInitialEquipment input, CancellationToken ct)
    {
        var found = await FindModelAsync(input.Manufacturer!, input.Model!, ct);
        if (found is not null)
        {
            CheckModel(found, input.Type);
            return found.Id;
        }
        var classification = await FindReferenceAsync(ClimateReference.EquipmentType, input.Type!, ct);
        CheckReference(classification);
        var type = classification?.Id ?? await assets.SaveAsync(ClimateAssets.EquipmentTypes, null, new()
        {
            Name = input.Type
        }, ct);
        return await assets.SaveAsync("modelos-equipamentos", null, new()
        {
            Name = input.Model, Manufacturer = input.Manufacturer, EquipmentTypeId = type, Capacity = input.Capacity
        }, ct);
    }

    private async Task<Plan> PlanAsync(ClimateInitialClientInput input, CancellationToken ct)
    {
        var name = CompanyService.Text(input.Client.Name, "Nome do cliente", 150);
        var address = Address(input.Address);
        var typed = CompanyService.Text(input.Client.Address, "Endereço de referência", 250, false);
        var reference = address is null ? typed : FormatAddress(address);
        var document = CompanyService.TaxId(input.Client.Document);
        var client = new ClientInput(name, document, typed.Length == 0 ? reference : typed,
            CompanyService.Text(input.Client.Contact, "Contato", 150, false), CompanyService.Email(input.Client.Email, false),
            ClimateProfile: CompanyService.NormalizeClimateProfile(input.Client.ClimateProfile, document));
        var site = CompanyService.Text(input.SiteName, "Nome do local", 150, false);
        var note = CompanyService.Text(input.SiteNote, "Observações do local", 1000, false);
        var lines = input.Equipment ?? [];
        CheckLineLimit(lines);

        if (!ClimatePermissions.CanManageAssets(access.Unit))
        {
            if (site.Length > 0 || note.Length > 0 || lines.Length > 0) throw new AccessDenied();
            return new(client, address, reference, null, "", []);
        }
        var equipment = await PlanEquipmentAsync(lines, false, ct);
        return new(client, address, reference, site.Length == 0 ? name : site, note, equipment);
    }

    internal async Task<EquipmentLine[]> PreparePmocEquipmentAsync(ClimateInitialEquipment[] lines, CancellationToken ct)
    {
        CheckLineLimit(lines);
        return await PlanEquipmentAsync(lines, true, ct);
    }

    private static void CheckLineLimit(ClimateInitialEquipment[] lines)
    {
        if (lines.Length > MaxLines || lines.Any(row => row is null || row.Quantity is < 1 or > MaxEquipment) ||
            lines.Sum(row => row.Quantity) > MaxEquipment)
            throw new InvalidData($"Informe até {MaxLines} linhas e {MaxEquipment} equipamentos neste cadastro.");
    }

    private async Task<EquipmentLine[]> PlanEquipmentAsync(ClimateInitialEquipment[] lines, bool forPmoc, CancellationToken ct)
    {
        var equipment = new List<EquipmentLine>();
        foreach (var line in lines) equipment.Add(await PrepareEquipmentLineAsync(line, forPmoc, ct));
        var serials = equipment.Select(row => row.Input.Serial).OfType<string>().Where(value => value.Length > 0).Select(value => value.ToUpperInvariant()).ToArray();
        if (serials.Distinct(StringComparer.Ordinal).Count() != serials.Length || serials.Length > 0 &&
            await Local(db.ClimateEquipment).AnyAsync(row => serials.Contains(row.Serial), ct))
            throw new InvalidData("Confira as séries. Cada identificação deve ser única na filial.");
        return equipment.ToArray();
    }

    private async Task<EquipmentLine> PrepareEquipmentLineAsync(ClimateInitialEquipment input, bool forPmoc, CancellationToken ct)
    {
        ClimateAssets.ValidateEquipmentTemperature(input.MinimumTemperature, input.MaximumTemperature);
        var serial = CompanyService.Text(input.Serial, "Série ou patrimônio", 100, false);
        if (serial.Length != 0 && input.Quantity > 1) throw new InvalidData("Informe a série em uma linha com quantidade um.");
        var room = CompanyService.Text(input.Room, "Ambiente", 150, false);
        var item = input with { Room = room.Length == 0 ? "Geral" : room, Serial = serial };
        ClimateModel? existing;
        if (input.ModelId is Guid id)
        {
            existing = await Local(db.ClimateModels).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
                ?? throw new InvalidData("Selecione um modelo ativo da filial.");
            CheckModel(existing, null);
        }
        else
        {
            var manufacturer = CompanyService.Text(input.Manufacturer, "Fabricante", 120);
            var kind = CompanyService.Text(input.Type, "Tipo de equipamento", 80);
            var model = CompanyService.Text(input.Model, "Modelo", 150, false);
            if (model.Length == 0) model = input.Capacity is int btu ? $"{kind} {btu} BTU/h" : kind;
            item = item with { Manufacturer = manufacturer, Type = kind, Model = model };
            existing = await FindModelAsync(manufacturer, model, ct);
            if (existing is not null) CheckModel(existing, kind);
        }
        var capacity = input.Capacity ?? (input.MinimumTemperature is null ? existing?.Capacity : null);
        if (capacity is <= 0 or > 10000000 || !forPmoc && capacity is null && input.MinimumTemperature is null)
            throw new InvalidData("Informe a capacidade do equipamento ou a faixa de temperatura.");
        var label = existing is null ? $"{item.Manufacturer} · {item.Model}" : $"{existing.Manufacturer} · {existing.Name}";
        var type = existing is null || forPmoc
            ? await FindReferenceAsync(ClimateReference.EquipmentType, existing?.Kind ?? item.Type!, ct) : null;
        if (forPmoc && type is { IncludesInPmoc: false }) throw new InvalidData("Selecione um tipo de equipamento que participa do PMOC.");
        var manufacturerRef = existing is null ? await FindReferenceAsync(ClimateReference.Manufacturer, item.Manufacturer!, ct) : null;
        CheckReference(type);
        CheckReference(manufacturerRef);
        return new(item with { Capacity = capacity, ModelId = existing?.Id }, existing?.Version, type?.Version, manufacturerRef?.Version, label);
    }

    private Task<ClimateModel?> FindModelAsync(string manufacturer, string model, CancellationToken ct) =>
        Local(db.ClimateModels).AsNoTracking().SingleOrDefaultAsync(row => row.Manufacturer == manufacturer && row.Name == model, ct);

    private Task<ClimateReference?> FindReferenceAsync(string category, string name, CancellationToken ct) =>
        Local(db.ClimateReferences).AsNoTracking().SingleOrDefaultAsync(row => row.Category == category && row.Name == name, ct);

    private static void CheckReference(ClimateReference? reference)
    {
        if (reference is { Active: false }) throw new InvalidData("Restaure o fabricante ou tipo arquivado antes de usá-lo no cadastro.");
    }

    private static void CheckModel(ClimateModel model, string? kind)
    {
        if (!model.Active || kind is not null && !Names.Equals(model.Kind, kind))
            throw new InvalidData("O modelo existente está arquivado ou tem outro tipo. Confira o catálogo da filial.");
    }

    private static ClimateInitialAddress? Address(ClimateInitialAddress? input)
    {
        if (input is null || new[] { input.PostalCode, input.Street, input.Number, input.Complement, input.District, input.City, input.State }
            .All(string.IsNullOrWhiteSpace)) return null;
        var clean = new ClientAddress();
        ClientDirectory.WriteAddress(clean, new(Guid.Empty, null, input.PostalCode, input.Street, input.Number, input.District,
            input.City, input.State, Complement: input.Complement), security: false, climate: true);
        return new(clean.PostalCode, clean.Street, clean.Number, clean.Complement, clean.District, clean.City, clean.State);
    }

    private static string FormatAddress(ClimateInitialAddress address)
    {
        var parts = new[] { address.Street, address.Number, address.Complement, address.District, address.City, address.State, address.PostalCode };
        var line = string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
        return line.Length <= 250 ? line : line[..249].TrimEnd() + "…";
    }

    private Review ReadReview(string? token)
    {
        const string error = "A conferência expirou ou está indisponível. Confira os dados novamente.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2000) throw new InvalidData(error);
        try { return JsonSerializer.Deserialize<Review>(Tickets.Unprotect(token)) ?? throw new InvalidData(error); }
        catch (Exception failure) when (failure is CryptographicException or FormatException or JsonException) { throw new InvalidData(error); }
    }

    private static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
