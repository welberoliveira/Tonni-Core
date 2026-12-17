using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarPlanOfferChange(string? Code, string? Name, string? Description, string[]? Features,
    decimal Amount, bool Published, int Version, string[]? Modules = null);
public sealed record SolarPlanPayment(string? Reference, decimal Amount, DateOnly PaidOn, int Version);

public sealed class SolarPlanAdministration(TonniDb db, TimeProvider clock)
{
    public async Task<SolarPlanOfferView> ConfigureAsync(SolarPlanOfferChange input, CancellationToken ct)
    {
        RequireSubscription();
        if (db.ProductSlug != "energia-solar" && input.Modules is { Length: > 0 })
            throw new InvalidData("Informe os recursos do plano na descrição ou na lista de recursos.");
        var code = SolarPlanPortal.OfferCode(input.Code);
        var name = CompanyService.Text(input.Name, "Nome do plano", 100);
        if (string.Equals(name, SolarPlanPortal.Free, StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Informe outro nome para a oferta paga.");
        var description = CompanyService.Text(input.Description, "Descrição", 350);
        var features = (input.Features ?? []).Select(item => CompanyService.Text(item, "Recurso", 100, false))
            .Where(item => item.Length != 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (features.Length > 30) throw new InvalidData("Informe até 30 recursos para comparar.");
        if (input.Amount is <= 0m or > 9_999_999.99m || input.Amount != decimal.Round(input.Amount, 2))
            throw new InvalidData("Informe o preço mensal positivo com até duas casas decimais.");

        var modules = db.ProductSlug == "energia-solar" && input.Modules is not null ? SolarPlanModules.WriteCodes(input.Modules) : null;
        var found = await db.SolarPlanOffers.SingleOrDefaultAsync(row => row.Code == code, ct);
        if ((found?.Version ?? 0) != input.Version) throw new ConcurrentEdit("Confira a revisão atual da oferta.");
        var offer = found ?? new SolarPlanOffer { Code = code };
        offer.Name = name;
        offer.Description = description;
        offer.Features = JsonSerializer.Serialize(features);
        if (modules is not null) offer.Modules = modules;
        offer.MonthlyPrice = input.Amount;
        offer.Published = input.Published;
        if (found is null) db.SolarPlanOffers.Add(offer);
        else offer.Version++;
        await db.SaveChangesAsync(ct);
        return SolarPlanPortal.Describe(offer);
    }

    public async Task<IReadOnlyList<SolarPlanOfferView>> OffersAsync(CancellationToken ct)
    {
        RequireSubscription();
        var rows = await db.SolarPlanOffers.AsNoTracking().OrderBy(row => row.Code).ToArrayAsync(ct);
        return rows.Select(SolarPlanPortal.Describe).ToArray();
    }

    public async Task<SolarCouponIssued> IssueCouponAsync(SolarCouponIssue input, string actor, CancellationToken ct)
    {
        RequireSolar();
        var now = clock.GetUtcNow();
        var campaign = CompanyService.Text(input.Campaign, "Campanha", 100);
        var operatorName = CompanyService.Text(actor, "Operador", 100);
        var today = SolarPlanPortal.Today(now);
        if (input.RedeemThrough < today || input.RedeemThrough > today.AddYears(3))
            throw new InvalidData("A última data para resgate deve ficar entre hoje e os próximos três anos.");
        if (input.Days is < 1 or > 1095 || input.MaxUses is < 1 or > 10_000)
            throw new InvalidData("Informe uma vigência de 1 a 1.095 dias e um limite de 1 a 10.000 empresas.");
        var modules = SolarPlanModules.WriteCodes(input.Modules, requireModule: true);
        var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var code = string.Join("-", Enumerable.Range(0, 6).Select(index => raw.Substring(index * 4, 4)));
        var coupon = new SolarPlanCoupon
        {
            Id = Guid.NewGuid(), CodeHash = SolarPlanModules.CodeHash(code), Campaign = campaign, Modules = modules,
            Days = input.Days, RedeemThrough = input.RedeemThrough, MaxUses = input.MaxUses, CreatedAt = now, CreatedBy = operatorName
        };
        db.SolarPlanCoupons.Add(coupon);
        await db.SaveChangesAsync(ct);
        return new(CouponView(coupon), code);
    }

    public async Task<IReadOnlyList<SolarCouponView>> CouponsAsync(CancellationToken ct)
    {
        RequireSolar();
        var rows = await db.SolarPlanCoupons.AsNoTracking().OrderByDescending(row => row.CreatedAt).Take(100).ToArrayAsync(ct);
        return rows.Select(CouponView).ToArray();
    }

    public async Task<bool> DisableCouponAsync(Guid id, string actor, CancellationToken ct)
    {
        RequireSolar();
        var operatorName = CompanyService.Text(actor, "Operador", 100);
        var now = clock.GetUtcNow();
        var coupons = db.SolarPlanCoupons.Where(row => row.Id == id);
        var changed = await coupons.Where(row => row.Active).ExecuteUpdateAsync(set => set
            .SetProperty(row => row.Active, false).SetProperty(row => row.DisabledAt, now).SetProperty(row => row.DisabledBy, operatorName), ct);
        if (changed == 0 && !await coupons.AnyAsync(ct)) throw new MissingRecord();
        return changed != 0;
    }

    private static SolarCouponView CouponView(SolarPlanCoupon coupon) => new(coupon.Id, coupon.Campaign,
        SolarPlanModules.ReadCodes(coupon.Modules), coupon.RedeemThrough, coupon.Days, coupon.MaxUses, coupon.UsedCount, coupon.Active);

    public async Task<IReadOnlyList<SolarPlanInvoiceView>> InvoicesAsync(Guid company, CancellationToken ct)
    {
        RequireSubscription();
        var now = SolarPlanPortal.Today(clock.GetUtcNow());
        var rows = await Invoices(company).AsNoTracking().OrderByDescending(row => row.Number).Take(50).ToArrayAsync(ct);
        return rows.Select(row => SolarPlanPortal.Describe(row, now, Prefix)).ToArray();
    }

    public Task<SolarPlanInvoiceView> ConfirmAsync(Guid company, Guid id, SolarPlanPayment payment, string actor, CancellationToken ct) =>
        ConfirmAsync(company, id, payment, actor, receipt: null, ct);

    internal Task<SolarPlanInvoiceView> ConfirmPixAsync(Guid company, Guid id, int version, SolarPixReceipt receipt, CancellationToken ct) =>
        ConfirmAsync(company, id, new(receipt.EndToEndId, receipt.Amount, SolarPlanPortal.Today(receipt.ReceivedAt), version),
            SolarPlanPix.AutomaticActor, receipt, ct);

    private async Task<SolarPlanInvoiceView> ConfirmAsync(Guid company, Guid id, SolarPlanPayment payment, string actor,
        SolarPixReceipt? receipt, CancellationToken ct)
    {
        RequireSubscription();
        var reference = CompanyService.Text(payment.Reference, "Referência de pagamento", 100).ToUpperInvariant();
        var operatorName = CompanyService.Text(actor, "Operador", 100);
        var now = clock.GetUtcNow();
        var today = SolarPlanPortal.Today(now);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await SolarPlanPortal.LockCompanyAsync(db, company, ct))
            throw new MissingRecord();
        var invoice = await Invoices(company).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (invoice.ConfirmedAt.HasValue)
        {
            if (invoice.PaymentReference == reference && invoice.PaidOn == payment.PaidOn && payment.Amount == invoice.Amount)
                return SolarPlanPortal.Describe(invoice, today, Prefix);
            throw new ConcurrentEdit("A fatura já tem outro pagamento confirmado.");
        }
        if (invoice.Version != payment.Version || invoice.CancelledAt.HasValue
            || receipt is not null && (receipt.TransactionId != invoice.PixTransactionId || invoice.PixReview is not null))
            throw new ConcurrentEdit("A fatura foi cancelada ou mudou de revisão.");
        if (payment.Amount != invoice.Amount || payment.PaidOn < SolarPlanPortal.Today(invoice.RequestedAt) || payment.PaidOn > today)
            throw new InvalidData("O pagamento precisa corresponder ao valor integral e à data da fatura.");
        if (await db.SolarPlanInvoices.IgnoreQueryFilters().AnyAsync(row => row.PaymentReference == reference, ct))
            throw new ConcurrentEdit("Esta referência de pagamento já está em uso.");
        var headquarters = await db.Branches.IgnoreQueryFilters().Where(branch => branch.CompanyId == company && branch.Headquarters)
            .Select(branch => branch.Id).SingleAsync(ct);

        var period = await SolarPlanChanges.ApplyAsync(Invoices(company), invoice, payment.PaidOn, now, ct);
        invoice.PaymentReference = reference;
        invoice.PaidOn = payment.PaidOn;
        invoice.ConfirmedAt = now;
        invoice.ConfirmedBy = operatorName;
        if (receipt is not null)
        {
            invoice.PixReceivedAt = receipt.ReceivedAt;
            invoice.PixCheckedAt = now;
        }
        invoice.StartsOn = period.Starts;
        invoice.EndsBefore = period.EndsBefore;
        invoice.Version++;
        db.Audit.Add(new Audit { CompanyId = company, BranchId = headquarters, EntityId = id, ActorId = Guid.Empty,
            Action = receipt is not null ? SolarPlanPortal.AuditAction(db.ProductSlug, "pix_confirmar")
                : invoice.UpgradeFromId.HasValue ? SolarPlanPortal.AuditAction(db.ProductSlug, "troca_confirmar") : SolarPlanPortal.AuditAction(db.ProductSlug, "pagamento_confirmar"),
            Result = "permitido", Created = now });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        {
            throw new ConcurrentEdit("A referência de pagamento já está em uso.");
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
        return SolarPlanPortal.Describe(invoice, today, Prefix);
    }

    public async Task<IReadOnlyList<SolarPixReview>> PixReviewsAsync(Guid? company, CancellationToken ct)
    {
        RequireSubscription();
        var rows = await db.SolarPlanInvoices.IgnoreQueryFilters().AsNoTracking().Where(row => row.PixReview != null
                && (!company.HasValue || row.CompanyId == company.Value))
            .OrderBy(row => row.ConfirmedAt.HasValue || row.CancelledAt.HasValue).ThenByDescending(row => row.PixCheckedAt).Take(100).ToArrayAsync(ct);
        return rows.Select(row => new SolarPixReview(row.CompanyId, row.Id, RecordCode.Format(row.Number, Prefix),
            row.PixTransactionId!, row.Amount, row.PixCheckedAt, SolarPlanPix.Reason(row.PixReview), row.Version, row.CancelledAt.HasValue,
            row.ConfirmedAt.HasValue)).ToArray();
    }

    public async Task<bool> CancelPixReviewAsync(Guid company, Guid invoice, int version, string actor, CancellationToken ct)
    {
        RequireSubscription();
        var operatorName = CompanyService.Text(actor, "Operador", 100);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await SolarPlanPortal.LockCompanyAsync(db, company, ct)) throw new MissingRecord();
        var row = await Invoices(company).SingleOrDefaultAsync(item => item.Id == invoice && item.PixReview != null, ct)
            ?? throw new MissingRecord();
        if (row.CancelledAt.HasValue) return false;
        if (row.ConfirmedAt.HasValue || row.Version != version)
            throw new ConcurrentEdit("Confira a situação e a revisão atuais da fatura.");
        var now = clock.GetUtcNow();
        var headquarters = await db.Branches.IgnoreQueryFilters().Where(branch => branch.CompanyId == company && branch.Headquarters)
            .Select(branch => branch.Id).SingleAsync(ct);
        row.CancelledAt = now;
        row.Version++;
        db.Audit.Add(new Audit { CompanyId = company, BranchId = headquarters, EntityId = invoice, ActorId = Guid.Empty,
            Action = SolarPlanPortal.AuditAction(db.ProductSlug, "pix_revisao_cancelar"), Result = "permitido", Detail = operatorName, Created = now });
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }

    private IQueryable<SolarPlanInvoice> Invoices(Guid company) =>
        db.SolarPlanInvoices.IgnoreQueryFilters().Where(row => row.CompanyId == company);

    private string Prefix => SolarPlanPortal.InvoicePrefix(db.ProductSlug);

    private void RequireSubscription()
    {
        if (!SolarPlanPortal.Supports(db.ProductSlug)) throw new MissingRecord();
    }

    private void RequireSolar()
    {
        if (db.ProductSlug != "energia-solar") throw new MissingRecord();
    }
}
