using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarCompanyExportRow(Guid Id, string Code, DateTimeOffset Requested, DateTimeOffset? Generated,
    DateTimeOffset? Expires, string Status, bool CanDownload);

public sealed record SolarCompanyExportsView(bool Allowed, IReadOnlyList<SolarCompanyExportRow> Rows);

public sealed class SolarCompanyExports(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection, TimeProvider clock)
{
    public const string Path = "/administracao/dados-da-empresa";
    public const string JobKind = "solar.empresa_exportar";
    internal const int MaximumArchiveBytes = 64 * 1024 * 1024;
    private const int PartSize = 1024 * 1024;
    private static readonly TimeSpan GenerationWindow = TimeSpan.FromDays(1);
    private static readonly TimeSpan DownloadWindow = TimeSpan.FromDays(7);
    private static readonly string[] ExportPermissions = [Permission.Clients, Permission.Reports, Permission.Operations, Permission.Finance];

    public async Task<SolarCompanyExportsView> ReadAsync(CancellationToken ct)
    {
        RequireAdministrator();
        var company = access.CompanyId;
        var actor = access.User.Id;
        var scope = await ScopeAsync(company, actor, ct);
        var rows = await (from export in db.SolarCompanyExports.AsNoTracking()
            join job in db.Jobs.AsNoTracking() on export.Id equals job.Id
            where export.CompanyId == company && export.RequestedBy == actor && job.CompanyId == company
                && job.BranchId == export.BranchId && job.Kind == JobKind
            orderby export.Requested descending, export.Number descending
            select new { Export = export, job.Failed, job.LastError }).Take(25).ToArrayAsync(ct);

        var now = clock.GetUtcNow();
        return new(scope is not null, rows.Select(row =>
        {
            var item = row.Export;
            var sameScope = scope is not null && scope.Digest == item.BranchScope;
            var status = row.Failed.HasValue ? row.LastError switch
            {
                JobKind + ".permissao" => "Interrompida por permissão",
                JobKind + ".dados" => "Interrompida por dados ou limite do pacote",
                _ => "Interrompida após retentativas"
            } : item.Expires is { } expiry ? expiry <= now ? "Expirada" : sameScope ? "Disponível" : "Escopo alterado"
                : item.Requested + GenerationWindow <= now ? "Prazo de geração vencido" : "Aguardando geração";
            return new SolarCompanyExportRow(item.Id, Code(item.Number), item.Requested, item.Generated, item.Expires, status,
                sameScope && item.Expires > now && item.PartCount > 0);
        }).ToArray());
    }

    public async Task<Guid> RequestAsync(Guid operation, CancellationToken ct)
    {
        RequireAdministrator();
        if (operation == Guid.Empty) throw new InvalidData("Recarregue a página antes de solicitar uma cópia.");
        var company = access.CompanyId;
        var actor = access.User.Id;
        var headquarters = access.Units.Single(row => row.CompanyId == company && row.IsHeadquarters && row.Active && row.Administrator).BranchId;
        if (!await DbScope.LockActiveBranchAsync(db, company, headquarters, ct)) throw new AccessDenied();
        var scope = await ScopeAsync(company, actor, ct) ?? throw new AccessDenied();
        var own = db.SolarCompanyExports.AsNoTracking().Where(row => row.CompanyId == company && row.RequestedBy == actor);
        if (await own.AnyAsync(row => row.Id == operation, ct)) return operation;
        if (await db.SolarCompanyExports.AsNoTracking().AnyAsync(row => row.Id == operation, ct)) throw new ConcurrentEdit();
        var now = clock.GetUtcNow();
        var since = now - GenerationWindow;
        var pending = await (from export in own
            join job in db.Jobs.AsNoTracking() on export.Id equals job.Id
            where export.BranchScope == scope.Digest && export.Generated == null && export.Requested > since
                && job.CompanyId == company && job.BranchId == headquarters && job.Kind == JobKind && job.Failed == null && job.Done == null
            select (Guid?)export.Id).FirstOrDefaultAsync(ct);
        if (pending.HasValue) return pending.Value;

        db.SolarCompanyExports.Add(new() { Id = operation, CompanyId = company, BranchId = headquarters, RequestedBy = actor,
            BranchScope = scope.Digest, Requested = now });
        db.Jobs.Add(new() { Id = operation, CompanyId = company, BranchId = headquarters, Kind = JobKind, Available = now });
        audit.Log(operation, "solar.empresa_exportacao_solicitar", branch: headquarters);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit(); }
        return operation;
    }

    public async Task<(string Name, byte[] Bytes)> DownloadAsync(Guid id, CancellationToken ct)
    {
        RequireAdministrator();
        var company = access.CompanyId;
        var actor = access.User.Id;
        var scope = await ScopeAsync(company, actor, ct) ?? throw new AccessDenied();
        var now = clock.GetUtcNow();
        var item = await db.SolarCompanyExports.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.CompanyId == company
            && row.RequestedBy == actor && row.BranchScope == scope.Digest && row.Expires > now && row.PartCount > 0, ct)
            ?? throw new MissingRecord();
        var protector = Protector(item);
        using var output = new MemoryStream();
        var position = 0;
        await foreach (var part in db.SolarCompanyExportParts.AsNoTracking()
            .Where(row => row.CompanyId == company && row.BranchId == item.BranchId && row.ExportId == id)
            .OrderBy(row => row.Position).AsAsyncEnumerable().WithCancellation(ct))
        {
            if (part.Position != position++) throw new MissingRecord();
            byte[] chunk;
            try { chunk = protector.Unprotect(part.Content); }
            catch (CryptographicException) { throw new MissingRecord(); }
            if (chunk.Length is <= 0 or > PartSize || output.Length + chunk.Length > MaximumArchiveBytes) throw new MissingRecord();
            await output.WriteAsync(chunk, ct);
        }

        var bytes = output.ToArray();
        if (item.Expires <= clock.GetUtcNow() || position != item.PartCount || item.Digest != Convert.ToHexString(SHA256.HashData(bytes)))
            throw new MissingRecord();
        audit.Log(id, "solar.empresa_exportacao_baixar", branch: item.BranchId);
        await db.SaveChangesAsync(ct);
        return ($"dados-empresa-{Code(item.Number)}.zip", bytes);
    }

    public async Task<Guid?> GenerateAsync(QueuedJob job, CancellationToken ct)
    {
        if (db.ProductSlug != "energia-solar" || job.Kind != JobKind) throw new MissingRecord();
        if (!await DbScope.LockOpenSolarCompanyAsync(db, job.CompanyId, ct)) throw new AccessDenied();
        var item = await db.SolarCompanyExports.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == job.Id
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId, ct) ?? throw new MissingRecord();
        if (item.Generated.HasValue) return item.Id;
        if (item.Requested + GenerationWindow <= clock.GetUtcNow())
            throw new InvalidData("O prazo para gerar a cópia venceu. Solicite outra exportação.");
        var scope = await ScopeAsync(item.CompanyId, item.RequestedBy, ct);
        if (scope is null || scope.Digest != item.BranchScope || scope.Headquarters != item.BranchId) throw new AccessDenied();
        DbScope.Actor(db, item.RequestedBy, false, "");
        DbScope.Context(db, item.CompanyId, scope.Units.Select(row => row.Id), null);
        var bytes = await new SolarCompanyArchive(db, item.CompanyId, scope.Units).BuildAsync(ct);
        var protector = Protector(item);
        item.PartCount = 0;
        foreach (var part in bytes.Chunk(PartSize))
            db.SolarCompanyExportParts.Add(new() { CompanyId = item.CompanyId, BranchId = item.BranchId, ExportId = item.Id,
                Position = item.PartCount++, Content = protector.Protect(part) });
        var generated = clock.GetUtcNow();
        item.Digest = Convert.ToHexString(SHA256.HashData(bytes));
        item.Generated = generated;
        item.Expires = generated + DownloadWindow;
        db.Audit.Add(new() { CompanyId = item.CompanyId, BranchId = item.BranchId, ActorId = item.RequestedBy, EntityId = item.Id,
            Action = "solar.empresa_exportacao_gerar", Result = "permitido", Created = generated });
        await db.SaveChangesAsync(ct);
        return item.Id;
    }

    public async Task PurgeExpiredAsync(CancellationToken ct)
    {
        if (db.ProductSlug != "energia-solar") throw new MissingRecord();
        var now = clock.GetUtcNow();
        var expired = db.SolarCompanyExports.IgnoreQueryFilters().Where(row => row.Expires <= now && row.PartCount > 0);
        await db.SolarCompanyExportParts.IgnoreQueryFilters().Where(part => expired
            .Any(row => row.CompanyId == part.CompanyId && row.BranchId == part.BranchId && row.Id == part.ExportId)).ExecuteDeleteAsync(ct);
        await expired.ExecuteUpdateAsync(set => set.SetProperty(row => row.PartCount, 0).SetProperty(row => row.Digest, (string?)null), ct);
    }

    private void RequireAdministrator()
    {
        if (db.ProductSlug != "energia-solar") throw new MissingRecord();
        if (access.Support || !access.CanManageCompany) throw new AccessDenied();
    }

    private async Task<CompanyScope?> ScopeAsync(Guid company, Guid account, CancellationToken ct)
    {
        if (!await db.Accounts.IgnoreQueryFilters().AnyAsync(row => row.Id == account && row.Active, ct)) return null;
        var units = await db.Branches.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company)
            .OrderBy(row => row.Id).Select(row => new SolarExportUnit(row.Id, row.Name, row.City, row.Headquarters, row.Active)).ToArrayAsync(ct);
        var matrix = units.SingleOrDefault(row => row.Headquarters && row.Active);
        if (matrix is null) return null;
        var permissions = await db.Memberships.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company
            && row.AccountId == account && row.Active && row.Role == Roles.Administrator)
            .Select(row => new { row.BranchId, row.Permissions }).ToArrayAsync(ct);
        var permitted = permissions.Where(row => ExportPermissions.All(row.Permissions.Contains)).Select(row => row.BranchId).ToHashSet();
        return units.Any(row => !permitted.Contains(row.Id)) ? null
            : new(matrix.Id, units, AccessService.Hash(string.Join("|", units.Select(row => row.Id.ToString("N")))));
    }

    private IDataProtector Protector(SolarCompanyExport item) =>
        protection.CreateProtector("Tonni.Solar.CompanyExport.v1", item.CompanyId.ToString("N"), item.Id.ToString("N"));
    private static string Code(ushort number) => RecordCode.Format(number, "EX");
    private sealed record CompanyScope(Guid Headquarters, SolarExportUnit[] Units, string Digest);
}
