using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class RentalManagementReports
{
    public const string Consolidated = "consolidado-financeiro";
    public const string DetailedRevenue = "receitas-detalhadas";
    public const string DetailedExpenses = "despesas-detalhadas";
    public const string CashForecast = "fluxo-projetado";
    public const string MonthlyClose = "fechamento-mensal";

    public static IReadOnlyList<string> RevenueMovements { get; } =
        [WorkshopCash.Receipt, WorkshopCash.ReverseReceipt, WorkshopCash.EntryIn];
    public static IReadOnlyList<int> ForecastHorizons { get; } = [30, 60, 90];
    public static bool IsRevenueCategory(RentalFinancialChoice choice) => choice.Kind == RentalFinancialCategories.Income
        || choice.Value is WorkshopCash.Receipt or WorkshopCash.RentalIncome;

    private sealed record ReceiptDetails(Guid Id, string Client, ushort? Order, ushort TitleNumber,
        bool Reversed, decimal Principal, decimal Penalty, decimal Interest);
    private sealed record RevenueMovement(WorkshopCashLine Line, ReceiptDetails? Receipt);

    private static (decimal Income, decimal Expenses) CashTotals(IEnumerable<WorkshopCashLine> lines) =>
        (lines.Where(line => RevenueMovements.Contains(line.Kind)).Sum(line => line.Amount),
            -lines.Where(line => !RevenueMovements.Contains(line.Kind)).Sum(line => line.Amount));

    private async Task<(RentalReportSection[], string, string?, bool)> ConsolidatedAsync(RentalReportFilter filter, bool export, CancellationToken ct)
    {
        var accrual = await cash.RentalAccrualsAsync(filter.From, filter.To, ct);
        var accrued = accrual.Where(row => !row.Expense).Sum(row => row.Amount);
        var expenses = accrual.Where(row => row.Expense).Sum(row => row.Amount);
        var journal = await cash.ReportAsync(filter.From, filter.To, null, null, export, ct);
        var (income, spending) = CashTotals(journal.Lines);
        return ([
            new("Receitas, despesas e resultado", ["Regime", "Receitas (R$)", "Despesas (R$)", "Resultado (R$)"],
                [new(["Competência", accrued, expenses, accrued - expenses]), new(["Caixa", income, spending, income - spending])]),
            new("Saldos efetivos", ["Saldo inicial (R$)", "Variação do caixa (R$)", "Saldo final (R$)"],
                [new([journal.Opening, journal.Closing - journal.Opening, journal.Closing])])
        ], "A competência usa a emissão das contas, o encerramento de ordens sem cobrança e os lançamentos avulsos. O caixa usa os movimentos efetivos e seus estornos.",
            null, false);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> DetailedRevenueAsync(RentalReportFilter filter, int offset, int limit,
        bool export, CancellationToken ct)
    {
        var extra = filter.Selection;
        var journal = await cash.ReportAsync(filter.From, filter.To, extra?.Movement, null, export, ct, extra?.Category, extra?.CashAccount);
        var payments = Local(db.WorkshopReceiptPayments);
        var periodPayments = payments.Where(row => row.ReceivedOn >= filter.From && row.ReceivedOn <= filter.To);
        if (extra?.CashAccount is Guid account)
        {
            var key = RentalCashAccounts.Normalize(account);
            periodPayments = periodPayments.Where(row => row.CashAccountId == key);
        }
        var titles = Local(db.WorkshopReceivables);
        if (extra?.Client is Guid client) titles = titles.Where(row => row.ClientUnitId == client);
        var info = await (from payment in periodPayments
                          join title in titles on payment.ReceivableId equals title.Id
                          join order in Local(db.Orders) on title.OrderId equals (Guid?)order.Id into orders
                          from order in orders.DefaultIfEmpty()
                          select new ReceiptDetails(payment.Id, title.ClientName, order == null ? null : order.SequenceNumber,
                              title.SequenceNumber, payments.Any(row => row.ReversesId == payment.Id), payment.PrincipalAmount ?? payment.Amount,
                              payment.PenaltyAmount ?? 0m, payment.LateInterestAmount ?? 0m)).ToDictionaryAsync(row => row.Id, ct);
        var query = extra?.Search ?? "";
        var movements = journal.Lines.Where(line => RevenueMovements.Contains(line.Kind))
            .Select(line => new RevenueMovement(line, info.GetValueOrDefault(line.Id)))
            .Where(item => (item.Receipt is not null || item.Line.Kind == WorkshopCash.EntryIn && extra?.Client is null)
                && (WorkshopCash.Match(item.Line, query) || MatchesReceipt(item.Receipt, query))).ToArray();

        var rows = movements.Skip(offset).Take(limit).Select(item =>
        {
            var line = item.Line;
            var receipt = item.Receipt;
            var origin = receipt?.Order is ushort order ? OrderCode(order)
                : receipt is null ? WorkshopCash.EntryIn : RecordCode.Format(receipt.TitleNumber, WorkshopReceivables.Prefix);
            var status = line.Kind == WorkshopCash.ReverseReceipt ? "Estorno"
                : receipt?.Reversed == true ? "Estornado" : receipt is null ? "Lançada" : "Recebido";
            return new RentalReportRow([line.Code, line.Day, origin, receipt?.Client, line.Description, line.Category, status,
                line.Part, line.Method, line.CashAccount, receipt?.Principal ?? line.Amount, receipt?.Penalty ?? 0m, receipt?.Interest ?? 0m, line.Amount],
                receipt is null ? $"/financeiro/{line.Source:D}" : $"/contas-a-receber/{line.Source:D}");
        }).ToArray();
        var inflow = movements.Where(item => item.Line.Amount > 0).Sum(item => item.Line.Amount);
        var reversals = -movements.Where(item => item.Line.Amount < 0).Sum(item => item.Line.Amount);
        return ([
            new("Resumo das receitas de caixa", ["Créditos (R$)", "Estornos (R$)", "Receita líquida (R$)"],
                [new([inflow, reversals, inflow - reversals])]),
            new("Movimentos das receitas", ["Protocolo", "Data", "Origem", "Cliente", "Descrição", "Categoria", "Situação",
                "Parcela", "Forma", "Conta de caixa", "Principal (R$)", "Multa (R$)", "Juros (R$)", "Movimento (R$)"], rows)
        ], "O período usa a data da baixa, do estorno ou da entrada avulsa. O total considera o sinal de cada movimento.",
            ScopeLabel(journal.CashAccount, journal.CategoryScope), offset + rows.Length < movements.Length);
    }

    private static bool MatchesReceipt(ReceiptDetails? receipt, string query)
    {
        if (receipt is null || query.Length == 0) return false;
        var comparison = Culture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        return comparison.IndexOf(receipt.Client, query, options) >= 0
            || string.Equals(RecordCode.Format(receipt.TitleNumber, WorkshopReceivables.Prefix), query, StringComparison.OrdinalIgnoreCase)
            || receipt.Order is ushort order && string.Equals(OrderCode(order), query, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> DetailedExpensesAsync(RentalReportFilter filter, int page, int offset, int limit,
        bool export, CancellationToken ct)
    {
        var extra = filter.Selection;
        var payable = new WorkshopPayables(db, access, audit, product);
        var parts = await payable.ListAsync(extra?.Search, extra?.TitleStatus, filter.From, filter.To, page, limit, export, ct, lookAhead: true);
        var journal = await cash.ReportAsync(filter.From, filter.To, WorkshopCash.EntryOut, extra?.Search, export, ct);
        var manual = journal.Lines.Skip(offset).Take(limit).Select(line => new RentalReportRow(
            [line.Code, line.Day, line.Supplier, line.Description, line.Category, line.CashAccount, -line.Amount], $"/financeiro/{line.Source:D}")).ToArray();
        return ([
            new("Parcelas das despesas", ["Conta", "Fornecedor", "Descrição", "Categoria", "Compra", "Parcela", "Vencimento", "Situação",
                "Valor (R$)", "Pago (R$)", "Saldo (R$)"], parts.Take(limit).Select(row => new RentalReportRow(
                    [row.Header.Number, row.Header.Supplier, row.Header.Description, row.Header.PurchaseId.HasValue ? "Compra" : "Conta a pagar",
                        row.Header.PurchaseNumber, $"{row.Part.Number}/{row.Parts}", row.Part.DueOn, row.Part.Status, row.Part.Amount,
                        row.Part.Paid, row.Part.Balance], $"/contas-a-pagar/{row.Header.Id:D}")).ToArray()),
            new("Saídas avulsas", ["Protocolo", "Data", "Fornecedor", "Descrição", "Categoria", "Conta de caixa", "Valor (R$)"], manual)
        ], "As parcelas usam o vencimento e mostram os pagamentos e estornos já registrados. As saídas avulsas usam a data do lançamento. Situação filtra apenas as parcelas.",
            null, parts.Count > limit || offset + manual.Length < journal.Lines.Count);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> CashForecastAsync(RentalReportFilter filter, CancellationToken ct)
    {
        var amounts = await cash.RentalForecastDaysAsync(filter.To, ct);
        var current = await new RentalCashAccounts(db, access, audit, product).CurrentBalanceAsync(ct);
        var overdue = amounts.Where(row => row.DueOn < filter.From).ToArray();
        var planned = amounts.Where(row => row.DueOn >= filter.From).ToArray();
        var weeks = planned.ToLookup(row => (row.DueOn.DayNumber - filter.From.DayNumber) / 7);
        var rows = new List<RentalReportRow>();
        var projected = current;
        for (var first = filter.From; first <= filter.To; first = first.AddDays(7))
        {
            var last = first.AddDays(6) < filter.To ? first.AddDays(6) : filter.To;
            var week = weeks[(first.DayNumber - filter.From.DayNumber) / 7];
            var incoming = week.Sum(row => row.Receivables);
            var outgoing = week.Sum(row => row.Payables);
            projected += incoming - outgoing;
            rows.Add(new([first, last, incoming, outgoing, projected]));
        }
        return ([
            new("Resumo da projeção", ["Saldo atual (R$)", "A receber até o horizonte (R$)", "A pagar até o horizonte (R$)", "Saldo projetado (R$)"],
                [new([current, planned.Sum(row => row.Receivables), planned.Sum(row => row.Payables), projected])]),
            new("Vencidas sem nova previsão", ["A receber vencido (R$)", "A pagar vencido (R$)"],
                [new([overdue.Sum(row => row.Receivables), overdue.Sum(row => row.Payables)])]),
            new("Projeção semanal", ["De", "Até", "A receber (R$)", "A pagar (R$)", "Saldo projetado (R$)"], rows)
        ], $"A projeção parte do saldo em {filter.From:dd/MM/yyyy} e usa as parcelas a vencer até o horizonte selecionado. "
            + "Vencidas ficam em separado. Os recebíveis projetam o principal em aberto, sem novos juros e multas.", null, false);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> MonthlyCloseAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        var from = WorkshopCash.MonthOf(filter.From);
        var through = WorkshopCash.MonthOf(filter.To);
        var closings = await Local(db.WorkshopCashClosings).Where(row => row.Month >= from && row.Month <= through)
            .OrderByDescending(row => row.Month).ThenByDescending(row => row.Revision).Skip(offset).Take(limit + 1)
            .Select(row => new
            {
                row.Id, row.SequenceNumber, row.Month, row.Revision, row.ClosedAt, row.Author, row.ReopenedAt,
                Opening = TonniDb.JsonText(row.Snapshot, "$.Opening"), Incoming = TonniDb.JsonText(row.Snapshot, "$.Incoming"),
                Outgoing = TonniDb.JsonText(row.Snapshot, "$.Outgoing"), Closing = TonniDb.JsonText(row.Snapshot, "$.Closing")
            }).ToArrayAsync(ct);
        static decimal? Balance(string? value) => value is null ? null : decimal.Parse(value, CultureInfo.InvariantCulture);
        return ([new("Histórico de fechamentos", ["Protocolo", "Competência", "Revisão", "Situação", "Confirmação", "Responsável",
            "Saldo inicial (R$)", "Entradas (R$)", "Saídas (R$)", "Saldo final (R$)"], closings.Take(limit).Select(row =>
                new RentalReportRow([RecordCode.Format(row.SequenceNumber, WorkshopCash.ClosingPrefix), row.Month.ToString("MM/yyyy", Culture),
                    row.Revision, row.ReopenedAt.HasValue ? "Reaberta" : "Fechada", RentalReportSchedules.LocalTime(row.ClosedAt).ToString("dd/MM/yyyy HH:mm", Culture),
                    row.Author, Balance(row.Opening), Balance(row.Incoming), Balance(row.Outgoing), Balance(row.Closing)], $"/fechamentos/{row.Id:D}")).ToArray())],
            "O período seleciona competências. Os valores vêm de cada fechamento gravado e são preservados quando a competência é reaberta.", null,
            closings.Length > limit);
    }
}
