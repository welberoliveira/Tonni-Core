using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarPlanOfferView(string Code, string Name, string Description, string[] Features, decimal Amount, int Version, string[] Modules);
public sealed record SolarPlanRequest(Guid OperationId, string? Code, int Version, Guid? UpgradeFrom = null, int? UpgradeVersion = null,
    DateOnly? UpgradeOn = null);
public sealed record SolarPlanQuote(SolarPlanOfferView Offer, DateOnly EstimatedStart, DateOnly DueOn, SolarPlanUpgrade? Upgrade);
public sealed record SolarPlanInvoiceView(Guid Id, string Number, string Name, decimal Amount, string Status, DateOnly DueOn, DateOnly? PaidOn,
    DateOnly? StartsOn, DateOnly? Through, bool MayCancelInvoice, bool MayCancelSubscription, int Version,
    SolarPlanUpgrade? Upgrade, DateTimeOffset? ReplacedAt)
{
    public decimal MonthlyAmount => Upgrade?.NewMonthly ?? Amount;
    public string? PaymentMethod { get; init; }
    public bool MayWithdrawCancellation { get; init; }
}
public sealed record SolarPlanInvoiceDetail(SolarPlanInvoiceView Invoice, DateTimeOffset RequestedAt, string? PaymentReference,
    string? PixReceiver, string? PixPayload, DateTimeOffset? PixReceivedAt);
public sealed record SolarPlanDirectory(string Company, IReadOnlyList<SolarPlanOfferView> Offers, SolarPlanInvoiceView? Active,
    SolarPlanInvoiceView? Next, IReadOnlyList<SolarPlanInvoiceView> Invoices, int Page, bool More)
{
    public DateOnly? PaidThrough { get; init; }
}
public sealed record SolarPlanPixConfig(string KeyType, string Key, string Receiver, string City);

public sealed partial class SolarPlanPortal(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection, TimeProvider clock,
    SolarPlanPixConfig? pix = null)
{
    public const string Path = "/administracao/assinatura";
    public const string Title = "Assinatura";
    public const string Free = "Gratuito";
    public const string Cancelled = "Cancelada";
    private const int PageSize = 15;
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public bool HasSolarModules => db.ProductSlug == "energia-solar";
    public bool IsExtinguisher => db.ProductSlug == "extintores";
    public bool SchedulesCancellation => SchedulesCancellationFor(db.ProductSlug);
    public bool MayManage => !access.Support && access.Current is { } unit && (db.ProductSlug switch
    {
        "climatizacao" => ClimatePermissions.CanManageSubscription(unit),
        "energia-solar" or "extintores" or "agua-e-gas" => CanRead(unit),
        _ => false
    });
    private string Prefix => InvoicePrefix(db.ProductSlug);

    public static bool Supports(string slug) => slug is "energia-solar" or "climatizacao" or "extintores" or "agua-e-gas";
    public static bool SchedulesCancellationFor(string slug) => slug is "extintores" or "agua-e-gas";
    public static string TitleFor(string slug) => SchedulesCancellationFor(slug) ? "Minha assinatura" : Title;
    public static bool CanRead(AllowedUnit unit, string slug) => slug == "climatizacao"
        ? ClimatePermissions.CanReadSubscription(unit) : Supports(slug) && CanRead(unit);

    public static string ConfigurationPath(string slug) => slug switch
    {
        "climatizacao" => "Tonni:ClimatePlan",
        "extintores" => "Tonni:ExtinguisherPlan",
        "agua-e-gas" => "Tonni:WaterPlan",
        _ => "Tonni:SolarPlan"
    };

    public static bool CanRead(AllowedUnit unit) => unit is { IsHeadquarters: true, Administrator: true, Active: true }
        && unit.Can(Permission.Finance);

    public async Task<SolarPlanDirectory> ReadAsync(int page, CancellationToken ct)
    {
        Require();
        page = Math.Clamp(page, 1, 4400);
        var today = Today(clock.GetUtcNow());
        var offers = await db.SolarPlanOffers.AsNoTracking().Where(row => row.Published)
            .OrderBy(row => row.MonthlyPrice).ThenBy(row => row.Name).ThenBy(row => row.Code).ToArrayAsync(ct);
        var active = await SolarPlanChanges.Current(Invoices.AsNoTracking(), today).FirstOrDefaultAsync(ct);
        var next = await SolarPlanChanges.PaidPeriods(Invoices.AsNoTracking()).Where(row => row.StartsOn > today)
            .OrderBy(row => row.StartsOn).FirstOrDefaultAsync(ct);
        var items = await Invoices.AsNoTracking().OrderByDescending(row => row.Number).Skip((page - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(ct);
        audit.Log(access.CompanyId, AuditAction(db.ProductSlug, "consultar"));
        await db.SaveChangesAsync(ct);
        var paidThrough = SchedulesCancellation
            ? (await SolarPlanChanges.PaidPeriods(Invoices.AsNoTracking()).MaxAsync(row => row.EndsBefore, ct))?.AddDays(-1) : null;
        return new(access.Unit.Company, offers.Select(Describe).ToArray(),
            active is null ? null : ForAccess(active, today), next is null ? null : ForAccess(next, today),
            items.Take(PageSize).Select(row => ForAccess(row, today)).ToArray(), page, items.Length > PageSize) { PaidThrough = paidThrough };
    }

    public async Task<SolarPlanQuote> PreviewAsync(SolarPlanRequest input, CancellationToken ct)
    {
        Require(manage: true);
        var offer = await FindOfferAsync(input, ct);
        var today = Today(clock.GetUtcNow());
        var upgrade = await UpgradeQuoteAsync(offer, today, ct);
        return new(Describe(offer), await NextPeriodAsync(Invoices, today, ct), today.AddDays(7), upgrade);
    }

    public Task<Guid> RequestAsync(SolarPlanRequest input, CancellationToken ct) => WriteAsync(async () =>
    {
        if (input.OperationId == Guid.Empty) throw new InvalidData("Atualize a página antes de solicitar a fatura.");
        var code = OfferCode(input.Code);
        var existing = await Invoices.SingleOrDefaultAsync(row => row.Id == input.OperationId, ct);
        if (existing is not null)
        {
            var previous = SolarPlanChanges.Read(existing.UpgradeTerms);
            if (existing.OfferCode == code && existing.OfferVersion == input.Version && MatchesUpgrade(input, previous)) return existing.Id;
            throw new ConcurrentEdit("A confirmação já foi usada com outro plano ou revisão.");
        }
        if (await Invoices.AnyAsync(row => row.ConfirmedAt == null && row.CancelledAt == null, ct))
            throw new ConcurrentEdit("Confira ou cancele a fatura em aberto antes de solicitar outra.");
        var offer = await FindOfferAsync(input, ct);
        var number = await Invoices.Select(row => (int?)row.Number).MaxAsync(ct) ?? 0;
        if (number >= ushort.MaxValue) throw new InvalidData("A numeração de faturas da empresa atingiu o limite.");
        var now = clock.GetUtcNow();
        var today = Today(now);
        SolarPlanUpgrade? upgrade = null;
        if (!MatchesUpgrade(input, null))
        {
            upgrade = await UpgradeQuoteAsync(offer, today, ct);
            if (upgrade is null || !MatchesUpgrade(input, upgrade))
                throw new ConcurrentEdit("A prévia da troca venceu ou mudou de versão. Confira a oferta e o plano atual novamente.");
        }
        var invoice = new SolarPlanInvoice
        {
            Id = input.OperationId, CompanyId = access.CompanyId, Number = (ushort)(number + 1), OfferCode = offer.Code,
            OfferVersion = offer.Version, PlanName = offer.Name, Modules = offer.Modules, Amount = upgrade?.Amount ?? offer.MonthlyPrice,
            RequestedAt = now, DueOn = upgrade?.PayOn ?? today.AddDays(7), UpgradeFromId = upgrade?.FromInvoice,
            UpgradeTerms = upgrade is null ? null : JsonSerializer.Serialize(upgrade)
        };
        if (pix is not null)
        {
            if (!ReceivablePix.KeyTypes.ContainsKey(pix.KeyType)) throw new ExternalUnavailable("Confira o tipo de chave Pix cadastrado pela Tonni.");
            invoice.PixReceiver = ReceivablePix.Text(pix.Receiver, "Nome do recebedor", 25);
            invoice.PixCity = ReceivablePix.Text(pix.City, "Cidade do recebedor", 15);
            invoice.ProtectedPixKey = PixKey(protection, invoice, db.ProductSlug).Protect(ReceivablePix.FormatKey(pix.KeyType, pix.Key));
            invoice.PixTransactionId = SolarPlanPix.NewTransactionId(Prefix);
        }
        db.SolarPlanInvoices.Add(invoice);
        audit.Log(invoice.Id, upgrade is null ? AuditAction(db.ProductSlug, "emitir") : AuditAction(db.ProductSlug, "troca_emitir"));
        return invoice.Id;
    }, ct);

    public async Task<SolarPlanInvoiceDetail> InvoiceAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Invoices.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var today = Today(clock.GetUtcNow());
        var view = ForAccess(row, today);
        string? payload = null;
        if (view.MayCancelInvoice && (view.Upgrade is null || view.DueOn >= today) && row.ProtectedPixKey is { } protectedKey)
        {
            string key;
            try { key = PixKey(protection, row, db.ProductSlug).Unprotect(protectedKey); }
            catch (CryptographicException) { throw new ExternalUnavailable("O código Pix está indisponível. Confira as chaves do segmento."); }
            payload = ReceivablePix.Payload(key, row.PixReceiver!, row.PixCity!, row.Amount,
                row.PixTransactionId ?? SolarPlanPix.PreviousTransactionId(row.Id));
        }
        audit.Log(id, AuditAction(db.ProductSlug, "fatura_consultar"));
        await db.SaveChangesAsync(ct);
        return new(view, row.RequestedAt, row.PaymentReference, payload is null ? null : row.PixReceiver, payload, row.PixReceivedAt);
    }

    public Task<bool> CancelInvoiceAsync(Guid id, int version, CancellationToken ct) => WriteAsync(async () =>
    {
        var row = await Invoices.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.CancelledAt.HasValue) return false;
        if (row.PixReview is not null && row.ConfirmedAt is null) throw new ConcurrentEdit("Esta fatura tem um Pix em conferência pelo faturamento.");
        if (row.Version != version || row.ConfirmedAt.HasValue) throw new ConcurrentEdit("Confira a situação atual da fatura.");
        row.CancelledAt = clock.GetUtcNow();
        row.Version++;
        audit.Log(id, AuditAction(db.ProductSlug, "fatura_cancelar"));
        return true;
    }, ct);

    public Task<bool> CancelSubscriptionAsync(Guid id, int version, CancellationToken ct) => WriteAsync(async () =>
    {
        var row = await Invoices.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.RenewalCancelledAt.HasValue) return false;
        var now = clock.GetUtcNow();
        var today = Today(now);
        if (row.Version != version || !Describe(row, today).MayCancelSubscription)
            throw new ConcurrentEdit("Confira a vigência atual da assinatura.");
        if (SchedulesCancellation)
        {
            await SchedulePaidPeriodCancellationAsync(row, now, today, ct);
            return true;
        }
        row.RenewalCancelledAt = now;
        row.Version++;
        var pending = await Invoices.Where(item => item.ConfirmedAt == null && item.CancelledAt == null
            && (item.OfferCode == row.OfferCode || item.UpgradeFromId == row.Id)).ToArrayAsync(ct);
        foreach (var invoice in pending)
        {
            invoice.CancelledAt = now;
            invoice.Version++;
            audit.Log(invoice.Id, AuditAction(db.ProductSlug, "fatura_cancelar"));
        }
        audit.Log(id, AuditAction(db.ProductSlug, "cancelar"));
        return true;
    }, ct);

    internal static async Task<int> StopForClosureAsync(TonniDb db, Guid company, DateTimeOffset when, CancellationToken ct)
    {
        var today = Today(when);
        var rows = await db.SolarPlanInvoices.IgnoreQueryFilters().Where(row => row.CompanyId == company && row.CancelledAt == null
            && (row.ConfirmedAt == null || row.ReplacedAt == null && row.AccessEndedAt == null && row.EndsBefore > today)).ToArrayAsync(ct);
        foreach (var row in rows)
        {
            if (row.ConfirmedAt.HasValue)
            {
                row.AccessEndedAt = when;
                row.RenewalCancelledAt ??= when;
            }
            else row.CancelledAt = when;
            row.Version++;
        }
        return rows.Length;
    }

    internal static async Task<DateOnly> NextPeriodAsync(IQueryable<SolarPlanInvoice> rows, DateOnly start, CancellationToken ct)
    {
        var last = await SolarPlanChanges.PaidPeriods(rows).Select(row => row.EndsBefore).MaxAsync(ct);
        return last > start ? last.Value : start;
    }

    internal static SolarPlanInvoiceView Describe(SolarPlanInvoice row, DateOnly today, string prefix = "FS")
    {
        var pending = row.ConfirmedAt is null && row.CancelledAt is null;
        var current = row.ConfirmedAt.HasValue && row.AccessEndedAt is null && row.ReplacedAt is null && row.StartsOn <= today && row.EndsBefore > today;
        var status = row.CancelledAt.HasValue ? Cancelled : pending ? row.PixReview is not null ? SolarPlanPix.ReviewStatus
                : row.DueOn < today ? "Vencida" : "Aguardando pagamento"
            : row.ReplacedAt.HasValue ? "Substituída pela troca de plano" : row.AccessEndedAt.HasValue ? "Encerrada com a empresa"
            : row.StartsOn > today ? "Programada" : row.EndsBefore <= today ? "Concluída"
            : row.RenewalCancelledAt.HasValue ? "Cancelamento ao fim da vigência" : "Em vigor";
        return new(row.Id, RecordCode.Format(row.Number, prefix), row.PlanName, row.Amount, status, row.DueOn, row.PaidOn,
            row.StartsOn, row.EndsBefore?.AddDays(-1), pending && row.PixReview is null, current && row.RenewalCancelledAt is null, row.Version,
            SolarPlanChanges.Read(row.UpgradeTerms), row.ReplacedAt)
        {
            PaymentMethod = row.PixReceivedAt.HasValue ? "Pix confirmado" : row.ConfirmedAt.HasValue ? "Pagamento confirmado pelo faturamento" : null
        };
    }

    internal static SolarPlanOfferView Describe(SolarPlanOffer row) =>
        new(row.Code, row.Name, row.Description, JsonSerializer.Deserialize<string[]>(row.Features) ?? [], row.MonthlyPrice, row.Version,
            SolarPlanModules.ReadCodes(row.Modules));

    internal static DateOnly Today(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, SaoPaulo).Date);

    internal static string OfferCode(string? raw)
    {
        var code = raw?.Trim().ToLowerInvariant() ?? "";
        if (code.Length is < 1 or > 32 || code == "gratuito" || code.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-'))
            throw new InvalidData("Informe o código de uma oferta paga com até 32 letras, números ou hífens.");
        return code;
    }

    private IQueryable<SolarPlanInvoice> Invoices => db.SolarPlanInvoices.Where(row => row.CompanyId == access.CompanyId);

    private async Task<SolarPlanUpgrade?> UpgradeQuoteAsync(SolarPlanOffer offer, DateOnly day, CancellationToken ct) =>
        SolarPlanChanges.Quote(await SolarPlanChanges.Current(Invoices.AsNoTracking(), day).FirstOrDefaultAsync(ct), offer, day, Prefix);

    private static bool MatchesUpgrade(SolarPlanRequest input, SolarPlanUpgrade? upgrade) =>
        input.UpgradeFrom == upgrade?.FromInvoice && input.UpgradeVersion == upgrade?.FromVersion && input.UpgradeOn == upgrade?.PayOn;

    private async Task<SolarPlanOffer> FindOfferAsync(SolarPlanRequest input, CancellationToken ct)
    {
        var code = OfferCode(input.Code);
        var offer = await db.SolarPlanOffers.AsNoTracking().SingleOrDefaultAsync(row => row.Code == code && row.Published, ct);
        if (offer is null) throw new MissingRecord();
        if (offer.Version != input.Version) throw new ConcurrentEdit("A oferta mudou. Confira a versão e o valor atuais.");
        return offer;
    }

    private async Task<T> WriteAsync<T>(Func<Task<T>> change, CancellationToken ct)
    {
        Require(manage: true);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await LockCompanyAsync(db, access.CompanyId, ct)) throw new AccessDenied();
        if (SchedulesCancellation) await RevalidateSubscriptionManagerAsync(ct);
        var result = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    private SolarPlanInvoiceView ForAccess(SolarPlanInvoice row, DateOnly day)
    {
        var result = Describe(row, day, Prefix);
        if (!MayManage) return result with { MayCancelInvoice = false, MayCancelSubscription = false };
        return result with { MayWithdrawCancellation = SchedulesCancellation && CurrentCancelledPeriod(row, day) };
    }

    private void Require(bool manage = false)
    {
        if (!Supports(db.ProductSlug)) throw new MissingRecord();
        if (access.Support || access.Current is not { } unit || !CanRead(unit, db.ProductSlug) || manage && !MayManage)
            throw new AccessDenied();
    }

    internal static Task<bool> LockCompanyAsync(TonniDb db, Guid company, CancellationToken ct) =>
        db.ProductSlug == "energia-solar" ? DbScope.LockOpenSolarCompanyAsync(db, company, ct, exclusive: true)
            : DbScope.LockCompanyAsync(db, company, ct);

    internal static string InvoicePrefix(string slug) => slug switch { "climatizacao" => "FC", "extintores" => "FE", "agua-e-gas" => "FA", _ => "FS" };

    internal static string AuditAction(string slug, string action) =>
        (slug switch { "climatizacao" => "clima", "extintores" => "oficina", "agua-e-gas" => "agua", _ => "solar" }) + ".assinatura_" + action;

    internal static IDataProtector PixKey(IDataProtectionProvider provider, SolarPlanInvoice row, string slug = "energia-solar") =>
        provider.CreateProtector(slug switch
        {
            "climatizacao" => "Tonni.Climatizacao.Assinatura.Pix.v1",
            "extintores" => "Tonni.Extintores.Assinatura.Pix.v1",
            "agua-e-gas" => "Tonni.AguaGas.Assinatura.Pix.v1",
            _ => "Tonni.Solar.Assinatura.Pix.v1"
        }, row.CompanyId.ToString("D"), row.Id.ToString("D"));
}
