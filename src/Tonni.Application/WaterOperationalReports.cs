using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterReportDefinition(string Key, string Title, string Description, bool HasDates, string? DateLabel = null);
public sealed record WaterReportFilter(DateOnly? Start, DateOnly? End, string? Search, int Page = 1);
public sealed record WaterReportMetric(string Label, decimal Amount);
public sealed record WaterReportCell(string? Text = null, DateOnly? Day = null, DateTimeOffset? Time = null, decimal? Amount = null)
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public string Display() => Amount?.ToString("C", Portuguese) ?? Day?.ToString("dd/MM/yyyy", Portuguese)
        ?? (Time is { } time ? WaterOrderAgenda.LocalTime(time).ToString("dd/MM/yyyy 'às' HH:mm", Portuguese) : null) ?? Text ?? "—";
}

public sealed record WaterReportLine(string? Source, IReadOnlyList<WaterReportCell> Cells);
public sealed record WaterReportResult(WaterReportDefinition Definition, WaterReportFilter Filter, string Company, string Branch,
    IReadOnlyList<string> Columns, IReadOnlyList<WaterReportMetric> Metrics, int Count, IReadOnlyList<WaterReportLine> Rows);
public sealed record WaterReportSummary(DateOnly Through, decimal Received, decimal Receivable, decimal Payable, decimal Cash);
internal sealed class WaterOpenPart
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public int? Part { get; init; }
    public required string Counterparty { get; init; }
    public required string Description { get; init; }
    public DateOnly Due { get; init; }
    public decimal Amount { get; init; }
    public decimal Settled { get; init; }
}

public sealed class WaterOperationalReports(TonniDb db, Access access, AccessService audit, Product product,
    WorkshopReceivables receivables, WorkshopPayables payables, WorkshopCash cash, WaterOrderAgenda agenda, CompanyService company)
{
    public const string Path = "/relatorios/distribuicao";
    public const string Receivable = "contas-a-receber";
    public const string Payable = "contas-a-pagar";
    public const string Received = "recebimentos";
    public const string Cash = "fluxo-de-caixa";
    public const string Agenda = "agenda-e-os";
    public const string Clients = "relacao-de-clientes";
    public const int PageSize = 25;
    public const int ExportLimit = 10000;
    public const string Help = "Escolha um relatório para consultar os registros da filial. Use os filtros da tela e selecione Imprimir ou Baixar PDF para obter o recorte completo.";

    private static readonly WaterReportDefinition[] Reports =
    [
        new(Receivable, "Contas a receber em aberto", "Parcelas de clientes com saldo a receber.", true, "Vencimento"),
        new(Payable, "Contas a pagar em aberto", "Parcelas de fornecedores com saldo a pagar.", true, "Vencimento"),
        new(Received, "Recebimentos realizados", "Baixas de cobranças, vendas à vista no balcão e estornos.", true, "Movimento"),
        new(Cash, "Fluxo de caixa", "Entradas, saídas e saldo da filial no período.", true, "Movimento"),
        new(Agenda, "Agenda e ordens de serviço", "Compromissos e ordens da filial.", true, "Agendamento"),
        new(Clients, "Relação de clientes", "Clientes ativos e contatos da filial.", false)
    ];

    public static IReadOnlyList<WaterReportDefinition> Available(AllowedUnit unit) =>
        Reports.Where(report => CanRead(unit, report.Key)).ToArray();

    private static bool CanRead(AllowedUnit unit, string key)
    {
        if (!unit.Can(Permission.Reports)) return false;
        return key switch
        {
            Agenda => unit.Can(Permission.Operations),
            Clients => Access.CanAccessClients(unit, "agua-e-gas"),
            Receivable or Payable or Received or Cash => unit.Can(Permission.Finance),
            _ => false
        };
    }

    public WaterReportDefinition Require(string key)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        var definition = Reports.SingleOrDefault(report => report.Key == key) ?? throw new MissingRecord();
        if (!CanRead(access.Unit, key)) throw new AccessDenied();
        return definition;
    }

    public async Task<WaterReportSummary> SummaryAsync(CancellationToken ct)
    {
        Require(Cash);
        var today = WorkshopPayables.Today;
        var report = await cash.ReportAsync(today, today, null, null, false, ct);
        var received = await cash.WaterReceiptsThroughAsync(today, ct);
        var openReceivable = await receivables.WaterOpenParts(null, null, null).SumAsync(row => (decimal?)(row.Amount - row.Settled), ct);
        var openPayable = await payables.WaterOpenParts(null, null, null).SumAsync(row => (decimal?)(row.Amount - row.Settled), ct);
        return new(today, received, openReceivable ?? 0, openPayable ?? 0, report.Closing);
    }

    public async Task<WaterReportResult> ReadAsync(string key, WaterReportFilter filter, bool export, CancellationToken ct)
    {
        var definition = Require(key);
        var query = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (filter.Page is < 1 or > 10000 || filter.Start > filter.End ||
            filter.Start is { Year: < 1001 or > 9998 } || filter.End is { Year: < 1001 or > 9998 }
            || !definition.HasDates && (filter.Start.HasValue || filter.End.HasValue))
            throw new InvalidData("Confira os filtros deste relatório.");
        filter = filter with { Search = query, Page = export ? 1 : filter.Page };

        var result = key switch
        {
            Receivable => await OpenAsync(definition, filter, receivables.WaterOpenParts(query, filter.Start, filter.End), export, ct),
            Payable => await OpenAsync(definition, filter, payables.WaterOpenParts(query, filter.Start, filter.End), export, ct),
            Received or Cash => await LedgerAsync(definition, filter, export, ct),
            Agenda => await AgendaAsync(definition, filter, export, ct),
            _ => await ClientsAsync(definition, filter, export, ct)
        };
        audit.Log(Guid.Empty, export ? "agua.relatorio_exportar" : "agua.relatorio_consultar", detail: definition.Key);
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<byte[]> PdfAsync(WaterReportResult report, CancellationToken ct)
    {
        Require(report.Definition.Key);
        var brand = await WaterDocumentBrand.CurrentAsync(db, access.CompanyId, report.Company, ct);
        var content = new List<ReportLine>
        {
            new($"{report.Company} · {report.Branch}"),
            new(Selection(report)),
            new($"{report.Count} {(report.Count == 1 ? "registro" : "registros")}"),
            new("")
        };
        content.AddRange(report.Metrics.Select(metric => new ReportLine($"{metric.Label}: {metric.Amount.ToString("C", CultureInfo.GetCultureInfo("pt-BR"))}")));
        if (report.Metrics.Count > 0) content.Add(new(""));
        if (report.Rows.Count == 0) content.Add(new("Nenhum registro neste recorte."));
        var tint = new ReportColor(229, 245, 253);
        foreach (var row in report.Rows)
        {
            content.Add(new($"{report.Columns[0]}: {row.Cells[0].Display()}", tint, KeepWithNext: true));
            var fields = report.Columns.Skip(1).Zip(row.Cells.Skip(1), (column, cell) => $"{column}: {cell.Display()}");
            foreach (var group in fields.Chunk(2)) content.Add(new(string.Join("   ·   ", group)));
            content.Add(new(""));
        }
        return PdfReport.CreateStyled(report.Definition.Title, content, brand: brand);
    }

    public static string Selection(WaterReportResult report)
    {
        var (start, end, search, _) = report.Filter;
        var range = (start, end) switch
        {
            ({ } first, { } last) => $"{report.Definition.DateLabel} de {first:dd/MM/yyyy} a {last:dd/MM/yyyy}",
            ({ } first, null) => $"{report.Definition.DateLabel} a partir de {first:dd/MM/yyyy}",
            (null, { } last) => $"{report.Definition.DateLabel} até {last:dd/MM/yyyy}",
            _ => report.Definition.HasDates ? "Todos os períodos" : "Clientes ativos"
        };
        return string.IsNullOrEmpty(search) ? range : $"{range} · Busca: {search}";
    }

    private async Task<WaterReportResult> OpenAsync(WaterReportDefinition report, WaterReportFilter filter,
        IQueryable<WaterOpenPart> source, bool export, CancellationToken ct)
    {
        var payable = report.Key == Payable;
        var total = await source.GroupBy(_ => 1).Select(group => new
        {
            Count = group.Count(), Amount = group.Sum(row => row.Amount), Balance = group.Sum(row => row.Amount - row.Settled)
        }).SingleOrDefaultAsync(ct);
        var count = total?.Count ?? 0;
        CheckSize(count, export);
        var page = await Slice(source.OrderBy(row => row.Due).ThenBy(row => row.Number).ThenBy(row => row.Part).ThenBy(row => row.Id),
            filter, export).ToListAsync(ct);
        var today = WorkshopPayables.Today;
        var prefix = payable ? WorkshopPayables.Prefix : WorkshopReceivables.Prefix;
        var path = payable ? "/contas-a-pagar/" : "/contas-a-receber/";
        var rows = page.Select(row =>
        {
            var code = RecordCode.Format(row.Number, prefix);
            var reference = row.Part is { } part ? $"{code} · Parcela {part}" : code;
            var status = row.Due < today ? WorkshopPayables.Overdue : row.Settled > 0 ? WorkshopPayables.Partial
                : payable ? WorkshopPayables.Open : WorkshopReceivables.Open;
            return new WaterReportLine(path + row.Id.ToString("D"),
                [new(reference), new(row.Counterparty), new(row.Description), new(Day: row.Due), new(status),
                 new(Amount: row.Amount), new(Amount: row.Settled), new(Amount: row.Amount - row.Settled)]);
        }).ToArray();
        return Result(report, filter, ["Registro", payable ? "Fornecedor" : "Cliente", "Descrição", "Vencimento", "Situação",
            "Valor da parcela", payable ? "Pago" : "Recebido", "Saldo"],
            [new("Valor original", total?.Amount ?? 0), new("Saldo em aberto", total?.Balance ?? 0)], count, rows);
    }

    private async Task<WaterReportResult> LedgerAsync(WaterReportDefinition report, WaterReportFilter filter, bool export, CancellationToken ct)
    {
        var today = WorkshopPayables.Today;
        var start = filter.Start ?? WorkshopCash.MonthOf(filter.End ?? today);
        var end = filter.End ?? (start <= today ? today : start);
        filter = filter with { Start = start, End = end };
        var received = report.Key == Received;
        var ledger = await cash.ReportAsync(start, end, null, received ? null : filter.Search, export, ct);
        var lines = received ? ledger.Lines.Where(line => IsReceipt(line) && WorkshopCash.Match(line, filter.Search ?? "")).ToArray()
            : ledger.Lines;
        CheckSize(lines.Count, export);
        var rows = Slice(lines, filter, export).Select(line => new WaterReportLine(CashSource(line),
            received
                ? [new(line.Code), new(Day: line.Day), new(line.Kind), new(line.Description), new(line.Method), new(Amount: line.Amount)]
                : [new(line.Code), new(Day: line.Day), new(line.Kind), new(line.Description), new(line.Method), new(Amount: line.Amount), new(Amount: line.Balance)])).ToArray();
        IReadOnlyList<WaterReportMetric> metrics = received
            ? [new("Recebimentos", lines.Where(row => row.Amount > 0).Sum(row => row.Amount)),
               new("Estornos", -lines.Where(row => row.Amount < 0).Sum(row => row.Amount)), new("Recebido líquido", lines.Sum(row => row.Amount))]
            : [new("Saldo inicial da filial", ledger.Opening), new("Entradas do recorte", ledger.Incoming),
               new("Saídas do recorte", ledger.Outgoing), new("Saldo final da filial", ledger.Closing)];
        string[] columns = ["Registro", "Data", "Tipo", "Descrição", "Meio", "Valor"];
        return Result(report, filter, received ? columns : [.. columns, "Saldo da filial"], metrics, lines.Count, rows);
    }

    private async Task<WaterReportResult> AgendaAsync(WaterReportDefinition report, WaterReportFilter filter, bool export, CancellationToken ct)
    {
        var result = await agenda.ReadAsync(new(filter.Search, null, filter.Start, filter.End, false, filter.Page), ct, export);
        var rows = result.Rows.Select(row => new WaterReportLine($"/ordens/{row.Id:D}",
            [new(row.Code), new(row.Title), new(row.Client), new(PendingSchedule(row), Time: row.ScheduledAt), new(Day: row.Due),
             new(WaterOrderAgenda.States[row.State])])).ToArray();
        return Result(report, filter, ["Registro", "Assunto", "Cliente", "Agendamento", "Prazo", "Situação"], [], result.Total, rows);
    }

    private async Task<WaterReportResult> ClientsAsync(WaterReportDefinition report, WaterReportFilter filter, bool export, CancellationToken ct)
    {
        var query = company.ClientRows().Where(row => row.Active);
        if (!string.IsNullOrEmpty(filter.Search))
        {
            var search = filter.Search;
            query = query.Where(row => row.Name.Contains(search) || row.Address.Contains(search)
                || row.Contact.Contains(search) || row.Email.Contains(search));
        }
        var count = await query.CountAsync(ct);
        CheckSize(count, export);
        var page = await Slice(query.OrderBy(row => row.Name).ThenBy(row => row.LocalId), filter, export)
            .Select(row => new { row.LocalId, row.Name, row.Address, row.Contact, row.Email }).ToListAsync(ct);
        var rows = page.Select(row => new WaterReportLine($"/clientes/{row.LocalId:D}",
            [new(row.Name), new(row.Contact), new(row.Email), new(row.Address)])).ToArray();
        return Result(report, filter, ["Cliente", "Contato", "E-mail", "Endereço"], [], count, rows);
    }

    private WaterReportResult Result(WaterReportDefinition definition, WaterReportFilter filter, IReadOnlyList<string> columns,
        IReadOnlyList<WaterReportMetric> metrics, int count, IReadOnlyList<WaterReportLine> rows) =>
        new(definition, filter, access.Unit.Company, access.Unit.Branch, columns, metrics, count, rows);

    private static bool IsReceipt(WorkshopCashLine line) => line.Kind is WorkshopCash.Receipt or WorkshopCash.ReverseReceipt
        or WorkshopCash.CounterPayment or WorkshopCash.CounterRefund;

    private static string CashSource(WorkshopCashLine line) => line.Kind switch
    {
        WorkshopCash.Receipt or WorkshopCash.ReverseReceipt => $"/contas-a-receber/{line.Source:D}",
        WorkshopCash.CounterPayment or WorkshopCash.CounterRefund => $"/balcao/{line.Source:D}",
        WorkshopCash.Payment or WorkshopCash.ReversePayment => $"/contas-a-pagar/{line.Source:D}",
        _ => $"/caixa/{line.Source:D}"
    };

    private static string? PendingSchedule(WaterAgendaRow row) => row.ScheduledAt is null ? "A agendar" : null;
    private static IQueryable<T> Slice<T>(IQueryable<T> query, WaterReportFilter filter, bool export) =>
        export ? query.Take(ExportLimit + 1) : query.Skip((filter.Page - 1) * PageSize).Take(PageSize);
    private static IEnumerable<T> Slice<T>(IReadOnlyList<T> rows, WaterReportFilter filter, bool export) =>
        export ? rows : rows.Skip((filter.Page - 1) * PageSize).Take(PageSize);
    internal static void CheckSize(int count, bool export)
    {
        if (export && count > ExportLimit) throw new InvalidData("Reduza os filtros para imprimir ou exportar até 10.000 registros.");
    }
}
