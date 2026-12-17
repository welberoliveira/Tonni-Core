using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestCommissionPreview(DateOnly Month, PestCommissionPerson Person, IReadOnlyList<PestCommissionEntry> Items,
    int Waiting, int Remaining, string? Token);
public sealed record PestCommissionPayoutInput(Guid Operation, int Version, DateOnly? PaidOn, string? Method, string? Reference, long ExpectedCents);
public sealed record PestCommissionPayoutView(Guid Id, DateOnly PaidOn, decimal Amount, decimal Reversed, string Method, string Reference, string Actor);
public sealed record PestCommissionDetail(PestCommissionHeader Closing, IReadOnlyList<PestCommissionEntry> Items,
    IReadOnlyList<PestCommissionPayoutView> Payouts, decimal Amount, decimal Paid, bool Waiting, string Status)
{
    public decimal Balance => Amount - Paid;
}

public sealed partial class PestCommissionClosings
{
    private const int BatchSize = 100;
    private readonly ITimeLimitedDataProtector tokens = protection.CreateProtector("Tonni.Dedetizacao.Comissao.Fechamento.v1").ToTimeLimitedDataProtector();
    private sealed record Selection(Guid Id, int Version);
    private sealed record ProtectedPreview(Guid Id, Guid Company, Guid Branch, Guid Actor, DateOnly Month, string Person, Selection[] Items);

    public async Task<PestCommissionPreview> PreviewAsync(string? monthValue, string? personValue, CancellationToken ct)
    {
        expenses.Require(true);
        var month = ReadMonth(monthValue);
        var person = PersonFilter(personValue) ?? throw new InvalidData("Selecione a pessoa para fechar as comissões.");
        if (month > PestExpenses.MonthOf(WorkshopPayables.Today)) throw new InvalidData("Selecione uma competência até o mês atual.");
        var drafts = await CandidatesAsync(month, person, ct);
        var eligible = drafts.Where(row => !row.Waiting || row.Record.Paid == row.Record.Amount).ToArray();
        var first = drafts.FirstOrDefault() ?? throw new InvalidData("Esta pessoa já teve as comissões do período fechadas ou não possui lançamentos nesta competência.");
        var items = eligible.Take(BatchSize).ToArray();
        var snapshot = new ProtectedPreview(Guid.NewGuid(), Company, Branch, access.User.Id, month, person, Selected(items));
        var token = items.Length == 0 ? null : tokens.Protect(JsonSerializer.Serialize(snapshot), TimeSpan.FromMinutes(20));
        audit.Log(Branch, "dedet.comissao_prever");
        await db.SaveChangesAsync(ct);
        return new(month, Person(first.Record), items.Select(View).ToArray(), drafts.Length - eligible.Length, eligible.Length - items.Length, token);
    }

    public async Task<Guid> ConfirmAsync(string? token, CancellationToken ct)
    {
        expenses.Require(true);
        var preview = ReadPreview(token);
        if (preview.Company != Company || preview.Branch != Branch || preview.Actor != access.User.Id) throw new MissingRecord();
        await LockAsync(ct);
        if (await Closings.AsNoTracking().AnyAsync(row => row.Id == preview.Id, ct)) return preview.Id;
        var drafts = await CandidatesAsync(preview.Month, preview.Person, ct);
        var eligible = drafts.Where(row => !row.Waiting || row.Record.Paid == row.Record.Amount).Take(BatchSize).ToArray();
        if (eligible.Length == 0 || !Selected(eligible).SequenceEqual(preview.Items))
            throw new ConcurrentEdit("Os lançamentos mudaram. Confira uma nova prévia de fechamento.");
        var ids = eligible.Select(row => row.Record.Id).ToArray();
        var records = await Local(db.PestExpenses).Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        var number = (await Closings.Select(row => (int?)row.Number).MaxAsync(ct)).GetValueOrDefault() + 1;
        if (number > ushort.MaxValue) throw new InvalidData("A sequência de fechamentos da filial atingiu o limite.");
        var closing = new PestCommissionClosing
        {
            Id = preview.Id, CompanyId = Company, BranchId = Branch, ActorId = access.User.Id, Actor = Actor,
            Number = (ushort)number, Month = preview.Month, Payee = eligible[0].Record.Payee, PersonKey = preview.Person, Created = DateTimeOffset.UtcNow
        };
        db.PestCommissionClosings.Add(closing);
        foreach (var row in eligible.Select(entry => records[entry.Record.Id]))
        {
            db.PestCommissionClosingItems.Add(new() { CompanyId = Company, BranchId = Branch, ClosingId = closing.Id, ExpenseId = row.Id,
                Description = row.Description, Amount = row.Amount, Category = PestExpenses.CommissionInfo(row).Category });
            row.CommissionClosingId = closing.Id;
            row.Version++;
        }
        audit.Log(closing.Id, "dedet.comissao_fechar", detail: $"Lançamentos: {eligible.Length}");
        await db.SaveChangesAsync(ct);
        return closing.Id;
    }

    public async Task<PestCommissionDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        expenses.Require();
        var row = await Closings.AsNoTracking().SingleOrDefaultAsync(entry => entry.Id == id, ct) ?? throw new MissingRecord();
        var items = Local(db.PestCommissionClosingItems).AsNoTracking().Where(item => item.ClosingId == id);
        var entries = await (from entry in Entries(Local(db.PestExpenses).AsNoTracking())
                             join item in items on entry.Record.Id equals item.ExpenseId
                             orderby entry.Record.Number
                             select new { Entry = entry, item.Description, item.Amount, item.Category }).ToArrayAsync(ct);
        var views = entries.Select(item => View(item.Entry) with
        {
            Description = item.Description, Amount = item.Amount, Category = item.Category, Person = row.Payee, ClosingId = row.Id,
            Paid = row.Reopened.HasValue ? 0 : item.Entry.Record.Paid, Waiting = !row.Reopened.HasValue && item.Entry.Waiting
        }).ToArray();
        var payments = Local(db.PestExpensePayments).AsNoTracking();
        var payouts = await Local(db.PestCommissionPayouts).AsNoTracking().Where(entry => entry.ClosingId == id)
            .OrderByDescending(entry => entry.Created).ThenBy(entry => entry.Id)
            .Select(entry => new PestCommissionPayoutView(entry.Id, entry.PaidOn, entry.Amount,
                -(from payment in payments.Where(payment => payment.CommissionPayoutId == entry.Id)
                  join reversal in payments on new { ReversesId = (Guid?)payment.Id, payment.ExpenseId }
                  equals new { reversal.ReversesId, reversal.ExpenseId }
                  select (decimal?)reversal.Amount).Sum().GetValueOrDefault(), entry.Method, entry.Reference, entry.Actor)).ToArrayAsync(ct);
        var amount = views.Sum(entry => entry.Amount);
        var paid = views.Sum(entry => entry.Paid);
        var waiting = views.Any(entry => entry.Waiting && entry.Balance > 0);
        var status = Status(row, paid, amount, waiting);
        audit.Log(row.Id, "dedet.comissao_fechamento_consultar");
        await db.SaveChangesAsync(ct);
        return new(Header(row), views, payouts, amount, paid, waiting, status);
    }

    public async Task<Guid> PayoutAsync(Guid id, PestCommissionPayoutInput input, CancellationToken ct)
    {
        expenses.Require(true);
        if (input.Operation == Guid.Empty || input.PaidOn is not DateOnly paidOn || input.Method is not { } method
            || !WorkshopPayables.Methods.Contains(method) || input.ExpectedCents <= 0)
            throw new InvalidData("Confira a data, forma de pagamento e o saldo apresentado no fechamento.");
        var reference = CompanyService.Text(input.Reference, "Referência do pagamento", 150, false);
        var expected = input.ExpectedCents / 100m;
        await LockAsync(ct);
        var closing = await Closings.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var payouts = Local(db.PestCommissionPayouts);
        var replay = await payouts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (replay is not null)
        {
            if (replay.ClosingId != id || replay.Amount != expected || replay.PaidOn != paidOn || replay.Method != method || replay.Reference != reference)
                throw new ConcurrentEdit("Esta operação já foi usada para outro repasse.");
            return replay.Id;
        }
        CheckVersion(closing, input.Version);
        var unpaid = Local(db.PestExpenses).Where(row => row.CommissionClosingId == id && row.Paid < row.Amount);
        if (await Entries(unpaid.AsNoTracking()).AnyAsync(row => row.Waiting, ct))
            throw new InvalidData("Há comissões aguardando a quitação do cliente. Confira as cobranças antes da baixa consolidada.");
        var parts = await (from part in Local(db.PestExpenseParts)
                           join row in unpaid on part.ExpenseId equals row.Id
                           where part.Paid < part.Amount
                           orderby row.Number, part.Number
                           select new { Expense = row, Part = part }).ToArrayAsync(ct);
        if (parts.Sum(row => row.Part.Amount - row.Part.Paid) != expected)
            throw new ConcurrentEdit("O saldo mudou. Confira o fechamento antes de baixar os pagamentos.");
        if (paidOn > WorkshopPayables.Today || parts.Any(row => paidOn < row.Expense.IssuedOn))
            throw new InvalidData("A data do pagamento deve estar entre a emissão dos lançamentos e hoje.");
        var payout = new PestCommissionPayout { Id = input.Operation, CompanyId = Company, BranchId = Branch, ClosingId = id,
            ActorId = access.User.Id, Actor = Actor, Amount = expected, PaidOn = paidOn, Method = method, Reference = reference, Created = DateTimeOffset.UtcNow };
        db.PestCommissionPayouts.Add(payout);
        foreach (var item in parts)
            expenses.AddPayment(item.Expense, item.Part, Guid.NewGuid(), paidOn, item.Part.Amount - item.Part.Paid, method, reference, commissionPayout: payout.Id);
        closing.Version++;
        audit.Log(closing.Id, "dedet.comissao_baixar");
        await db.SaveChangesAsync(ct);
        return payout.Id;
    }

    public async Task ReopenAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        expenses.Require(true);
        var note = CompanyService.Text(reason, "Motivo da reabertura", 350);
        await LockAsync(ct);
        var closing = await Closings.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (closing.Reopened.HasValue && closing.ReopenReason == note) return;
        CheckVersion(closing, version);
        var rows = await Local(db.PestExpenses).Where(row => row.CommissionClosingId == id).ToArrayAsync(ct);
        if (rows.Any(row => row.Paid > 0)) throw new InvalidData("Estorne os pagamentos do fechamento antes de reabrir.");
        foreach (var row in rows)
        {
            row.CommissionClosingId = null;
            row.Version++;
        }
        closing.Reopened = DateTimeOffset.UtcNow;
        closing.ReopenedBy = Actor;
        closing.ReopenReason = note;
        closing.Version++;
        audit.Log(id, "dedet.comissao_reabrir", detail: note);
        await db.SaveChangesAsync(ct);
    }

    private async Task<ExpenseEntry[]> CandidatesAsync(DateOnly month, string person, CancellationToken ct)
    {
        var candidates = Period(CommissionRows(), month, month.AddMonths(1)).Where(row => row.CommissionClosingId == null);
        candidates = Guid.TryParse(person, out var id) ? candidates.Where(row => row.CommissionPersonId == id)
            : candidates.Where(row => row.CommissionPersonId == null && row.Payee == person.Substring(5));
        var rows = await Entries(candidates).OrderBy(row => row.Record.IssuedOn).ThenBy(row => row.Record.Number).ToArrayAsync(ct);
        return rows.Where(row => Key(row.Record) == person).ToArray();
    }

    private static Selection[] Selected(IEnumerable<ExpenseEntry> items) => items.Select(row => new Selection(row.Record.Id, row.Record.Version)).ToArray();

    private ProtectedPreview ReadPreview(string? token)
    {
        const string invalid = "A prévia de fechamento expirou ou é inválida. Faça uma nova conferência.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 20000) throw new InvalidData(invalid);
        try { return JsonSerializer.Deserialize<ProtectedPreview>(tokens.Unprotect(token)) ?? throw new InvalidData(invalid); }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException) { throw new InvalidData(invalid); }
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        if (!await DbScope.BranchAdministratorAsync(db, Company, Branch, access.User.Id, ct)) throw new AccessDenied();
    }

    private static void CheckVersion(PestCommissionClosing row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Reopened.HasValue) throw new InvalidData("Este fechamento já foi reaberto.");
    }
}
