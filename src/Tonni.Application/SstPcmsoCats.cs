using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoCatInput(Guid? Operation = null, Guid? Worker = null, Guid? Role = null, Guid? Group = null,
    string? Receipt = null, string? InitialReceipt = null, DateOnly? IssuedOn = null, string? Communication = null,
    string? Occurrence = null, string? DiseaseCode = null, bool Confirmed = false, int Version = 0);

public sealed record SstPcmsoCatRow(SstPcmsoCat Record, string Worker, string Registration, string Role, string? Group)
{
    public string Code => RecordCode.Format(Record.Number, SstPcmso.CatPrefix);
}

public sealed record SstPcmsoCatPage(IReadOnlyList<SstPcmsoCatRow> Rows, bool HasNext);
public sealed record SstPcmsoCatOption(Guid Id, string Label);
public sealed record SstPcmsoCatOptions(IReadOnlyList<SstPcmsoCatOption> Workers, IReadOnlyList<SstPcmsoCatOption> Roles,
    IReadOnlyList<SstPcmsoCatOption> Groups, Guid? FixedRole, Guid? FixedGroup);
public sealed record SstPcmsoCatCount(string Communication, string Occurrence, string DiseaseCode, int Count);

public sealed partial class SstPcmso
{
    public const string CatPrefix = "CT";
    public const string CatInitial = "Inicial";
    public const string CatReopened = "Reabertura";
    public const string CatDeath = "Comunicação de óbito";
    public const string CatDisease = "Doença";
    public static IReadOnlyList<string> CatCommunications { get; } = [CatInitial, CatReopened, CatDeath];
    public static IReadOnlyList<string> CatOccurrences { get; } = ["Típico", "Trajeto", CatDisease];
    public const string CatReportBasis = "O relatório conta as CATs oficiais registradas no Tonni pela data da emissão. Registros de teste ficam fora.";
    private static readonly Regex CatReceiptPattern = new(@"\A[0-9]\.[0-9]\.[0-9]{19}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex DiseaseCidPattern = new(@"\A[A-Z][0-9]{2}(?:\.?[0-9])?\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public bool MayUseCats => MayReport && access.Unit.Can(Permission.Clinical);

    public async Task<SstPcmsoCatPage> ListCatsAsync(Guid programId, DateOnly? from, DateOnly? to, bool archived, int page, CancellationToken ct)
    {
        var program = await PublishedClinicalProgramAsync(programId, ct);
        if (from is { Year: < 1000 } || to is { Year: < 1000 } || from > to)
            throw new InvalidData("Informe um período de emissão válido.");
        var cats = Cats(program).AsNoTracking().Where(row => row.Active != archived);
        if (from.HasValue) cats = cats.Where(row => row.IssuedOn >= from);
        if (to.HasValue) cats = cats.Where(row => row.IssuedOn <= to);
        var rows = await CatRows(cats).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        await LogAsync(programId, "sst.pcmso_cat_listar", null, ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<SstPcmsoCatRow> ReadCatAsync(Guid programId, Guid id, CancellationToken ct)
    {
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var row = await CatRows(Cats(program).AsNoTracking().Where(item => item.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await LogAsync(id, "sst.pcmso_cat_consultar", null, ct);
        return row;
    }

    public async Task<SstPcmsoCatOptions> CatOptionsAsync(Guid programId, string? search, Guid? selected, CancellationToken ct)
    {
        var program = await PublishedClinicalProgramAsync(programId, ct);
        return await ClinicalOptionsAsync(program, search, selected, true, null, "sst.pcmso_cat_consultar_opcoes", ct);
    }

    private async Task<SstPcmsoCatOptions> ClinicalOptionsAsync(SstPcmsoProgram program, string? search, Guid? selected, bool ownOnly,
        IQueryable<Guid>? eligible, string auditAction, CancellationToken ct)
    {
        var term = CompanyService.Text(search, "Busca", 120, false);
        var roster = Local(db.SstWorkers).AsNoTracking().Where(row => row.EstablishmentId == program.EstablishmentId);
        if (ownOnly) roster = roster.Where(row => row.Employment == SstStructure.DirectEmployment);
        if (eligible is not null) roster = roster.Where(row => eligible.Contains(row.Id));
        var workers = await (from worker in roster
                             join item in Local(db.Catalog).AsNoTracking() on worker.Id equals item.Id
                             where item.Id == selected || term.Length == 0 || item.Name.Contains(term) || item.Code.Contains(term)
                             orderby item.Id == selected descending, item.Active descending, item.Name, item.Id
                             select new SstPcmsoCatOption(worker.Id, item.Name + " · " + item.Code)).Take(60).ToArrayAsync(ct);
        var roles = await Local(db.SstRoles).AsNoTracking().Where(row => row.EstablishmentId == program.EstablishmentId
            && (!program.RoleId.HasValue || row.Id == program.RoleId)).OrderBy(row => row.Sector).ThenBy(row => row.Name)
            .Select(row => new SstPcmsoCatOption(row.Id, row.Sector + " · " + row.Name + (row.Active ? "" : " · Inativa"))).ToArrayAsync(ct);
        var groups = await Local(db.SstGroups).AsNoTracking().Where(row => row.EstablishmentId == program.EstablishmentId
            && (!program.GroupId.HasValue || row.Id == program.GroupId)).OrderBy(row => row.Name)
            .Select(row => new SstPcmsoCatOption(row.Id, row.Name + (row.Active ? "" : " · Inativo"))).ToArrayAsync(ct);
        await LogAsync(program.Id, auditAction, null, ct);
        return new(workers, roles, groups, program.RoleId, program.GroupId);
    }

    public async Task<Guid> SaveCatAsync(Guid programId, Guid? id, SstPcmsoCatInput input, CancellationToken ct)
    {
        RequireClinicalReport();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct, requireReports: true);
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var existing = id.HasValue ? await Cats(program).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord() : null;
        if (existing is not null && existing.Version != input.Version) throw new ConcurrentEdit();
        if (existing is { Active: false }) throw new InvalidData("Restaure o registro para editar.");
        if (existing is null && (input.Operation.GetValueOrDefault() == Guid.Empty || !input.Confirmed))
            throw new InvalidData("Confira o recibo oficial da CAT emitida pelo empregador e confirme antes de cadastrar.");

        var workerId = existing?.WorkerId ?? input.Worker;
        if (!workerId.HasValue || existing is not null && input.Worker.HasValue && input.Worker != workerId)
            throw new InvalidData("Selecione o empregado da comunicação. O vínculo é fixado no cadastro.");
        if (existing is null && !await Local(db.SstWorkers).AnyAsync(row => row.Id == workerId && row.EstablishmentId == program.EstablishmentId
            && row.Employment == SstStructure.DirectEmployment, ct))
            throw new InvalidData("Selecione um empregado do estabelecimento.");
        var role = input.Role;
        if (!role.HasValue || program.RoleId.HasValue && role != program.RoleId || !await Local(db.SstRoles).AnyAsync(row =>
            row.Id == role && row.EstablishmentId == program.EstablishmentId, ct))
            throw new InvalidData("Selecione a função do empregado na data da emissão dentro do recorte do programa.");
        var group = input.Group;
        if (program.GroupId.HasValue && group != program.GroupId || group.HasValue && !await Local(db.SstGroups).AnyAsync(row =>
            row.Id == group && row.EstablishmentId == program.EstablishmentId, ct))
            throw new InvalidData("Selecione um grupo de exposição do recorte do programa.");

        if (input.IssuedOn is not { Year: >= 1000 } issued || issued > SstTrainings.Today)
            throw new InvalidData("Informe a data da emissão oficial, até hoje.");
        if (input.Communication is not { } communication || !CatCommunications.Contains(communication))
            throw new InvalidData("Selecione o tipo da comunicação.");
        if (input.Occurrence is not { } occurrence || !CatOccurrences.Contains(occurrence))
            throw new InvalidData("Selecione o tipo do evento.");
        var receipt = existing?.Receipt ?? CatReceipt(input.Receipt);
        if (existing is not null && !string.IsNullOrWhiteSpace(input.Receipt) && input.Receipt.Trim() != receipt)
            throw new InvalidData("O recibo do cadastro é fixo. Se foi digitado incorretamente, arquive o registro e cadastre o recibo correto.");
        var initial = communication == CatInitial ? "" : CatReceipt(input.InitialReceipt);
        if (receipt == initial) throw new InvalidData("Informe um recibo inicial diferente do recibo desta comunicação.");
        if (initial.Length > 0 && await Local(db.SstPcmsoCats).AsNoTracking().Where(row => row.Receipt == initial)
            .AnyAsync(row => row.WorkerId != workerId || row.Communication != CatInitial || row.IssuedOn > issued, ct))
            throw new InvalidData("Confira o recibo da CAT inicial, o empregado e a data de emissão.");
        if (await Local(db.SstPcmsoCats).AsNoTracking().Where(row => row.InitialReceipt == receipt)
            .AnyAsync(row => row.WorkerId != workerId || communication != CatInitial || row.IssuedOn < issued, ct))
            throw new InvalidData("Confira a data e o tipo da CAT inicial, pois há comunicações vinculadas a este recibo.");
        var cid = (input.DiseaseCode ?? "").Trim().ToUpperInvariant();
        if (occurrence == CatDisease && !DiseaseCidPattern.IsMatch(cid))
            throw new InvalidData("Informe o código CID da doença tal como consta na CAT.");
        cid = occurrence == CatDisease ? cid.Replace(".", "") : "";

        var row = existing;
        if (row is null)
        {
            var repeat = await Local(db.SstPcmsoCats).AsNoTracking().SingleOrDefaultAsync(item => item.OperationId == input.Operation, ct);
            if (repeat is not null)
            {
                if (repeat.EstablishmentId == program.EstablishmentId && repeat.WorkerId == workerId && repeat.RoleId == role
                    && repeat.GroupId == group && repeat.Receipt == receipt && repeat.InitialReceipt == initial && repeat.IssuedOn == issued
                    && repeat.Communication == communication && repeat.Occurrence == occurrence && repeat.DiseaseCode == cid) return repeat.Id;
                throw new ConcurrentEdit("Identificador de cadastro já usado.");
            }
            var next = (await Local(db.SstPcmsoCats).MaxAsync(item => (int?)item.Number, ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de CATs da filial atingiu o limite.");
            row = new SstPcmsoCat { CompanyId = Company, BranchId = Branch, EstablishmentId = program.EstablishmentId,
                WorkerId = workerId.Value, OperationId = input.Operation.GetValueOrDefault(), Receipt = receipt, Number = (ushort)next };
            db.SstPcmsoCats.Add(row);
        }
        else row.Version++;
        row.RoleId = role.Value;
        row.GroupId = group;
        row.InitialReceipt = initial;
        row.IssuedOn = issued;
        row.Communication = communication;
        row.Occurrence = occurrence;
        row.DiseaseCode = cid;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (id is null && error.InnerException is MySqlException { Number: 1062 })
        {
            db.Entry(row).State = EntityState.Detached;
            throw new ConcurrentEdit("Este recibo já consta no registro de CATs. Confira o número antes de continuar.");
        }
        await LogAsync(row.Id, id.HasValue ? "sst.pcmso_cat_editar" : "sst.pcmso_cat_cadastrar", null, ct);
        return row.Id;
    }

    public async Task SetCatActiveAsync(Guid programId, Guid id, SstPcmsoActivation input, CancellationToken ct)
    {
        RequireClinicalReport();
        await SstEncounters.LockClinicalWriteAsync(db, access, ct, requireReports: true);
        var program = await PublishedClinicalProgramAsync(programId, ct);
        var row = await Cats(program).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Active == input.Active) return;
        row.Active = input.Active;
        row.Version++;
        await LogAsync(id, input.Active ? "sst.pcmso_cat_restaurar" : "sst.pcmso_cat_arquivar", null, ct);
    }

    private void RequireClinicalReport()
    {
        Require();
        access.Require(Permission.Clinical);
        access.Require(Permission.Reports);
    }

    private async Task<SstPcmsoProgram> PublishedClinicalProgramAsync(Guid id, CancellationToken ct)
    {
        RequireClinicalReport();
        var program = await FindAsync(id, false, ct);
        if (!await Local(db.SstPcmsoRevisions).AnyAsync(row => row.ProgramId == id, ct)) throw new MissingRecord();
        return program;
    }

    private IQueryable<SstPcmsoCat> Cats(SstPcmsoProgram program) => Local(db.SstPcmsoCats)
        .Where(row => row.EstablishmentId == program.EstablishmentId && (!program.GroupId.HasValue || row.GroupId == program.GroupId)
            && (!program.RoleId.HasValue || row.RoleId == program.RoleId));

    private IQueryable<SstPcmsoCatRow> CatRows(IQueryable<SstPcmsoCat> records) =>
        from cat in records
        join worker in Local(db.Catalog).AsNoTracking() on cat.WorkerId equals worker.Id
        join role in Local(db.SstRoles).AsNoTracking() on cat.RoleId equals role.Id
        join exposure in Local(db.SstGroups).AsNoTracking() on cat.GroupId equals (Guid?)exposure.Id into groups
        from exposure in groups.DefaultIfEmpty()
        orderby cat.IssuedOn descending, cat.Number descending
        select new SstPcmsoCatRow(cat, worker.Name, worker.Code, role.Name, exposure == null ? null : exposure.Name);

    private Task<SstPcmsoCatCount[]> CatCountsAsync(SstPcmsoProgram program, DateOnly from, DateOnly to, CancellationToken ct) =>
        Cats(program).Where(row => row.Active && row.IssuedOn >= from && row.IssuedOn <= to)
            .GroupBy(row => new { row.Communication, row.Occurrence, row.DiseaseCode })
            .Select(group => new { group.Key.Communication, group.Key.Occurrence, group.Key.DiseaseCode, Count = group.Count() })
            .OrderBy(row => row.Communication).ThenBy(row => row.Occurrence).ThenBy(row => row.DiseaseCode)
            .Select(row => new SstPcmsoCatCount(row.Communication, row.Occurrence, row.DiseaseCode, row.Count)).ToArrayAsync(ct);

    private static string CatReceipt(string? value)
    {
        var receipt = (value ?? "").Trim();
        if (CatReceiptPattern.IsMatch(receipt)) return receipt;
        throw new InvalidData("Informe o recibo do eSocial com 23 caracteres, incluindo os dois pontos separadores.");
    }
}
