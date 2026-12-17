using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstImportPreviewLine(int Line, string Code, string Name, string Sector, string Role,
    DateOnly? Admission, string Employment, string Status, string? Error);
public sealed record SstImportPreview(IReadOnlyList<SstImportPreviewLine> Rows, string? Token)
{
    public int Errors => Rows.Count(row => row.Error is not null);
    public int Inserted => Rows.Count(row => row.Status == SstWorkerImports.Insert);
    public int Linked => Rows.Count(row => row.Status == SstWorkerImports.Link);
    public int Unchanged => Rows.Count(row => row.Status == SstWorkerImports.Unchanged);
}

public sealed record SstImportResultRow(int Line, Guid Worker, string Status);
public sealed record SstImportReceipt(Guid Id, ushort Number, Guid EstablishmentId, string Establishment, string Author, DateTimeOffset Created,
    int Inserted, int Linked, int Unchanged, IReadOnlyList<SstImportResultRow>? Rows = null)
{
    public string Code => RecordCode.Format(Number, "IM");
}

public sealed class SstWorkerImports(TonniDb db, SstStructure structure, Access access, AccessService audit, IDataProtectionProvider protector)
{
    public const string Insert = "Cadastrar";
    public const string Link = "Vincular cadastro anterior";
    public const string Unchanged = "Sem alteração";
    public const int PageSize = 25;
    private readonly ITimeLimitedDataProtector _tokens = protector.CreateProtector("Tonni.Sst.Trabalhadores.Importacao.v1").ToTimeLimitedDataProtector();
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    private sealed record PlanLine(SstSheetWorker Source, SstImportPreviewLine Notice, Guid? Role, int? RoleVersion, Guid? Catalog, int? CatalogVersion);
    private sealed record ImportPlan(Guid Operation, Guid Company, Guid Branch, Guid Actor, Guid Establishment, int EstablishmentVersion, PlanLine[] Lines);

    public static byte[] Template() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(SstWorkerSheet.Template)).ToArray();

    public async Task<SstImportPreview> PreviewAsync(Guid establishment, Upload upload, CancellationToken ct)
    {
        structure.Require(SstStructure.Workers);
        var parent = await structure.ActiveEstablishmentAsync(establishment, ct);
        var source = await SstWorkerSheet.ReadAsync(upload, ct);
        var lines = await PlanAsync(establishment, source, ct);
        var plan = new ImportPlan(Guid.NewGuid(), Company, Branch, access.User.Id, establishment, parent.Version, lines);
        var token = lines.All(line => line.Notice.Error is null) ? _tokens.Protect(JsonSerializer.Serialize(plan), TimeSpan.FromMinutes(30)) : null;
        audit.Log(establishment, "sst.importacao_prever", detail: $"Linhas: {lines.Length}");
        await db.SaveChangesAsync(ct);
        return new(lines.Select(line => line.Notice).ToArray(), token);
    }

    public async Task<SstImportReceipt> ConfirmAsync(string? token, CancellationToken ct)
    {
        structure.Require(SstStructure.Workers);
        var plan = Open(token);
        if (plan.Company != Company || plan.Branch != Branch || plan.Actor != access.User.Id) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var previous = await Visible().SingleOrDefaultAsync(row => row.Id == plan.Operation, ct);
        if (previous is not null) return await ReceiptAsync(previous, ct);
        SstEstablishment parent;
        try { parent = await structure.ActiveEstablishmentAsync(plan.Establishment, ct); }
        catch (InvalidData) { throw new ConcurrentEdit("O estabelecimento mudou de situação. Gere uma nova prévia."); }
        var current = await PlanAsync(parent.Id, plan.Lines.Select(line => line.Source).ToArray(), ct);
        if (parent.Version != plan.EstablishmentVersion || !current.SequenceEqual(plan.Lines))
            throw new ConcurrentEdit("O cadastro mudou desde a prévia. Confira a planilha em uma nova prévia.");
        var results = new List<SstImportResultRow>(current.Length);
        foreach (var line in current)
        {
            if (line.Notice.Status == Unchanged)
            {
                results.Add(new(line.Source.Line, line.Catalog!.Value, Unchanged));
                continue;
            }
            var worker = await structure.SaveWorkerAsync(line.Catalog, new()
            {
                Parent = parent.Id, Role = line.Role, Name = line.Notice.Name, Code = line.Notice.Code, AdmittedOn = line.Notice.Admission,
                Employment = line.Notice.Employment, Version = line.CatalogVersion ?? 0
            }, line.Catalog.HasValue, ct);
            audit.Log(worker, line.Catalog.HasValue ? "sst.estrutura_vincular" : "sst.estrutura_cadastrar", detail: SstStructure.Workers);
            results.Add(new(line.Source.Line, worker, line.Notice.Status));
        }
        var next = (await Local(db.SstWorkerImports).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0) + 1;
        if (next > ushort.MaxValue) throw new InvalidData("A sequência de importações da filial atingiu o limite.");
        var record = new SstWorkerImport { Id = plan.Operation, CompanyId = Company, BranchId = Branch, EstablishmentId = parent.Id, ActorId = access.User.Id,
            Number = (ushort)next, Author = access.User.Name[..Math.Min(access.User.Name.Length, 150)], Created = DateTimeOffset.UtcNow,
            Inserted = results.Count(row => row.Status == Insert), Linked = results.Count(row => row.Status == Link),
            Unchanged = results.Count(row => row.Status == Unchanged), Result = JsonSerializer.Serialize(results) };
        db.SstWorkerImports.Add(record);
        audit.Log(record.Id, "sst.importacao_confirmar", detail: $"Cadastros: {record.Inserted}. Vínculos: {record.Linked}. Mantidos: {record.Unchanged}.");
        await db.SaveChangesAsync(ct);
        return ToReceipt(record, parent.Name) with { Rows = results };
    }

    public async Task<IReadOnlyList<SstImportReceipt>> ListAsync(Guid? establishment, int page, CancellationToken ct)
    {
        structure.Require(SstStructure.Workers);
        var query = from row in Visible().AsNoTracking()
                    join parent in Local(db.SstEstablishments).AsNoTracking() on row.EstablishmentId equals parent.Id
                    where !establishment.HasValue || row.EstablishmentId == establishment
                    orderby row.Number descending
                    select new SstImportReceipt(row.Id, row.Number, row.EstablishmentId, parent.Name, row.Author, row.Created,
                        row.Inserted, row.Linked, row.Unchanged, null);
        var rows = await query.Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize).ToArrayAsync(ct);
        audit.Log(Branch, "sst.importacao_listar");
        await db.SaveChangesAsync(ct);
        return rows;
    }

    public async Task<SstImportReceipt> ReadAsync(Guid id, CancellationToken ct)
    {
        structure.Require(SstStructure.Workers);
        var row = await Visible().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var record = await ReceiptAsync(row, ct);
        audit.Log(id, "sst.importacao_consultar");
        await db.SaveChangesAsync(ct);
        return record;
    }

    private ImportPlan Open(string? token)
    {
        const string invalid = "A prévia expirou ou é inválida. Envie a planilha novamente.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2_500_000) throw new InvalidData(invalid);
        try
        {
            return JsonSerializer.Deserialize<ImportPlan>(_tokens.Unprotect(token)) ?? throw new InvalidData(invalid);
        }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException)
        { throw new InvalidData(invalid); }
    }

    private async Task<PlanLine[]> PlanAsync(Guid establishment, IReadOnlyList<SstSheetWorker> rows, CancellationToken ct)
    {
        static string Key(string value) => SstWorkerSheet.Key(value);
        var roles = await Local(db.SstRoles).AsNoTracking().Where(row => row.EstablishmentId == establishment && row.Active)
            .Select(row => new { row.Id, row.Name, row.Sector, row.Version }).ToArrayAsync(ct);
        var coded = rows.Where(row => row.Error is null && row.Code.Length > 0).Select(row => row.Code.ToUpperInvariant()).Distinct().ToArray();
        var matching = coded.Length == 0 ? [] : await (from item in Local(db.Catalog).AsNoTracking()
                              join person in Local(db.SstWorkers).AsNoTracking() on item.Id equals person.Id into profiles
                              from person in profiles.DefaultIfEmpty()
                              where coded.Contains(item.Code)
                              select new ExistingWorker(item.Id, item.Code, item.Name, item.Active, item.Version,
                                  person != null ? person.EstablishmentId : null, person != null ? person.RoleId : null,
                                  person != null ? person.AdmittedOn : null, person != null ? person.Employment : null)).ToArrayAsync(ct);
        var workers = matching.ToLookup(row => Key(row.Code));
        var duplicates = rows.Where(row => row.Code.Length > 0).GroupBy(row => Key(row.Code)).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet();
        var byRole = roles.ToLookup(row => (Key(row.Sector), Key(row.Name)));
        var lines = new List<PlanLine>(rows.Count);
        foreach (var source in rows)
        {
            var notice = new SstImportPreviewLine(source.Line, source.Code, source.Name, source.Sector, source.Role, source.Admission, source.Employment, "Corrigir", null);
            PlanLine Error(string message) => new(source, notice with { Error = message }, null, null, null, null);
            if (source.Error is not null) { lines.Add(Error(source.Error)); continue; }
            if (source.Code.Length > 0 && duplicates.Contains(Key(source.Code))) { lines.Add(Error("A matrícula aparece mais de uma vez na planilha.")); continue; }
            try
            {
                var employment = SstStructure.EmploymentKinds.SingleOrDefault(kind => Key(kind) == Key(source.Employment));
                var (name, code) = SstStructure.WorkerData(new() { Name = source.Name, Code = source.Code, Employment = employment, AdmittedOn = source.Admission });
                notice = notice with { Name = name, Code = code, Employment = employment! };
            }
            catch (InvalidData error) { lines.Add(Error(error.Message)); continue; }
            var options = byRole[(Key(source.Sector), Key(source.Role))].ToArray();
            if (options.Length != 1) { lines.Add(Error("Confira o setor e a função ativa no estabelecimento selecionado.")); continue; }
            var role = options[0];
            notice = notice with { Sector = role.Sector, Role = role.Name };
            var matches = workers[Key(notice.Code)].ToArray();
            if (matches.Length == 0) { lines.Add(new(source, notice with { Status = Insert }, role.Id, role.Version, null, null)); continue; }
            var worker = matches[0];
            if (matches.Length != 1 || !string.Equals(worker.Code, notice.Code, StringComparison.OrdinalIgnoreCase) || Key(worker.Name) != Key(notice.Name))
            { lines.Add(Error("A matrícula já existe com outros dados. Confira a ficha individual.")); continue; }
            if (!worker.Active) { lines.Add(Error("Restaure o cadastro arquivado antes de importar essa matrícula.")); continue; }
            notice = notice with { Name = worker.Name, Code = worker.Code };
            if (!worker.Establishment.HasValue)
                lines.Add(new(source, notice with { Status = Link }, role.Id, role.Version, worker.Id, worker.Version));
            else if (worker.Establishment == establishment && worker.Role == role.Id && worker.Admission == source.Admission && worker.Employment == notice.Employment)
                lines.Add(new(source, notice with { Status = Unchanged }, role.Id, role.Version, worker.Id, worker.Version));
            else lines.Add(Error("A matrícula já está vinculada a outros dados. Edite a ficha individual se precisar alterá-los."));
        }
        return lines.ToArray();
    }

    private sealed record ExistingWorker(Guid Id, string Code, string Name, bool Active, int Version, Guid? Establishment, Guid? Role, DateOnly? Admission, string? Employment);
    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord => set.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstWorkerImport> Visible() => Local(db.SstWorkerImports).Where(row => access.Unit.Administrator || row.ActorId == access.User.Id);

    private async Task<SstImportReceipt> ReceiptAsync(SstWorkerImport row, CancellationToken ct)
    {
        var name = await Local(db.SstEstablishments).Where(parent => parent.Id == row.EstablishmentId).Select(parent => parent.Name).SingleAsync(ct);
        return ToReceipt(row, name) with { Rows = JsonSerializer.Deserialize<SstImportResultRow[]>(row.Result) ?? [] };
    }

    private static SstImportReceipt ToReceipt(SstWorkerImport row, string name) => new(row.Id, row.Number, row.EstablishmentId, name,
        row.Author, row.Created, row.Inserted, row.Linked, row.Unchanged);
}
