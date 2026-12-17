using System.Data;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalPlanTerms(string? Name, DateOnly StartsOn, DateOnly? EndsOn, int Version);
public sealed record RentalPlanIssue(string? Reference, DateOnly Period, DateOnly DueOn, decimal Amount);
public sealed record RentalPlanPixRecipient(string KeyType, string Key, string Name, string City);
public sealed record RentalPlanReceipt(string? Reference, DateOnly PaidOn, decimal Amount, string? Method, int Version);
public sealed record RentalPlanBillingPayment(Guid Id, string Reference, decimal Amount, string Method, DateOnly PaidOn, DateTimeOffset? ReversedAt);
public sealed record RentalPlanBillingInvoice(Guid Id, string Number, string Reference, decimal Amount, decimal Received, int Version,
    DateTimeOffset? CancelledAt, IReadOnlyList<RentalPlanBillingPayment> Payments);

public sealed class RentalPlanBilling(TonniDb db, IDataProtectionProvider protection)
{
    private static readonly string[] Methods = ["Pix", "Boleto", "Transferência", "Cartão", "Outro"];

    public async Task<RentalPlanBillingInvoice> InvoiceAsync(Guid company, Guid invoice, CancellationToken ct)
    {
        if (db.ProductSlug != "locacao") throw new MissingRecord();
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct) : null;
        var row = await Invoices(company).AsNoTracking().SingleOrDefaultAsync(item => item.Id == invoice, ct) ?? throw new MissingRecord();
        var history = await Payments(company).AsNoTracking().Where(entry => entry.InvoiceId == invoice).OrderBy(entry => entry.RecordedAt)
            .Select(entry => new RentalPlanBillingPayment(entry.Id, entry.Reference, entry.Amount, entry.Method, entry.PaidOn, entry.ReversedAt)).ToArrayAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new(row.Id, RecordCode.Format(row.Number, "MP"), row.Reference, row.Amount, row.Received, row.Version, row.CancelledAt, history);
    }

    public Task<int> ConfigureAsync(Guid company, RentalPlanTerms input, string actor, CancellationToken ct) =>
        WriteAsync(company, async () =>
        {
            if (!await DbScope.LockOpenRentalCompanyAsync(db, company, ct)) throw new MissingRecord();
            var name = CompanyService.Text(input.Name, "Plano", 100);
            ValidDate(input.StartsOn, "início");
            if (input.EndsOn is DateOnly end && (end < input.StartsOn || end.Year > 2100))
                throw new InvalidData("A data final deve ser igual ou posterior ao início do plano.");
            var row = await db.RentalPlans.IgnoreQueryFilters().SingleOrDefaultAsync(plan => plan.CompanyId == company, ct);
            if (row is not null && row.Name == name && row.StartsOn == input.StartsOn && row.EndsOn == input.EndsOn) return row.Version;
            if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
            var author = Actor(actor);
            if (row is null)
            {
                row = new() { CompanyId = company };
                db.RentalPlans.Add(row);
            }
            else row.Version++;
            row.Name = name;
            row.StartsOn = input.StartsOn;
            row.EndsOn = input.EndsOn;
            row.UpdatedBy = author;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            return row.Version;
        }, ct);

    public Task<Guid> IssueAsync(Guid company, RentalPlanIssue input, RentalPlanPixRecipient? pix, string actor, CancellationToken ct) =>
        WriteAsync(company, async () =>
        {
            if (!await DbScope.LockOpenRentalCompanyAsync(db, company, ct)) throw new MissingRecord();
            var reference = Reference(input.Reference);
            ValidDate(input.Period, "competência");
            ValidDate(input.DueOn, "vencimento");
            if (input.Period.Day != 1) throw new InvalidData("Informe o primeiro dia da competência.");
            ValidateAmount(input.Amount);
            var same = await Invoices(company).SingleOrDefaultAsync(row => row.Reference == reference, ct);
            if (same is not null)
            {
                if (same.Period != input.Period || same.DueOn != input.DueOn || same.Amount != input.Amount)
                    throw new ConcurrentEdit("Esta referência já pertence a uma fatura com outros dados.");
                return same.Id;
            }
            var plan = await db.RentalPlans.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.CompanyId == company, ct) ?? throw new MissingRecord();
            if (input.Period < new DateOnly(plan.StartsOn.Year, plan.StartsOn.Month, 1) || plan.EndsOn is DateOnly end && input.Period > end)
                throw new InvalidData("A competência precisa estar na vigência do plano.");
            if (await Invoices(company).AnyAsync(row => row.Period == input.Period && row.CancelledAt == null, ct))
                throw new InvalidData("Já existe uma fatura válida para a competência.");
            var last = await Invoices(company).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0;
            if (last >= ushort.MaxValue) throw new InvalidData("A numeração de faturas da empresa atingiu o limite.");
            var entry = new RentalPlanInvoice { CompanyId = company, Number = (ushort)(last + 1), Reference = reference,
                PlanName = plan.Name, Period = input.Period, DueOn = input.DueOn, Amount = input.Amount,
                IssuedBy = Actor(actor), IssuedAt = DateTimeOffset.UtcNow };
            if (pix is not null)
            {
                if (!ReceivablePix.KeyTypes.ContainsKey(pix.KeyType)) throw new InvalidData("Informe um tipo válido de chave Pix.");
                entry.PixReceiver = ReceivablePix.Text(pix.Name, "Nome do recebedor", 25);
                entry.PixCity = ReceivablePix.Text(pix.City, "Cidade", 15);
                entry.ProtectedPixKey = RentalPlanPix.Key(protection, company, entry.Id).Protect(ReceivablePix.FormatKey(pix.KeyType, pix.Key));
            }
            db.RentalPlanInvoices.Add(entry);
            return entry.Id;
        }, ct);

    public Task<Guid> ReceiveAsync(Guid company, Guid invoice, RentalPlanReceipt input, string actor, CancellationToken ct) =>
        WriteAsync(company, async () =>
        {
            var reference = Reference(input.Reference);
            ValidateAmount(input.Amount);
            ValidDate(input.PaidOn, "pagamento");
            if (input.PaidOn > RentalAvailability.Today) throw new InvalidData("A data do pagamento não pode estar no futuro.");
            var method = CompanyService.Text(input.Method, "Meio de pagamento", 20);
            if (!Methods.Contains(method, StringComparer.Ordinal)) throw new InvalidData("Selecione um meio de pagamento válido.");
            var existing = await Payments(company).SingleOrDefaultAsync(row => row.Reference == reference, ct);
            if (existing is not null)
            {
                if (existing.InvoiceId != invoice || existing.Amount != input.Amount || existing.Method != method || existing.PaidOn != input.PaidOn)
                    throw new ConcurrentEdit("Esta referência já pertence a outro pagamento.");
                return existing.Id;
            }
            var row = await FindInvoiceAsync(company, invoice, ct);
            CheckVersion(row, input.Version);
            if (row.CancelledAt.HasValue || input.Amount > row.Amount - row.Received)
                throw new InvalidData("Confira o saldo em aberto antes de registrar o pagamento.");
            var payment = new RentalPlanPayment { CompanyId = company, InvoiceId = row.Id, Reference = reference, PaidOn = input.PaidOn,
                Method = method, Amount = input.Amount, RecordedBy = Actor(actor), RecordedAt = DateTimeOffset.UtcNow };
            row.Received += payment.Amount;
            row.Version++;
            db.RentalPlanPayments.Add(payment);
            return payment.Id;
        }, ct);

    public Task<int> ReverseAsync(Guid company, Guid invoice, Guid payment, int version, string? reason, string actor, CancellationToken ct) =>
        WriteAsync(company, async () =>
        {
            var explanation = CompanyService.Text(reason, "Motivo do estorno", 300);
            var row = await FindInvoiceAsync(company, invoice, ct);
            var entry = await Payments(company).SingleOrDefaultAsync(item => item.InvoiceId == invoice && item.Id == payment, ct) ?? throw new MissingRecord();
            if (entry.ReversedAt.HasValue && entry.ReversalReason == explanation) return row.Version;
            CheckVersion(row, version);
            if (entry.ReversedAt.HasValue || row.CancelledAt.HasValue) throw new InvalidData("Este pagamento já foi estornado ou pertence a uma fatura cancelada.");
            entry.ReversedBy = Actor(actor);
            entry.ReversedAt = DateTimeOffset.UtcNow;
            entry.ReversalReason = explanation;
            row.Received -= entry.Amount;
            row.Version++;
            return row.Version;
        }, ct);

    public Task<int> CancelAsync(Guid company, Guid invoice, int version, string? reason, string actor, CancellationToken ct) =>
        WriteAsync(company, async () =>
        {
            var explanation = CompanyService.Text(reason, "Motivo do cancelamento", 300);
            var row = await FindInvoiceAsync(company, invoice, ct);
            if (row.CancelledAt.HasValue && row.CancellationReason == explanation) return row.Version;
            CheckVersion(row, version);
            if (row.CancelledAt.HasValue || row.Received != 0)
                throw new InvalidData("Cancele apenas faturas válidas sem pagamentos ativos.");
            row.CancelledBy = Actor(actor);
            row.CancelledAt = DateTimeOffset.UtcNow;
            row.CancellationReason = explanation;
            row.Version++;
            return row.Version;
        }, ct);

    private async Task<T> WriteAsync<T>(Guid company, Func<Task<T>> action, CancellationToken ct)
    {
        if (db.ProductSlug != "locacao") throw new MissingRecord();
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockCompanyAsync(db, company, ct)) throw new MissingRecord();
        var result = await action();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    private IQueryable<RentalPlanInvoice> Invoices(Guid company) => db.RentalPlanInvoices.IgnoreQueryFilters().Where(row => row.CompanyId == company);
    private IQueryable<RentalPlanPayment> Payments(Guid company) => db.RentalPlanPayments.IgnoreQueryFilters().Where(row => row.CompanyId == company);
    private async Task<RentalPlanInvoice> FindInvoiceAsync(Guid company, Guid invoice, CancellationToken ct) =>
        await Invoices(company).SingleOrDefaultAsync(row => row.Id == invoice, ct) ?? throw new MissingRecord();

    private static void CheckVersion(RentalPlanInvoice row, int expected)
    {
        if (row.Version != expected) throw new ConcurrentEdit();
    }

    private static string Actor(string? raw) => CompanyService.Text(raw, "Operador do faturamento", 100);

    private static string Reference(string? raw)
    {
        var value = CompanyService.Text(raw, "Referência", 64).ToUpperInvariant();
        if (value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or '/')))
            throw new InvalidData("Use letras, números, hífen, sublinhado, ponto ou barra na referência.");
        return value;
    }

    private static void ValidDate(DateOnly day, string label)
    {
        if (day.Year is < 2000 or > 2100) throw new InvalidData($"Informe uma data de {label} válida.");
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount is <= 0m or > 9_999_999_999.99m || amount != decimal.Round(amount, 2))
            throw new InvalidData("Informe um valor positivo com até duas casas decimais.");
    }
}

internal static class RentalPlanPix
{
    internal static IDataProtector Key(IDataProtectionProvider provider, Guid company, Guid invoice) =>
        provider.CreateProtector("Tonni.Locacao.MeuPlano.Pix.v1", company.ToString("D"), invoice.ToString("D"));

    internal static string Payload(IDataProtectionProvider provider, RentalPlanInvoice invoice)
    {
        string key;
        try { key = Key(provider, invoice.CompanyId, invoice.Id).Unprotect(invoice.ProtectedPixKey); }
        catch (CryptographicException) { throw new ExternalUnavailable("O código Pix está temporariamente indisponível. Confira as chaves de Locação."); }
        var reference = "MP" + invoice.Id.ToString("N")[..23].ToUpperInvariant();
        return ReceivablePix.Payload(key, invoice.PixReceiver, invoice.PixCity, invoice.Amount - invoice.Received, reference);
    }
}
