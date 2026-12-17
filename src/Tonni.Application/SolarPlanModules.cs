using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarPlanModule(string Code, string Name, string Path);
public sealed record SolarPlanModuleStatus(string Code, string Name, bool IncludedBeforeMigration, bool IncludedByPlan, DateOnly? CouponThrough)
{
    public bool Enabled => IncludedBeforeMigration || IncludedByPlan || CouponThrough.HasValue;
}
public sealed record SolarCouponRedeem(string? Code);
public sealed record SolarCouponHistory(Guid Id, string Campaign, string[] Modules, DateTimeOffset RedeemedAt, DateOnly Through, string Status);
public sealed record SolarPlanAccessView(IReadOnlyList<SolarPlanModuleStatus> Modules, IReadOnlyList<SolarCouponHistory> Coupons);
public sealed record SolarCouponIssue(string? Campaign, string[]? Modules, DateOnly RedeemThrough, int Days, int MaxUses);
public sealed record SolarCouponView(Guid Id, string Campaign, string[] Modules, DateOnly RedeemThrough, int Days, int MaxUses, int UsedCount, bool Active);
public sealed record SolarCouponIssued(SolarCouponView Coupon, string Code);

public sealed class SolarModuleUnavailable(string message) : Exception(message);

public sealed class SolarPlanModules(TonniDb db, Access access, AccessService audit, TimeProvider clock)
{
    public const string Radar = "radar-comercial";
    public const string Comparison = "comparacao-cenarios";

    public static IReadOnlyList<SolarPlanModule> Catalog { get; } = Array.AsReadOnly(new SolarPlanModule[]
    {
        new(Radar, "Radar e relatórios comerciais", "/relatorios/comercial"),
        new(Comparison, "Comparação de cenários", "/cenarios")
    });

    public static string Name(string code) => Catalog.Single(module => module.Code == code).Name;

    public static string? ForPath(string? path)
    {
        if (path is null) return null;
        if (path.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase)) path = path[7..];
        return Catalog.FirstOrDefault(module => path.Equals(module.Path, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(module.Path + "/", StringComparison.OrdinalIgnoreCase))?.Code;
    }

    public static void Require(Access access, string code)
    {
        if (!access.SolarModuleEnabled(code)) throw new SolarModuleUnavailable(
            $"O módulo {Name(code)} está indisponível. Confira os módulos em Assinatura com a administração da empresa.");
    }

    public async Task LoadForRequestAsync(string? path, CancellationToken ct)
    {
        if (db.ProductSlug != "energia-solar" || access.Current is null) return;
        SolarPlanModuleStatus[] modules = access.Support ? [] : await EvaluateAsync(clock.GetUtcNow(), ct);
        access.EnabledSolarModules = modules.Where(module => module.Enabled).Select(module => module.Code).ToHashSet(StringComparer.Ordinal);
        if (ForPath(path) is { } code) Require(access, code);
    }

    public async Task<SolarPlanAccessView> ReadAsync(CancellationToken ct)
    {
        RequireBilling();
        var now = clock.GetUtcNow();
        var history = await Redemptions.AsNoTracking().OrderByDescending(row => row.RedeemedAt).ThenBy(row => row.Id)
            .Take(25).ToArrayAsync(ct);
        return new(await EvaluateAsync(now, ct), history.Select(row => Describe(row, SolarPlanPortal.Today(now))).ToArray());
    }

    public async Task<SolarCouponHistory> RedeemAsync(SolarCouponRedeem input, CancellationToken ct)
    {
        RequireBilling();
        var hash = CodeHash(input.Code);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockOpenSolarCompanyAsync(db, access.CompanyId, ct, exclusive: true)) throw new MissingRecord();

        var now = clock.GetUtcNow();
        var day = SolarPlanPortal.Today(now);
        var coupon = await db.SolarPlanCoupons.AsNoTracking().Where(row => row.CodeHash == hash)
            .Select(row => new { row.Id, row.Campaign, row.Modules, row.Days }).SingleOrDefaultAsync(ct) ?? throw Unavailable();
        var existing = await Redemptions.AsNoTracking().SingleOrDefaultAsync(row => row.CouponId == coupon.Id, ct);
        if (existing is not null && existing.AccessEndedAt is null && existing.EndsBefore > day) return Describe(existing, day);
        if (existing is not null) throw new InvalidData("Este cupom já foi usado pela empresa.");

        var updated = await db.SolarPlanCoupons.Where(row => row.Id == coupon.Id && row.Active
                && row.RedeemThrough >= day && row.UsedCount < row.MaxUses)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.UsedCount, row => row.UsedCount + 1), ct);
        if (updated != 1) throw Unavailable();

        var redemption = new SolarCouponRedemption
        {
            Id = Guid.NewGuid(), CompanyId = access.CompanyId, CouponId = coupon.Id, Campaign = coupon.Campaign,
            Modules = coupon.Modules, RedeemedAt = now, EndsBefore = day.AddDays(coupon.Days)
        };
        db.SolarCouponRedemptions.Add(redemption);
        audit.Log(redemption.Id, "solar.assinatura_cupom_aplicar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Describe(redemption, day);
    }

    internal static Task<int> EndForClosureAsync(TonniDb db, Guid company, DateTimeOffset when, CancellationToken ct)
    {
        var day = SolarPlanPortal.Today(when);
        return db.SolarCouponRedemptions.IgnoreQueryFilters().Where(row => row.CompanyId == company
                && row.AccessEndedAt == null && row.EndsBefore > day)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.AccessEndedAt, when), ct);
    }

    internal static string[] ReadCodes(string? json) => json is null ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];

    internal static string WriteCodes(IEnumerable<string>? codes, bool requireModule = false)
    {
        var result = (codes ?? []).Distinct(StringComparer.Ordinal).ToArray();
        if (requireModule && result.Length == 0 || result.Any(code => !Catalog.Any(module => module.Code == code)))
            throw new InvalidData("Informe apenas módulos válidos de Energia Solar.");
        return JsonSerializer.Serialize(result);
    }

    internal static string CodeHash(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 36) throw Unavailable();
        var clean = raw.Trim().Replace("-", "", StringComparison.Ordinal).ToUpperInvariant();
        if (clean.Length != 24 || clean.Any(letter => !char.IsAsciiHexDigit(letter))) throw Unavailable();
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(clean)));
    }

    private IQueryable<SolarCouponRedemption> Redemptions => db.SolarCouponRedemptions.Where(row => row.CompanyId == access.CompanyId);

    private async Task<SolarPlanModuleStatus[]> EvaluateAsync(DateTimeOffset now, CancellationToken ct)
    {
        var company = access.CompanyId;
        var day = SolarPlanPortal.Today(now);
        var legacy = await db.Companies.AsNoTracking().Where(row => row.Id == company && row.SolarClosedAt == null)
            .Select(row => (bool?)row.SolarLegacyModules).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var invoices = db.SolarPlanInvoices.AsNoTracking().Where(row => row.CompanyId == company);
        var plan = await SolarPlanChanges.Current(invoices, day).Select(row => row.Modules).FirstOrDefaultAsync(ct);
        var benefits = await Redemptions.AsNoTracking().Where(row => row.AccessEndedAt == null && row.EndsBefore > day)
            .OrderByDescending(row => row.EndsBefore).Select(row => new { row.Modules, row.EndsBefore }).ToArrayAsync(ct);
        var paid = ReadCodes(plan);
        var couponDates = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        foreach (var benefit in benefits)
            foreach (var code in ReadCodes(benefit.Modules)) couponDates.TryAdd(code, benefit.EndsBefore.AddDays(-1));
        return Catalog.Select(module => new SolarPlanModuleStatus(module.Code, module.Name, legacy,
            paid.Contains(module.Code, StringComparer.Ordinal), couponDates.TryGetValue(module.Code, out var until) ? until : null)).ToArray();
    }

    private static SolarCouponHistory Describe(SolarCouponRedemption row, DateOnly today) => new(row.Id, row.Campaign,
        ReadCodes(row.Modules), row.RedeemedAt, row.EndsBefore.AddDays(-1),
        row.AccessEndedAt.HasValue ? "Encerrado com a empresa" : row.EndsBefore > today ? "Em vigor" : "Vencido");

    private void RequireBilling()
    {
        if (db.ProductSlug != "energia-solar") throw new MissingRecord();
        if (access.Support || access.Current is not { } unit || !SolarPlanPortal.CanRead(unit)) throw new AccessDenied();
    }

    private static InvalidData Unavailable() => new("Cupom inválido ou indisponível. Confira o código e a validade.");
}
