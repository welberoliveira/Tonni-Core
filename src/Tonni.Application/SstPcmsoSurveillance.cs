using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoFollowupInput(Guid? Operation = null, Guid? Worker = null, Guid? Role = null, Guid? Group = null,
    DateOnly? From = null, DateOnly? Through = null, int Version = 0);
public sealed record SstPcmsoDiseaseInput(Guid? Operation = null, Guid? Worker = null, string? Cid = null,
    DateOnly? ConfirmedOn = null, DateOnly? EndedOn = null, bool Confirmed = false, int Version = 0);
public sealed record SstPcmsoFollowupRow(SstPcmsoFollowup Record, string Worker, string Registration, string Role);
public sealed record SstPcmsoDiseaseRow(SstPcmsoDisease Record, string Worker, string Registration);
public sealed record SstPcmsoSurveillancePage<T>(IReadOnlyList<T> Rows, bool HasNext);

public sealed partial class SstPcmso
{
    public const string FollowupPrefix = "AO";
    public const string DiseasePrefix = "DO";
    private const string FollowupAudit = "sst.pcmso_acompanhamento";
    private const string DiseaseAudit = "sst.pcmso_doenca";

    public async Task<SstPcmsoSurveillancePage<SstPcmsoFollowupRow>> FollowupListAsync(Guid programId, bool archived, int page, CancellationToken ct)
    {
        var program = await PublishedClinicalProgramAsync(programId, ct);
        return await SurveillancePageAsync(programId, FollowupRows(ScopedFollowup(program).AsNoTracking().Where(row => row.Active != archived)),
            page, FollowupAudit, ct);
    }

    public async Task<SstPcmsoSurveillancePage<SstPcmsoDiseaseRow>> DiseaseListAsync(Guid programId, bool archived, int page, CancellationToken ct)
    {
        var program = await PublishedClinicalProgramAsync(programId, ct);
        return await SurveillancePageAsync(programId, DiseaseRows(ScopedDiseases(program).AsNoTracking().Where(row => row.Active != archived)),
            page, DiseaseAudit, ct);
    }

    public async Task<SstPcmsoFollowupRow> ReadFollowupAsync(Guid programId, Guid id, CancellationToken ct)
    {
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var row = await FollowupRows(ScopedFollowup(program).AsNoTracking().Where(item => item.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await LogAsync(id, FollowupAudit + "_consultar", null, ct);
        return row;
    }

    public async Task<SstPcmsoDiseaseRow> ReadDiseaseAsync(Guid programId, Guid id, CancellationToken ct)
    {
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var row = await DiseaseRows(ScopedDiseases(program).AsNoTracking().Where(item => item.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await LogAsync(id, DiseaseAudit + "_consultar", null, ct);
        return row;
    }

    public async Task<SstPcmsoCatOptions> SurveillanceOptionsAsync(Guid programId, bool disease, string? search, Guid? selected, CancellationToken ct)
    {
        var program = await PublishedClinicalProgramAsync(programId, ct);
        return await ClinicalOptionsAsync(program, search, selected, false, disease && RestrictedScope(program) ? ScopeWorkers(program) : null,
            (disease ? DiseaseAudit : FollowupAudit) + "_consultar_opcoes", ct);
    }

    public async Task<Guid> SaveFollowupAsync(Guid programId, Guid? id, SstPcmsoFollowupInput input, CancellationToken ct)
    {
        RequireClinicalReport();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct, requireReports: true);
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var row = id is Guid record ? await ScopedFollowup(program).SingleOrDefaultAsync(item => item.Id == record, ct) ?? throw new MissingRecord() : null;
        CheckVersion(row, input.Version, input.Operation.GetValueOrDefault());
        var worker = await SurveillanceWorkerAsync(program, row?.WorkerId, input.Worker, false, ct);
        if (input.Role is not Guid role || (program.RoleId.HasValue && program.RoleId != role)
            || !await Local(db.SstRoles).AnyAsync(item => item.Id == role && item.EstablishmentId == program.EstablishmentId, ct))
            throw new InvalidData("Selecione uma função do recorte do programa.");
        if (program.GroupId.HasValue && input.Group != program.GroupId || input.Group is Guid group
            && !await Local(db.SstGroups).AnyAsync(item => item.Id == group && item.EstablishmentId == program.EstablishmentId, ct))
            throw new InvalidData("Selecione um grupo do recorte do programa.");
        var start = ConfirmedDay(input.From, "a data de início do acompanhamento");
        var end = input.Through;
        if (end is { Year: < 1000 } || end < start || end > SstTrainings.Today)
            throw new InvalidData("O último dia de acompanhamento deve estar entre o início e hoje.");

        if (row is null)
        {
            var previous = await Local(db.SstPcmsoFollowups).AsNoTracking().SingleOrDefaultAsync(item => item.OperationId == input.Operation, ct);
            if (previous is not null)
                return previous.WorkerId == worker && previous.EstablishmentId == program.EstablishmentId && previous.RoleId == role
                    && previous.GroupId == input.Group && previous.From == start && previous.Through == end
                    ? previous.Id : throw new ConcurrentEdit("Identificador de cadastro já usado.");
        }
        await CheckFollowupOverlapAsync(row?.Id, worker, start, end, ct);
        if (row is null)
        {
            var next = (await Local(db.SstPcmsoFollowups).MaxAsync(item => (int?)item.Number, ct) ?? 0) + 1;
            row = new SstPcmsoFollowup { CompanyId = Company, BranchId = Branch, EstablishmentId = program.EstablishmentId,
                WorkerId = worker, OperationId = input.Operation.GetValueOrDefault(), Number = SurveillanceNumber(next) };
            db.SstPcmsoFollowups.Add(row);
        }
        else row.Version++;
        row.RoleId = role;
        row.GroupId = input.Group;
        row.From = start;
        row.Through = end;
        await LogAsync(row.Id, FollowupAudit + (id.HasValue ? "_editar" : "_cadastrar"), null, ct);
        return row.Id;
    }

    public async Task<Guid> SaveDiseaseAsync(Guid programId, Guid? id, SstPcmsoDiseaseInput input, CancellationToken ct)
    {
        RequireClinicalReport();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct, requireReports: true);
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var row = id is Guid record ? await ScopedDiseases(program).SingleOrDefaultAsync(item => item.Id == record, ct) ?? throw new MissingRecord() : null;
        CheckVersion(row, input.Version, input.Operation.GetValueOrDefault());
        if (row is null && !input.Confirmed)
            throw new InvalidData("Confirme que a doença relacionada ao trabalho consta do prontuário revisado pela equipe clínica.");
        var worker = await SurveillanceWorkerAsync(program, row?.WorkerId, input.Worker, true, ct);
        var cid = (input.Cid ?? "").Trim().ToUpperInvariant();
        if (!DiseaseCidPattern.IsMatch(cid)) throw new InvalidData("Informe o código CID tal como consta no prontuário.");
        cid = cid.Replace(".", "");
        var start = ConfirmedDay(input.ConfirmedOn, "a data de confirmação no prontuário");
        var end = input.EndedOn;
        if (end is { Year: < 1000 } || end <= start || end > SstTrainings.Today)
            throw new InvalidData("O primeiro dia sem a doença ativa deve ser posterior à confirmação e até hoje.");

        if (row is null)
        {
            var previous = await Local(db.SstPcmsoDiseases).AsNoTracking().SingleOrDefaultAsync(item => item.OperationId == input.Operation, ct);
            if (previous is not null)
                return previous.WorkerId == worker && previous.EstablishmentId == program.EstablishmentId && previous.Cid == cid
                    && previous.ConfirmedOn == start && previous.EndedOn == end
                    ? previous.Id : throw new ConcurrentEdit("Identificador de cadastro já usado.");
        }
        await CheckDiseaseOverlapAsync(row?.Id, worker, cid, start, end, ct);
        if (row is null)
        {
            var next = (await Local(db.SstPcmsoDiseases).MaxAsync(item => (int?)item.Number, ct) ?? 0) + 1;
            row = new SstPcmsoDisease { CompanyId = Company, BranchId = Branch, EstablishmentId = program.EstablishmentId,
                WorkerId = worker, OperationId = input.Operation.GetValueOrDefault(), Number = SurveillanceNumber(next) };
            db.SstPcmsoDiseases.Add(row);
        }
        else row.Version++;
        row.Cid = cid;
        row.ConfirmedOn = start;
        row.EndedOn = end;
        await LogAsync(row.Id, DiseaseAudit + (id.HasValue ? "_editar" : "_cadastrar"), null, ct);
        return row.Id;
    }

    public async Task SetFollowupActiveAsync(Guid programId, Guid id, SstPcmsoActivation input, CancellationToken ct)
    {
        RequireClinicalReport();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct, requireReports: true);
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var row = await ScopedFollowup(program).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Active == input.Active) return;
        if (input.Active) await CheckFollowupOverlapAsync(id, row.WorkerId, row.From, row.Through, ct);
        await SetSurveillanceActiveAsync(row, input.Active, FollowupAudit, ct);
    }

    public async Task SetDiseaseActiveAsync(Guid programId, Guid id, SstPcmsoActivation input, CancellationToken ct)
    {
        RequireClinicalReport();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct, requireReports: true);
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var row = await ScopedDiseases(program).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Active == input.Active) return;
        if (input.Active) await CheckDiseaseOverlapAsync(id, row.WorkerId, row.Cid, row.ConfirmedOn, row.EndedOn, ct);
        await SetSurveillanceActiveAsync(row, input.Active, DiseaseAudit, ct);
    }

    private async Task SetSurveillanceActiveAsync(ISstActiveRecord row, bool active, string action, CancellationToken ct)
    {
        row.Active = active;
        row.Version++;
        await LogAsync(row.Id, action + (active ? "_restaurar" : "_arquivar"), null, ct);
    }

    private async Task<SstPcmsoSurveillancePage<T>> SurveillancePageAsync<T>(Guid program, IQueryable<T> source, int page, string action, CancellationToken ct)
    {
        var rows = await source.Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        await LogAsync(program, action + "_listar", null, ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    private async Task<Guid> SurveillanceWorkerAsync(SstPcmsoProgram program, Guid? existing, Guid? selected, bool disease, CancellationToken ct)
    {
        if (existing.HasValue && selected.HasValue && existing != selected)
            throw new InvalidData("O trabalhador é definido no cadastro.");
        var id = existing ?? selected;
        if (!id.HasValue || !await Local(db.SstWorkers).AnyAsync(row => row.Id == id && row.EstablishmentId == program.EstablishmentId, ct))
            throw new InvalidData("Selecione um trabalhador do estabelecimento.");
        if (disease && RestrictedScope(program) && !await ScopeWorkers(program).ContainsAsync(id.Value, ct))
            throw new InvalidData("Inclua o período de acompanhamento do trabalhador neste recorte.");
        return id.Value;
    }

    private static void CheckVersion(ISstActiveRecord? record, int version, Guid operation)
    {
        if (record is null && operation == Guid.Empty) throw new InvalidData("Atualize o formulário antes de cadastrar.");
        if (record is not null && record.Version != version) throw new ConcurrentEdit();
        if (record is { Active: false }) throw new InvalidData("Restaure o registro para editar.");
    }

    private static DateOnly ConfirmedDay(DateOnly? input, string label) => input is { Year: >= 1000 } day && day <= SstTrainings.Today
        ? day : throw new InvalidData($"Informe {label}, até hoje.");
    private static ushort SurveillanceNumber(int next) => next <= ushort.MaxValue ? (ushort)next
        : throw new InvalidData("A sequência de registros da filial atingiu o limite.");
    private static bool RestrictedScope(SstPcmsoProgram program) => program.RoleId.HasValue || program.GroupId.HasValue;

    private IQueryable<SstPcmsoFollowup> ScopedFollowup(SstPcmsoProgram program) => Local(db.SstPcmsoFollowups)
        .Where(item => item.EstablishmentId == program.EstablishmentId && (!program.RoleId.HasValue || item.RoleId == program.RoleId)
            && (!program.GroupId.HasValue || item.GroupId == program.GroupId));
    private IQueryable<Guid> ScopeWorkers(SstPcmsoProgram program) => ScopedFollowup(program).Where(row => row.Active).Select(row => row.WorkerId);
    private IQueryable<SstPcmsoDisease> SiteDiseases(SstPcmsoProgram program) => Local(db.SstPcmsoDiseases)
        .Where(item => item.EstablishmentId == program.EstablishmentId);
    private IQueryable<SstPcmsoDisease> ScopedDiseases(SstPcmsoProgram program) => RestrictedScope(program)
        ? SiteDiseases(program).Where(item => ScopeWorkers(program).Contains(item.WorkerId)) : SiteDiseases(program);

    private async Task CheckFollowupOverlapAsync(Guid? id, Guid worker, DateOnly start, DateOnly? end, CancellationToken ct)
    {
        if (await Local(db.SstPcmsoFollowups).AnyAsync(row => row.Active && row.WorkerId == worker && row.Id != id
            && (row.Through == null || row.Through >= start) && (end == null || row.From <= end), ct))
            throw new InvalidData("O trabalhador já tem um período de acompanhamento que coincide com essas datas.");
    }

    private async Task CheckDiseaseOverlapAsync(Guid? id, Guid worker, string cid, DateOnly start, DateOnly? end, CancellationToken ct)
    {
        if (await Local(db.SstPcmsoDiseases).AnyAsync(row => row.Active && row.WorkerId == worker && row.Cid == cid && row.Id != id
            && (row.EndedOn == null || row.EndedOn > start) && (end == null || row.ConfirmedOn < end), ct))
            throw new InvalidData("Já existe um caso ativo com este CID nas datas informadas. Atualize o registro existente.");
    }

    private IQueryable<SstPcmsoFollowupRow> FollowupRows(IQueryable<SstPcmsoFollowup> records) =>
        from entry in records
        join worker in Local(db.Catalog).AsNoTracking() on entry.WorkerId equals worker.Id
        join role in Local(db.SstRoles).AsNoTracking() on entry.RoleId equals role.Id
        orderby entry.From descending, entry.Number descending
        select new SstPcmsoFollowupRow(entry, worker.Name, worker.Code, role.Sector + " · " + role.Name);

    private IQueryable<SstPcmsoDiseaseRow> DiseaseRows(IQueryable<SstPcmsoDisease> records) =>
        from entry in records
        join worker in Local(db.Catalog).AsNoTracking() on entry.WorkerId equals worker.Id
        orderby entry.ConfirmedOn descending, entry.Number descending
        select new SstPcmsoDiseaseRow(entry, worker.Name, worker.Code);
}
