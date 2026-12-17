using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateBillInitialPayment(DateOnly Date, string Method, Guid? AccountId = null);
public sealed record ClimateBillInstallment(Guid Id, string Number, int Installment, DateOnly Due, decimal Amount,
    decimal Balance, string Status);

public sealed partial class ClimateBilling
{
    public const int MaximumInstallments = 24;

    public Task<ClimateChoice[]> InitialPaymentAccountsAsync(CancellationToken ct)
    {
        Require(true);
        return ClimateCashAccounts.OptionsAsync(db, Company, Branch, ct);
    }

    private static void ValidateInstallments(Guid? id, ClimateBillInput input)
    {
        if (input.Installments is < 1 or > MaximumInstallments || input.Amount * 100 < input.Installments)
            throw new InvalidData("Informe de uma a 24 parcelas com pelo menos um centavo por parcela.");
        if (id.HasValue && (input.Installments != 1 || input.InitialPayment is not null))
            throw new InvalidData("O parcelamento e a baixa no cadastro são definidos na inclusão.");
        if ((input.DueOn.Year - 1) * 12 + input.DueOn.Month + input.Installments - 1 > 9999 * 12)
            throw new InvalidData("O vencimento da última parcela está fora do calendário.");
    }

    private static decimal InstallmentAmount(decimal amount, int count, int index)
    {
        var cents = decimal.ToInt64(amount * 100);
        return (cents / count + (index < cents % count ? 1 : 0)) / 100m;
    }

    private async Task ValidateInitialPaymentAsync(ClimateBillInitialPayment payment, DateOnly today, CancellationToken ct)
    {
        if (payment.Date.Year < 1000 || payment.Date > today || !Methods.Contains(payment.Method))
            throw new InvalidData("Confira a data e a forma da baixa no cadastro.");
        if (InitialAccount(payment) is Guid account)
            await ClimateCashAccounts.ValidateAccountAsync(db, Company, Branch, account, payment.Date, ct);
    }

    private static Guid? InitialAccount(ClimateBillInitialPayment payment) =>
        payment.AccountId == Guid.Empty ? null : payment.AccountId;

    private static string SubmissionFingerprint(ClimateBillInput input, Guid? client, string description, string note) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Version = 1,
            Client = client, input.ContractId, input.OrderId, input.Kind, Description = description, input.DueOn,
            Amount = input.Amount.ToString("0.00", CultureInfo.InvariantCulture), input.Installments, Note = note,
            Category = input.CategoryId == Guid.Empty ? null : input.CategoryId,
            Supplier = ClimateSuppliers.NewSelection(input.SupplierId), Center = ClimateCostCenters.Normalize(input.CostCenterId),
            Payment = input.InitialPayment is { } paid ? new { paid.Date, paid.Method, Account = InitialAccount(paid) } : null
        })));

    private async Task<IReadOnlyList<ClimateBillInstallment>?> InstallmentsAsync(ClimateBill bill, CancellationToken ct)
    {
        if (bill.InstallmentNumber is null) return null;
        var root = bill.InstallmentRootId ?? bill.Id;
        var rows = await Scope(db.ClimateBills).AsNoTracking().Where(row => row.Id == root || row.InstallmentRootId == root)
            .OrderBy(row => row.InstallmentNumber).ToListAsync(ct);
        var today = Today;
        return rows.Select(row =>
        {
            var view = View(row, today);
            return new ClimateBillInstallment(row.Id, view.Number, row.InstallmentNumber!.Value, row.DueOn, row.Amount, view.Balance, view.Status);
        }).ToArray();
    }
}