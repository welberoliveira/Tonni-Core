using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalReportSelection(string? Search = null, string? Movement = null, string? Category = null, Guid? CashAccount = null,
    Guid? Client = null, string? TitleStatus = null, int? ForecastDays = null, string? CustomerClass = null);

public sealed record RentalReportFilterOptions(IReadOnlyList<RentalCashAccountChoice> Accounts, IReadOnlyList<RentalFinancialChoice> Categories,
    IReadOnlyList<ReceivableClient> Clients);

public sealed partial class RentalManagementReports
{
    public const string Indicators = "indicadores";
    public const string CashJournal = "extrato-financeiro";
    public const string Receivables = "parcelas-receber";
    public const string Payables = "parcelas-pagar";

    public async Task<RentalReportFilterOptions> FilterOptionsAsync(CancellationToken ct)
    {
        if (!Tabs().Any(tab => tab.Key == CashJournal)) return new([], [], []);
        var accounts = await new RentalCashAccounts(db, access, audit, product).OptionsAsync(true, ct);
        var categories = await new RentalFinancialCategories(db, access, audit, product).FiltersAsync(ct);
        var clients = await (from unit in Local(db.ClientUnits)
                             join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                             orderby client.Name, unit.Id
                             select new ReceivableClient(unit.Id, client.Name)).ToArrayAsync(ct);
        return new(accounts, categories, clients);
    }

    internal async Task<RentalReportSelection?> PrepareSelectionAsync(string view, RentalReportSelection? filters, CancellationToken ct)
    {
        if (view == CashForecast)
        {
            var horizon = filters?.ForecastDays ?? 30;
            if (!ForecastHorizons.Contains(horizon)) throw new InvalidData("Selecione um horizonte de 30, 60 ou 90 dias.");
            return new(ForecastDays: horizon);
        }
        if (IsCustomerReport(view))
        {
            var customerSearch = CompanyService.Text(filters?.Search, "Buscar cliente", 150, false);
            var customerClass = view == CustomerAbc ? filters?.CustomerClass?.Trim().ToUpperInvariant() : null;
            if (!string.IsNullOrEmpty(customerClass) && !CustomerClasses.Contains(customerClass)) throw new InvalidData("Selecione uma classe de cliente válida.");
            return string.IsNullOrEmpty(customerSearch) && string.IsNullOrEmpty(customerClass) ? null
                : new(Search: string.IsNullOrEmpty(customerSearch) ? null : customerSearch,
                    CustomerClass: string.IsNullOrEmpty(customerClass) ? null : customerClass);
        }
        if (view is RevenueByProduct or RevenueByCategory)
        {
            var productSearch = CompanyService.Text(filters?.Search, "Buscar produto ou categoria", 150, false);
            return string.IsNullOrEmpty(productSearch) ? null : new(Search: productSearch);
        }
        if (view is not (CashJournal or Receivables or Payables or DetailedRevenue or DetailedExpenses) || filters is null) return null;
        var search = CompanyService.Text(filters.Search, "Busca", 150, false);
        string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
        if (view is CashJournal or DetailedRevenue)
        {
            var movement = Blank(filters.Movement);
            var category = Blank(filters.Category);
            var movements = view == DetailedRevenue ? RevenueMovements : WorkshopCash.Kinds;
            if (movement is not null && !movements.Contains(movement)) throw new InvalidData("Selecione um tipo de movimento válido.");
            if (category is not null) await cash.ReadCategoryFilterAsync(category, ct);
            if (filters.CashAccount is Guid account && account != Guid.Empty && !await Local(db.RentalCashAccounts).AnyAsync(row => row.Id == account, ct))
                throw new MissingRecord();
            var customer = view == DetailedRevenue ? filters.Client : null;
            if (customer is Guid customerId && !await Local(db.ClientUnits).AnyAsync(row => row.Id == customerId, ct)) throw new MissingRecord();
            var result = new RentalReportSelection(Blank(search), movement, category, filters.CashAccount, customer);
            return result == new RentalReportSelection() ? null : result;
        }
        var status = Blank(filters.TitleStatus);
        if (status is not null && !(view == Receivables ? WorkshopReceivables.Statuses : WorkshopPayables.Statuses).Contains(status))
            throw new InvalidData("Selecione uma situação de parcela válida.");
        var client = view == Receivables ? filters.Client : null;
        if (client is Guid key && !await Local(db.ClientUnits).AnyAsync(row => row.Id == key, ct)) throw new MissingRecord();
        var titles = new RentalReportSelection(Blank(search), Client: client, TitleStatus: status);
        return titles == new RentalReportSelection() ? null : titles;
    }

    private async Task<(RentalReportSection[], string, string?, bool)> BranchIndicatorsAsync(RentalReportFilter filter, bool export, bool includeAmounts,
        CancellationToken ct)
    {
        var rows = await new CompanyService(db, access, audit).ReportAsync(filter.From, filter.To, access.BranchId, false, export, ct, includeAmounts);
        var financial = includeAmounts && access.Unit.Can(Permission.Finance);
        string[] columns = ["Filial", "Ordens abertas", "No prazo", "Concluídas", "Pendências"];
        if (financial) columns = [.. columns, "Faturamento (R$)", "Recebido líquido (R$)"];
        var items = rows.Select(row =>
        {
            object?[] cells = [row.Branch, row.Orders, row.InTime, row.Closed, row.Pending];
            return new RentalReportRow(financial ? [.. cells, row.Revenue, row.NetReceipts] : cells);
        }).ToArray();
        return ([new("Indicadores da filial", columns, items)], "Mesmo período e critério dos Indicadores gerais da filial.", null, false);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> CashJournalAsync(RentalReportFilter filter, int offset, int limit, bool export,
        CancellationToken ct)
    {
        var extra = filter.Selection;
        var journal = await cash.ReportAsync(filter.From, filter.To, extra?.Movement, extra?.Search, export, ct, extra?.Category, extra?.CashAccount);
        var lines = journal.Lines.Skip(offset).Take(limit).Select(item => new RentalReportRow(
            [item.Day, item.Kind, item.Code, item.Description, item.Reference, item.Method, item.Author, item.Part,
                item.Amount, item.Balance, item.Category, item.Supplier, item.CashAccount])).ToArray();
        return ([
            new("Saldos e movimentos", ["Saldo inicial (R$)", "Entradas do recorte (R$)", "Saídas do recorte (R$)", "Saldo final (R$)"],
                [new([journal.Opening, journal.Incoming, journal.Outgoing, journal.Closing])]),
            new("Movimentações do caixa", ["Data", "Tipo", "Protocolo", "Descrição", "Referência", "Forma", "Responsável", "Parcela",
                "Movimento (R$)", "Saldo (R$)", "Categoria", "Fornecedor", "Conta de caixa"], lines)
        ], "O saldo acumulado usa o extrato da filial, da conta ou da categoria selecionada. A busca e o tipo filtram as movimentações.",
            ScopeLabel(journal.CashAccount, journal.CategoryScope), offset + lines.Length < journal.Lines.Count);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> ReceivablesAsync(RentalReportFilter filter, int page, int limit, bool export,
        CancellationToken ct)
    {
        var extra = filter.Selection;
        var result = await receivables.ListAsync(extra?.Search, extra?.TitleStatus, filter.From, filter.To, page, limit,
            export, ct, byPart: true, client: extra?.Client, lookAhead: true);
        var rows = result.Take(limit).Select(item => new RentalReportRow(
            [item.Number, item.Client, item.Description, item.OrderNumber ?? item.Reference, item.IssuedOn, item.DueOn,
                item.Amount, item.Received, item.Balance, item.Status, item.LastPayment, item.LastMethod, $"{item.PartNumber}/{item.PartCount}"],
            $"/contas-a-receber/{item.Id:D}")).ToArray();
        return ([new("Parcelas a receber", ["Cobrança", "Cliente", "Descrição", "Origem", "Emissão", "Vencimento", "Valor (R$)",
            "Recebido (R$)", "Saldo principal (R$)", "Situação", "Último recebimento", "Forma", "Parcela"], rows)],
            "O período filtra o vencimento das parcelas. Situação e saldo refletem as baixas e estornos conhecidos na consulta.", null,
            result.Count > limit);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> PayablesAsync(RentalReportFilter filter, int page, int limit, bool export,
        CancellationToken ct)
    {
        var extra = filter.Selection;
        var result = await new WorkshopPayables(db, access, audit, product).ListAsync(extra?.Search, extra?.TitleStatus, filter.From,
            filter.To, page, limit, export, ct, lookAhead: true);
        var rows = result.Take(limit).Select(item => new RentalReportRow(
            [item.Header.Number, item.Header.Supplier, item.Header.Description, item.Header.PurchaseNumber ?? "Manual",
                $"{item.Part.Number}/{item.Parts}", item.Part.DueOn, item.Part.Amount, item.Part.Paid, item.Part.Balance, item.Part.Status,
                item.LastPayment, item.Method], $"/contas-a-pagar/{item.Header.Id:D}")).ToArray();
        return ([new("Parcelas a pagar", ["Conta", "Fornecedor", "Descrição", "Origem", "Parcela", "Vencimento", "Valor (R$)",
            "Pago (R$)", "Saldo (R$)", "Situação", "Último pagamento", "Forma"], rows)],
            "O período filtra o vencimento das parcelas. Situação e saldo refletem os pagamentos e estornos conhecidos na consulta.", null,
            result.Count > limit);
    }

    private static string? ScopeLabel(string? account, string? category) => (account, category) switch
    {
        (null, null) => null,
        (null, _) => $"Categoria: {category}",
        (_, null) => $"Conta: {account}",
        _ => $"Conta: {account} · Categoria: {category}"
    };
}
