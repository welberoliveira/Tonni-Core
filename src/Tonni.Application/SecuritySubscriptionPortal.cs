using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class SecuritySubscriptionPortal(TonniDb db, Access access, AccessService audit)
{
    public const string Path = "/ajustes/meu-plano";
    public const string Title = "Meu plano";
    private const int PageSize = 15;

    public static bool CanRead(AllowedUnit unit) => unit is { IsHeadquarters: true, Administrator: true, Active: true }
        && unit.Can(Permission.Finance);

    public async Task<SecuritySubscriptionPage> ListAsync(int page, CancellationToken ct)
    {
        Require();
        var company = access.CompanyId;
        var today = SecuritySubscriptionRules.Today;
        page = Math.Clamp(page, 1, 5000);
        var terms = await TermsAsync(ct);
        var requests = db.SecuritySubscriptionRequests.AsNoTracking().Where(row => row.CompanyId == company);
        var active = await SecuritySubscriptionRules.ActiveOn(requests, today).FirstOrDefaultAsync(ct);
        var scheduled = await requests.Where(row => row.Status == SecuritySubscriptionRules.Approved && row.StartsOn > today)
            .OrderBy(row => row.StartsOn).FirstOrDefaultAsync(ct);
        var pending = await requests.FirstOrDefaultAsync(row => row.Status == SecuritySubscriptionRules.Pending, ct);
        var converted = terms?.TrialStartsOn is DateOnly trialStart && terms.TrialEndsOn is DateOnly trialEnd
            && await requests.AnyAsync(row => row.Status == SecuritySubscriptionRules.Approved && row.StartsOn <= today
                && row.StartsOn >= trialStart && row.StartsOn <= trialEnd, ct);
        var rows = await requests.OrderByDescending(row => row.Number).Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        audit.Log(company, "seguranca.assinatura_consultar");
        await db.SaveChangesAsync(ct);
        return new(SecuritySubscriptionRules.Trial(terms, today, converted), Describe(active), Describe(scheduled), Describe(pending),
            SecuritySubscriptionRules.Offer(terms), terms?.Version ?? 0,
            rows.Take(PageSize).Select(SecuritySubscriptionRules.Describe).ToArray(), page, rows.Length > PageSize);
    }

    public async Task<SecuritySubscriptionQuote> PreviewAsync(SecuritySubscriptionInput input, CancellationToken ct)
    {
        Require();
        var quote = SecuritySubscriptionRules.Quote(await TermsAsync(ct), input);
        audit.Log(access.CompanyId, "seguranca.assinatura_previa");
        await db.SaveChangesAsync(ct);
        return quote;
    }

    public async Task<SecuritySubscriptionItem> RequestAsync(SecuritySubscriptionInput input, CancellationToken ct)
    {
        Require();
        if (input.OperationId == Guid.Empty) throw new InvalidData("Atualize a página antes de confirmar a solicitação.");
        var company = access.CompanyId;
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(db, company, ct);
        var requests = db.SecuritySubscriptionRequests.Where(row => row.CompanyId == company);
        var previous = await requests.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.OperationId, ct);
        if (previous is not null)
        {
            if (previous.Period != input.Period || previous.ExtraTechnicians != input.ExtraTechnicians || previous.TermsVersion != input.TermsVersion)
                throw new ConcurrentEdit("A confirmação já foi usada com outras condições.");
            return SecuritySubscriptionRules.Describe(previous);
        }

        if (await requests.AnyAsync(row => row.Status == SecuritySubscriptionRules.Pending, ct))
            throw new ConcurrentEdit("Já existe uma solicitação aguardando análise.");
        var quote = SecuritySubscriptionRules.Quote(await TermsAsync(ct), input);
        var number = await requests.Select(row => (int?)row.Number).MaxAsync(ct) ?? 0;
        if (number == ushort.MaxValue) throw new InvalidData("A numeração de solicitações da empresa atingiu o limite.");
        var request = new SecuritySubscriptionRequest
        {
            CompanyId = company, Number = (ushort)(number + 1), OperationId = input.OperationId, Name = quote.Name,
            Period = quote.Period, IncludedTechnicians = quote.IncludedTechnicians, ExtraTechnicians = quote.ExtraTechnicians,
            Amount = quote.Amount, TermsVersion = quote.TermsVersion, Status = SecuritySubscriptionRules.Pending,
            RequestedAt = DateTimeOffset.UtcNow
        };
        db.SecuritySubscriptionRequests.Add(request);
        audit.Log(request.Id, "seguranca.assinatura_solicitar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return SecuritySubscriptionRules.Describe(request);
    }

    public async Task CancelAsync(Guid id, int version, CancellationToken ct)
    {
        Require();
        var company = access.CompanyId;
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(db, company, ct);
        var request = await db.SecuritySubscriptionRequests.SingleOrDefaultAsync(row => row.CompanyId == company && row.Id == id, ct)
            ?? throw new MissingRecord();
        if (request.Status == SecuritySubscriptionRules.Cancelled) return;
        if (version != request.Version || request.Status != SecuritySubscriptionRules.Pending)
            throw new ConcurrentEdit("A solicitação já mudou de situação. Consulte o histórico.");
        request.Status = SecuritySubscriptionRules.Cancelled;
        request.CancelledAt = DateTimeOffset.UtcNow;
        request.Version++;
        audit.Log(request.Id, "seguranca.assinatura_cancelar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private void Require()
    {
        if (db.ProductSlug != "seguranca") throw new MissingRecord();
        if (access.Current is not { } unit || !CanRead(unit)) throw new AccessDenied();
    }

    private Task<SecuritySubscriptionTerms?> TermsAsync(CancellationToken ct) =>
        db.SecuritySubscriptionTerms.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId, ct);

    private static SecuritySubscriptionItem? Describe(SecuritySubscriptionRequest? row) => row is null ? null : SecuritySubscriptionRules.Describe(row);

    internal static async Task LockAsync(TonniDb db, Guid company, CancellationToken ct)
    {
        if (db.ProductSlug != "seguranca" || !await DbScope.LockCompanyAsync(db, company, ct)) throw new MissingRecord();
    }
}
