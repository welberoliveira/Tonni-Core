using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoProtocol(string? Kind, string? Procedure, int? IntervalMonths,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SstPcmsoAgeBand[]? AgeBands = null);
public sealed record SstPcmsoPresentation
{
    public string? GroupColor { get; init; }
    public string? ExamColor { get; init; }
    public bool RemoveCover { get; init; }
}
public sealed record SstPcmsoInput(Guid? Site, Guid? Group, Guid? Role, Guid? Doctor, string? Title, DateOnly? StartsOn, DateOnly? EndsOn,
    string? LegalRepresentative, string? RevisionNote, string? Remarks, string? Model, bool ShowWorkerCount, SstPcmsoProtocol[]? Protocols,
    int Version = 0, Guid? Operation = null, SstPcmsoPresentation? Presentation = null);
public sealed record SstPcmsoFilter(Guid? Site, string? Search, string? Status);
public sealed record SstPcmsoRow(Guid Id, ushort Number, string Title, string Employer, string Site, string Doctor, DateOnly StartsOn,
    DateOnly EndsOn, bool Active, int? Revision, bool HasDraft)
{
    public string Code => RecordCode.Format(Number, SstPcmso.Prefix);
    public string Status => SstPcmso.Status(Active, Revision.HasValue, StartsOn, EndsOn, SstTrainings.Today);
}
public sealed record SstPcmsoPage(IReadOnlyList<SstPcmsoRow> Rows, bool HasNext, int Current, int DueSoon, int Overdue);
public sealed record SstPcmsoPublished(Guid Id, int Number, int SourceVersion, Guid DoctorId, string Doctor, string Scope, string Title,
    string RevisionNote, string Protocols, DateOnly StartsOn, DateOnly EndsOn, string Author, DateTimeOffset Created, bool HasWord = false);
public sealed record SstPcmsoDetail(Guid Id, ushort Number, Guid SiteId, bool Active, string Title, string Employer, string Site, string Scope,
    string Doctor, SstPcmsoProgram? Draft, IReadOnlyList<SstPcmsoPublished> Revisions, IReadOnlyList<SstRelationshipHistory> History, int WorkerCount)
{
    public string Code => RecordCode.Format(Number, SstPcmso.Prefix);
    public SstPcmsoPublished? Published => Revisions.FirstOrDefault();
    public string Status => SstPcmso.Status(Active, Published is not null, Published?.StartsOn ?? Draft?.StartsOn ?? default,
        Published?.EndsOn ?? Draft?.EndsOn ?? default, SstTrainings.Today);
}
public sealed record SstPcmsoPublication(int Version, Guid Operation, string? Fingerprint = null);
public sealed record SstPcmsoActivation(int Version, bool Active);

public sealed partial class SstPcmso(TonniDb db, Access access, AccessService audit, SstStructure structure, SstRelationships relationships, SstExams exams,
    SstExamNotices notices, FileVerification verifier)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const string Prefix = "PC";
    public const int PageSize = 25;
    public const int ProtocolLimit = 12;
    public const string DefaultGroupColor = "#D9EBF5";
    public const string DefaultExamColor = "#FFE7CE";
    public static IReadOnlyList<string> Models { get; } = ["Padrão", "Detalhado"];
    public static IReadOnlyList<(string Value, string Label)> States { get; } =
        [("vigentes", "Vigentes"), ("vence", "Vencem em até 30 dias"), ("vencidos", "Vencidos"), ("futuros", "Futuros"),
         ("rascunhos", "Rascunhos"), ("arquivados", "Arquivados")];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool MayManage => access.Unit.Administrator;
    public bool MayReport => access.Unit.Can(Permission.Reports);
    public void Require() => structure.Require();
    public void RequireManage()
    {
        Require();
        access.RequireAdmin();
    }
    private IQueryable<T> Local<T>(IQueryable<T> source) where T : IBranchRecord => source.Where(item => item.CompanyId == Company && item.BranchId == Branch);

    internal static IQueryable<SstPcmsoRevision> Latest(TonniDb db) => db.SstPcmsoRevisions.Where(row => !db.SstPcmsoRevisions.Any(other =>
        other.CompanyId == row.CompanyId && other.BranchId == row.BranchId && other.ProgramId == row.ProgramId && other.Number > row.Number));

    public static string Status(bool active, bool published, DateOnly start, DateOnly end, DateOnly today) => !active ? "Arquivado"
        : !published ? "Rascunho" : end < today ? "Vencido" : start > today ? "Futuro" : "Vigente";

    public static IReadOnlyList<SstPcmsoProtocol> Protocols(string json) => JsonSerializer.Deserialize<SstPcmsoProtocol[]>(json, Json) ?? [];

    public async Task<SstPcmsoPage> ListAsync(SstPcmsoFilter filter, int page, CancellationToken ct)
    {
        Require();
        var today = SstTrainings.Today;
        var soon = today.AddDays(30);
        var manage = MayManage;
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var number = RecordCode.Parse(term, Prefix);
        var programs = Local(db.SstPcmsoPrograms).AsNoTracking();
        var revisions = Local(Latest(db)).AsNoTracking();
        var rows = from program in programs
                   join site in Local(db.SstEstablishments) on program.EstablishmentId equals site.Id
                   join unit in Local(db.ClientUnits) on site.ClientUnitId equals unit.Id
                   join client in db.Clients on unit.ClientId equals client.Id
                   join person in Local(db.SstProfessionals) on program.DoctorId equals person.Id
                   join issued in revisions on program.Id equals issued.ProgramId into editions
                   from published in editions.DefaultIfEmpty()
                   where (!filter.Site.HasValue || program.EstablishmentId == filter.Site) && (manage || published != null)
                      && (number.HasValue ? program.Number == number : term.Length == 0 || (manage && (program.Title.Contains(term) || person.Name.Contains(term)))
                          || site.Name.Contains(term) || client.Name.Contains(term) || published != null && (published.Title.Contains(term) || published.Doctor.Contains(term)))
                   select new { program.Id, program.Number, Title = published == null ? program.Title : published.Title,
                       Employer = client.Name, Site = site.Name, Doctor = published == null ? person.Name : published.Doctor,
                       StartsOn = published == null ? program.StartsOn : published.StartsOn, EndsOn = published == null ? program.EndsOn : published.EndsOn,
                       program.Active, Revision = published == null ? (int?)null : published.Number,
                       HasDraft = manage && (published == null || program.Version != published.SourceVersion) };
        var current = await rows.CountAsync(row => row.Active && row.Revision.HasValue && row.StartsOn <= today && row.EndsOn >= today, ct);
        var due = await rows.CountAsync(row => row.Active && row.Revision.HasValue && row.StartsOn <= today && row.EndsOn >= today && row.EndsOn <= soon, ct);
        var overdue = await rows.CountAsync(row => row.Active && row.Revision.HasValue && row.EndsOn < today, ct);
        rows = filter.Status switch
        {
            null or "" => rows.Where(row => row.Active),
            "vigentes" => rows.Where(row => row.Active && row.Revision.HasValue && row.StartsOn <= today && row.EndsOn >= today),
            "vence" => rows.Where(row => row.Active && row.Revision.HasValue && row.StartsOn <= today && row.EndsOn >= today && row.EndsOn <= soon),
            "vencidos" => rows.Where(row => row.Active && row.Revision.HasValue && row.EndsOn < today),
            "futuros" => rows.Where(row => row.Active && row.Revision.HasValue && row.StartsOn > today),
            "rascunhos" => rows.Where(row => row.Active && !row.Revision.HasValue),
            "arquivados" => rows.Where(row => !row.Active),
            _ => throw new InvalidData("Selecione uma situação válida para o PCMSO.")
        };
        var result = await rows.OrderBy(row => row.EndsOn).ThenBy(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new SstPcmsoRow(row.Id, row.Number, row.Title, row.Employer, row.Site, row.Doctor, row.StartsOn, row.EndsOn,
                row.Active, row.Revision, row.HasDraft)).ToArrayAsync(ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize, current, due, overdue);
    }

    public async Task<SstPcmsoDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, false, ct);
        var revisions = await Local(db.SstPcmsoRevisions).AsNoTracking().Where(item => item.ProgramId == id).OrderByDescending(item => item.Number)
            .Select(item => new SstPcmsoPublished(item.Id, item.Number, item.SourceVersion, item.DoctorId, item.Doctor, item.Scope, item.Title,
                item.RevisionNote, item.Protocols, item.StartsOn, item.EndsOn, item.Author, item.Created, item.WordContent != null)).ToArrayAsync(ct);
        if (revisions.Length == 0 && !MayManage) throw new MissingRecord();
        var site = await SiteAsync(row.EstablishmentId, ct);
        var doctor = await Local(db.SstProfessionals).Where(person => person.Id == row.DoctorId).Select(person => person.Name).SingleAsync(ct);
        var scope = await ScopeAsync(row.EstablishmentId, row.GroupId, row.RoleId, false, ct);
        var history = await (from entry in Local(db.Audit).AsNoTracking()
            join author in db.Accounts.AsNoTracking() on entry.ActorId equals author.Id
            where entry.EntityId == id && (entry.Action == "sst.pcmso_cadastrar" || entry.Action == "sst.pcmso_editar"
                || entry.Action == "sst.pcmso_emitir" || entry.Action == "sst.pcmso_situacao" || entry.Action == "sst.pcmso_programar")
            orderby entry.Created descending, entry.Id descending
            select new SstRelationshipHistory(entry.Action, author.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);
        var published = revisions.FirstOrDefault();
        return new(row.Id, row.Number, row.EstablishmentId, row.Active, published?.Title ?? row.Title, site.Employer, site.Name,
            published?.Scope ?? scope, published?.Doctor ?? doctor, MayManage ? row : null, revisions, history, await Workers(row).CountAsync(ct));
    }

    public Task<Guid> SaveAsync(Guid? id, SstPcmsoInput input, CancellationToken ct) => SaveAsync(id, input, null, ct);

    public async Task<Guid> SaveAsync(Guid? id, SstPcmsoInput input, Upload? cover, CancellationToken ct)
    {
        RequireManage();
        await LockAsync(ct);
        var operation = input.Operation is Guid token && token != Guid.Empty ? token : Guid.NewGuid();
        var programs = Local(db.SstPcmsoPrograms);
        if (!id.HasValue && await programs.AsNoTracking().Where(item => item.OperationId == operation).Select(item => (Guid?)item.Id)
            .SingleOrDefaultAsync(ct) is Guid previous) return previous;
        var site = await structure.ActiveEstablishmentAsync(input.Site, ct);
        await ScopeAsync(site.Id, input.Group, input.Role, true, ct);
        if (input.StartsOn is not { Year: >= 1000 } start || input.EndsOn is not { Year: >= 1000 } end || start > end)
            throw new InvalidData("O fim da vigência deve ser igual ou posterior ao início.");
        var doctor = await DoctorAsync(input.Doctor, site.ClientUnitId, start, ct);
        var protocols = Normalize(input.Protocols);
        var model = input.Model ?? Models[0];
        if (!Models.Contains(model)) throw new InvalidData("Selecione um modelo de documento válido.");
        var row = id.HasValue ? await FindAsync(id.Value, true, ct) : new SstPcmsoProgram
        { CompanyId = Company, BranchId = Branch, EstablishmentId = site.Id, GroupId = input.Group, RoleId = input.Role, OperationId = operation };
        if (id.HasValue)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active) throw new InvalidData("Restaure o programa antes de editar.");
            if (row.EstablishmentId != site.Id || row.GroupId != input.Group || row.RoleId != input.Role)
                throw new InvalidData("O estabelecimento e o recorte são definidos no cadastro do programa.");
        }
        var title = CompanyService.Text(input.Title, "Nome do programa", 150);
        var legal = CompanyService.Text(input.LegalRepresentative, "Responsável legal", 150, false);
        var note = CompanyService.Text(input.RevisionNote, "Descrição da revisão", 1000, false);
        var remarks = CompanyService.Text(input.Remarks, "Considerações finais", 4000, false);
        await UpdatePresentationAsync(row, input.Presentation, cover, ct);
        row.Title = title;
        row.DoctorId = doctor.Id;
        row.StartsOn = start;
        row.EndsOn = end;
        row.LegalRepresentative = legal;
        row.RevisionNote = note;
        row.Remarks = remarks;
        row.ShowWorkerCount = input.ShowWorkerCount;
        row.Model = model;
        row.Protocols = JsonSerializer.Serialize(protocols, Json);
        if (id.HasValue) row.Version++;
        else
        {
            var next = (await programs.Select(item => (int?)item.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de programas chegou ao limite.");
            row.Number = (ushort)next;
            db.SstPcmsoPrograms.Add(row);
        }
        await LogAsync(row.Id, id.HasValue ? "sst.pcmso_editar" : "sst.pcmso_cadastrar", null, ct);
        return row.Id;
    }

    public async Task ActivateAsync(Guid id, SstPcmsoActivation input, CancellationToken ct)
    {
        RequireManage();
        await LockAsync(ct);
        var row = await FindAsync(id, true, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Active == input.Active) return;
        if (input.Active)
        {
            await structure.ActiveEstablishmentAsync(row.EstablishmentId, ct);
            await ScopeAsync(row.EstablishmentId, row.GroupId, row.RoleId, true, ct);
        }
        row.Active = input.Active;
        row.Version++;
        await LogAsync(id, "sst.pcmso_situacao", row.Active ? "Restaurado" : "Arquivado", ct);
    }

    private static IReadOnlyList<SstPcmsoProtocol> Normalize(SstPcmsoProtocol[]? input)
    {
        if (input is null || input.Length > ProtocolLimit) throw new InvalidData($"Informe até {ProtocolLimit} protocolos de exames.");
        var rules = new List<SstPcmsoProtocol>();
        foreach (var rule in input)
        {
            if (rule is null) throw new InvalidData("Confira as linhas do programa de exames.");
            if (string.IsNullOrWhiteSpace(rule.Kind) && string.IsNullOrWhiteSpace(rule.Procedure) && !rule.IntervalMonths.HasValue && rule.AgeBands is not { Length: > 0 }) continue;
            if (!SstExams.Kinds.Contains(rule.Kind) || rule.IntervalMonths is < 1 or > 120)
                throw new InvalidData("Em cada protocolo, selecione o tipo e, se houver periodicidade, informe entre 1 e 120 meses.");
            var procedure = CompanyService.Text(rule.Procedure, "Procedimento", 300);
            if (rules.Any(item => item.Kind == rule.Kind && string.Equals(item.Procedure, procedure, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidData("Já existe um protocolo para este tipo e procedimento no programa.");
            rules.Add(new(rule.Kind, procedure, rule.IntervalMonths, NormalizeAgeBands(rule)));
        }
        if (rules.Count == 0) throw new InvalidData("Inclua pelo menos um protocolo de exames.");
        return rules;
    }

    private async Task<SstProfessional> DoctorAsync(Guid? id, Guid employer, DateOnly day, CancellationToken ct)
    {
        if (!id.HasValue || id == Guid.Empty) throw new InvalidData("Selecione o médico responsável.");
        await relationships.ResolveAsync(id.Value, employer, day, ct);
        var doctor = await Local(db.SstProfessionals).AsNoTracking().SingleAsync(person => person.Id == id, ct);
        if (doctor.Category != SstClinicalGrant.ClinicalCategory || doctor.Credential.Length == 0)
            throw new InvalidData("Selecione um profissional de Medicina com credencial registrada.");
        return doctor;
    }

    private async Task<(Guid EmployerId, string Employer, string Name)> SiteAsync(Guid id, CancellationToken ct)
    {
        var result = await (from site in Local(db.SstEstablishments).AsNoTracking()
            join unit in Local(db.ClientUnits) on site.ClientUnitId equals unit.Id
            join client in db.Clients on unit.ClientId equals client.Id
            where site.Id == id select new { EmployerId = unit.Id, Employer = client.Name, site.Name }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        return (result.EmployerId, result.Employer, result.Name);
    }

    private async Task<string> ScopeAsync(Guid site, Guid? group, Guid? role, bool active, CancellationToken ct)
    {
        if (group.HasValue && role.HasValue) throw new InvalidData("Selecione um grupo de exposição ou uma função para este programa.");
        if (group.HasValue)
            return await Local(db.SstGroups).Where(row => row.Id == group && row.EstablishmentId == site && (!active || row.Active))
                .Select(row => row.Name).SingleOrDefaultAsync(ct) ?? throw new InvalidData("Selecione um grupo do estabelecimento.");
        if (role.HasValue)
            return await Local(db.SstRoles).Where(row => row.Id == role && row.EstablishmentId == site && (!active || row.Active))
                .Select(row => row.Name).SingleOrDefaultAsync(ct) ?? throw new InvalidData("Selecione uma função do estabelecimento.");
        return "Todo o estabelecimento";
    }

    private IQueryable<SstWorker> Workers(SstPcmsoProgram program) => from worker in Local(db.SstWorkers).AsNoTracking()
        join person in Local(db.Catalog) on worker.Id equals person.Id
        where person.Active && worker.EstablishmentId == program.EstablishmentId && (!program.RoleId.HasValue || worker.RoleId == program.RoleId)
            && (!program.GroupId.HasValue || Local(db.SstGroupWorkers).Any(link => link.GroupId == program.GroupId && link.WorkerId == worker.Id))
        select worker;

    private async Task<SstPcmsoProgram> FindAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var rows = Local(db.SstPcmsoPrograms);
        if (!tracking) rows = rows.AsNoTracking();
        return await rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid id, string action, string? detail, CancellationToken ct)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }
}
