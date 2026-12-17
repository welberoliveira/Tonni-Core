using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstGroupImportPreview(IReadOnlyList<SstGroupImportLine> Lines, int Sites, int Groups, int Risks, string? Token);
public sealed record SstGroupImportItem(Guid Id, string Name, string Site, int Environments, int Functions, int Risks);
public sealed record SstGroupImportReceipt(Guid Id, ushort Number, string Author, DateTimeOffset Created, IReadOnlyList<SstGroupImportItem> Items)
{
    public string Code => RecordCode.Format(Number, "IG");
}
public sealed record SstGroupImportSummary(Guid Id, ushort Number, string Author, DateTimeOffset Created)
{
    public string Code => RecordCode.Format(Number, "IG");
}

public sealed class SstGroupImports(TonniDb db, SstStructure structure, SstPrevention prevention, Access access, AccessService audit,
    IDataProtectionProvider protection)
{
    public const int PageSize = 25;
    private readonly ITimeLimitedDataProtector _tokens = protection.CreateProtector("Tonni.Sst.Ghe.Importacao.v1").ToTimeLimitedDataProtector();
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    private sealed record SiteGroup(Guid Site, string SiteName, int Version, string Group, RoleVersion[] Roles);
    private sealed record RoleVersion(Guid Id, int Version);
    private sealed record Plan(Guid Id, Guid Company, Guid Branch, Guid Actor, Guid[] Sites, SstGroupSheet.Group[] Groups, SiteGroup[] Targets);

    public async Task<SstGroupImportPreview> PreviewAsync(Guid[] sites, Upload upload, CancellationToken ct)
    {
        structure.Require(SstStructure.Groups);
        var siteIds = sites.Distinct().Order().ToArray();
        if (siteIds.Length is < 1 or > SstGroupSheet.MaxSites)
            throw new InvalidData($"Selecione de 1 a {SstGroupSheet.MaxSites} estabelecimentos da filial.");
        var workbook = await SstGroupSheet.ReadAsync(upload, ct);
        var lines = workbook.Lines.ToList();
        var targets = await ResolveAsync(siteIds, workbook.Groups, lines, ct);
        var plan = new Plan(Guid.NewGuid(), Company, Branch, access.User.Id, siteIds, workbook.Groups, targets);
        var token = lines.All(row => row.Error is null) ? _tokens.Protect(JsonSerializer.Serialize(plan), TimeSpan.FromMinutes(30)) : null;
        audit.Log(Branch, "sst.ghe_importacao_prever", detail: $"Estabelecimentos: {siteIds.Length}. Linhas: {workbook.Lines.Count}.");
        await db.SaveChangesAsync(ct);
        return new(lines, siteIds.Length, workbook.Groups.Length * siteIds.Length,
            workbook.Groups.Sum(group => group.Risks.Length) * siteIds.Length, token);
    }

    public async Task<SstGroupImportReceipt> ConfirmAsync(string? token, CancellationToken ct)
    {
        structure.Require(SstStructure.Groups);
        var plan = Open(token);
        if (plan.Company != Company || plan.Branch != Branch || plan.Actor != access.User.Id) throw new MissingRecord();
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var existing = await Local(db.SstGroupImports).SingleOrDefaultAsync(row => row.Id == plan.Id, ct);
        if (existing is not null) return Receipt(existing);
        var lines = new List<SstGroupImportLine>();
        SiteGroup[] targets;
        try { targets = await ResolveAsync(plan.Sites, plan.Groups, lines, ct); }
        catch (InvalidData) { throw new ConcurrentEdit("Um estabelecimento mudou desde a prévia. Verifique a planilha novamente."); }
        if (lines.Count > 0 || !JsonSerializer.SerializeToUtf8Bytes(targets).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(plan.Targets)))
            throw new ConcurrentEdit("Os cadastros mudaram desde a prévia. Verifique a planilha novamente.");

        var sequence = (await Local(db.SstGroupImports).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0) + 1;
        if (sequence > ushort.MaxValue) throw new InvalidData("A sequência de importações da filial atingiu o limite.");
        var groups = plan.Groups.ToDictionary(row => row.Name);
        var results = new List<SstGroupImportItem>(targets.Length);
        foreach (var target in targets)
        {
            var group = groups[target.Group];
            var id = await structure.SaveAsync(SstStructure.Groups, null, new()
            {
                Parent = target.Site, Name = group.Name, Environment = group.Environment, AdditionalEnvironments = group.AdditionalEnvironments,
                Roles = target.Roles.Select(role => role.Id).ToArray()
            }, ct);
            foreach (var risk in group.Risks)
                await prevention.SaveAsync(SstPrevention.Risks, null, new()
                {
                    Source = id, Name = risk.Name, Category = risk.Category, Exposure = risk.ExposureText,
                    Probability = risk.Probability, Severity = risk.Severity, Control = risk.Control
                }, ct);
            var environmentCount = 1 + (group.AdditionalEnvironments?.Split('\n').Length ?? 0);
            results.Add(new(id, group.Name, target.SiteName, environmentCount, target.Roles.Length, group.Risks.Length));
        }
        var entry = new SstGroupImport
        {
            Id = plan.Id, CompanyId = Company, BranchId = Branch, ActorId = access.User.Id, Number = (ushort)sequence,
            Author = access.User.Name[..Math.Min(access.User.Name.Length, 150)], Created = DateTimeOffset.UtcNow, Result = JsonSerializer.Serialize(results)
        };
        db.SstGroupImports.Add(entry);
        audit.Log(entry.Id, "sst.ghe_importacao_confirmar", detail: $"Grupos: {results.Count}. Riscos: {results.Sum(item => item.Risks)}.");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return Receipt(entry);
    }

    public async Task<SstGroupImportReceipt> ReadAsync(Guid id, CancellationToken ct)
    {
        structure.Require(SstStructure.Groups);
        var row = await Local(db.SstGroupImports).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "sst.ghe_importacao_consultar");
        await db.SaveChangesAsync(ct);
        return Receipt(row);
    }

    public async Task<IReadOnlyList<SstGroupImportSummary>> ListAsync(int page, CancellationToken ct)
    {
        structure.Require(SstStructure.Groups);
        var rows = await Local(db.SstGroupImports).AsNoTracking().OrderByDescending(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize)
            .Select(row => new SstGroupImportSummary(row.Id, row.Number, row.Author, row.Created)).ToArrayAsync(ct);
        audit.Log(Branch, "sst.ghe_importacao_listar");
        await db.SaveChangesAsync(ct);
        return rows;
    }

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private async Task<SiteGroup[]> ResolveAsync(Guid[] sites, SstGroupSheet.Group[] groups, List<SstGroupImportLine> lines, CancellationToken ct)
    {
        var targets = new List<SiteGroup>();
        var groupNames = groups.Select(group => group.Name).ToArray();
        foreach (var siteId in sites)
        {
            var site = await structure.ActiveEstablishmentAsync(siteId, ct);
            var roles = (await Local(db.SstRoles).AsNoTracking().Where(row => row.EstablishmentId == siteId && row.Active)
                .Select(row => new { row.Id, row.Version, row.Sector, row.Name }).ToArrayAsync(ct))
                .ToLookup(row => (ImportSheet.Key(row.Sector), ImportSheet.Key(row.Name)));
            var names = await Local(db.SstGroups).AsNoTracking().Where(row => row.EstablishmentId == site.Id && groupNames.Contains(row.Name))
                .Select(row => row.Name).ToArrayAsync(ct);
            var existing = names.Select(ImportSheet.Key).ToHashSet();
            foreach (var group in groups)
            {
                if (existing.Contains(ImportSheet.Key(group.Name)))
                    lines.Add(new(SstGroupSheet.Tabs[0].Name, group.Roles.FirstOrDefault()?.Line ?? 1, group.Name, site.Name,
                        "Já existe um GHE com esse nome no estabelecimento, inclusive entre os arquivados."));
                var matches = new List<RoleVersion>(group.Roles.Length);
                foreach (var role in group.Roles)
                {
                    var found = roles[(ImportSheet.Key(role.Sector), ImportSheet.Key(role.Name))].ToArray();
                    if (found.Length == 1) matches.Add(new(found[0].Id, found[0].Version));
                    else lines.Add(new(SstGroupSheet.Tabs[0].Name, role.Line, group.Name, site.Name,
                        $"Faça a correspondência com uma única função ativa para “{role.Sector} · {role.Name}” neste estabelecimento."));
                }
                targets.Add(new(site.Id, site.Name, site.Version, group.Name, matches.ToArray()));
            }
        }
        return targets.ToArray();
    }

    private Plan Open(string? token)
    {
        const string invalid = "A prévia expirou ou é inválida. Envie a planilha novamente.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 1_500_000) throw new InvalidData(invalid);
        try { return JsonSerializer.Deserialize<Plan>(_tokens.Unprotect(token)) ?? throw new InvalidData(invalid); }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException) { throw new InvalidData(invalid); }
    }

    private static SstGroupImportReceipt Receipt(SstGroupImport row) =>
        new(row.Id, row.Number, row.Author, row.Created, JsonSerializer.Deserialize<SstGroupImportItem[]>(row.Result) ?? []);
}
