using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstStructureInput
{
    public Guid? Parent { get; init; }
    public string? Name { get; init; }
    public string? TaxId { get; init; }
    public string? Address { get; init; }
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StateCode { get; init; }
    public string? Responsible { get; init; }
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? InspectionReportEmails { get; init; }
    public string? Sector { get; init; }
    public string? Cbo { get; init; }
    public string? Notes { get; init; }
    public Guid? Role { get; init; }
    public string? Code { get; init; }
    public string? LookupCpf { get; init; }
    public bool RemoveLookupCpf { get; init; }
    public DateOnly? AdmittedOn { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateOnly? BirthDate { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool RemoveBirthDate { get; init; }
    public string? Employment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? ThirdPartyId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Supervisor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? BiometricStatus { get; init; }
    public string? Environment { get; init; }
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AdditionalEnvironments { get; init; }
    public string? ExternalKind { get; init; }
    public Guid? ExternalEnvironmentId { get; init; }
    public Guid[]? Roles { get; init; }
    public Guid[]? Workers { get; init; }
    public int Version { get; init; }
}
public sealed record SstStructureRow
{
    public Guid Id { get; init; }
    public string Title { get; init; } = "";
    public string Context { get; init; } = "";
    public bool Active { get; init; }
    public bool HasLookupCpf { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? LastInspectionId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateOnly? LastInspectionDay { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EstablishmentName { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ActiveWorkerCount { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? WorkerRoleName { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ThirdPartyName { get; init; }
    public ushort? SequenceNumber { get; init; }
    [JsonIgnore] public string? SequencePrefix { get; init; }
    public string? Code => SequenceNumber is ushort number ? RecordCode.Format(number, SequencePrefix ?? (Form.ExternalKind is null ? "GH" : "AE")) : Form.Code;
    public SstStructureInput Form { get; init; } = new();
}
public sealed record SstChoice(Guid Id, string Label, Guid? Establishment = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? Employer { get; init; }
}
public sealed record SstMembership(IReadOnlyList<SstChoice> Roles, IReadOnlyList<SstChoice> Workers, IReadOnlyList<SstChoice> Groups);
public sealed record SstExposureSnapshot(Guid WorkerId, Guid GroupId, Guid EstablishmentId, Guid ClientUnitId, string Employer,
    string Establishment, string Worker, string Registration, string Role, string Sector, string GroupCode, string Group, string Environment);

public sealed partial class SstStructure(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider? protection = null)
{
    public const string Establishments = "empregadores";
    public const string Roles = "setores";
    public const string Workers = "trabalhadores";
    public const string Groups = "ghe";
    public const string ExternalEnvironments = "ambientes-externos";
    public const string ThirdParties = "terceiros";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Resources { get; } = [Establishments, Roles, Workers, Groups, ExternalEnvironments, ThirdParties];
    public static IReadOnlyList<string> ExternalKinds { get; } = ["Obra", "Contrato", "Cliente externo", "Outro"];
    public const string DirectEmployment = "Próprio";
    public const string ThirdPartyEmployment = "Terceiro";
    public static IReadOnlyList<string> EmploymentKinds { get; } = [DirectEmployment, ThirdPartyEmployment];
    public bool MayReviewExposure => access.Unit.Can(Permission.Operations) && access.Unit.Can(Permission.Clinical)
        && access.Unit.Can(Permission.Reports);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(string? resource = null)
    {
        if (product.Slug != "sst" || resource is not null && !Resources.Contains(resource)) throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<SstStructureRow> Rows(string resource)
    {
        var mayManageBiometrics = MayManageWorkerBiometrics;
        return resource switch
        {
        Establishments => from establishment in Local(db.SstEstablishments).AsNoTracking()
                          join unit in Local(db.ClientUnits) on establishment.ClientUnitId equals unit.Id
                          join client in db.Clients on unit.ClientId equals client.Id
                          select new SstStructureRow { Id = establishment.Id, Title = establishment.Name, Context = client.Name, Active = establishment.Active,
                              Form = new SstStructureInput { Parent = establishment.ClientUnitId, Name = establishment.Name, TaxId = establishment.TaxId,
                                  Address = establishment.Address, Responsible = establishment.Responsible, Version = establishment.Version,
                                  InspectionReportEmails = establishment.InspectionReportEmails, StateCode = establishment.StateCode } },
        Roles => RoleRows(),
        ThirdParties => ThirdPartyRows(),
        Workers => from worker in Local(db.SstWorkers).AsNoTracking()
                   join item in Local(db.Catalog) on worker.Id equals item.Id
                   join role in Local(db.SstRoles) on worker.RoleId equals role.Id
                   join establishment in Local(db.SstEstablishments) on worker.EstablishmentId equals establishment.Id
                   join unit in Local(db.ClientUnits) on establishment.ClientUnitId equals unit.Id
                   join client in db.Clients on unit.ClientId equals client.Id
                   join party in Local(db.SstThirdParties) on worker.ThirdPartyId equals party.Id into parties
                   from party in parties.DefaultIfEmpty()
                   select new SstStructureRow { Id = worker.Id, Title = item.Name, Context = client.Name + " · " + establishment.Name + " · " + role.Name,
                       EstablishmentName = establishment.Name, WorkerRoleName = role.Name, ThirdPartyName = party == null ? null : party.Name,
                       Active = item.Active, HasLookupCpf = worker.CpfHash != null, Form = new SstStructureInput { Parent = worker.EstablishmentId, Name = item.Name, Sector = role.Sector,
                           Cbo = role.Cbo, Role = role.Id, Code = item.Code, AdmittedOn = worker.AdmittedOn, Employment = worker.Employment,
                           ThirdPartyId = worker.ThirdPartyId, Supervisor = worker.Supervisor,
                           BiometricStatus = mayManageBiometrics ? worker.BiometricStatus ?? UnknownBiometricStatus : null,
                           Version = item.Version } },
        ExternalEnvironments => from external in Local(db.SstExternalEnvironments).AsNoTracking()
                                join site in Local(db.SstEstablishments) on external.EstablishmentId equals site.Id
                                join affiliation in Local(db.ClientUnits) on site.ClientUnitId equals affiliation.Id
                                join employer in db.Clients on affiliation.ClientId equals employer.Id
                                select new SstStructureRow { Id = external.Id, Title = external.Name, SequenceNumber = external.SequenceNumber,
                                    Context = employer.Name + " · " + site.Name, Active = external.Active,
                                    Form = new SstStructureInput { Parent = site.Id, Name = external.Name, Notes = external.Notes,
                                        ExternalKind = external.Kind, Address = external.Address, Version = external.Version } },
        _ => from exposureGroup in Local(db.SstGroups).AsNoTracking()
             join establishment in Local(db.SstEstablishments) on exposureGroup.EstablishmentId equals establishment.Id
             select new SstStructureRow { Id = exposureGroup.Id, Title = exposureGroup.Name, Context = establishment.Name + " · " + exposureGroup.Environment,
                 Active = exposureGroup.Active, SequenceNumber = exposureGroup.SequenceNumber, Form = new SstStructureInput { Parent = exposureGroup.EstablishmentId,
                     Name = exposureGroup.Name, Notes = exposureGroup.Notes, Environment = exposureGroup.Environment,
                     AdditionalEnvironments = exposureGroup.AdditionalEnvironments,
                     ExternalEnvironmentId = exposureGroup.ExternalEnvironmentId, Version = exposureGroup.Version } }
        };
    }

    public async Task<IReadOnlyList<SstStructureRow>> ListAsync(string resource, string? search, Guid? parent, bool archived, int page, CancellationToken ct,
        bool absentToday = false, bool pendingExams = false, string? employment = null, bool exposureReview = false, string? exposureEnvironment = null,
        Guid? workerRole = null, string? taxIdEnding = null)
    {
        Require(resource);
        var rows = Rows(resource).Where(row => row.Active != archived);
        rows = await ApplyStructureFiltersAsync(rows, resource, search, parent, absentToday, pendingExams, employment, exposureReview,
            exposureEnvironment, workerRole, ct);
        if (resource == ThirdParties && !string.IsNullOrWhiteSpace(taxIdEnding))
        {
            var ending = taxIdEnding.Trim();
            if (ending.Length != 4 || !ending.All(char.IsAsciiLetterOrDigit))
                throw new InvalidData("Informe as quatro últimas posições do CPF ou CNPJ.");
            rows = rows.Where(row => row.Form.TaxId!.EndsWith(ending.ToUpperInvariant()));
        }
        var selected = await rows.OrderBy(row => row.Title).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize).ToArrayAsync(ct);
        await ReadAuditAsync(Branch, "sst.estrutura_listar", resource, ct);
        return resource == ThirdParties ? selected.Select(MaskThirdPartyTaxId).ToArray() : selected;
    }

    private async Task<IQueryable<SstStructureRow>> ApplyStructureFiltersAsync(IQueryable<SstStructureRow> rows, string resource,
        string? search, Guid? parent, bool absentToday, bool pendingExams, string? employment, bool exposureReview,
        string? exposureEnvironment, Guid? workerRole, CancellationToken ct)
    {
        if (workerRole is Guid role)
        {
            if (resource != Workers) throw new InvalidData("O filtro de função se aplica aos trabalhadores.");
            rows = rows.Where(row => row.Form.Role == role);
        }
        if (absentToday)
        {
            if (resource != Workers) throw new InvalidData("O filtro de afastamento se aplica aos trabalhadores.");
            access.Require(Permission.Clinical);
            var away = SstCertificates.LeavesAt(SstCertificates.VisibleRows(db, access), SstTrainings.Today);
            rows = rows.Where(row => away.Any(certificate => certificate.WorkerId == row.Id));
        }
        if (pendingExams)
        {
            if (resource != Workers) throw new InvalidData("O filtro de exames se aplica aos trabalhadores.");
            var pending = SstExams.PendingRows(SstExams.VisibleRows(db, access));
            rows = rows.Where(row => pending.Any(exam => exam.WorkerId == row.Id));
        }
        if (!string.IsNullOrWhiteSpace(employment))
        {
            if (resource != Workers || !EmploymentKinds.Contains(employment)) throw new InvalidData("Selecione um tipo de vínculo válido para os trabalhadores.");
            rows = rows.Where(row => row.Form.Employment == employment);
        }
        rows = SearchRows(rows, resource, search, parent);
        if (exposureReview)
        {
            if (resource != Workers) throw new InvalidData("A conferência do S-2240 se aplica aos trabalhadores.");
            var environment = exposureEnvironment ?? IntegrationCatalog.Production;
            var reviews = await ReviewExposureAsync(rows.Select(row => row.Id), environment, ct);
            var pendingWorkers = reviews.Where(row => row.NeedsReview).Select(row => row.WorkerId).Distinct().ToArray();
            rows = rows.Where(row => pendingWorkers.Contains(row.Id));
            audit.Log(Branch, "sst.estrutura_s2240_listar", detail: environment);
        }
        return rows;
    }

    private static IQueryable<SstStructureRow> SearchRows(IQueryable<SstStructureRow> rows, string resource, string? search, Guid? parent)
    {
        if (parent.HasValue) rows = rows.Where(row => row.Form.Parent == parent);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length == 0) return rows;
        if (resource == Workers) return rows.Where(row => row.Form.Code!.Contains(term) || row.Title.Contains(term) || row.Context.Contains(term));
        if (resource == ThirdParties && RecordCode.Parse(term, ThirdPartyPrefix) is ushort thirdPartyNumber)
            return rows.Where(row => row.SequenceNumber == thirdPartyNumber);
        if (resource is (Groups or ExternalEnvironments) && RecordCode.Parse(term, resource == Groups ? "GH" : "AE") is ushort number)
            return rows.Where(row => row.SequenceNumber == number);
        return rows.Where(row => row.Title.Contains(term) || row.Context.Contains(term));
    }

    public async Task<IReadOnlyList<SstExposureReview>> ExposureReviewsAsync(string resource, Guid id, string? environment, CancellationToken ct)
    {
        Require(resource);
        if (resource != Workers) throw new MissingRecord();
        if (!MayReviewExposure) throw new AccessDenied();
        var workers = Local(db.SstWorkers).Where(row => row.Id == id);
        if (!await workers.AnyAsync(ct)) throw new MissingRecord();
        var selected = environment ?? IntegrationCatalog.Production;
        var reviews = await ReviewExposureAsync(workers.Select(row => row.Id), selected, ct);
        await ReadAuditAsync(id, "sst.estrutura_s2240_consultar", selected, ct);
        return reviews;
    }

    private Task<SstExposureReview[]> ReviewExposureAsync(IQueryable<Guid> workers, string environment, CancellationToken ct)
    {
        if (!MayReviewExposure) throw new AccessDenied();
        return SstExposureReviews.ReadAsync(db, access, protection ?? throw new ExternalUnavailable("A proteção de dados do eSocial está indisponível."),
            workers, environment, ct);
    }

    public async Task<SstStructureRow> GetAsync(string resource, Guid id, CancellationToken ct)
    {
        Require(resource);
        var rows = resource switch
        {
            Establishments => EstablishmentDirectoryRows(),
            Roles => RoleRows(includeWorkerCount: true),
            _ => Rows(resource)
        };
        var row = await rows.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        await ReadAuditAsync(id, "sst.estrutura_consultar", resource, ct);
        if (resource == Workers && access.Unit.Administrator)
        {
            var token = await Local(db.SstWorkers).AsNoTracking().Where(item => item.Id == id)
                .Select(item => item.ProtectedBirthDate).SingleOrDefaultAsync(ct);
            if (token is not null)
            {
                var birthDate = ReadBirthDate(id, token);
                await ReadAuditAsync(id, "sst.trabalhador_nascimento_consultar", resource, ct);
                return row with { Form = row.Form with { BirthDate = birthDate } };
            }
        }
        if (resource != Groups) return row;
        return row with { Form = row.Form with
        {
            Roles = await Local(db.SstGroupRoles).Where(link => link.GroupId == id).Select(link => link.RoleId).ToArrayAsync(ct),
            Workers = await Local(db.SstGroupWorkers).Where(link => link.GroupId == id).Select(link => link.WorkerId).ToArrayAsync(ct)
        }};
    }

    public async Task<IReadOnlyList<SstChoice>> OptionsAsync(string resource, CancellationToken ct)
    {
        Require(resource);
        if (resource is Establishments or ThirdParties)
            return await (from unit in Local(db.ClientUnits).AsNoTracking()
                          join client in db.Clients on unit.ClientId equals client.Id where unit.Active
                          orderby client.Name, unit.Id select new SstChoice(unit.Id, client.Name, null)).ToListAsync(ct);
        return await (from establishment in Local(db.SstEstablishments).AsNoTracking()
            join unit in Local(db.ClientUnits) on establishment.ClientUnitId equals unit.Id
            join client in db.Clients on unit.ClientId equals client.Id
            where establishment.Active && unit.Active
            orderby client.Name, establishment.Name, establishment.Id
            select new SstChoice(establishment.Id, client.Name + " · " + establishment.Name, null) { Employer = unit.Id }).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SstChoice>> RoleChoicesAsync(Guid? group, CancellationToken ct)
    {
        Require();
        return await Local(db.SstRoles).AsNoTracking().Where(row => row.Active ||
                group.HasValue && Local(db.SstGroupRoles).Any(link => link.GroupId == group && link.RoleId == row.Id))
            .OrderBy(row => row.Sector).ThenBy(row => row.Name)
            .Select(row => new SstChoice(row.Id, row.Sector + " · " + row.Name, row.EstablishmentId)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SstChoice>> WorkerChoicesAsync(Guid? groupId, CancellationToken ct, bool activeOnly = true)
    {
        Require();
        return await (from worker in Local(db.SstWorkers).AsNoTracking()
            join item in Local(db.Catalog) on worker.Id equals item.Id
            where !activeOnly || item.Active || groupId.HasValue && Local(db.SstGroupWorkers).Any(link => link.GroupId == groupId && link.WorkerId == item.Id)
            orderby item.Name, item.Id
            select new SstChoice(item.Id, item.Code + " · " + item.Name, worker.EstablishmentId)).ToListAsync(ct);
    }

    public async Task<SstMembership> MembershipAsync(string resource, Guid id, CancellationToken ct)
    {
        Require(resource);
        if (resource == Groups)
        {
            var roles = await (from link in Local(db.SstGroupRoles).AsNoTracking()
                               join role in Local(db.SstRoles) on link.RoleId equals role.Id
                               where link.GroupId == id orderby role.Sector, role.Name
                               select new SstChoice(role.Id, role.Sector + " · " + role.Name, null)).ToListAsync(ct);
            var workers = await (from link in Local(db.SstGroupWorkers).AsNoTracking()
                                 join item in Local(db.Catalog) on link.WorkerId equals item.Id
                                 where link.GroupId == id && item.Active orderby item.Name
                                 select new SstChoice(item.Id, item.Code + " · " + item.Name, null)).ToListAsync(ct);
            return new(roles, workers, []);
        }
        if (resource == Workers)
        {
            var groups = await (from link in Local(db.SstGroupWorkers).AsNoTracking()
                                join exposureGroup in Local(db.SstGroups) on link.GroupId equals exposureGroup.Id
                                where link.WorkerId == id && exposureGroup.Active orderby exposureGroup.Name
                                select new SstChoice(exposureGroup.Id, exposureGroup.Name + " · " + exposureGroup.Environment, null)).ToListAsync(ct);
            return new([], [], groups);
        }
        return new([], [], []);
    }

    public Task<bool> ProfileAsync(Guid id, CancellationToken ct)
    {
        Require();
        return Local(db.SstWorkers).AnyAsync(row => row.Id == id, ct);
    }

    public async Task<IReadOnlySet<Guid>> ProfilesAsync(Guid[] ids, CancellationToken ct)
    {
        Require();
        return (await Local(db.SstWorkers).Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToListAsync(ct)).ToHashSet();
    }

    public async Task<Guid> SaveAsync(string resource, Guid? id, SstStructureInput input, CancellationToken ct, bool linkLegacy = false)
    {
        Require(resource);
        if (input.InspectionReportEmails is not null && resource != Establishments)
            throw new InvalidData("Os e-mails de relatórios pertencem ao estabelecimento.");
        if (input.StateCode is not null && resource != Establishments)
            throw new InvalidData("A UF pertence ao estabelecimento.");
        if (input.Supervisor.HasValue && resource != Workers) throw new InvalidData("A classificação de encarregado pertence ao trabalhador.");
        if (input.BiometricStatus is not null && resource != Workers) throw new InvalidData("A situação biométrica pertence ao trabalhador.");
        if (input.ThirdPartyId.HasValue && resource != Workers) throw new InvalidData("O vínculo com o terceiro pertence ao trabalhador.");
        if (input.AdditionalEnvironments is not null && resource != Groups) throw new InvalidData("Os ambientes complementares pertencem ao GHE.");
        await LockAsync(ct);
        var saved = resource switch
        {
            Establishments => await SaveEstablishmentAsync(id, input, ct),
            Roles => await SaveRoleAsync(id, input, ct),
            Workers => await SaveWorkerAsync(id, input, linkLegacy, ct),
            ThirdParties => await SaveThirdPartyAsync(id, input, ct),
            ExternalEnvironments => await SaveExternalEnvironmentAsync(id, input, ct),
            _ => await SaveGroupAsync(id, input, ct)
        };
        audit.Log(saved, linkLegacy ? "sst.estrutura_vincular" : id.HasValue ? "sst.estrutura_editar" : "sst.estrutura_cadastrar", detail: resource);
        await db.SaveChangesAsync(ct);
        return saved;
    }

    private async Task<Guid> SaveEstablishmentAsync(Guid? id, SstStructureInput input, CancellationToken ct)
    {
        if (input.Parent is not Guid client || !await DbScope.ActiveClientAsync(db, Company, Branch, client, ct))
            throw new InvalidData("Escolha um empregador ativo da filial.");
        var reportEmails = input.InspectionReportEmails is null ? null : NormalizeInspectionReportEmails(input.InspectionReportEmails);
        var state = input.StateCode is null ? null : CompanyService.Text(input.StateCode, "UF do estabelecimento", 2, false).ToUpperInvariant();
        if (state is { Length: > 0 } && !BrazilianStates.Codes.Contains(state)) throw new InvalidData("Selecione uma UF válida.");
        var row = id.HasValue ? await FindAsync(db.SstEstablishments, id.Value, ct)
            : new SstEstablishment { CompanyId = Company, BranchId = Branch, ClientUnitId = client };
        if (id.HasValue)
        {
            CheckEdit(row.Active, row.Version, input.Version);
            RequireSameParent(row.ClientUnitId, client);
            row.Version++;
        }
        else db.SstEstablishments.Add(row);
        var taxId = CompanyService.SstTaxId(input.TaxId);
        if (taxId is not null && taxId.Length != 14) throw new InvalidData("Informe o CNPJ do estabelecimento com 14 dígitos.");
        row.Name = CompanyService.Text(input.Name, "Estabelecimento", 150);
        row.TaxId = taxId ?? "";
        row.Address = CompanyService.Text(input.Address, "Endereço do estabelecimento", 250, false);
        if (state is not null) row.StateCode = state.Length == 0 ? null : state;
        row.Responsible = CompanyService.Text(input.Responsible, "Responsável", 150);
        if (input.InspectionReportEmails is not null) row.InspectionReportEmails = reportEmails;
        return row.Id;
    }

    private async Task<Guid> SaveRoleAsync(Guid? id, SstStructureInput input, CancellationToken ct)
    {
        var parent = await ActiveEstablishmentAsync(input.Parent, ct);
        var row = id.HasValue ? await FindAsync(db.SstRoles, id.Value, ct)
            : new SstRole { CompanyId = Company, BranchId = Branch, EstablishmentId = parent.Id };
        if (id.HasValue)
        {
            CheckEdit(row.Active, row.Version, input.Version);
            RequireSameParent(row.EstablishmentId, parent.Id);
            row.Version++;
        }
        else db.SstRoles.Add(row);
        row.Name = CompanyService.Text(input.Name, "Função", 120);
        row.Sector = CompanyService.Text(input.Sector, "Setor", 120);
        row.Cbo = CompanyService.Text(input.Cbo, "CBO de referência", 12, false);
        row.Description = CompanyService.Text(input.Notes, "Descrição", 1000, false);
        return row.Id;
    }

    internal async Task<Guid> SaveWorkerAsync(Guid? id, SstStructureInput input, bool linkLegacy, CancellationToken ct)
    {
        if (input.RemoveLookupCpf || !string.IsNullOrWhiteSpace(input.LookupCpf) || input.BirthDate.HasValue || input.RemoveBirthDate)
            access.RequireAdmin();
        if (input.BiometricStatus is { } biometricStatus)
        {
            access.RequireAdmin();
            ValidateWorkerBiometricStatus(biometricStatus);
        }
        if (!input.RemoveBirthDate && input.BirthDate is DateOnly birth &&
            (birth < SstTrainings.Today.AddYears(-SstPcmso.MaximumProtocolAge) || birth > SstTrainings.Today || birth > input.AdmittedOn))
            throw new InvalidData("Informe uma data de nascimento válida, anterior ou igual à data de admissão.");
        var parent = await ActiveEstablishmentAsync(input.Parent, ct);
        var role = await Local(db.SstRoles).AsNoTracking()
            .SingleOrDefaultAsync(row => row.EstablishmentId == parent.Id && row.Id == input.Role && row.Active, ct)
            ?? throw new InvalidData("Escolha uma função ativa do estabelecimento.");
        var (name, code) = WorkerData(input);
        var item = id.HasValue ? await Local(db.Catalog).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord()
            : new CatalogItem { CompanyId = Company, BranchId = Branch, Code = code };
        var worker = id.HasValue ? await Local(db.SstWorkers).SingleOrDefaultAsync(row => row.Id == id, ct) : null;
        var thirdParty = await ResolveWorkerThirdPartyAsync(parent.ClientUnitId, input.Employment, input.ThirdPartyId, worker?.ThirdPartyId, ct);
        if (id.HasValue)
        {
            CheckEdit(item.Active, item.Version, input.Version);
            if (!string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase)) throw new InvalidData("Conserve a matrícula original.");
            if (linkLegacy == (worker is not null)) throw new ConcurrentEdit("Confira o vínculo atual do trabalhador.");
            item.Version++;
        }
        else db.Catalog.Add(item);
        if (worker is null)
        {
            worker = new() { Id = item.Id, CompanyId = Company, BranchId = Branch, EstablishmentId = parent.Id };
            db.SstWorkers.Add(worker);
        }
        else
        {
            RequireSameParent(worker.EstablishmentId, parent.Id);
            if (worker.RoleId != role.Id && await Local(db.SstGroupWorkers).AnyAsync(link => link.WorkerId == item.Id
                && !Local(db.SstGroupRoles).Any(member => member.GroupId == link.GroupId && member.RoleId == role.Id), ct))
                throw new InvalidData("A nova função deve constar nos grupos vinculados. Ajuste os vínculos primeiro.");
        }
        item.Name = name;
        item.Detail = role.Name;
        worker.RoleId = role.Id;
        worker.AdmittedOn = input.AdmittedOn;
        worker.Employment = input.Employment!;
        if (worker.ThirdPartyId != thirdParty?.Id)
            audit.Log(item.Id, "sst.trabalhador_alterar_terceiro", detail: thirdParty?.Id.ToString("D"));
        worker.ThirdPartyId = thirdParty?.Id;
        if (input.Supervisor is bool supervisor) worker.Supervisor = supervisor;
        if (input.BiometricStatus is not null)
        {
            var status = input.BiometricStatus == UnknownBiometricStatus ? null : input.BiometricStatus;
            if (status != worker.BiometricStatus)
            {
                worker.BiometricStatus = status;
                audit.Log(item.Id, "sst.trabalhador_biometria_alterar");
            }
        }
        await UpdateLookupCpfAsync(worker, input, ct);
        if ((input.BirthDate.HasValue || input.RemoveBirthDate) &&
            (input.RemoveBirthDate ? worker.ProtectedBirthDate is not null : ReadBirthDate(worker.Id, worker.ProtectedBirthDate) != input.BirthDate))
        {
            worker.ProtectedBirthDate = ProtectBirthDate(worker.Id, input.RemoveBirthDate ? null : input.BirthDate);
            audit.Log(item.Id, "sst.trabalhador_nascimento_alterar");
        }
        return item.Id;
    }

    internal static (string Name, string Code) WorkerData(SstStructureInput input)
    {
        if (!EmploymentKinds.Contains(input.Employment ?? "")) throw new InvalidData("Informe o vínculo Próprio ou Terceiro.");
        if (input.AdmittedOn is DateOnly admitted && (admitted.Year < 1000 || admitted > WorkshopPayables.Today))
            throw new InvalidData("Informe uma data de admissão válida até hoje.");
        return (CompanyService.Text(input.Name, "Nome do trabalhador", 150), CompanyService.Text(input.Code, "Matrícula", 150).ToUpperInvariant());
    }

    private async Task<Guid> SaveGroupAsync(Guid? id, SstStructureInput input, CancellationToken ct)
    {
        var parent = await ActiveEstablishmentAsync(input.Parent, ct);
        if (input.ExternalEnvironmentId is Guid externalId && externalId != Guid.Empty
            && !await Local(db.SstExternalEnvironments).AnyAsync(external =>
                external.Id == externalId && external.EstablishmentId == parent.Id && external.Active, ct))
            throw new InvalidData("Selecione um ambiente externo ativo do estabelecimento.");
        var roles = (input.Roles ?? []).Distinct().ToArray();
        var workers = (input.Workers ?? []).Distinct().ToArray();
        if (roles.Length is < 1 or > 100 || workers.Length > 500 ||
            await Local(db.SstRoles).CountAsync(row => roles.Contains(row.Id) && row.EstablishmentId == parent.Id && row.Active, ct) != roles.Length)
            throw new InvalidData("Escolha de 1 a 100 funções ativas do estabelecimento e até 500 trabalhadores.");
        if (workers.Length > 0 && await (from person in Local(db.SstWorkers) join item in Local(db.Catalog) on person.Id equals item.Id
            where workers.Contains(item.Id) && person.EstablishmentId == parent.Id && roles.Contains(person.RoleId)
                && (item.Active || id.HasValue && Local(db.SstGroupWorkers).Any(link => link.GroupId == id && link.WorkerId == item.Id))
            select item.Id).CountAsync(ct) != workers.Length)
            throw new InvalidData("Vincule trabalhadores do estabelecimento e das funções selecionadas.");
        var row = id.HasValue ? await FindAsync(db.SstGroups, id.Value, ct)
            : new SstGroup { CompanyId = Company, BranchId = Branch, EstablishmentId = parent.Id };
        if (id.HasValue)
        {
            CheckEdit(row.Active, row.Version, input.Version);
            RequireSameParent(row.EstablishmentId, parent.Id);
            if (input.ExternalEnvironmentId.HasValue && row.ExternalEnvironmentId is Guid former
                && former != input.ExternalEnvironmentId && await Local(db.SstRiskPrograms).AnyAsync(program => program.ExternalEnvironmentId == former && program.Active, ct)
                && await Local(db.SstRisks).AnyAsync(risk => risk.GroupId == row.Id && risk.Active, ct)
                && !await Local(db.SstRisks).AnyAsync(risk => risk.EstablishmentId == parent.Id && risk.GroupId != row.Id && risk.Active
                    && Local(db.SstGroups).Any(group => group.Id == risk.GroupId && group.Active && group.ExternalEnvironmentId == former), ct))
                throw new InvalidData("O PGR ativo do ambiente externo precisa manter pelo menos um risco no recorte.");
            row.Version++;
        }
        else db.SstGroups.Add(row);
        row.Name = CompanyService.Text(input.Name, "Nome do grupo", 150);
        row.Environment = CompanyService.Text(input.Environment, "Ambiente", 150);
        if (input.AdditionalEnvironments is not null)
            row.AdditionalEnvironments = FormatGroupEnvironments(row.Environment,
                input.AdditionalEnvironments.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        row.Notes = CompanyService.Text(input.Notes, "Observações", 1000, false);
        if (input.ExternalEnvironmentId.HasValue)
            row.ExternalEnvironmentId = input.ExternalEnvironmentId == Guid.Empty ? null : input.ExternalEnvironmentId;

        var existingRoles = id.HasValue ? await Local(db.SstGroupRoles).Where(link => link.GroupId == id).ToListAsync(ct) : [];
        var existingWorkers = id.HasValue ? await Local(db.SstGroupWorkers).Where(link => link.GroupId == id).ToListAsync(ct) : [];
        db.SstGroupRoles.RemoveRange(existingRoles.Where(link => !roles.Contains(link.RoleId)));
        db.SstGroupWorkers.RemoveRange(existingWorkers.Where(link => !workers.Contains(link.WorkerId)));
        db.SstGroupRoles.AddRange(roles.Except(existingRoles.Select(link => link.RoleId)).Select(role => new SstGroupRole
        { CompanyId = Company, BranchId = Branch, EstablishmentId = parent.Id, GroupId = row.Id, RoleId = role }));
        db.SstGroupWorkers.AddRange(workers.Except(existingWorkers.Select(link => link.WorkerId)).Select(worker => new SstGroupWorker
        { CompanyId = Company, BranchId = Branch, EstablishmentId = parent.Id, GroupId = row.Id, WorkerId = worker }));
        return row.Id;
    }

    internal static string? FormatGroupEnvironments(string primary, IEnumerable<string> additional)
    {
        var names = new HashSet<string> { ImportSheet.Key(primary) };
        var environments = new List<string>();
        foreach (var value in additional)
        {
            var name = CompanyService.Text(value, "Ambiente complementar", 150);
            if (name.Contains('\r') || name.Contains('\n') || !names.Add(ImportSheet.Key(name)))
                throw new InvalidData("Informe ambientes distintos, um por linha.");
            environments.Add(name);
        }
        return environments.Count == 0 ? null
            : CompanyService.Text(string.Join('\n', environments), "Ambientes complementares", 1500);
    }

    public async Task SetActiveAsync(string resource, Guid id, int version, bool active, CancellationToken ct)
    {
        Require(resource);
        await LockAsync(ct);
        if (resource == Workers)
        {
            var worker = await Local(db.SstWorkers).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
            var item = await Local(db.Catalog).SingleAsync(row => row.Id == id, ct);
            if (item.Version != version) throw new ConcurrentEdit();
            if (item.Active == active) return;
            if (active)
            {
                if (await Local(db.SstWorkerTransferItems).AnyAsync(row => row.SourceWorkerId == id, ct))
                    throw new InvalidData("O vínculo foi encerrado por transferência. Use a ficha de destino.");
                var site = await ActiveEstablishmentAsync(worker.EstablishmentId, ct);
                await ResolveWorkerThirdPartyAsync(site.ClientUnitId, worker.Employment, worker.ThirdPartyId, null, ct);
                if (!await Local(db.SstRoles).AnyAsync(role => role.Id == worker.RoleId && role.Active, ct))
                    throw new InvalidData("Restaure a função antes de restaurar o trabalhador.");
            }
            else await RequireWithoutOpenOrdersAsync(id, null, ct);
            item.Active = active;
            item.Version++;
        }
        else
        {
            ISstActiveRecord row = resource switch
            {
                Establishments => await FindAsync(db.SstEstablishments, id, ct),
                Roles => await FindAsync(db.SstRoles, id, ct),
                ThirdParties => await FindAsync(db.SstThirdParties, id, ct),
                ExternalEnvironments => await FindAsync(db.SstExternalEnvironments, id, ct),
                _ => await FindAsync(db.SstGroups, id, ct)
            };
            if (row.Version != version) throw new ConcurrentEdit();
            if (row.Active == active) return;
            await CheckParentsAndDependentsAsync(row, active, ct);
            row.Active = active;
            row.Version++;
        }
        audit.Log(id, active ? "sst.estrutura_restaurar" : "sst.estrutura_arquivar", detail: resource);
        await db.SaveChangesAsync(ct);
    }

    private async Task CheckParentsAndDependentsAsync(ISstActiveRecord row, bool active, CancellationToken ct)
    {
        switch (row)
        {
            case SstThirdParty thirdParty:
                if (active && !await DbScope.ActiveClientAsync(db, Company, Branch, thirdParty.ClientUnitId, ct))
                    throw new InvalidData("Restaure o empregador antes de restaurar o terceiro.");
                if (!active && await Local(db.SstWorkers).AnyAsync(worker => worker.ThirdPartyId == thirdParty.Id
                    && Local(db.Catalog).Any(item => item.Id == worker.Id && item.Active), ct))
                    throw new InvalidData("Revise os vínculos dos trabalhadores ativos antes de arquivar o terceiro.");
                break;
            case SstEstablishment establishment:
                if (active && !await DbScope.ActiveClientAsync(db, Company, Branch, establishment.ClientUnitId, ct))
                    throw new InvalidData("Restaure o empregador antes de restaurar o estabelecimento.");
                if (!active && (await Local(db.SstRoles).AnyAsync(role => role.EstablishmentId == row.Id && role.Active, ct)
                    || await Local(db.SstGroups).AnyAsync(group => group.EstablishmentId == row.Id && group.Active, ct)
                    || await Local(db.SstExternalEnvironments).AnyAsync(external => external.EstablishmentId == row.Id && external.Active, ct)
                    || await Local(db.SstInspections).AnyAsync(inspection => inspection.EstablishmentId == row.Id && inspection.Active, ct)
                    || await Local(db.SstAccidents).AnyAsync(accident => accident.EstablishmentId == row.Id && accident.Active, ct)))
                    throw new InvalidData("Arquive as funções, os grupos, os ambientes externos, as inspeções e os acidentes ativos do estabelecimento primeiro.");
                if (!active && await Local(db.SstAgendaActivities).AnyAsync(activity => activity.EstablishmentId == row.Id && activity.Status == SstAgenda.Planned, ct))
                    throw new InvalidData("Encerre as atividades agendadas do estabelecimento primeiro.");
                if (!active && await Local(db.SstProjects).AnyAsync(project => project.EstablishmentId == row.Id && project.Status == SstRelationships.Current, ct))
                    throw new InvalidData("Encerre os contratos ativos deste estabelecimento primeiro.");
                if (!active && await Local(db.SstPcmsoPrograms).AnyAsync(program => program.EstablishmentId == row.Id && program.Active, ct))
                    throw new InvalidData("Arquive os programas de PCMSO ativos deste estabelecimento primeiro.");
                if (!active && await Local(db.SstRiskPrograms).AnyAsync(program => program.EstablishmentId == row.Id && program.Active, ct))
                    throw new InvalidData("Arquive os PGRs ativos deste estabelecimento primeiro.");
                break;
            case SstRole role:
                if (active) await ActiveEstablishmentAsync(role.EstablishmentId, ct);
                else if (await Local(db.SstWorkers).AnyAsync(worker => worker.RoleId == row.Id && Local(db.Catalog).Any(item => item.Id == worker.Id && item.Active), ct)
                    || await Local(db.SstGroupRoles).AnyAsync(link => link.RoleId == row.Id && Local(db.SstGroups).Any(group => group.Id == link.GroupId && group.Active), ct))
                    throw new InvalidData("Arquive os trabalhadores ou ajuste os grupos ativos desta função primeiro.");
                else if (await Local(db.SstPcmsoPrograms).AnyAsync(program => program.RoleId == row.Id && program.Active, ct))
                    throw new InvalidData("Arquive os programas de PCMSO ativos desta função primeiro.");
                break;
            case SstGroup group:
                if (active)
                {
                    await ActiveEstablishmentAsync(group.EstablishmentId, ct);
                    if (group.ExternalEnvironmentId is Guid environment && !await Local(db.SstExternalEnvironments).AnyAsync(item => item.Id == environment && item.Active, ct))
                        throw new InvalidData("Restaure o ambiente externo antes de restaurar o grupo.");
                    if (await Local(db.SstGroupRoles).AnyAsync(link => link.GroupId == row.Id && Local(db.SstRoles).Any(role => role.Id == link.RoleId && !role.Active), ct))
                        throw new InvalidData("Restaure as funções do grupo primeiro.");
                }
                else
                {
                    await RequireWithoutOpenOrdersAsync(null, group.Id, ct);
                    if (await Local(db.SstRisks).AnyAsync(risk => risk.GroupId == group.Id && risk.Active, ct)
                        || await Local(db.SstRiskPrograms).AnyAsync(program => program.GroupId == group.Id && program.Active, ct)
                        || await Local(db.SstPcmsoPrograms).AnyAsync(program => program.GroupId == group.Id && program.Active, ct))
                        throw new InvalidData("Arquive o inventário e os programas ativos deste grupo primeiro.");
                    if (await Local(db.SstInspections).AnyAsync(inspection => inspection.GroupId == group.Id && inspection.Active, ct))
                        throw new InvalidData("Arquive as inspeções ativas deste grupo primeiro.");
                    if (await Local(db.SstAccidents).AnyAsync(accident => accident.GroupId == group.Id && accident.Active, ct))
                        throw new InvalidData("Arquive os acidentes ativos deste grupo primeiro.");
                    if (await Local(db.SstAgendaActivities).AnyAsync(activity => activity.GroupId == group.Id && activity.Status == SstAgenda.Planned, ct))
                        throw new InvalidData("Encerre as atividades agendadas deste grupo primeiro.");
                }
                break;
            case SstExternalEnvironment external:
                if (active) await ActiveEstablishmentAsync(external.EstablishmentId, ct);
                else if (await Local(db.SstGroups).AnyAsync(group => group.ExternalEnvironmentId == external.Id && group.Active, ct))
                    throw new InvalidData("Retire o vínculo dos grupos ativos antes de arquivar o ambiente externo.");
                else if (await Local(db.SstRiskPrograms).AnyAsync(program => program.ExternalEnvironmentId == external.Id && program.Active, ct))
                    throw new InvalidData("Arquive os PGRs ativos deste ambiente primeiro.");
                break;
        }
    }

    private async Task RequireWithoutOpenOrdersAsync(Guid? workerId, Guid? groupId, CancellationToken ct)
    {
        if (await (from link in Local(db.SstOrderExposures) join order in Local(db.Orders) on link.OrderId equals order.Id
                   where order.Closed == null && !order.Archived && (workerId == null || link.WorkerId == workerId) && (groupId == null || link.GroupId == groupId)
                   select order.Id).AnyAsync(ct)) throw new InvalidData("Conclua as ordens vinculadas antes de arquivar.");
    }

    private async Task<T> FindAsync<T>(DbSet<T> set, Guid id, CancellationToken ct) where T : class, ISstActiveRecord =>
        await Local(set).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    internal async Task<SstEstablishment> ActiveEstablishmentAsync(Guid? id, CancellationToken ct) =>
        await Local(db.SstEstablishments).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.Active
            && Local(db.ClientUnits).Any(unit => unit.Id == row.ClientUnitId && unit.Active), ct)
        ?? throw new InvalidData("Escolha um estabelecimento e um empregador ativos da filial.");

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task ReadAuditAsync(Guid id, string action, string resource, CancellationToken ct)
    {
        audit.Log(id, action, detail: resource);
        await db.SaveChangesAsync(ct);
    }

    private static void CheckEdit(bool active, int version, int supplied)
    {
        if (version != supplied) throw new ConcurrentEdit();
        if (!active) throw new InvalidData("Restaure o cadastro antes de editar.");
    }

    private static void RequireSameParent(Guid current, Guid requested)
    {
        if (current != requested) throw new InvalidData("O vínculo de origem foi definido no cadastro.");
    }

    public Task<SstExposureSnapshot> SnapshotAsync(Guid worker, Guid group, CancellationToken ct)
    {
        Require();
        return FindSnapshotAsync(db, Company, Branch, worker, group, ct);
    }

    internal static async Task<SstExposureSnapshot> FindSnapshotAsync(TonniDb db, Guid company, Guid branch, Guid workerId, Guid groupId, CancellationToken ct) =>
        await (from link in db.SstGroupWorkers.AsNoTracking()
               join worker in db.SstWorkers.AsNoTracking() on link.WorkerId equals worker.Id
               join exposureGroup in db.SstGroups.AsNoTracking() on link.GroupId equals exposureGroup.Id
               join establishment in db.SstEstablishments.AsNoTracking() on worker.EstablishmentId equals establishment.Id
               join role in db.SstRoles.AsNoTracking() on worker.RoleId equals role.Id
               join item in db.Catalog.AsNoTracking() on worker.Id equals item.Id
               join unit in db.ClientUnits.AsNoTracking() on establishment.ClientUnitId equals unit.Id
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
               where link.CompanyId == company && link.BranchId == branch && worker.Id == workerId && exposureGroup.Id == groupId
                   && item.Active && exposureGroup.Active && establishment.Active && role.Active && unit.Active
                   && db.SstGroupRoles.Any(member => member.GroupId == exposureGroup.Id && member.RoleId == role.Id)
               select new SstExposureSnapshot(worker.Id, exposureGroup.Id, establishment.Id, unit.Id, client.Name, establishment.Name,
                   item.Name, item.Code, role.Name, role.Sector, RecordCode.Format(exposureGroup.SequenceNumber, "GH"), exposureGroup.Name, exposureGroup.Environment))
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    internal static async Task<SstExposureSnapshot?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct)
    {
        var json = await db.SstOrderExposures.AsNoTracking().Where(row => row.CompanyId == order.CompanyId
            && row.BranchId == order.BranchId && row.OrderId == order.Id).Select(row => row.Snapshot).SingleOrDefaultAsync(ct);
        return json is null ? null : JsonSerializer.Deserialize<SstExposureSnapshot>(json);
    }

    public static (string Key, string Value)[] StageFields(string stage, SstExposureSnapshot? exposure) =>
        exposure is null ? [] : stage switch
        {
            "empregadores" => [("trabalhador", exposure.Worker), ("matricula", exposure.Registration), ("funcao", exposure.Role)],
            "ghe" => [("grupo", exposure.GroupCode + " · " + exposure.Group), ("ambiente", exposure.Environment)],
            _ => []
        };
}
