using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPreventionInput
{
    public Guid? Source { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? Site { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? ExternalEnvironment { get; init; }
    public Guid? Operation { get; init; }
    public int Version { get; init; }
    public string? Name { get; init; }
    public string? Category { get; init; }
    public string? Exposure { get; init; }
    public byte? Probability { get; init; }
    public byte? Severity { get; init; }
    public string? Control { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Monitoring { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public byte? RiskPriority { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? MatrixRevision { get; init; }
    public Guid? Assignee { get; init; }
    public DateOnly? Deadline { get; init; }
    public string? State { get; init; }
    public string? Responsible { get; init; }
    public string? Notes { get; init; }
    public bool IncludeActions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SstProgramOptions? Program { get; init; }
}

public sealed record SstPreventionRow
{
    public Guid Id { get; init; }
    public Guid? GroupId { get; init; }
    public ushort Number { get; init; }
    public string Prefix { get; init; } = "";
    public string Code => RecordCode.Format(Number, Prefix);
    public string Title { get; init; } = "";
    public string Employer { get; init; } = "";
    public Guid EstablishmentId { get; init; }
    public string Establishment { get; init; } = "";
    public string Group { get; init; } = "";
    public string Environment { get; init; } = "";
    public string SourceName { get; init; } = "";
    public bool InspectionSource { get; init; }
    public bool AccidentSource { get; init; }
    public string SourceResource => AccidentSource ? "acidentes" : InspectionSource ? "inspecoes" : SstPrevention.Risks;
    public string ResponsibleName { get; init; } = "";
    public bool Active { get; init; }
    public bool Issued { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CoverName { get; init; }
    public SstPreventionInput Form { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SstRiskMatrixReference? Matrix { get; init; }
    [JsonIgnore] public byte? MatrixBand { get; init; }
    public string? Evaluation => SstPrevention.AssessedRiskLevel(Form.Probability, Form.Severity, MatrixBand);
}

public sealed record SstRiskInventoryFilter(string? Search = null, Guid? Group = null, Guid? Source = null,
    string? Category = null, bool Archived = false, string? Cbo = null, string? Monitoring = null, byte? Priority = null, string? Status = null,
    string? EmployerGroup = null, Guid? Employer = null, Guid? Establishment = null);

public sealed record SstRiskInventoryChoices(IReadOnlyList<SstProgramSiteOption> Sites, IReadOnlyList<SstChoice> Groups);

public sealed record SstEvidenceRow(Guid Id, string Name, string Author, DateTimeOffset Created);
public sealed record SstRevisionRow(Guid Id, int Number, string Author, DateTimeOffset Created, bool HasWord = false,
    DateOnly? RiskReviewDueOn = null);
public sealed record SstPreventionFile(byte[] Content, string Name, string MediaType = "application/pdf");

public sealed partial class SstPrevention(TonniDb db, Access access, AccessService audit, Product product, IObjectStore storage, FileVerification verifier)
{
    public const string Risks = "inventario-riscos";
    public const string Actions = "acoes";
    public const string Programs = "pgr";
    public const int PageSize = 25;
    public const string NoMonitoring = "sem-periodicidade";
    public const string ActiveRiskStatus = "ativos";
    public const string ArchivedRiskStatus = "arquivados";
    public const string AllRiskStatuses = "todos";
    public static IReadOnlyList<string> RiskPriorities { get; } =
        ["Sem prioridade definida", "Imediato", "Curto prazo", "Médio prazo", "Longo prazo", "Medida já implantada"];
    public static IReadOnlyList<string> MonitoringIntervals { get; } = ["Semanal", "Mensal", "Trimestral", "Semestral", "Anual", "Bienal"];
    public static IReadOnlyList<string> Categories { get; } = ["Físico", "Químico", "Biológico", "Ergonômico", "Psicossocial", "Acidente"];
    public static IReadOnlyList<string> Priorities { get; } = ["Baixa", "Normal", "Alta"];
    public static IReadOnlyList<string> States { get; } = ["Aberto", "Em andamento", "Concluído"];
    internal const string ActionCompleted = "sst.prevencao_acao_concluir";
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool IsAdministrator => access.Unit.Administrator;
    public bool MayExport => access.Unit.Can(Permission.Reports);

    public void Require(string resource)
    {
        if (product.Slug != "sst" || resource is not (Risks or Actions or Programs)) throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    public static string? AssessedRiskLevel(byte? probability, byte? severity, byte? band) =>
        band is >= 1 and <= 4 ? RiskBandLabel(band.Value) : RiskLevel(probability, severity);

    public static string? RiskLevel(byte? probability, byte? severity) => (probability * severity) switch
    {
        null => null, <= 2 => "Baixo", <= 4 => "Moderado", <= 6 => "Alto", _ => "Crítico"
    };

    public static string RiskPriorityLabel(byte? priority) =>
        priority is > 0 && priority.Value < RiskPriorities.Count
            ? $"{priority.Value} · {RiskPriorities[priority.Value]}"
            : RiskPriorities[0];

    private static byte? ResolveRiskPriority(byte code) => code switch
    {
        0 => null,
        _ when code < RiskPriorities.Count => code,
        _ => throw new InvalidData("Selecione uma prioridade válida para a avaliação de risco.")
    };

    public static string LevelLabel(byte? score) => score switch { 1 => "Baixa", 2 => "Média", 3 => "Alta", _ => "Não avaliada" };

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<GroupInfo> Groups() =>
        from exposureGroup in Local(db.SstGroups).AsNoTracking()
        join establishment in Local(db.SstEstablishments) on exposureGroup.EstablishmentId equals establishment.Id
        join unit in Local(db.ClientUnits) on establishment.ClientUnitId equals unit.Id
        join client in db.Clients on unit.ClientId equals client.Id
        select new GroupInfo { Id = exposureGroup.Id, EstablishmentId = establishment.Id, ClientUnitId = unit.Id, Employer = client.Name, Establishment = establishment.Name,
            Group = exposureGroup.Name, Environment = exposureGroup.Environment, Number = exposureGroup.SequenceNumber, EmployerGroup = unit.EmployerGroup,
            Active = exposureGroup.Active && establishment.Active && unit.Active };

    private sealed record GroupInfo
    {
        public Guid Id { get; init; }
        public Guid EstablishmentId { get; init; }
        public Guid ClientUnitId { get; init; }
        public string? EmployerGroup { get; init; }
        public string Employer { get; init; } = "";
        public string Establishment { get; init; } = "";
        public string Group { get; init; } = "";
        public string Environment { get; init; } = "";
        public ushort Number { get; init; }
        public bool Active { get; init; }
    }

    internal IQueryable<SstPreventionAction> VisibleActions() => Local(db.SstPreventionActions)
        .Where(row => IsAdministrator || row.ResponsibleId == access.User.Id);

    private IQueryable<SstPreventionRow> Rows(string resource, bool reportScope = false) => resource switch
    {
        Risks => from risk in Local(db.SstRisks).AsNoTracking()
                 join origin in Groups() on risk.GroupId equals origin.Id
                 join revision in Local(db.SstRiskMatrixRevisions).AsNoTracking() on risk.MatrixRevisionId equals (Guid?)revision.Id into revisions
                 from matrix in revisions.DefaultIfEmpty()
                 select new SstPreventionRow { Id = risk.Id, GroupId = risk.GroupId, EstablishmentId = origin.EstablishmentId,
                     Prefix = "RI", Number = risk.Number, Title = risk.Hazard, Employer = origin.Employer, Establishment = origin.Establishment,
                     Group = origin.Group, Environment = origin.Environment, Active = risk.Active, MatrixBand = risk.MatrixBand,
                     Matrix = matrix != null ? new SstRiskMatrixReference(matrix.MatrixNumber, matrix.Name, matrix.Revision) : null,
                     Form = new SstPreventionInput { Source = risk.GroupId, Version = risk.Version, Name = risk.Hazard, Category = risk.Category,
                         Exposure = risk.Exposure, Probability = risk.Probability, Severity = risk.Severity, Control = risk.Control,
                         Monitoring = risk.Monitoring, RiskPriority = risk.RiskPriority, MatrixRevision = risk.MatrixRevisionId } },
        Actions => from action in (reportScope ? Local(db.SstPreventionActions) : VisibleActions()).AsNoTracking()
                   join establishment in Local(db.SstEstablishments) on action.EstablishmentId equals establishment.Id
                   join unit in Local(db.ClientUnits) on establishment.ClientUnitId equals unit.Id
                   join client in db.Clients on unit.ClientId equals client.Id
                   join risk in Local(db.SstRisks) on action.RiskId equals (Guid?)risk.Id into risks
                   from risk in risks.DefaultIfEmpty()
                   join inspection in Local(db.SstInspections) on action.InspectionId equals (Guid?)inspection.Id into inspections
                   from inspection in inspections.DefaultIfEmpty()
                   join accidentRow in Local(db.SstAccidents) on action.AccidentId equals (Guid?)accidentRow.Id into accidents
                   from accident in accidents.DefaultIfEmpty()
                   join groupRow in Local(db.SstGroups) on action.GroupId equals (Guid?)groupRow.Id into groups
                   from exposure in groups.DefaultIfEmpty()
                   select new SstPreventionRow { Id = action.Id, GroupId = action.GroupId, EstablishmentId = establishment.Id,
                       Prefix = "AP", Number = action.Number, Title = action.Title, Employer = client.Name, Establishment = establishment.Name,
                       Group = exposure == null ? "" : exposure.Name, Environment = exposure == null ? "" : exposure.Environment,
                       InspectionSource = action.InspectionId.HasValue,
                       AccidentSource = action.AccidentId.HasValue,
                       SourceName = risk != null ? risk.Hazard : inspection != null ? inspection.Location : accident != null ? "Ocorrência em " + accident.Establishment : "",
                       Active = action.Active, ResponsibleName = action.ResponsibleName,
                       Form = new SstPreventionInput { Source = action.RiskId ?? action.InspectionId ?? action.AccidentId, Version = action.Version, Name = action.Title, Category = action.Priority,
                           Assignee = action.ResponsibleId, Deadline = action.DueOn, State = action.Status, Control = action.Measure } },
        _ => from program in Local(db.SstRiskPrograms).AsNoTracking()
             join site in Local(db.SstEstablishments) on program.EstablishmentId equals site.Id
             join unit in Local(db.ClientUnits) on site.ClientUnitId equals unit.Id
             join employer in db.Clients on unit.ClientId equals employer.Id
             join groupRow in Local(db.SstGroups) on program.GroupId equals (Guid?)groupRow.Id into programGroups
             from exposure in programGroups.DefaultIfEmpty()
             join externalRow in Local(db.SstExternalEnvironments) on program.ExternalEnvironmentId equals (Guid?)externalRow.Id into programEnvironments
             from external in programEnvironments.DefaultIfEmpty()
             select new SstPreventionRow { Id = program.Id, GroupId = program.GroupId, EstablishmentId = site.Id,
                 Prefix = "PR", Number = program.Number, Title = employer.Name, Employer = employer.Name, Establishment = site.Name,
                 Group = exposure != null ? exposure.Name : external != null ? external.Name : "Estabelecimento completo",
                 Environment = exposure == null ? "" : exposure.Environment, Active = program.Active,
                 Issued = Local(db.SstProgramRevisions).Any(revision => revision.ProgramId == program.Id),
                 CoverName = program.CoverName,
                 Form = new SstPreventionInput { Source = program.GroupId, Version = program.Version, Responsible = program.Responsible,
                     Site = program.EstablishmentId, ExternalEnvironment = program.ExternalEnvironmentId,
                     Notes = program.RevisionNote, Deadline = program.ValidUntil, IncludeActions = program.IncludeActions,
                     Program = new SstProgramOptions { IncludeCompanyLogo = program.IncludeCompanyLogo, Template = program.TemplateRevisionId,
                         EnvironmentColor = program.EnvironmentColor, ActionColor = program.ActionColor, Professional = program.ProfessionalId,
                         LegalRepresentative = program.LegalRepresentative, ReferenceDay = program.ReferenceDay, IncludeWorkerCount = program.IncludeWorkerCount,
                         RiskAssessmentOn = program.RiskAssessmentOn, ManagementCertificateUntil = program.ManagementCertificateUntil,
                         PsychosocialExternal = program.PsychosocialExternal, WarnUncoveredRisks = program.WarnUncoveredRisks } } }
    };

    public async Task<IReadOnlyList<SstPreventionRow>> ListAsync(string resource, string? search, Guid? groupId, Guid? source,
        string? filter, bool archived, int page, CancellationToken ct, Guid? site = null, Guid? externalEnvironment = null,
        string? cbo = null, string? monitoring = null, byte? riskPriority = null, string? riskStatus = null,
        string? employerGroup = null, Guid? employer = null)
    {
        Require(resource);
        if (resource != Risks && (!string.IsNullOrWhiteSpace(cbo) || !string.IsNullOrWhiteSpace(monitoring)
            || riskPriority.HasValue || !string.IsNullOrWhiteSpace(riskStatus) || !string.IsNullOrWhiteSpace(employerGroup) || employer.HasValue))
            throw new InvalidData("Os filtros do inventário se aplicam às avaliações de risco.");
        if ((externalEnvironment.HasValue && resource != Programs) || (site.HasValue && resource == Actions))
            throw new InvalidData("O recorte de ambiente externo se aplica ao PGR. O recorte de estabelecimento se aplica ao PGR e ao inventário.");
        var rows = resource == Risks
            ? InventoryRows(new(search, groupId, source, filter, archived, cbo, monitoring, riskPriority, riskStatus, employerGroup, employer, site))
            : FilteredRows(resource, search, groupId, source, filter, archived);
        if (resource == Programs && site.HasValue) rows = rows.Where(row => row.EstablishmentId == site);
        if (externalEnvironment.HasValue) rows = rows.Where(row => row.Form.ExternalEnvironment == externalEnvironment);
        var result = await rows.Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.prevencao_listar", resource, ct);
        return result;
    }

    private IQueryable<SstPreventionRow> FilteredRows(string resource, string? search, Guid? groupId, Guid? source, string? filter, bool? archived)
    {
        var rows = Rows(resource);
        if (archived is bool onlyArchived) rows = rows.Where(row => row.Active != onlyArchived);
        if (groupId.HasValue) rows = resource == Programs
            ? rows.Where(row => row.GroupId == groupId || row.GroupId == null && Local(db.SstGroups).Any(item => item.Id == groupId
                && item.Active && item.EstablishmentId == row.EstablishmentId
                && (row.Form.ExternalEnvironment == null || row.Form.ExternalEnvironment == item.ExternalEnvironmentId)))
            : rows.Where(row => row.GroupId == groupId);
        if (source.HasValue) rows = rows.Where(row => row.Form.Source == source);
        if (!string.IsNullOrEmpty(filter)) rows = resource switch
        {
            Risks => rows.Where(row => row.Form.Category == filter),
            Actions => rows.Where(row => row.Form.State == filter),
            _ => rows
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, resource == Risks ? "RI" : resource == Actions ? "AP" : "PR");
            if (code.HasValue) rows = rows.Where(row => row.Number == code);
            else if (resource == Actions) rows = rows.Where(row => row.Title.Contains(term) || row.Employer.Contains(term) || row.Group.Contains(term)
                || row.SourceName.Contains(term) || row.ResponsibleName.Contains(term));
            else rows = rows.Where(row => row.Title.Contains(term) || row.Employer.Contains(term) || row.Group.Contains(term) || row.Establishment.Contains(term));
        }
        return resource == Actions ? rows.OrderBy(row => row.Form.Deadline).ThenByDescending(row => row.Number) : rows.OrderByDescending(row => row.Number);
    }

    public async Task<SstPreventionRow> ReadAsync(string resource, Guid id, CancellationToken ct)
    {
        Require(resource);
        var row = await Rows(resource).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.prevencao_consultar", resource, ct);
        return row;
    }

    public async Task<IReadOnlyList<SstChoice>> SourcesAsync(string resource, Guid? include, CancellationToken ct)
    {
        Require(resource);
        if (resource == Actions)
        {
            var risks = await Rows(Risks).Where(row => row.Active || row.Id == include).OrderBy(row => row.Employer).ThenBy(row => row.Title).ToArrayAsync(ct);
            var inspections = await ActionInspections().AsNoTracking().Where(row => row.Id == include || row.Active && row.Completed.HasValue
                && row.Deviation != "" && (IsAdministrator || row.ResponsibleId == access.User.Id))
                .OrderByDescending(row => row.Number).ToArrayAsync(ct);
            var accidents = await Local(db.SstAccidents).AsNoTracking().Where(row => row.Id == include || row.Active && row.Status == SstAccidents.Closed
                && (IsAdministrator || row.InvestigatorId == access.User.Id)).OrderByDescending(row => row.Number).ToArrayAsync(ct);
            return [.. risks.Select(row => new SstChoice(row.Id, $"{row.Code} · {row.Title} · {row.Establishment} · {row.Group}")),
                .. inspections.Select(row => new SstChoice(row.Id, $"{RecordCode.Format(row.Number, "IN")} · Inspeção · {row.Location}")),
                .. accidents.Select(row => new SstChoice(row.Id, $"{RecordCode.Format(row.Number, "AC")} · Acidente · {row.Establishment}"))];
        }
        var groups = await Groups().Where(row => row.Active || row.Id == include).OrderBy(row => row.Employer)
            .ThenBy(row => row.Establishment).ThenBy(row => row.Group).ToArrayAsync(ct);
        return groups.Select(row => new SstChoice(row.Id, $"{row.Employer} · {row.Establishment} · {RecordCode.Format(row.Number, "GH")} {row.Group}")).ToArray();
    }

    public async Task<IReadOnlyList<SstChoice>> AssigneesAsync(CancellationToken ct)
    {
        Require(Actions);
        if (!IsAdministrator) return [new(access.User.Id, access.User.Name)];
        var rows = await (from membership in Local(db.Memberships).AsNoTracking()
                          join account in db.Accounts.AsNoTracking() on membership.AccountId equals account.Id
                          where membership.Active && account.Active orderby account.Name, account.Id
                          select new { account.Id, account.Name, membership.Permissions }).ToArrayAsync(ct);
        return rows.Where(row => row.Permissions.Contains(Permission.Operations)).Select(row => new SstChoice(row.Id, row.Name)).ToArray();
    }

    public Task<Guid> SaveAsync(string resource, Guid? id, SstPreventionInput input, CancellationToken ct) =>
        SaveAsync(resource, id, input, null, ct);

    public async Task<Guid> SaveAsync(string resource, Guid? id, SstPreventionInput input, Upload? cover, CancellationToken ct)
    {
        Require(resource);
        if (resource != Programs && (input.Program is not null || cover is not null || input.Site.HasValue || input.ExternalEnvironment.HasValue))
            throw new InvalidData("As opções de recorte e apresentação pertencem ao PGR.");
        if (resource != Risks && input.MatrixRevision.HasValue) throw new InvalidData("Selecione a matriz na avaliação de risco.");
        await LockAsync(ct);
        var operation = input.Operation is { } supplied && supplied != Guid.Empty ? supplied : Guid.NewGuid();
        var saved = resource switch
        {
            Risks => await SaveRiskAsync(id, operation, input, ct),
            Actions => await SaveActionAsync(id, operation, input, ct),
            _ => await SaveProgramAsync(id, operation, input, cover, ct)
        };
        await AuditAsync(saved, id.HasValue ? "sst.prevencao_editar" : "sst.prevencao_cadastrar", resource, ct);
        return saved;
    }

    private async Task<Guid> SaveRiskAsync(Guid? id, Guid operation, SstPreventionInput input, CancellationToken ct, bool copy = false)
    {
        var risks = Local(db.SstRisks);
        if (!id.HasValue && await ExistingAsync(risks.Where(row => row.OperationId == operation).Select(row => row.Id), ct) is Guid repeated) return repeated;
        var origin = await ActiveGroupAsync(input.Source, ct);
        var row = id.HasValue ? await FindAsync(risks, id.Value, ct) : new SstRisk { CompanyId = Company, BranchId = Branch,
            EstablishmentId = origin.EstablishmentId, GroupId = origin.Id, OperationId = operation };
        if (id.HasValue) CheckEdit(row, row.GroupId, origin.Id, input.Version);
        var hazard = CompanyService.Text(input.Name, "Perigo", 150);
        var category = Choice(input.Category, Categories, "a categoria do risco");
        var exposure = CompanyService.Text(input.Exposure, "Exposição", 1000, false);
        var control = CompanyService.Text(input.Control, "Medida de controle", 1500, false);
        var monitoring = row.Monitoring;
        var riskPriority = input.RiskPriority is byte priority ? ResolveRiskPriority(priority) : row.RiskPriority;
        if (input.Monitoring is { } value)
        {
            var interval = value.Trim();
            monitoring = interval is "" or NoMonitoring ? null : Choice(interval, MonitoringIntervals, "a periodicidade de monitoramento");
        }
        if (input.Probability.HasValue != input.Severity.HasValue || input.Probability is < 1 or > 3 || input.Severity is < 1 or > 3)
            throw new InvalidData("Selecione probabilidade e gravidade juntas, ou deixe ambas em branco para avaliar depois.");
        if (await risks.AnyAsync(item => item.Id != row.Id && item.GroupId == origin.Id && item.Active && item.Hazard == hazard && item.Category == category, ct))
            throw new InvalidData("Este perigo já está ativo na mesma categoria do grupo. Atualize a avaliação existente.");
        var matrix = await ResolveRiskMatrixAsync(input.MatrixRevision, row.MatrixRevisionId, copy, ct);
        row.MatrixRevisionId = matrix?.Id;
        row.MatrixBand = matrix is not null && input.Probability is byte probability && input.Severity is byte severity
            ? (byte)RiskMatrixCell(matrix.Cells, probability, severity) : null;
        row.Hazard = hazard;
        row.Category = category;
        row.Exposure = exposure;
        row.Control = control;
        row.Monitoring = monitoring;
        row.RiskPriority = riskPriority;
        row.Probability = input.Probability;
        row.Severity = input.Severity;
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(risks.Select(item => (int?)item.Number), ct);
            db.SstRisks.Add(row);
        }
        return row.Id;
    }

    private async Task<Guid> SaveActionAsync(Guid? id, Guid operation, SstPreventionInput input, CancellationToken ct)
    {
        var actions = VisibleActions();
        if (!id.HasValue && await ExistingAsync(actions.Where(row => row.OperationId == operation).Select(row => row.Id), ct) is Guid repeated) return repeated;
        var row = id.HasValue ? await FindAsync(actions, id.Value, ct) : new SstPreventionAction { CompanyId = Company, BranchId = Branch, OperationId = operation };
        if (input.Source is not Guid source) throw new InvalidData("Selecione o registro de origem da ação.");
        if (id.HasValue) CheckEdit(row, (row.RiskId ?? row.InspectionId ?? row.AccidentId)!.Value, source, input.Version);
        await SetActionOriginAsync(row, source, id.HasValue, ct);
        var owner = (await AssigneesAsync(ct)).SingleOrDefault(person => person.Id == input.Assignee)
            ?? throw new InvalidData("Selecione um responsável com permissão operacional nesta filial.");
        var title = CompanyService.Text(input.Name, "Título", 150);
        var priority = Choice(input.Category ?? "Normal", Priorities, "a prioridade");
        var due = input.Deadline ?? throw new InvalidData("Informe o prazo da ação.");
        var state = Choice(input.State ?? "Aberto", States, "a situação da ação");
        var measure = CompanyService.Text(input.Control, "Ação corretiva", 1500, state == "Concluído");
        if (!ValidTransition(row.Status, state, id.HasValue, IsAdministrator)) throw new InvalidData("Respeite a sequência Aberto, Em andamento e Concluído. A reabertura exige um administrador.");
        row.ResponsibleId = owner.Id;
        row.ResponsibleName = owner.Label;
        row.Title = title;
        row.Priority = priority;
        row.DueOn = due;
        if (row.Status != state && state == "Concluído")
            audit.Log(row.Id, ActionCompleted, detail: Actions);
        row.Status = state;
        row.Measure = measure;
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(Local(db.SstPreventionActions).Select(item => (int?)item.Number), ct);
            db.SstPreventionActions.Add(row);
        }
        return row.Id;
    }

    private async Task<Guid> SaveProgramAsync(Guid? id, Guid operation, SstPreventionInput input, Upload? cover, CancellationToken ct)
    {
        access.RequireAdmin();
        var programs = Local(db.SstRiskPrograms);
        if (!id.HasValue && await ExistingAsync(programs.Where(row => row.OperationId == operation).Select(row => row.Id), ct) is Guid repeated) return repeated;
        var scope = await ResolveProgramScopeAsync(input.Site, input.Source, input.ExternalEnvironment, ct);
        var row = id.HasValue ? await FindAsync(programs, id.Value, ct) : new SstRiskProgram { CompanyId = Company, BranchId = Branch,
            EstablishmentId = scope.SiteId, GroupId = scope.GroupId, ExternalEnvironmentId = scope.External?.Id, OperationId = operation };
        if (id.HasValue)
        {
            CheckEdit(row, row.GroupId, scope.GroupId, input.Version);
            if (row.EstablishmentId != scope.SiteId || row.ExternalEnvironmentId != scope.External?.Id)
                throw new InvalidData("O recorte do PGR foi definido no cadastro.");
        }
        if (!await HasProgramRisksAsync(scope, [], ct))
            throw new InvalidData("Registre pelo menos um risco ativo no inventário do recorte.");
        var responsible = CompanyService.Text(input.Responsible, "Responsáveis", 250);
        var notes = CompanyService.Text(input.Notes, "Descrição da revisão", 1000, false);
        await UpdateProgramPresentationAsync(row, scope.Employer, input, cover, ct);
        row.Responsible = responsible;
        row.RevisionNote = notes;
        row.ValidUntil = input.Deadline;
        row.IncludeActions = input.IncludeActions;
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(programs.Select(item => (int?)item.Number), ct);
            db.SstRiskPrograms.Add(row);
        }
        return row.Id;
    }

    public async Task SetActiveAsync(string resource, Guid id, int version, bool active, CancellationToken ct)
    {
        Require(resource);
        access.RequireAdmin();
        await LockAsync(ct);
        ISstActiveRecord row = resource switch
        {
            Risks => await FindAsync(Local(db.SstRisks), id, ct),
            Actions => await FindAsync(VisibleActions(), id, ct),
            _ => await FindAsync(Local(db.SstRiskPrograms), id, ct)
        };
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        switch (row)
        {
            case SstRisk risk when active:
                await ActiveGroupAsync(risk.GroupId, ct);
                if (await Local(db.SstRisks).AnyAsync(item => item.Id != risk.Id && item.GroupId == risk.GroupId && item.Active
                    && item.Hazard == risk.Hazard && item.Category == risk.Category, ct)) throw new InvalidData("Já existe uma avaliação ativa para este perigo.");
                break;
            case SstRisk risk:
                await RequireRisksCanBeArchivedAsync([risk], ct);
                break;
            case SstPreventionAction action when active:
                await SetActionOriginAsync(action, (action.RiskId ?? action.InspectionId ?? action.AccidentId)!.Value, linked: true, ct);
                break;
            case SstRiskProgram program when active:
                var scope = await ResolveProgramScopeAsync(program.EstablishmentId, program.GroupId, program.ExternalEnvironmentId, ct);
                if (!await HasProgramRisksAsync(scope, [], ct))
                    throw new InvalidData("Restaure um risco do inventário do recorte antes de restaurar o PGR.");
                break;
            case SstRiskProgram program:
                if ((await ReadReviewOccurrencesAsync(null, program.Id, null, null, ct)).Any(item => item.Pending))
                    throw new InvalidData("Trate as ocorrências em aberto antes de arquivar o PGR.");
                break;
        }
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.prevencao_restaurar" : "sst.prevencao_arquivar", resource, ct);
    }

    internal async Task RequireRisksCanBeArchivedAsync(IReadOnlyList<SstRisk> risks, CancellationToken ct)
    {
        var excluded = risks.Select(risk => risk.Id).ToArray();
        if (await Local(db.SstPreventionActions).AnyAsync(action => action.RiskId.HasValue
            && excluded.Contains(action.RiskId.Value) && action.Active, ct))
            throw new InvalidData("Arquive as ações ativas dos riscos selecionados primeiro.");
        foreach (var risk in risks.DistinctBy(row => row.GroupId))
            await CheckProgramRiskArchiveAsync(risk, excluded, ct);
    }

    private async Task<GroupInfo> ActiveGroupAsync(Guid? id, CancellationToken ct) =>
        await Groups().SingleOrDefaultAsync(row => row.Id == id && row.Active, ct)
        ?? throw new InvalidData("Selecione um grupo de exposição ativo desta filial.");

    private IQueryable<SstInspection> ActionInspections() => Local(db.SstInspections);

    public async Task<string> SourceResourceAsync(Guid id, CancellationToken ct)
    {
        Require(Actions);
        if (await ActionInspections().AnyAsync(row => row.Id == id && (IsAdministrator || row.ResponsibleId == access.User.Id), ct)) return "inspecoes";
        if (await Local(db.SstAccidents).AnyAsync(row => row.Id == id && (IsAdministrator || row.InvestigatorId == access.User.Id), ct)) return "acidentes";
        return Risks;
    }

    private async Task SetActionOriginAsync(SstPreventionAction action, Guid source, bool linked, CancellationToken ct)
    {
        if (!linked || action.RiskId.HasValue)
        {
            var risk = await Local(db.SstRisks).AsNoTracking().SingleOrDefaultAsync(row => row.Id == source && row.Active, ct);
            if (risk is not null)
            {
                action.RiskId = risk.Id;
                action.EstablishmentId = risk.EstablishmentId;
                action.GroupId = risk.GroupId;
                return;
            }
            if (linked) throw new InvalidData("Restaure o risco de origem antes de prosseguir.");
        }
        if (!linked || action.InspectionId.HasValue)
        {
            var inspection = await ActionInspections().AsNoTracking().SingleOrDefaultAsync(row => row.Id == source && row.Active && row.Completed.HasValue
                && row.Deviation != "" && (linked || IsAdministrator || row.ResponsibleId == access.User.Id), ct);
            if (inspection is not null)
            {
                action.InspectionId = inspection.Id;
                action.EstablishmentId = inspection.EstablishmentId;
                action.GroupId = inspection.GroupId;
                return;
            }
            if (linked) throw new InvalidData("Restaure a inspeção de origem antes de prosseguir.");
        }
        var accident = await Local(db.SstAccidents).AsNoTracking().SingleOrDefaultAsync(row => row.Id == source && row.Active
            && row.Status == SstAccidents.Closed && (linked || IsAdministrator || row.InvestigatorId == access.User.Id), ct)
            ?? throw new InvalidData("Selecione um risco ativo, uma inspeção com desvio ou um acidente com investigação concluída na filial.");
        action.AccidentId = accident.Id;
        action.EstablishmentId = accident.EstablishmentId;
        action.GroupId = accident.GroupId;
    }

    private static async Task<T> FindAsync<T>(IQueryable<T> rows, Guid id, CancellationToken ct) where T : class, ISstActiveRecord =>
        await rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static Task<Guid?> ExistingAsync(IQueryable<Guid> rows, CancellationToken ct) => rows.Select(id => (Guid?)id).SingleOrDefaultAsync(ct);

    private static async Task<ushort> NextAsync(IQueryable<int?> numbers, CancellationToken ct)
    {
        var next = (await numbers.MaxAsync(ct) ?? 0) + 1;
        if (next > ushort.MaxValue) throw new InvalidData("A sequência de protocolos da filial atingiu o limite.");
        return (ushort)next;
    }

    private static string Choice(string? value, IReadOnlyList<string> options, string label) => value is not null && options.Contains(value)
        ? value : throw new InvalidData($"Selecione {label}.");

    private static bool ValidTransition(string current, string next, bool existing, bool admin) => next == current || existing && ((current, next) switch
    {
        ("Aberto", "Em andamento") or ("Em andamento", "Concluído") => true,
        ("Concluído", "Em andamento") => admin,
        _ => false
    });

    private static void CheckEdit(ISstActiveRecord row, Guid? previousSource, Guid? source, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o registro antes de editar.");
        if (source != previousSource) throw new InvalidData("O vínculo de origem foi definido no cadastro.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task AuditAsync(Guid id, string action, string resource, CancellationToken ct)
    {
        audit.Log(id, action, detail: resource);
        await db.SaveChangesAsync(ct);
    }
}
