using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateQuickPmocInput(Guid Operation, Guid? Client, string? ClientName, Guid? Place, string? PlaceName,
    string? PostalCode, string? Category, Guid[]? Equipment, ClimateInitialEquipment[]? NewEquipment,
    string? PropertyResponsible, string? PropertyRole, string? PropertyContact, bool PrepareRoutines,
    Guid? Technician, int RoutineMonths = 3);
public sealed record ClimateQuickPmocConfirmation(ClimateQuickPmocInput Input, string? Confirmation);
public sealed record ClimateQuickPmocEquipment(string Label, string Room, int? Capacity, int Quantity, bool Existing);
public sealed record ClimateQuickPmocPreview(string Client, string Place, string? PostalCode, string Category, string Responsible,
    string Role, DateOnly StartsOn, DateOnly ValidUntil, IReadOnlyList<ClimateQuickPmocEquipment> Equipment, long KnownCapacity,
    int UnknownCapacity, int PlannedRoutines, string? Technician, int? RoutineMonths, string Confirmation);
public sealed record ClimateQuickPmocResult(Guid Id, Guid Client, Guid Place, int NewEquipment, int NewRoutines);

public sealed class ClimateQuickPmoc(TonniDb db, Access access, AccessService audit, ClimateSitePmocs pmocs,
    ClimateClientRegistration registration, CompanyService clients, ClientDirectory directory, ClimateAssets assets,
    ClimatePlans routines, IDataProtectionProvider protection)
{
    public const string Path = ClimateSitePmocs.Path + "/rapido";
    public const string DefaultEmergency = "Em caso de falha, interrompa o uso do equipamento se houver risco, comunique o responsável pelo imóvel e acione a assistência técnica. Retome o uso após avaliação do responsável técnico.";
    public const string RoutineName = "Inspeção preventiva inicial do PMOC";
    private const string RoutineInstructions = "Conferir o estado do equipamento e dos filtros, verificar fluxo de ar, dreno e sinais de falha. Registrar as condições observadas e ajustar o procedimento ao equipamento antes da execução.";
    private const string AuditAction = "clima.pmoc_cadastro_rapido";
    private const string Savepoint = "clima_pmoc_rapido";

    public bool CanCreateClient => ClimatePermissions.CanManageClients(access.Unit);
    public bool CanCreateAssets => ClimatePermissions.CanManageAssets(access.Unit);
    public void Require() => pmocs.Require(true);

    private sealed record Review(Guid Company, Guid Branch, Guid Actor, DateOnly StartsOn, string Input, string Plan);
    private sealed record Receipt(string Input, ClimateQuickPmocResult Result);
    private sealed record Plan(string Client, string Place, string? PostalCode, string Category, string Responsible,
        string Role, string Contact, DateOnly StartsOn, DateOnly ValidUntil, ClimateSitePmocAsset[] Existing,
        ClimateClientRegistration.EquipmentLine[] New, Guid[] Covered, ClimateChoice? Technician, int? Months, ClimateCompanyTechnical? Technical);

    private ITimeLimitedDataProtector Tickets => protection.CreateProtector("Tonni.Climatizacao.PmocRapido.v1").ToTimeLimitedDataProtector();

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<ClimateQuickPmocPreview> PreviewAsync(ClimateQuickPmocInput input, CancellationToken ct)
    {
        Require();
        var plan = await PrepareAsync(input, ClimatePortal.Today, ct);
        var review = new Review(access.CompanyId, access.BranchId, access.User.Id, plan.StartsOn, Hash(input), Hash(plan));
        var existing = plan.Existing.Select(item => new ClimateQuickPmocEquipment($"{item.Code} · {item.Manufacturer} {item.Model}",
            item.Room, item.Capacity, 1, true));
        var registered = plan.New.Select(row => new ClimateQuickPmocEquipment(row.Label, row.Input.Room!, row.Input.Capacity,
            row.Input.Quantity, false));
        var equipment = existing.Concat(registered).ToArray();
        var confirmation = Tickets.Protect(JsonSerializer.Serialize(review), TimeSpan.FromMinutes(30));
        return new(plan.Client, plan.Place, plan.PostalCode, plan.Category, plan.Responsible, plan.Role, plan.StartsOn, plan.ValidUntil, equipment,
            equipment.Sum(item => (long)item.Capacity.GetValueOrDefault() * item.Quantity),
            equipment.Where(item => item.Capacity is null).Sum(item => item.Quantity),
            plan.Technician is null ? 0 : equipment.Sum(item => item.Quantity) - plan.Covered.Length,
            plan.Technician?.Label, plan.Months, confirmation);
    }

    public async Task<ClimateQuickPmocResult> SaveAsync(ClimateQuickPmocConfirmation confirmation, CancellationToken ct)
    {
        Require();
        if (confirmation?.Input is not { } input) throw new InvalidData("Informe os dados do cadastro rápido.");
        var review = ReadReview(confirmation.Confirmation);
        if (review.Company != access.CompanyId || review.Branch != access.BranchId || review.Actor != access.User.Id) throw new MissingRecord();
        var hash = Hash(input);
        if (review.Input != hash) throw new ConcurrentEdit("Os dados mudaram. Confira novamente o cadastro.");

        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var transaction = db.Database.CurrentTransaction!;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var previous = await Local(db.Audit).AsNoTracking().Where(row => row.EntityId == input.Operation && row.ActorId == access.User.Id
            && row.Action == AuditAction).Select(row => row.Detail).SingleOrDefaultAsync(ct);
        if (previous is not null)
        {
            var result = JsonSerializer.Deserialize<Receipt>(previous) ?? throw new MissingRecord();
            return result.Input == hash ? result.Result : throw new ConcurrentEdit("Este envio já criou outro PMOC.");
        }

        var plan = await PrepareAsync(input, review.StartsOn, ct);
        if (review.Plan != Hash(plan)) throw new ConcurrentEdit("Os cadastros vinculados mudaram. Confira novamente antes de salvar.");

        if (own is null) await transaction.CreateSavepointAsync(Savepoint, ct);
        try
        {
            var client = input.Client ?? await clients.AddClientAsync(new(plan.Client, null, plan.PostalCode ?? "", "", ""), ct, preserveExistingBranchDetails: true);
            var place = input.Place ?? await CreatePlaceAsync(client, plan, ct);
            var added = await registration.SaveEquipmentAsync(place, plan.New, true, ct);
            var equipment = plan.Existing.Select(item => item.Id).Concat(added).ToArray();
            var prepared = await CreateRoutinesAsync(plan, equipment, ct);
            var data = new ClimateSitePmocData(plan.Category, plan.Responsible, plan.Role, plan.Contact, plan.Technical?.Responsible,
                plan.Technical?.Registration, null, plan.StartsOn, plan.ValidUntil, DefaultEmergency, null, equipment);
            var id = await pmocs.SaveAsync(null, new(input.Operation, 0, client, place, data), ct);
            var result = new ClimateQuickPmocResult(id, client, place, added.Length, prepared);
            audit.Log(input.Operation, AuditAction, detail: JsonSerializer.Serialize(new Receipt(hash, result)));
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

    private async Task<Plan> PrepareAsync(ClimateQuickPmocInput input, DateOnly starts, CancellationToken ct)
    {
        if (input is null || input.Operation == Guid.Empty || input.Client == Guid.Empty || input.Place == Guid.Empty)
            throw new InvalidData("Confira a identificação do cadastro, o cliente e o local.");
        if (!ClimateSitePmocs.Categories.Contains(input.Category) || !ClimateSitePmocs.PropertyRoles.Contains(input.PropertyRole))
            throw new InvalidData("Selecione a atividade do local e o vínculo do responsável pelo imóvel.");
        var responsible = CompanyService.Text(input.PropertyResponsible, "Responsável pelo imóvel", 150);
        var contact = CompanyService.Text(input.PropertyContact, "Contato do responsável", 160, false);
        var options = input.NewEquipment ?? [];
        var selected = input.Equipment ?? [];
        if (!input.Client.HasValue && !CanCreateClient || (!input.Place.HasValue || options.Length != 0) && !CanCreateAssets)
            throw new AccessDenied();
        if (input.Place.HasValue && !input.Client.HasValue || !input.Place.HasValue && selected.Length != 0)
            throw new InvalidData("Selecione o cliente e o local dos equipamentos existentes.");
        if (selected.Length > ClimateSitePmocs.MaxEquipment || selected.Any(id => id == Guid.Empty) || selected.Distinct().Count() != selected.Length)
            throw new InvalidData("Confira a seleção dos equipamentos existentes.");

        var client = await ClientNameAsync(input, ct);
        var site = input.Place is Guid place ? await pmocs.SiteAsync(input.Client!.Value, place, ct) : null;
        if (site is not null && await Local(db.ClimateSitePmocs).AnyAsync(row => row.PlaceId == site.PlaceId, ct))
            throw new InvalidData("Este local já tem uma ficha de PMOC. Abra a ficha do plano para continuar.");
        var postal = site is null ? ClientDirectory.NormalizePostalCode(input.PostalCode) : "";
        var placeName = site?.Place ?? CompanyService.Text(input.PlaceName, "Nome do local", 150, false);
        if (placeName.Length == 0) placeName = client;
        if (site is null && input.Client is Guid existing && await Local(db.ClimatePlaces).AnyAsync(row => row.ClientUnitId == existing && row.Name == placeName, ct))
            throw new InvalidData("Já existe um local com esse nome neste cliente. Selecione-o na lista.");

        var equipment = selected.Length == 0 ? [] :
            (await pmocs.EquipmentAsync(input.Client!.Value, input.Place!.Value, ct)).Where(row => selected.Contains(row.Id)).ToArray();
        if (equipment.Length != selected.Length) throw new InvalidData("Selecione apenas equipamentos ativos do local classificados para o PMOC.");
        if (options.Any(row => row is null)) throw new InvalidData("Confira as linhas dos equipamentos novos.");
        var added = await registration.PreparePmocEquipmentAsync(options.Select(row => row with
        {
            Manufacturer = row.ModelId is null && string.IsNullOrWhiteSpace(row.Manufacturer) ? "Não informada" : row.Manufacturer
        }).ToArray(), ct);
        var total = equipment.Length + added.Sum(row => row.Input.Quantity);
        if (total is < 1 or > ClimateSitePmocs.MaxEquipment)
            throw new InvalidData($"Informe de 1 a {ClimateSitePmocs.MaxEquipment} equipamentos para o PMOC.");

        var ends = starts.AddYears(1);
        var covered = selected.Length == 0 ? [] :
            (await pmocs.RoutinesAsync(selected, starts, ends, ct)).Select(row => row.EquipmentId).Distinct().Order().ToArray();
        ClimateChoice? technician = null;
        if (input.PrepareRoutines && covered.Length != total)
        {
            if (!ClimatePlans.Intervals.Any(option => option.Months == input.RoutineMonths))
                throw new InvalidData("Selecione a frequência das rotinas iniciais.");
            technician = (await routines.TechniciansAsync(ct)).SingleOrDefault(row => row.Id == input.Technician)
                ?? throw new InvalidData("Selecione um técnico da filial para as rotinas iniciais.");
        }
        return new(client, placeName, postal.Length == 0 ? null : postal, input.Category!, responsible, input.PropertyRole!, contact,
            starts, ends, equipment, added, covered, technician, technician is null ? null : input.RoutineMonths, await pmocs.DefaultTechnicalAsync(ct));
    }

    private async Task<string> ClientNameAsync(ClimateQuickPmocInput input, CancellationToken ct)
    {
        var activeClients = from local in Local(db.ClientUnits).AsNoTracking()
                            join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                            select new { local.Id, local.Active, client.Name };
        if (input.Client is Guid existing)
            return await activeClients.Where(row => row.Id == existing && row.Active).Select(row => row.Name).SingleOrDefaultAsync(ct)
                ?? throw new InvalidData("Selecione um cliente ativo desta filial.");
        var name = CompanyService.Text(input.ClientName, "Nome do cliente", 150);
        if (await activeClients.AnyAsync(row => row.Name == name, ct))
            throw new InvalidData("Já existe um cliente com esse nome na filial. Selecione a ficha cadastrada.");
        return name;
    }

    private async Task<Guid> CreatePlaceAsync(Guid client, Plan plan, CancellationToken ct)
    {
        var id = await assets.SaveAsync("locais", null, new ClimateInput
        {
            ParentId = client, Name = plan.Place, Address = plan.PostalCode, Contact = plan.Responsible,
            Place = new() { PostalCode = plan.PostalCode }
        }, ct);
        if (plan.PostalCode is not null && CanCreateClient)
            await directory.SaveAddressAsync(null, new(client, plan.Place, plan.PostalCode, null, null, null, null, null), ct);
        return id;
    }

    private async Task<int> CreateRoutinesAsync(Plan plan, Guid[] equipment, CancellationToken ct)
    {
        if (plan.Technician is not { } technician || plan.Months is not int months) return 0;
        var missing = equipment.Except(plan.Covered).ToArray();
        foreach (var id in missing)
            await routines.SaveRoutineAsync(null, new(Guid.NewGuid(), id, null, technician.Id, RoutineName, RoutineInstructions,
                plan.StartsOn, months, Automatic: false), ct);
        return missing.Length;
    }

    private Review ReadReview(string? token)
    {
        const string message = "A conferência expirou ou está indisponível. Confira o PMOC novamente.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2000) throw new InvalidData(message);
        try { return JsonSerializer.Deserialize<Review>(Tickets.Unprotect(token)) ?? throw new InvalidData(message); }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException) { throw new InvalidData(message); }
    }

    private static string Hash<T>(T input) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
}
