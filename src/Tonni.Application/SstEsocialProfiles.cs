using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record EsocialProfileInput(Guid Operation, Guid? Employer, string? Environment, string? Registration,
    string? Transmitter, string? Reference, string? Representative, DateOnly? ValidUntil, int Version = 0);
public sealed record EsocialProfileCheckInput(Guid Operation, int Version);
public sealed record EsocialEmployer
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string? Document { get; init; }
    public bool Active { get; init; }
    public string? Group { get; init; }
}
public sealed record EsocialProfilePreview(EsocialEmployer Employer, string Environment, string Registration, string Transmitter,
    string Reference, string Representative, DateOnly ValidUntil, string Destination);
public sealed record EsocialCheckView(Guid Id, int Version, string Actor, string Result, string Detail,
    DateTimeOffset Requested, DateTimeOffset? Finished, DateTimeOffset? CertificateExpiry);
public sealed record EsocialProfileRow(SstEsocialProfile Record, EsocialEmployer Employer, EsocialCheckView? Latest)
{
    public string Code => RecordCode.Format(Record.SequenceNumber, "ES");
    public string Status => !Record.Active ? "Arquivada" : Record.ValidUntil < SstEsocialProfiles.Today ? "Vencida"
        : !Employer.Active || !Esocial.MatchesEmployer(Record.Registration, Employer.Document) ? "Empregador requer revisão"
        : Latest?.CertificateExpiry <= DateTimeOffset.UtcNow ? "Certificado vencido"
        : Latest?.Result ?? "Aguardando conferência";
    public EsocialProfileInput ToInput(Guid operation) => new(operation, Record.EmployerId, Record.Environment, Record.Registration,
        Record.Transmitter, Record.Reference, Record.Representative, Record.ValidUntil, Record.Version);
}
public sealed record EsocialProfilePage(IReadOnlyList<EsocialProfileRow> Rows, bool HasNext);
public sealed record EsocialProfileDetail(EsocialProfileRow Row, IReadOnlyList<EsocialCheckView> Checks, bool HasNext);
public sealed record EsocialProfileBinding(Guid Profile, int Version, Guid Check);
public sealed record EsocialDispatch(Guid? Order, string Input, EsocialProfileBinding Binding, Guid RequestedBy,
    Guid? Event = null, Guid? Revision = null, int? EventVersion = null);

public sealed class SstEsocialProfiles(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Title = "Empregador e certificado do eSocial";
    public const string CheckJob = "esocial.perfil_conferir";
    public const string LocalReady = "Certificado conferido localmente";
    public static IReadOnlyList<string> Environments { get; } = [IntegrationCatalog.Testing, IntegrationCatalog.Production];
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
    private const int PageSize = 25;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<SstEsocialProfile> Profiles => Scope(db.SstEsocialProfiles, Company, Branch);
    private IQueryable<SstEsocialCheck> Checks => Scope(db.SstEsocialChecks, Company, Branch);

    public void RequireManagement()
    {
        if (product.Slug != "sst") throw new MissingRecord();
        access.RequireAdmin();
    }

    public static IQueryable<T> Scope<T>(IQueryable<T> rows, Guid company, Guid branch) where T : IBranchRecord =>
        rows.Where(row => row.CompanyId == company && row.BranchId == branch);

    public static IQueryable<EsocialEmployer> Employers(TonniDb database, Guid company, Guid branch) =>
        from unit in Scope(database.ClientUnits.IgnoreQueryFilters().AsNoTracking(), company, branch)
        join client in database.Clients.IgnoreQueryFilters().AsNoTracking()
            on new { unit.CompanyId, Id = unit.ClientId } equals new { client.CompanyId, client.Id }
        select new EsocialEmployer { Id = unit.Id, Name = client.Name, Document = client.TaxId, Active = unit.Active, Group = unit.EmployerGroup };

    public async Task<IReadOnlyList<EsocialEmployer>> OptionsAsync(Guid? selected, CancellationToken ct)
    {
        RequireManagement();
        return await Employers(db, Company, Branch).Where(row => row.Active && row.Document != null || row.Id == selected)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
    }

    private sealed class ProfileChoice
    {
        public required SstEsocialProfile Record { get; init; }
        public required EsocialEmployer Employer { get; init; }
    }

    private IQueryable<ProfileChoice> Rows() => from row in Profiles.AsNoTracking()
        join employer in Employers(db, Company, Branch) on row.EmployerId equals employer.Id
        select new ProfileChoice { Record = row, Employer = employer };

    public async Task<EsocialProfilePage> ListAsync(string? search, string? environment, bool archived, int page, CancellationToken ct)
    {
        RequireManagement();
        var rows = Rows().Where(item => item.Record.Active != archived);
        if (!string.IsNullOrEmpty(environment))
        {
            if (!Environments.Contains(environment)) throw new InvalidData("Selecione o ambiente do eSocial.");
            rows = rows.Where(item => item.Record.Environment == environment);
        }
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var normalized = Esocial.NormalizeDocument(term, allowRoot: true) ?? term;
            rows = RecordCode.Parse(term, "ES") is ushort number ? rows.Where(row => row.Record.SequenceNumber == number)
                : rows.Where(row => row.Employer.Name.Contains(term) || row.Employer.Document != null && row.Employer.Document.Contains(normalized)
                    || row.Record.Reference.Contains(term));
        }
        var checks = Checks.AsNoTracking();
        var pageRows = await rows.OrderByDescending(item => item.Record.SequenceNumber).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).Select(item => new
            {
                item.Record, item.Employer,
                Latest = checks.Where(check => check.ProfileId == item.Record.Id && check.ProfileVersion == item.Record.Version)
                    .OrderByDescending(check => check.Requested).ThenByDescending(check => check.Id).FirstOrDefault()
            }).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.esocial_perfil_listar", ct);
        return new(pageRows.Take(PageSize).Select(item => new EsocialProfileRow(item.Record, item.Employer, View(item.Latest))).ToArray(),
            pageRows.Length > PageSize);
    }

    public async Task<EsocialProfileDetail> DetailAsync(Guid id, int page, CancellationToken ct)
    {
        RequireManagement();
        var row = await Rows().SingleOrDefaultAsync(item => item.Record.Id == id, ct) ?? throw new MissingRecord();
        var checks = await OrderedChecks(Checks.AsNoTracking().Where(item => item.ProfileId == id))
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        var latest = View(await LatestAsync(db, row.Record, ct));
        await AuditAsync(id, "sst.esocial_perfil_consultar", ct);
        return new(new(row.Record, row.Employer, latest), checks.Take(PageSize).Select(item => View(item)!).ToArray(), checks.Length > PageSize);
    }

    public async Task<EsocialProfilePreview> PreviewAsync(Guid? id, EsocialProfileInput input, CancellationToken ct)
    {
        RequireManagement();
        var preview = await ValidateAsync(input, ct);
        if (id.HasValue) CheckEdit(await FindAsync(id.Value, ct), input);
        else await CheckUniqueAsync(preview, ct);
        return preview;
    }

    public async Task<Guid> SaveAsync(Guid? id, EsocialProfileInput input, CancellationToken ct)
    {
        RequireManagement();
        RequireOperation(input.Operation);
        await LockAsync(ct);
        var preview = await ValidateAsync(input, ct);
        if (!id.HasValue && await Profiles.AsNoTracking().SingleOrDefaultAsync(row =>
            row.CreatedBy == access.User.Id && row.OperationId == input.Operation, ct) is { } prior)
        {
            if (prior.Version != 1 || prior.EmployerId != preview.Employer.Id || prior.Environment != preview.Environment
                || prior.Registration != preview.Registration || prior.Transmitter != preview.Transmitter || prior.Reference != preview.Reference
                || prior.Representative != preview.Representative || prior.ValidUntil != preview.ValidUntil)
                throw new ConcurrentEdit("Este identificador de gravação já foi usado.");
            return prior.Id;
        }
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new SstEsocialProfile
        {
            CompanyId = Company, BranchId = Branch, EmployerId = preview.Employer.Id, Environment = preview.Environment,
            CreatedBy = access.User.Id, OperationId = input.Operation
        };
        if (id.HasValue) { CheckEdit(row, input); row.Version++; }
        else
        {
            await CheckUniqueAsync(preview, ct);
            db.SstEsocialProfiles.Add(row);
        }
        row.Registration = preview.Registration;
        row.Transmitter = preview.Transmitter;
        row.Reference = preview.Reference;
        row.Representative = preview.Representative;
        row.ValidUntil = preview.ValidUntil;
        await AuditAsync(row.Id, id.HasValue ? "sst.esocial_perfil_editar" : "sst.esocial_perfil_cadastrar", ct);
        return row.Id;
    }

    public async Task<Guid> QueueCheckAsync(Guid id, EsocialProfileCheckInput input, CancellationToken ct)
    {
        RequireManagement();
        RequireOperation(input.Operation);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (await Checks.AsNoTracking().SingleOrDefaultAsync(item => item.ProfileId == id && item.ActorId == access.User.Id
            && item.OperationId == input.Operation, ct) is { } replay)
        {
            if (replay.ProfileVersion != input.Version) throw new ConcurrentEdit();
            return replay.Id;
        }
        if (row.Version != input.Version) throw new ConcurrentEdit();
        var source = await Employers(db, Company, Branch).SingleAsync(item => item.Id == row.EmployerId, ct);
        if (!row.Active || row.ValidUntil < Today || !source.Active || !Esocial.MatchesEmployer(row.Registration, source.Document))
            throw new InvalidData("Revise o vínculo com o empregador, a validade e a situação antes de solicitar a conferência.");
        if (await Checks.AnyAsync(item => item.ProfileId == id && item.ProfileVersion == row.Version && item.Finished == null, ct))
            throw new ConcurrentEdit("Já existe uma conferência pendente para esta versão.");
        var now = DateTimeOffset.UtcNow;
        var check = new SstEsocialCheck { CompanyId = Company, BranchId = Branch, ProfileId = row.Id, ProfileVersion = row.Version,
            OperationId = input.Operation, ActorId = access.User.Id, Actor = access.User.Name, Requested = now };
        db.SstEsocialChecks.Add(check);
        db.Jobs.Add(new() { Id = check.Id, CompanyId = Company, BranchId = Branch, Kind = CheckJob, Available = now });
        await AuditAsync(id, "sst.esocial_certificado_solicitar", ct);
        return check.Id;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        RequireManagement();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.esocial_perfil_restaurar" : "sst.esocial_perfil_arquivar", ct);
    }

    public static async Task<(SstEsocialProfile? Profile, EsocialEmployer Employer, SstEsocialCheck? Check)> ForEmployerAsync(
        TonniDb db, Guid company, Guid branch, Guid employerId, CancellationToken ct, string environment = IntegrationCatalog.Testing)
    {
        var employer = await Employers(db, company, branch).SingleOrDefaultAsync(row => row.Id == employerId, ct) ?? throw new MissingRecord();
        var profile = await Scope(db.SstEsocialProfiles.IgnoreQueryFilters().AsNoTracking(), company, branch)
            .SingleOrDefaultAsync(row => row.EmployerId == employerId && row.Environment == environment, ct);
        return (profile, employer, profile is null ? null : await LatestAsync(db, profile, ct));
    }

    public static bool IsReady(SstEsocialProfile? profile, EsocialEmployer employer, SstEsocialCheck? check, DateTimeOffset now) =>
        profile is { Active: true, Environment: IntegrationCatalog.Testing } && employer.Active && Esocial.MatchesEmployer(profile.Registration, employer.Document)
        && profile.ValidUntil >= DateOnly.FromDateTime(now.UtcDateTime.AddHours(-3))
        && check is { Result: LocalReady, Finished: not null, Fingerprint.Length: 64 } && check.CertificateExpiry > now
        && check.ProfileId == profile.Id && check.ProfileVersion == profile.Version
        && check.CompanyId == profile.CompanyId && check.BranchId == profile.BranchId;

    public static Task<SstEsocialCheck?> LatestAsync(TonniDb db, SstEsocialProfile row, CancellationToken ct) =>
        OrderedChecks(Scope(db.SstEsocialChecks.IgnoreQueryFilters().AsNoTracking(), row.CompanyId, row.BranchId)
            .Where(item => item.ProfileId == row.Id && item.ProfileVersion == row.Version)).FirstOrDefaultAsync(ct);

    private static IOrderedQueryable<SstEsocialCheck> OrderedChecks(IQueryable<SstEsocialCheck> checks) =>
        checks.OrderByDescending(item => item.Requested).ThenByDescending(item => item.Id);

    private async Task<EsocialProfilePreview> ValidateAsync(EsocialProfileInput input, CancellationToken ct)
    {
        if (input.Environment is not { } environment || !Environments.Contains(environment)) throw new InvalidData("Selecione o ambiente do eSocial.");
        var employer = await Employers(db, Company, Branch).SingleOrDefaultAsync(row => row.Id == input.Employer && row.Active, ct)
            ?? throw new InvalidData("Selecione um empregador ativo da filial.");
        var registration = Esocial.NormalizeDocument(input.Registration, allowRoot: true);
        if (registration is null || !Esocial.MatchesEmployer(registration, employer.Document))
            throw new InvalidData("Informe a inscrição do empregador no eSocial. Use o CPF, o CNPJ cadastrado ou a raiz de oito posições.");
        var transmitter = Esocial.NormalizeDocument(input.Transmitter) ?? throw new InvalidData("Informe o CPF ou o CNPJ completo do transmissor.");
        var reference = CompanyService.Text(input.Reference, "Referência de credencial", 48);
        if (!reference.StartsWith("ref-", StringComparison.Ordinal) || reference.Length < 5 || reference.Contains("__", StringComparison.Ordinal)
            || reference.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.')))
            throw new InvalidData("Use uma referência no formato ref-exemplo, com letras, números, pontos, hífens ou sublinhados.");
        var representative = CompanyService.Text(input.Representative, "Representante autorizado", 150);
        if (representative.Any(char.IsControl)) throw new InvalidData("Informe o representante em uma linha.");
        if (input.ValidUntil is not DateOnly validity || validity < Today)
            throw new InvalidData("Informe uma data de validade a partir de hoje.");
        return new(employer, environment, registration, transmitter, reference, representative, validity,
            environment == IntegrationCatalog.Testing ? "Produção restrita do eSocial" : "Produção · conferência cadastral");
    }

    private async Task CheckUniqueAsync(EsocialProfilePreview preview, CancellationToken ct)
    {
        if (await Profiles.AnyAsync(row => row.EmployerId == preview.Employer.Id && row.Environment == preview.Environment, ct))
            throw new ConcurrentEdit("Já existe um perfil para este empregador e ambiente. Abra a ficha para editar ou restaurar.");
    }

    private async Task<SstEsocialProfile> FindAsync(Guid id, CancellationToken ct) =>
        await Profiles.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static EsocialCheckView? View(SstEsocialCheck? row) => row is null ? null : new(row.Id, row.ProfileVersion, row.Actor,
        row.Result, row.Detail, row.Requested, row.Finished, row.CertificateExpiry);

    private static void CheckEdit(SstEsocialProfile row, EsocialProfileInput input)
    {
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active || row.EmployerId != input.Employer || row.Environment != input.Environment)
            throw new InvalidData("Restaure o perfil e preserve o empregador e o ambiente definidos no cadastro.");
    }

    private static void RequireOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Atualize o formulário para identificar a operação.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
