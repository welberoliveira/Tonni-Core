using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalPlanSummary(string Name, string Status, DateOnly StartsOn, DateOnly? EndsOn);
public sealed record RentalPlanInvoiceView(Guid Id, string Number, string Plan, DateOnly Period, DateOnly DueOn, decimal Amount,
    decimal Received, decimal Balance, string Status, int Version);
public sealed record RentalPlanPage(RentalPlanSummary? Plan, RentalPlanInvoiceView? Next, IReadOnlyList<RentalPlanInvoiceView> Rows,
    int Page, bool More);
public sealed record RentalPlanPaymentView(string Reference, DateOnly PaidOn, string Method, decimal Amount, DateTimeOffset? ReversedAt,
    string ReversalReason);
public sealed record RentalPlanPixView(string Receiver, string Payload);
public sealed record RentalPlanDetail(RentalPlanInvoiceView Invoice, DateTimeOffset IssuedAt, string CancellationReason,
    IReadOnlyList<RentalPlanPaymentView> Payments, RentalPlanPixView? Pix);

public sealed class RentalPlanPortal(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection)
{
    public const string Path = "/ajustes/meu-plano";
    public const string Title = "Meu plano";
    public const string Pending = "Pendente";
    public const string Late = "Vencida";
    public const string Paid = "Paga";
    public const string Cancelled = "Cancelada";
    public static IReadOnlyList<string> Statuses { get; } = [Pending, Late, Paid, Cancelled];

    public static bool CanRead(AllowedUnit unit) => unit is { IsHeadquarters: true, Administrator: true, Active: true } && unit.Can(Permission.Finance);

    public async Task<RentalPlanPage> ListAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var now = RentalAvailability.Today;
        var term = CompanyService.Text(search, "Busca", 60, false);
        page = Math.Clamp(page, 1, 3500);
        var plan = await db.RentalPlans.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId, ct);
        var rows = db.RentalPlanInvoices.AsNoTracking().Where(row => row.CompanyId == access.CompanyId);
        var next = await rows.Where(row => row.CancelledAt == null && row.Received < row.Amount)
            .OrderBy(row => row.DueOn).ThenBy(row => row.Number).FirstOrDefaultAsync(ct);
        if (term.Length != 0)
            rows = RecordCode.Parse(term, "MP") is ushort number ? rows.Where(row => row.Number == number)
                : rows.Where(row => row.PlanName.Contains(term) || row.Reference.Contains(term));
        rows = status switch
        {
            null or "" => rows,
            Pending => rows.Where(row => row.CancelledAt == null && row.Received < row.Amount && row.DueOn >= now),
            Late => rows.Where(row => row.CancelledAt == null && row.Received < row.Amount && row.DueOn < now),
            Paid => rows.Where(row => row.CancelledAt == null && row.Received == row.Amount),
            Cancelled => rows.Where(row => row.CancelledAt != null),
            _ => throw new InvalidData("Selecione uma situação de fatura válida.")
        };
        var selected = await rows.OrderByDescending(row => row.Period).ThenByDescending(row => row.Number)
            .Skip((page - 1) * 20).Take(21).ToListAsync(ct);
        var header = plan is null ? null : new RentalPlanSummary(plan.Name,
            plan.StartsOn > now ? "Programado" : plan.EndsOn < now ? "Encerrado" : "Em vigor", plan.StartsOn, plan.EndsOn);
        return new(header, next is null ? null : Describe(next, now),
            selected.Take(20).Select(row => Describe(row, now)).ToArray(), page, selected.Count > 20);
    }

    public async Task<RentalPlanDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var company = access.CompanyId;
        var row = await db.RentalPlanInvoices.AsNoTracking().SingleOrDefaultAsync(item => item.CompanyId == company && item.Id == id, ct)
            ?? throw new MissingRecord();
        var model = Describe(row, RentalAvailability.Today);
        var payments = await db.RentalPlanPayments.AsNoTracking().Where(payment => payment.CompanyId == company && payment.InvoiceId == id)
            .OrderByDescending(payment => payment.PaidOn).ThenByDescending(payment => payment.RecordedAt)
            .Select(payment => new RentalPlanPaymentView(payment.Reference, payment.PaidOn, payment.Method, payment.Amount,
                payment.ReversedAt, payment.ReversalReason)).ToArrayAsync(ct);
        var pix = model.Balance > 0 && row.ProtectedPixKey.Length != 0
            ? new RentalPlanPixView(row.PixReceiver, RentalPlanPix.Payload(protection, row)) : null;
        audit.Log(id, pix is null ? "locacao.meu_plano_consultar" : "locacao.meu_plano_pix_consultar");
        await db.SaveChangesAsync(ct);
        return new(model, row.IssuedAt, row.CancellationReason, payments, pix);
    }

    private void Require()
    {
        if (db.ProductSlug != "locacao") throw new MissingRecord();
        if (access.Current is not { } unit || !CanRead(unit)) throw new AccessDenied();
    }

    private static RentalPlanInvoiceView Describe(RentalPlanInvoice row, DateOnly today)
    {
        var cancelled = row.CancelledAt.HasValue;
        var balance = cancelled ? 0 : row.Amount - row.Received;
        var status = cancelled ? Cancelled : balance == 0 ? Paid : row.DueOn < today ? Late : Pending;
        return new(row.Id, RecordCode.Format(row.Number, "MP"), row.PlanName, row.Period, row.DueOn, row.Amount,
            row.Received, balance, status, row.Version);
    }
}
