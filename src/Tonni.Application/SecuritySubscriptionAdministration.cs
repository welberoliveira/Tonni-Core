using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class SecuritySubscriptionAdministration(TonniDb db)
{
    public async Task<int> ConfigureAsync(Guid company, SecuritySubscriptionConfiguration input, string actor, CancellationToken ct)
    {
        if (input.TrialStartsOn.HasValue != input.TrialEndsOn.HasValue
            || input.TrialStartsOn is DateOnly trialStart && (trialStart.Year < 2000 || input.TrialEndsOn!.Value.Year > 2100 || input.TrialEndsOn < trialStart))
            throw new InvalidData("Informe as duas datas do teste em ordem cronológica.");
        var offer = input.Offer;
        var name = offer is null ? "" : CompanyService.Text(offer.Name, "Nome do plano", 100);
        if (offer is not null)
        {
            if (offer.IncludedTechnicians < 1 || offer.MaximumExtraTechnicians < 0
                || offer.MaximumExtraTechnicians > int.MaxValue - offer.IncludedTechnicians)
                throw new InvalidData("Informe a quantidade de técnicos inclusos e o limite de adicionais.");
            if (offer.MonthlyPrice <= 0 || offer.AnnualPrice <= 0 || !Price(offer.MonthlyPrice) || !Price(offer.AnnualPrice)
                || !Price(offer.MonthlyExtraPrice) || !Price(offer.AnnualExtraPrice)
                || !Price(offer.MonthlyPrice + offer.MonthlyExtraPrice * offer.MaximumExtraTechnicians)
                || !Price(offer.AnnualPrice + offer.AnnualExtraPrice * offer.MaximumExtraTechnicians))
                throw new InvalidData("Confira os preços por modalidade e o valor máximo com adicionais. Informe até duas casas decimais.");
        }

        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await SecuritySubscriptionPortal.LockAsync(db, company, ct);
        var row = await db.SecuritySubscriptionTerms.IgnoreQueryFilters().SingleOrDefaultAsync(terms => terms.CompanyId == company, ct);
        var normalizedOffer = offer is null ? null : offer with { Name = name };
        if (row is not null && row.TrialStartsOn == input.TrialStartsOn && row.TrialEndsOn == input.TrialEndsOn
            && SecuritySubscriptionRules.Offer(row) == normalizedOffer) return row.Version;
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        var author = CompanyService.Text(actor, "Operador da Tonni", 100);
        if (row is null)
        {
            row = new() { CompanyId = company };
            db.SecuritySubscriptionTerms.Add(row);
        }
        else row.Version++;
        row.TrialStartsOn = input.TrialStartsOn;
        row.TrialEndsOn = input.TrialEndsOn;
        row.Name = name;
        row.IncludedTechnicians = offer?.IncludedTechnicians ?? 0;
        row.MaximumExtraTechnicians = offer?.MaximumExtraTechnicians ?? 0;
        row.MonthlyPrice = offer?.MonthlyPrice ?? 0;
        row.MonthlyExtraPrice = offer?.MonthlyExtraPrice ?? 0;
        row.AnnualPrice = offer?.AnnualPrice ?? 0;
        row.AnnualExtraPrice = offer?.AnnualExtraPrice ?? 0;
        row.UpdatedBy = author;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return row.Version;
    }

    public async Task<SecuritySubscriptionItem[]> RequestsAsync(Guid company, CancellationToken ct)
    {
        RequireProduct();
        var items = await Requests(company).AsNoTracking().OrderByDescending(row => row.Number).Take(50).ToArrayAsync(ct);
        return items.Select(SecuritySubscriptionRules.Describe).ToArray();
    }

    public async Task<SecuritySubscriptionItem> ReviewAsync(Guid company, Guid id, SecuritySubscriptionDecision decision, string actor, CancellationToken ct)
    {
        var status = decision.Action switch
        {
            "aprovar" => SecuritySubscriptionRules.Approved,
            "recusar" => SecuritySubscriptionRules.Declined,
            _ => throw new InvalidData("Informe se a solicitação será aprovada ou recusada.")
        };
        if (status == SecuritySubscriptionRules.Approved && decision.StartsOn is null
            || status == SecuritySubscriptionRules.Declined && decision.StartsOn is not null)
            throw new InvalidData("Informe o início da vigência somente ao aprovar.");
        var reason = CompanyService.Text(decision.Reason, "Motivo ou referência do aceite comercial", 300);
        var author = CompanyService.Text(actor, "Operador da Tonni", 100);

        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await SecuritySubscriptionPortal.LockAsync(db, company, ct);
        var requests = Requests(company);
        var row = await requests.SingleOrDefaultAsync(request => request.Id == id, ct) ?? throw new MissingRecord();
        if (row.Status == status && row.StartsOn == decision.StartsOn && row.ReviewReason == reason)
            return SecuritySubscriptionRules.Describe(row);
        if (row.Version != decision.Version || row.Status != SecuritySubscriptionRules.Pending)
            throw new ConcurrentEdit("A solicitação já mudou de situação. Consulte o histórico.");

        if (decision.StartsOn is DateOnly start)
        {
            if (start < SecuritySubscriptionRules.Today || start.Year > 2099)
                throw new InvalidData("Informe uma data de início a partir de hoje e até 2099.");
            var end = start.AddMonths(row.Period == SecuritySubscriptionRules.Annual ? 12 : 1).AddDays(-1);
            if (await requests.AnyAsync(other => other.Status == SecuritySubscriptionRules.Approved
                && other.StartsOn <= end && other.EndsOn >= start, ct))
                throw new InvalidData("Já existe um plano aprovado para parte dessa vigência.");
            row.StartsOn = start;
            row.EndsOn = end;
        }
        row.Status = status;
        row.ReviewedBy = author;
        row.ReviewedAt = DateTimeOffset.UtcNow;
        row.ReviewReason = reason;
        row.Version++;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return SecuritySubscriptionRules.Describe(row);
    }

    private void RequireProduct()
    {
        if (db.ProductSlug != "seguranca") throw new MissingRecord();
    }

    private IQueryable<SecuritySubscriptionRequest> Requests(Guid company) =>
        db.SecuritySubscriptionRequests.IgnoreQueryFilters().Where(row => row.CompanyId == company);

    private static bool Price(decimal value) => value is >= 0 and <= 9_999_999_999.99m && value == decimal.Round(value, 2);
}
