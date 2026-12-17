using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarCompanyClosureView(Guid Company, string Name, int Version, DateTimeOffset? ClosedAt, DateTimeOffset? RestoreUntil);

public sealed class SolarCompanyLifecycle(TonniDb db, Access access, AccessService audit, TimeProvider clock)
{
    public const string ClosePath = SolarCompanyExports.Path + "/encerrar";
    public const string RestorePath = "/contexto/reativar-empresa";
    public const string ConfirmationText = "ENCERRAR";

    public async Task<SolarCompanyClosureView> ReadAsync(CancellationToken ct)
    {
        RequireContext();
        var row = await db.Companies.AsNoTracking().SingleOrDefaultAsync(item => item.Id == access.CompanyId, ct)
            ?? throw new MissingRecord();
        if (row.SolarClosedAt.HasValue) throw new MissingRecord();
        return View(row);
    }

    public async Task CloseAsync(int version, string? confirmation, CancellationToken ct)
    {
        RequireContext();
        if (!string.Equals(confirmation?.Trim(), ConfirmationText, StringComparison.Ordinal))
            throw new InvalidData($"Digite {ConfirmationText} para confirmar a suspensão.");
        var company = access.CompanyId;
        var row = await LockAsync(company, ct);
        var admin = await VerifyAdministratorAsync(company, headquarters: true, ct);
        if (row.SolarClosedAt.HasValue) return;
        if (row.Version != version) throw new ConcurrentEdit("Os dados da empresa mudaram. Reveja a confirmação.");
        var ticks = clock.GetUtcNow().UtcTicks;
        row.SolarClosedAt = new DateTimeOffset(ticks - ticks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);
        row.Version++;
        if (await SolarPlanPortal.StopForClosureAsync(db, company, row.SolarClosedAt.Value, ct) > 0)
            audit.Log(company, "solar.assinatura_encerrar_empresa", company: company, branch: admin.Id);
        if (await SolarPlanModules.EndForClosureAsync(db, company, row.SolarClosedAt.Value, ct) > 0)
            audit.Log(company, "solar.assinatura_cupom_encerrar_empresa", company: company, branch: admin.Id);
        audit.Log(company, "solar.empresa_encerrar", company: company, branch: admin.Id);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SolarCompanyClosureView>> ListSuspendedAsync(CancellationToken ct)
    {
        if (db.ProductSlug != "energia-solar" || access.Account is null || access.Support) return [];
        var administratorBranches = AdminBranches(access.User.Id);
        var rows = await db.Companies.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.SolarClosedAt != null && administratorBranches.Any(member => member.CompanyId == row.Id))
            .OrderBy(row => row.Name).ToArrayAsync(ct);
        return rows.Select(View).ToArray();
    }

    public bool CanRestore(SolarCompanyClosureView row) => row.RestoreUntil > clock.GetUtcNow();

    public async Task<Guid> RestoreAsync(Guid company, int version, CancellationToken ct)
    {
        if (db.ProductSlug != "energia-solar") throw new MissingRecord();
        if (access.Support || access.Account is null) throw new AccessDenied();
        if (!await AdminBranches(access.User.Id).AnyAsync(row => row.CompanyId == company, ct)) throw new MissingRecord();
        var row = await LockAsync(company, ct);
        var admin = await VerifyAdministratorAsync(company, headquarters: false, ct);
        if (row.SolarClosedAt is not { } closed)
        {
            if (row.Version == (long)version + 1) return admin.Id;
            throw new ConcurrentEdit("Confira a situação atual da empresa.");
        }
        if (row.Version != version) throw new ConcurrentEdit("Confira a situação atual da empresa antes de reativar.");
        if (closed + SolarCompanyRetention.Window <= clock.GetUtcNow()) throw new InvalidData("O prazo de 30 dias para reativar esta empresa terminou.");
        row.SolarClosedAt = null;
        row.Version++;
        audit.Log(company, "solar.empresa_reativar", company: company, branch: admin.Id);
        await db.SaveChangesAsync(ct);
        return admin.Id;
    }

    private async Task<Company> LockAsync(Guid company, CancellationToken ct)
    {
        if (!await DbScope.LockCompanyAsync(db, company, ct)) throw new MissingRecord();
        return await db.Companies.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == company, ct) ?? throw new MissingRecord();
    }

    private async Task<Branch> VerifyAdministratorAsync(Guid company, bool headquarters, CancellationToken ct)
    {
        var admin = await AdminBranches(access.User.Id).Where(row => row.CompanyId == company && (!headquarters || row.Headquarters))
            .OrderByDescending(row => row.Headquarters).ThenBy(row => row.Id).FirstOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (!await DbScope.BranchAdministratorAsync(db, company, admin.Id, access.User.Id, ct)) throw new AccessDenied();
        return admin;
    }

    private IQueryable<Branch> AdminBranches(Guid actor) =>
        from member in db.Memberships.IgnoreQueryFilters().AsNoTracking()
        join unit in db.Branches.IgnoreQueryFilters().AsNoTracking() on new { member.CompanyId, Id = member.BranchId } equals new { unit.CompanyId, unit.Id }
        where member.AccountId == actor && member.Active && member.Role == Roles.Administrator && unit.Active
        select unit;

    private void RequireContext()
    {
        if (db.ProductSlug != "energia-solar") throw new MissingRecord();
        if (access.Support || !access.CanManageCompany) throw new AccessDenied();
    }

    private static SolarCompanyClosureView View(Company row) =>
        new(row.Id, row.Name, row.Version, row.SolarClosedAt, row.SolarClosedAt + SolarCompanyRetention.Window);
}
