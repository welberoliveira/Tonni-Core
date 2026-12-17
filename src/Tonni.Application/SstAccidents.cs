using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstAccidentInput(Guid? Establishment, Guid? Worker, Guid? Group, Guid? Investigator, DateTimeOffset? Occurred,
    string? Description, string? Findings, string? Status, int Version = 0, Guid? Operation = null, string? AccidentType = null);
public sealed record SstAccidentView(SstAccident Record, IReadOnlyList<SstEvidenceRow> Evidence,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<SstAccidentEsocial>? Esocial = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<SstAccidentAbsence>? Absences = null)
{
    public string Code => RecordCode.Format(Record.Number, "AC");
}
public sealed record SstAccidentEsocial(Guid Id, string Code, Guid AccidentId, string Environment, string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? AbsenceEndOn = null);
public sealed record SstAccidentFilter(string? Search, Guid? Establishment, string? Status, bool Archived, DateOnly? From = null,
    DateOnly? To = null, string? EsocialStatus = null, string? EsocialEnvironment = null, bool IncludeArchived = false, int? PageSize = null,
    string? AccidentType = null, Guid? Employer = null, string? EmployerGroup = null);
public sealed record SstAccidentPageResult(IReadOnlyList<SstAccidentView> Rows, bool HasNext);
public sealed record SstAccidentDraftData(Guid Id, string Code, string Employer, string Establishment, string Name,
    string Registration, DateTimeOffset Occurred, string Reviewer, DateTimeOffset Created, string? AccidentType = null);
public sealed record SstAccidentCount(string Status, int Count);

public sealed partial class SstAccidents(TonniDb db, SstStructure structure, SstPrevention prevention, Access access, AccessService audit,
    IObjectStore storage, FileVerification verifier)
{
    public const int PageSize = 25;
    public const string NoEsocialEvent = "Sem evento visível";
    public const string Open = "Aberto";
    public const string Investigating = "Em investigação";
    public const string Closed = "Concluído";
    public static IReadOnlyList<string> Statuses { get; } = [Open, Investigating, Closed];
    public const string Unclassified = "Sem classificação";
    public static IReadOnlyDictionary<string, string> AccidentTypes { get; } = new Dictionary<string, string>
    {
        ["Típico"] = "1", ["Doença ocupacional"] = "2", ["Trajeto"] = "3"
    };
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool Administrator => access.Unit.Administrator;
    public bool CanReport => access.Unit.Can(Permission.Reports);
    public bool CanPrepare => access.Unit.Can(Permission.Clinical);
    private IQueryable<SstAccident> Assigned => Local(db.SstAccidents).Where(row => Administrator || row.InvestigatorId == access.User.Id);
    private IQueryable<SstAccident> Visible => Local(db.SstAccidents).Where(row => Administrator || row.InvestigatorId == access.User.Id
        || CanPrepare && row.Status == Closed || Local(db.SstPreventionActions).Any(action => action.Active && action.AccidentId == row.Id && action.ResponsibleId == access.User.Id));
    public void Require() => structure.Require();
    public bool CanEdit(SstAccident row) => row.Active && row.Status != Closed && (Administrator || row.InvestigatorId == access.User.Id);
    public bool CanOpenAction(SstAccident row) => row.Active && row.Status == Closed && (Administrator || row.InvestigatorId == access.User.Id);

    public async Task<IReadOnlyList<SstAccidentView>> ListAsync(string? search, Guid? establishment, string? status, bool archived,
        int page, CancellationToken ct, DateOnly? from = null, DateOnly? to = null) =>
        (await BrowseAsync(new(search, establishment, status, archived, from, to), page, ct)).Rows;

    public async Task<SstAccidentPageResult> BrowseAsync(SstAccidentFilter filter, int page, CancellationToken ct)
    {
        Require();
        var rows = Filtered(filter);
        if (filter.AccidentType == Unclassified) rows = rows.Where(row => row.AccidentType == null);
        else if (!string.IsNullOrEmpty(filter.AccidentType))
        {
            if (!AccidentTypes.ContainsKey(filter.AccidentType)) throw new InvalidData("Selecione um tipo de ocorrência válido.");
            rows = rows.Where(row => row.AccidentType == filter.AccidentType);
        }
        if (!string.IsNullOrWhiteSpace(filter.Status)) rows = rows.Where(row => row.Status == filter.Status);
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "AC");
            rows = number.HasValue ? rows.Where(row => row.Number == number) : rows.Where(row => row.Worker.Contains(term)
                || row.Registration.Contains(term) || row.Establishment.Contains(term) || row.Investigator.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(filter.EsocialStatus) || !string.IsNullOrWhiteSpace(filter.EsocialEnvironment))
        {
            access.Require(Permission.Clinical);
            var events = AccidentEvents();
            if (!string.IsNullOrWhiteSpace(filter.EsocialEnvironment))
            {
                if (!SstEsocialProfiles.Environments.Contains(filter.EsocialEnvironment)) throw new InvalidData("Selecione um ambiente válido do eSocial.");
                events = events.Where(item => item.Record.Environment == filter.EsocialEnvironment);
            }
            if (filter.EsocialStatus == NoEsocialEvent) rows = rows.Where(row => !events.Any(item => item.Record.SourceId == row.Id));
            else
            {
                if (!string.IsNullOrWhiteSpace(filter.EsocialStatus))
                {
                    if (!SstEsocialEvents.Statuses.Contains(filter.EsocialStatus)) throw new InvalidData("Selecione uma situação válida do S-2210.");
                    events = events.Where(item => item.Status == filter.EsocialStatus);
                }
                rows = rows.Where(row => events.Any(item => item.Record.SourceId == row.Id));
            }
        }
        var size = SstEsocialEvents.NormalizePageSize(filter.PageSize);
        var result = await rows.OrderByDescending(row => row.Occurred).ThenByDescending(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size + 1).ToArrayAsync(ct);
        var currentPage = result.Take(size).ToArray();
        var ids = currentPage.Select(row => row.Id).ToArray();
        var eventsByAccident = CanPrepare ? await EventStatusesAsync(ids, ct) : null;
        var absences = CanPrepare ? await LinkedAbsencesAsync(ids, ct) : null;
        await AuditAsync(Branch, "sst.acidente_listar", ct);
        return new(currentPage.Select(row => new SstAccidentView(row, [], eventsByAccident?[row.Id].ToArray(),
            absences?[row.Id].ToArray())).ToArray(), result.Length > size);
    }

    private IQueryable<SstEsocialEvents.CurrentEventRevision> AccidentEvents() =>
        SstEsocialEvents.CurrentVisibleRevisions(db, access).Where(item => item.Record.Kind == SstEsocialSources.Accident);

    private async Task<ILookup<Guid, SstAccidentEsocial>> EventStatusesAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return Array.Empty<SstAccidentEsocial>().ToLookup(item => item.AccidentId);
        var events = await AccidentEvents().Where(item => ids.Contains(item.Record.SourceId))
            .OrderBy(item => item.Record.Environment)
            .Select(item => new { item.Record.Id, item.Record.SequenceNumber, item.Record.SourceId, item.Record.Environment, item.Status })
            .ToArrayAsync(ct);
        return events.ToLookup(item => item.SourceId, item => new SstAccidentEsocial(item.Id,
            RecordCode.Format(item.SequenceNumber, SstEsocialEvents.Prefix), item.SourceId, item.Environment, item.Status));
    }

    public async Task<IReadOnlyList<SstEmployerSiteOption>> SiteOptionsAsync(CancellationToken ct)
    {
        Require();
        return await (from site in Local(db.SstEstablishments).AsNoTracking()
                      join unit in Local(db.ClientUnits) on site.ClientUnitId equals unit.Id
                      join employer in db.Clients on unit.ClientId equals employer.Id
                      where site.Active && unit.Active || Visible.Any(row => row.EstablishmentId == site.Id)
                      orderby employer.Name, unit.Id, site.Name, site.Id
                      select new SstEmployerSiteOption(site.Id, unit.Id, employer.Name, unit.EmployerGroup, site.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstAccidentCount>> TotalsAsync(Guid? establishment, DateOnly? from, DateOnly? to, CancellationToken ct,
        Guid? employer = null, string? employerGroup = null)
    {
        Require();
        access.Require(Permission.Reports);
        var totals = await Filtered(new(null, establishment, null, false, from, to, Employer: employer, EmployerGroup: employerGroup))
            .GroupBy(row => row.Status)
            .Select(group => new SstAccidentCount(group.Key, group.Count())).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.acidente_painel", ct);
        return Statuses.Select(status => totals.SingleOrDefault(item => item.Status == status) ?? new(status, 0)).ToArray();
    }

    private IQueryable<SstAccident> Filtered(SstAccidentFilter filter)
    {
        if (filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 } || filter.From > filter.To)
            throw new InvalidData("Informe um período de ocorrência válido.");
        var rows = Visible.AsNoTracking();
        if (!filter.IncludeArchived) rows = rows.Where(row => row.Active != filter.Archived);
        if (filter.Establishment is Guid site) rows = rows.Where(row => row.EstablishmentId == site);

        var employerGroup = CompanyService.Text(filter.EmployerGroup, "Grupo do empregador", 100, false);
        if (filter.Employer.HasValue || employerGroup.Length > 0)
        {
            var matchingSites = SstEmployerScope.Sites(db, access, filter.Employer, employerGroup).Select(site => site.Id);
            rows = rows.Where(row => matchingSites.Contains(row.EstablishmentId));
        }
        if (filter.From is DateOnly firstDay)
        {
            var start = StartOfDay(firstDay);
            rows = rows.Where(row => row.Occurred >= start);
        }
        if (filter.To is DateOnly lastDay && lastDay < DateOnly.MaxValue)
        {
            var end = StartOfDay(lastDay.AddDays(1));
            rows = rows.Where(row => row.Occurred < end);
        }
        return rows;
    }

    internal static DateTimeOffset StartOfDay(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        if (SaoPaulo.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(local, SaoPaulo.GetUtcOffset(local)).ToUniversalTime();
    }

    public async Task<SstAccidentView> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var files = await Local(db.SstAccidentEvidence).AsNoTracking().Where(file => file.AccidentId == id).OrderBy(file => file.Created).ThenBy(file => file.Id)
            .Select(file => new SstEvidenceRow(file.Id, file.Name, file.Author, file.Created)).ToArrayAsync(ct);
        await AuditAsync(id, "sst.acidente_consultar", ct);
        var events = CanPrepare ? (await EventStatusesAsync([id], ct))[id].ToArray() : null;
        var absences = CanPrepare ? (await LinkedAbsencesAsync([id], ct))[id].ToArray() : null;
        return new(row, files, events, absences);
    }

    public async Task<Guid> SaveAsync(Guid? id, SstAccidentInput input, Upload? upload, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var operation = input.Operation is Guid token && token != Guid.Empty ? token : Guid.NewGuid();
        if (!id.HasValue && await Assigned.Where(row => row.OperationId == operation).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid repeated)
            return repeated;
        var row = id is Guid record ? await FindAsync(record, ct) : new SstAccident { CompanyId = Company, BranchId = Branch, OperationId = operation };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active || row.Status == Closed) throw new InvalidData("A investigação concluída ou arquivada está disponível para consulta.");
        var status = input.Status ?? Open;
        if (status != row.Status && !(id.HasValue && (row.Status, status) is (Open, Investigating) or (Investigating, Closed)))
            throw new InvalidData("Registre a ocorrência, inicie a investigação e conclua nessa ordem.");
        if (input.Occurred is not DateTimeOffset occurred || occurred.UtcDateTime.Year < 1000 || occurred > DateTimeOffset.UtcNow)
            throw new InvalidData("Informe uma data e hora de ocorrência válidas até agora.");
        var description = CompanyService.Text(input.Description, "Descrição da ocorrência", 1500);
        var type = string.IsNullOrWhiteSpace(input.AccidentType) ? row.AccidentType : input.AccidentType;
        if (type is not null && !AccidentTypes.ContainsKey(type)) throw new InvalidData("Selecione um tipo de ocorrência válido.");
        if (id.HasValue && OccurrenceDay(occurred) != OccurrenceDay(row.Occurred)
            && await HasEarlierLinkedAbsenceAsync(row.Id, OccurrenceDay(occurred), ct))
            throw new InvalidData("A data da ocorrência precisa anteceder ou coincidir com o início dos afastamentos vinculados.");
        var findings = CompanyService.Text(input.Findings, "Apuração e medidas propostas", 2500, status == Closed);
        var owner = (await prevention.AssigneesAsync(ct)).SingleOrDefault(person => person.Id == input.Investigator)
            ?? throw new InvalidData("Selecione um investigador com permissão operacional da filial.");
        if (id.HasValue && (row.EstablishmentId != input.Establishment || row.WorkerId != input.Worker || row.GroupId != input.Group))
            throw new InvalidData("O estabelecimento, o trabalhador e o grupo de exposição são definidos na abertura.");
        if (!id.HasValue) await SetOriginAsync(row, input, ct);
        var data = upload is null ? null : await SstPrevention.ReadEvidenceAsync(upload, verifier, false, ct);

        row.Occurred = occurred.ToUniversalTime();
        row.AccidentType = type;
        row.LastChangedAt = DateTimeOffset.UtcNow;
        row.Description = description;
        row.Findings = findings;
        row.Status = status;
        row.InvestigatorId = owner.Id;
        row.Investigator = owner.Label;
        if (id.HasValue) row.Version++;
        else
        {
            var next = (await Local(db.SstAccidents).Select(item => (int?)item.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de acidentes da filial atingiu o limite.");
            row.Number = (ushort)next;
            db.SstAccidents.Add(row);
        }
        string? stored = null;
        try
        {
            if (data is not null && !await Local(db.SstAccidentEvidence).AnyAsync(item => item.AccidentId == row.Id && item.OperationId == operation, ct))
            {
                stored = $"{Company:N}/{Branch:N}/sst-acidentes/{Guid.NewGuid():N}";
                await storage.PutAsync(stored, data.Bytes, data.Media, ct);
                db.SstAccidentEvidence.Add(new() { CompanyId = Company, BranchId = Branch, AccidentId = row.Id, OperationId = operation,
                    Name = data.Name, MediaType = data.Media, ObjectKey = stored, Author = Author(), Created = DateTimeOffset.UtcNow });
                audit.Log(row.Id, "sst.acidente_anexar");
            }
            await AuditAsync(row.Id, status == Closed ? "sst.acidente_concluir" : id.HasValue ? "sst.acidente_editar" : "sst.acidente_registrar", ct);
        }
        catch
        {
            if (stored is not null)
            {
                try { await storage.DeleteAsync(stored, CancellationToken.None); }
                catch (Amazon.Runtime.AmazonServiceException) { /* Objects without a database link remain private. */ }
            }
            throw;
        }
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active)
        {
            await structure.ActiveEstablishmentAsync(row.EstablishmentId, ct);
            if (row.GroupId.HasValue && !await Local(db.SstGroups).AnyAsync(item => item.Id == row.GroupId && item.Active, ct))
                throw new InvalidData("Restaure o grupo de exposição antes de restaurar o acidente.");
        }
        else if (await Local(db.SstPreventionActions).AnyAsync(action => action.AccidentId == id && action.Active, ct))
            throw new InvalidData("Arquive as ações ativas vinculadas antes de arquivar o acidente.");
        row.Active = active;
        row.LastChangedAt = DateTimeOffset.UtcNow;
        row.Version++;
        await AuditAsync(id, active ? "sst.acidente_restaurar" : "sst.acidente_arquivar", ct);
    }

    public async Task<SstPreventionFile> EvidenceAsync(Guid id, Guid file, CancellationToken ct)
    {
        Require();
        if (!await Visible.AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var found = await Local(db.SstAccidentEvidence).AsNoTracking().SingleOrDefaultAsync(row => row.AccidentId == id && row.Id == file, ct)
            ?? throw new MissingRecord();
        var bytes = await storage.GetAsync(found.ObjectKey, ct) ?? throw new MissingRecord();
        await AuditAsync(file, "sst.acidente_baixar", ct);
        return new(bytes, found.Name, found.MediaType);
    }

    public async Task<SstPreventionFile> ReportAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var view = await ReadAsync(id, ct);
        var row = view.Record;
        var lines = new List<string> { $"{view.Code} · {row.Status}", $"Empregador: {row.Employer}", $"Estabelecimento: {row.Establishment}",
            $"Trabalhador: {row.Worker} · {row.Registration}", $"Ocorrência: {TimeZoneInfo.ConvertTime(row.Occurred, SaoPaulo):dd/MM/yyyy HH:mm}",
            $"Tipo de ocorrência: {row.AccidentType ?? Unclassified}",
            $"Investigador: {row.Investigator}", "", "Descrição da ocorrência", row.Description, "", "Apuração e medidas propostas", row.Findings };
        lines.AddRange(view.Evidence.Select(file => $"Evidência: {file.Name} · {file.Author}"));
        await AuditAsync(id, "sst.acidente_exportar", ct);
        return new(PdfReport.Create("Investigação de acidente de SST", lines), $"{view.Code}.pdf");
    }

    public async Task<SstAccidentDraftData?> DraftAsync(Guid id, bool prepare, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Clinical);
        if (prepare) await LockAsync(ct);
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var previous = await Local(db.SstAccidentDrafts).AsNoTracking().SingleOrDefaultAsync(item => item.AccidentId == id, ct);
        if (previous is not null)
        {
            await AuditAsync(previous.Id, "sst.acidente_rascunho_consultar", ct);
            return JsonSerializer.Deserialize<SstAccidentDraftData>(previous.Snapshot);
        }
        if (!prepare) return null;
        if (!row.Active || row.Status != Closed) throw new InvalidData("Conclua a investigação ativa para preparar o rascunho.");
        var draft = new SstAccidentDraft { CompanyId = Company, BranchId = Branch, AccidentId = id, ReviewerId = access.User.Id,
            Reviewer = Author(), Created = DateTimeOffset.UtcNow };
        var data = new SstAccidentDraftData(draft.Id, RecordCode.Format(row.Number, "AC"), row.Employer, row.Establishment,
            row.Worker, row.Registration, row.Occurred, draft.Reviewer, draft.Created, row.AccidentType);
        draft.Snapshot = JsonSerializer.Serialize(data);
        db.SstAccidentDrafts.Add(draft);
        await AuditAsync(id, "sst.acidente_rascunho_preparar", ct);
        return data;
    }

    private async Task SetOriginAsync(SstAccident row, SstAccidentInput input, CancellationToken ct)
    {
        var site = await structure.ActiveEstablishmentAsync(input.Establishment, ct);
        var worker = await structure.GetAsync(SstStructure.Workers, input.Worker ?? Guid.Empty, ct);
        if (!worker.Active || worker.Form.Parent != site.Id) throw new InvalidData("Selecione um trabalhador ativo deste estabelecimento.");
        if (input.Group.HasValue && !await Local(db.SstGroups).AnyAsync(groupRow => groupRow.Id == input.Group && groupRow.Active && groupRow.EstablishmentId == site.Id
            && Local(db.SstGroupWorkers).Any(member => member.GroupId == groupRow.Id && member.WorkerId == worker.Id), ct))
            throw new InvalidData("Selecione um grupo ativo ao qual o trabalhador está vinculado.");
        var employer = await (from unit in Local(db.ClientUnits) join client in db.Clients on unit.ClientId equals client.Id
                              where unit.Id == site.ClientUnitId select client.Name).SingleAsync(ct);
        row.WorkerId = worker.Id;
        row.Worker = worker.Title;
        row.Registration = worker.Form.Code ?? "";
        row.Employer = employer;
        row.EstablishmentId = site.Id;
        row.Establishment = site.Name;
        row.GroupId = input.Group;
    }

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord => rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private async Task<SstAccident> FindAsync(Guid id, CancellationToken ct) => await Assigned.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private string Author() => access.User.Name[..Math.Min(150, access.User.Name.Length)];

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
