using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalLateChargeInput(decimal PenaltyRate, decimal MonthlyInterestRate, int Version = 0);
public sealed record RentalLateChargeTerms(decimal PenaltyRate, decimal MonthlyInterestRate, int Version)
{
    public bool Enabled => PenaltyRate > 0 || MonthlyInterestRate > 0;
}
public sealed record RentalLateChargeBalance(DateOnly AsOf, int DaysLate, decimal Principal, decimal Penalty, decimal Interest)
{
    public decimal Total => Principal + Penalty + Interest;
}
public sealed record RentalReceiptAllocation(decimal Principal, decimal Penalty, decimal Interest)
{
    public decimal Total => Principal + Penalty + Interest;
    internal RentalReceiptAllocation Reverse() => new(-Principal, -Penalty, -Interest);
}

public sealed class RentalLateCharges(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/ajustes/encargos-financeiros";
    public const string Title = "Encargos financeiros";

    public void Require()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        access.RequireAdmin();
    }

    public async Task<RentalLateChargeTerms> ReadAsync(CancellationToken ct)
    {
        Require();
        var terms = await TermsAsync(db, access.CompanyId, access.BranchId, ct);
        audit.Log(access.BranchId, "locacao.encargos_consultar");
        await db.SaveChangesAsync(ct);
        return terms;
    }

    public async Task<RentalLateChargeTerms> SaveAsync(RentalLateChargeInput input, CancellationToken ct)
    {
        Require();
        if (!Valid(input.PenaltyRate) || !Valid(input.MonthlyInterestRate))
            throw new InvalidData("Informe percentuais de 0 a 100 com até quatro casas decimais.");
        var company = access.CompanyId;
        var branch = access.BranchId;
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)) throw new MissingRecord();
        var row = await db.RentalLateChargePolicies.SingleOrDefaultAsync(item => item.CompanyId == company && item.BranchId == branch, ct);
        if (input.Version != (row?.Version ?? 0)) throw new ConcurrentEdit();
        if (row is null)
        {
            row = new() { CompanyId = company, BranchId = branch };
            db.RentalLateChargePolicies.Add(row);
        }
        else row.Version++;
        row.PenaltyRate = input.PenaltyRate;
        row.MonthlyInterestRate = input.MonthlyInterestRate;
        audit.Log(branch, "locacao.encargos_configurar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new(row.PenaltyRate, row.MonthlyInterestRate, row.Version);
    }

    internal static async Task<string?> CaptureAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct)
    {
        var terms = await TermsAsync(db, company, branch, ct);
        return terms.Enabled ? JsonSerializer.Serialize(terms) : null;
    }

    internal static RentalLateChargeTerms? ReadSnapshot(WorkshopReceivable title) => title.RentalChargeTerms is { } data
        ? JsonSerializer.Deserialize<RentalLateChargeTerms>(data) : null;

    internal static RentalLateChargeBalance Calculate(RentalLateChargeTerms terms, WorkshopReceivablePart part,
        IEnumerable<WorkshopReceiptPayment> movements, DateOnly day)
    {
        var principal = part.Amount;
        var penalty = 0m;
        var penaltyAssessed = false;
        var interest = 0m;
        var last = part.DueOn;

        void Accrue(DateOnly until)
        {
            if (until < last) return;
            if (until > part.DueOn && principal > 0)
            {
                if (!penaltyAssessed)
                {
                    penalty += Money(principal * terms.PenaltyRate / 100m);
                    penaltyAssessed = true;
                }
                interest += principal * terms.MonthlyInterestRate * (until.DayNumber - last.DayNumber) / 3000m;
            }
            last = until;
        }

        var interestPaid = 0m;
        foreach (var move in movements.Where(item => item.ReceivedOn <= day).OrderBy(item => item.ReceivedOn)
                     .ThenBy(item => item.Created).ThenBy(item => item.SequenceNumber))
        {
            Accrue(move.ReceivedOn);
            principal -= move.PrincipalAmount ?? move.Amount;
            penalty -= move.PenaltyAmount ?? 0;
            interestPaid += move.LateInterestAmount ?? 0;
        }
        Accrue(day);
        return new(day, Math.Max(0, day.DayNumber - part.DueOn.DayNumber), Math.Max(0, principal), Math.Max(0, penalty),
            Math.Max(0, Money(interest) - interestPaid));
    }

    internal static RentalReceiptAllocation Allocate(RentalLateChargeBalance balance, decimal amount)
    {
        if (amount > balance.Total) throw new InvalidData("O recebimento supera o saldo atualizado da parcela.");
        var penalty = Math.Min(amount, balance.Penalty);
        var interest = Math.Min(amount - penalty, balance.Interest);
        return new(amount - penalty - interest, penalty, interest);
    }

    internal static RentalReceiptAllocation? Breakdown(WorkshopReceiptPayment payment) => payment.PrincipalAmount is { } principal
        ? new(principal, payment.PenaltyAmount ?? 0, payment.LateInterestAmount ?? 0) : null;

    private static async Task<RentalLateChargeTerms> TermsAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct) =>
        await db.RentalLateChargePolicies.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch)
            .Select(row => new RentalLateChargeTerms(row.PenaltyRate, row.MonthlyInterestRate, row.Version)).SingleOrDefaultAsync(ct) ?? new(0, 0, 0);

    private static decimal Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    private static bool Valid(decimal rate) => rate is >= 0 and <= 100 && rate == decimal.Round(rate, 4);
}
