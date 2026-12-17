using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstProfessionalInput(string? Name, string? Category, string? Credential, string? Scope, DateOnly? ExpiresOn,
    Guid? Employer, int Version = 0, Guid? Operation = null, string[]? InstructorStates = null, Guid[]? InstructorCourses = null);
public sealed record SstProfessionalRow(SstProfessional Record, string Employer)
{
    public string Code => RecordCode.Format(Record.Number, "PF");
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SstInstructorCoverage? Instructor { get; init; }
}
public readonly record struct SstProfessionalSelection(Guid Id, int Version);
public sealed record SstProfessionalChoice(Guid Id, string Name, Guid? Employer, string Category, string Credential);
public sealed record SstEmployerChoice(Guid Id, string Name);
public sealed record SstRelationshipHistory(string Action, string Actor, DateTimeOffset At, string? Detail);

public sealed partial class SstRelationships(TonniDb db, SstStructure structure, Access access, AccessService audit, IObjectStore storage, FileVerification verifier)
{
    private sealed class EmployerSelection
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
    }

    private sealed class ProfessionalSelection
    {
        public required SstProfessional Record { get; init; }
        public required string Employer { get; init; }
    }

    public const int PageSize = 25;
    public const string InstructorsView = "instrutores";
    public const string HealthView = "saude";
    public const string InstructorCategory = "Instrutor";
    public static IReadOnlyList<string> HealthCategories { get; } = ["Medicina", "Enfermagem"];
    public static IReadOnlyList<string> Categories { get; } = ["Engenharia", .. HealthCategories, "Técnico", "Terceiro", InstructorCategory];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool Administrator => access.Unit.Administrator;
    public bool MayManageClinical => Administrator && access.Unit.Can(Permission.Clinical);
    public bool Finance => access.Unit.Can(Permission.Finance);
    public bool Reports => access.Unit.Can(Permission.Reports);
    public void Require() => structure.Require();
    public void RequireAdmin() { Require(); access.RequireAdmin(); }

    private IQueryable<EmployerSelection> Employers(bool activeOnly) =>
        from local in Local(db.ClientUnits).AsNoTracking()
        join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
        where !activeOnly || local.Active
        select new EmployerSelection { Id = local.Id, Name = client.Name };

    public async Task<IReadOnlyList<SstEmployerChoice>> EmployersAsync(bool activeOnly, CancellationToken ct)
    {
        Require();
        return await Employers(activeOnly).OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new SstEmployerChoice(item.Id, item.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstProfessionalRow>> PeopleAsync(string? search, string? category, Guid? employer, string? credential,
        bool expired, bool archived, int page, CancellationToken ct, string? view = null)
    {
        Require();
        if (!string.IsNullOrWhiteSpace(category) && !Categories.Contains(category)) throw new InvalidData("Selecione uma categoria válida.");
        var term = CompanyService.Text(search, "Busca", 150, false);
        var registration = CompanyService.Text(credential, "Credencial ou inscrição", 80, false);
        var today = SstTrainings.Today;
        var rows = People().Where(item => item.Record.Active != archived);
        if (view == HealthView) rows = rows.Where(item => HealthCategories.Contains(item.Record.Category));
        else if (view == InstructorsView)
        {
            var instructors = Local(db.SstTrainingInstructors).AsNoTracking();
            rows = rows.Where(item => item.Record.Category == InstructorCategory || instructors.Any(row => row.ProfessionalId == item.Record.Id));
        }
        else if (!string.IsNullOrEmpty(view)) throw new InvalidData("Escolha uma lista de profissionais válida.");
        if (category is not null && category.Length > 0) rows = rows.Where(item => item.Record.Category == category);
        if (employer.HasValue) rows = rows.Where(item => item.Record.ClientUnitId == employer);
        if (expired) rows = rows.Where(item => item.Record.ExpiresOn < today);
        if (registration.Length > 0) rows = rows.Where(item => item.Record.Credential.Contains(registration));
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, "PF");
            rows = code.HasValue ? rows.Where(item => item.Record.Number == code) : rows.Where(item =>
                item.Record.Name.Contains(term) || item.Employer.Contains(term) || item.Record.Scope.Contains(term));
        }
        var result = await rows.OrderBy(item => item.Record.Name).ThenBy(item => item.Record.Number).Skip(Offset(page)).Take(PageSize + 1)
            .Select(item => new SstProfessionalRow(item.Record, item.Employer)).ToArrayAsync(ct);
        if (!string.IsNullOrEmpty(view)) await AuditAsync(Branch, "sst.profissional_listar", view, ct);
        return result;
    }

    public async Task<SstProfessionalRow> PersonAsync(Guid id, CancellationToken ct)
    {
        Require();
        var person = await People().Where(item => item.Record.Id == id).Select(item => new SstProfessionalRow(item.Record, item.Employer))
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.profissional_consultar", null, ct);
        return person with { Instructor = await InstructorCoverageAsync(id, ct) };
    }

    public async Task<IReadOnlyList<SstProfessionalChoice>> ChoicesAsync(Guid? employer, Guid? selected, CancellationToken ct)
    {
        Require();
        return await Local(db.SstProfessionals).AsNoTracking()
            .Where(item => item.Active && (!employer.HasValue || item.ClientUnitId == null || item.ClientUnitId == employer)
                || item.Id == selected)
            .OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new SstProfessionalChoice(item.Id, item.Name, item.ClientUnitId, item.Category, item.Credential)).ToArrayAsync(ct);
    }

    public async Task<string> ResolveAsync(Guid id, Guid employer, DateOnly date, CancellationToken ct)
    {
        Require();
        var person = await Local(db.SstProfessionals).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (!person.Active || person.ExpiresOn < date || person.ClientUnitId.HasValue && person.ClientUnitId != employer)
            throw new InvalidData("Selecione um profissional ativo, com credencial válida na data e autorizado para o empregador.");
        return person.Name;
    }

    public async Task<Guid> SavePersonAsync(Guid? id, SstProfessionalInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var operation = Operation(input.Operation);
        if (!id.HasValue && await Local(db.SstProfessionals).Where(item => item.OperationId == operation)
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct) is Guid saved) return saved;
        if (!Categories.Contains(input.Category)) throw new InvalidData("Selecione uma categoria válida.");
        if (input.ExpiresOn is { Year: < 1000 }) throw new InvalidData("Informe um vencimento válido.");
        if (input.Employer is Guid employer && !await DbScope.ActiveClientAsync(db, Company, Branch, employer, ct))
            throw new InvalidData("Selecione um empregador ativo da filial.");
        var row = id.HasValue ? await FindPersonAsync(id.Value, ct) : new SstProfessional
        { CompanyId = Company, BranchId = Branch, OperationId = operation };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o profissional antes de editar.");
        if (id.HasValue && row.ClientUnitId != input.Employer && await HasPendingAssignmentsAsync(row.Id, ct))
            throw new InvalidData("Encerre os vínculos em uso antes de alterar o empregador.");
        var credential = CompanyService.Text(input.Credential, "Credencial ou inscrição", 80, false);
        if (id.HasValue && (row.Credential != credential || row.Category != input.Category || row.ExpiresOn != input.ExpiresOn
                || row.ClientUnitId != input.Employer) && await HasClinicalGrantAsync(row.Id, ct))
            throw new InvalidData("Revogue a autorização clínica vigente antes de alterar a credencial, a categoria ou o empregador.");
        if (credential.Length > 0 && await Local(db.SstProfessionals).AnyAsync(item => item.Id != row.Id
            && item.ClientUnitId == input.Employer && item.Category == input.Category && item.Credential == credential, ct))
            throw new InvalidData("Já existe um profissional com essa credencial nesta categoria e neste empregador.");
        await SaveInstructorCoverageAsync(row, input, ct);
        row.Name = CompanyService.Text(input.Name, "Nome", 150);
        row.Category = input.Category!;
        row.Credential = credential;
        row.Scope = CompanyService.Text(input.Scope, "Escopo de atuação", 400);
        row.ExpiresOn = input.ExpiresOn;
        row.ClientUnitId = input.Employer;
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(Local(db.SstProfessionals).Select(item => (int?)item.Number), ct);
            db.SstProfessionals.Add(row);
        }
        await AuditAsync(row.Id, id.HasValue ? "sst.profissional_editar" : "sst.profissional_cadastrar", null, ct);
        return row.Id;
    }

    public async Task SetPersonActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await SetPeopleActiveAsync([new(id, version)], active, ct);
    }

    public async Task<int> SetPeopleActiveAsync(SstProfessionalSelection[]? selection, bool active, CancellationToken ct)
    {
        RequireAdmin();
        if (selection is not { Length: >= 1 and <= PageSize })
            throw new InvalidData("Selecione de 1 a 25 profissionais para continuar.");
        var ids = selection.Select(item => item.Id).ToArray();
        if (ids.Distinct().Count() != ids.Length)
            throw new InvalidData("A seleção contém profissionais repetidos.");

        await LockAsync(ct);
        var people = await Local(db.SstProfessionals).Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        if (people.Count != ids.Length) throw new MissingRecord();
        if (selection.Any(item => people[item.Id].Version != item.Version)) throw new ConcurrentEdit();
        var changes = people.Values.Where(row => row.Active != active).ToArray();
        foreach (var row in changes)
            await ValidatePersonStatusAsync(row, active, ct);

        foreach (var row in changes)
        {
            row.Active = active;
            row.Version++;
            audit.Log(row.Id, active ? "sst.profissional_restaurar" : "sst.profissional_arquivar");
        }
        if (changes.Length > 0) await db.SaveChangesAsync(ct);
        return changes.Length;
    }

    private async Task ValidatePersonStatusAsync(SstProfessional row, bool active, CancellationToken ct)
    {
        var id = row.Id;
        if (!active && await HasPendingAssignmentsAsync(id, ct))
            throw new InvalidData("Encerre ou reatribua os contratos ativos e as turmas programadas deste profissional primeiro.");
        if (!active && await HasClinicalGrantAsync(id, ct))
            throw new InvalidData("Revogue a autorização clínica vigente antes de arquivar o profissional.");
        if (!active && await Local(db.SstPcmsoPrograms).AnyAsync(program => program.Active && (program.DoctorId == id
            || SstPcmso.Latest(db).Any(revision => revision.CompanyId == program.CompanyId && revision.BranchId == program.BranchId
                && revision.ProgramId == program.Id && revision.DoctorId == id)), ct))
            throw new InvalidData("Reatribua ou arquive os programas de PCMSO ativos antes de arquivar o médico responsável.");
        if (active && row.ClientUnitId is Guid employer && !await DbScope.ActiveClientAsync(db, Company, Branch, employer, ct))
            throw new InvalidData("Restaure o empregador antes de reativar o profissional.");
    }

    private IQueryable<ProfessionalSelection> People() =>
        from person in Local(db.SstProfessionals).AsNoTracking()
        join employer in Employers(false) on person.ClientUnitId equals (Guid?)employer.Id into matches
        from match in matches.DefaultIfEmpty()
        select new ProfessionalSelection { Record = person, Employer = match.Name ?? "" };

    private Task<SstProfessional> FindPersonAsync(Guid id, CancellationToken ct) => FindAsync(db.SstProfessionals, id, ct);
    private Task<bool> HasClinicalGrantAsync(Guid id, CancellationToken ct) => Local(db.SstClinicalGrants).AnyAsync(row =>
        row.ProfessionalId == id && row.RevokedAt == null && row.ExpiresOn >= SstTrainings.Today, ct);
    private async Task<bool> HasPendingAssignmentsAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstProjects).AnyAsync(row => row.ProfessionalId == id && row.Status == Current, ct)
        || await Local(db.SstTrainingInstructors).AnyAsync(row => row.ProfessionalId == id
            && Local(db.SstTrainings).Any(training => training.Id == row.TrainingId && training.Status == SstTrainings.Planned), ct);

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(item => item.CompanyId == Company && item.BranchId == Branch);
    private async Task<T> FindAsync<T>(DbSet<T> rows, Guid id, CancellationToken ct) where T : class, IBranchRecord =>
        await Local(rows).SingleOrDefaultAsync(item => EF.Property<Guid>(item, "Id") == id, ct) ?? throw new MissingRecord();
    private static Guid Operation(Guid? id) => id is Guid value && value != Guid.Empty ? value : Guid.NewGuid();
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    private static async Task<ushort> NextAsync(IQueryable<int?> codes, CancellationToken ct)
    {
        var next = (await codes.MaxAsync(ct) ?? 0) + 1;
        return next <= ushort.MaxValue ? (ushort)next : throw new InvalidData("A sequência de códigos chegou ao limite.");
    }
    private string Author() => access.User.Name[..Math.Min(access.User.Name.Length, 150)];
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
    private async Task AuditAsync(Guid id, string action, string? detail, CancellationToken ct)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }
}
