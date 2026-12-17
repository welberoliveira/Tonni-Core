using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateManagementReport(string Key, string Group, string Title, string Description, string Rule, string Mode);
public sealed record ClimateManagementFilter(DateOnly? From = null, DateOnly? To = null, int? Days = null,
    string? Search = null, Guid? Client = null, string? Status = null, string? EquipmentType = null, string? Refrigerant = null,
    int? MinimumCapacity = null, int? MaximumCapacity = null, int Page = 1);
public sealed record ClimateManagementColumn(string Label, string Kind = "texto");
public sealed record ClimateManagementCell(string? Text = null, decimal? Number = null, DateOnly? Date = null);
public sealed record ClimateManagementRow(string Path, ClimateManagementCell[] Cells);
public sealed record ClimateManagementMetric(string Label, decimal? Value, string Kind = "numero");
public sealed record ClimateManagementResult(ClimateManagementReport Report, ClimateManagementFilter Filter, DateOnly Today,
    IReadOnlyList<ClimateManagementColumn> Columns, IReadOnlyList<ClimateManagementRow> Rows,
    IReadOnlyList<ClimateManagementMetric> Metrics, IReadOnlyList<string> Statuses, int Total, int Pages);

public sealed partial class ClimateManagementReports(TonniDb db, Access access, AccessService audit,
    WorkService work, CompanyService companies, ClimateAssets assets)
{
    public const string Path = "/relatorios/gestao";
    public const string QuoteSummary = "resumo-orcamentos";
    public const string OpenQuotes = "orcamentos-abertos";
    public const string Completed = "servicos-realizados";
    public const string Backlog = "carteira-ordens";
    public const string Ranking = "ranking-clientes";
    public const string Inactive = "clientes-sem-atendimento";
    public const string Inventory = "inventario-equipamentos";
    public const string Period = "periodo";
    public const string Window = "janela";
    public const string Recency = "recencia";
    public const string Text = "texto";
    public const string Number = "numero";
    public const string Money = "moeda";
    public const string Percentage = "percentual";
    public const string Date = "data";
    public const int PageSize = 25;
    public const int ExportLimit = 10000;
    public static IReadOnlyList<int> Windows { get; } = [7, 15, 30];
    public static IReadOnlyList<int> RecencyWindows { get; } = [90, 180, 365];

    public static IReadOnlyList<ClimateManagementReport> Reports { get; } =
    [
        new(QuoteSummary, "Orçamentos", "Resumo de orçamentos", "Volume, valor e taxa de aprovação no período.",
            "A data de criação define o período. A taxa divide aprovados e convertidos pelo total de aprovados, convertidos e recusados. A soma usa o valor de cada orçamento do recorte.", Period),
        new(OpenQuotes, "Orçamentos", "Orçamentos em aberto", "Rascunhos e propostas enviadas próximas do vencimento.",
            "A consulta inclui os rascunhos e os orçamentos apresentados com validade entre o início e o fim da janela ao redor de hoje.", Window),
        new(Completed, "Ordens de serviço", "Serviços realizados", "Ordens concluídas e valor no período.",
            "A data de conclusão define o período. O valor usa o total registrado na ordem. Técnicos consultam as ordens atribuídas.", Period),
        new(Backlog, "Ordens de serviço", "Carteira de ordens de serviço", "Ordens atrasadas, de hoje e dos próximos dias.",
            "A consulta inclui as ordens abertas e ativas com prazo até o último dia da janela. O prazo da ordem determina a situação.", Window),
        new(Ranking, "Clientes", "Ranking de clientes", "Clientes ordenados pelo número de serviços concluídos.",
            "Cada ordem concluída do período conta uma vez para o cliente. Empates usam a data da última conclusão e o nome.", Period),
        new(Inactive, "Clientes", "Clientes sem atendimento", "Clientes ativos sem serviço concluído recentemente.",
            "A consulta considera todos os serviços concluídos da filial. Inclui clientes sem conclusões e quem teve a última conclusão antes do início da janela.", Recency),
        new(Inventory, "Equipamentos", "Inventário de equipamentos", "Tipo, refrigerante, capacidade e último serviço.",
            "A capacidade em BTU/h vem da ficha do equipamento. A última conclusão considera os serviços vinculados ao equipamento que o perfil pode consultar.", Inventory)
    ];

    private static readonly IReadOnlyList<string> OpenQuoteStates = ["Rascunho", "A vencer", "Vence hoje", "Vencido"];
    private static readonly IReadOnlyList<string> BacklogStates = ["Atrasada", "Vence hoje", "Próximos dias"];
    private static readonly IReadOnlyList<string> InactivityStates = ["Sem serviço concluído", "Atendimento antigo"];
    private static readonly IReadOnlyList<string> InventoryStates = ["Ativo", "Arquivado"];

    public static bool CanRead(AllowedUnit unit, string key)
    {
        if (!unit.Active || !unit.Can(Permission.Reports)) return false;
        var orders = ClimatePermissions.CanOrder(unit, ClimatePermissions.OrdersRead);
        var clients = ClimatePermissions.CanReadClients(unit);
        return key switch
        {
            QuoteSummary or OpenQuotes => ClimatePermissions.CanReadQuotes(unit),
            Completed or Backlog => orders,
            Ranking => orders && clients,
            Inactive => unit.Administrator && orders && clients,
            Inventory => ClimatePermissions.CanReadAssets(unit),
            _ => false
        };
    }

    public static IReadOnlyList<ClimateManagementReport> Available(AllowedUnit unit) => Reports
        .Where(report => CanRead(unit, report.Key)).ToArray();

    private static IReadOnlyList<string> Statuses(string key) => key switch
    {
        QuoteSummary => ClimateCommercial.QuoteStates,
        OpenQuotes => OpenQuoteStates,
        Backlog => BacklogStates,
        Inactive => InactivityStates,
        Inventory => InventoryStates,
        _ => []
    };

    public async Task<ClimateManagementResult> ReadAsync(string key, ClimateManagementFilter requested, bool export, CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        var report = Reports.SingleOrDefault(item => item.Key == key) ?? throw new MissingRecord();
        if (!CanRead(access.Unit, key)) throw new AccessDenied();
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var filter = Normalize(report, requested, today);
        var contents = key switch
        {
            QuoteSummary or OpenQuotes => await QuotesAsync(filter, today, key == OpenQuotes, export, ct),
            Completed or Backlog => await OrdersAsync(filter, today, key == Completed, export, ct),
            Ranking => await RankingAsync(filter, export, ct),
            Inactive => await InactiveAsync(filter, today, export, ct),
            Inventory => await InventoryAsync(filter, export, ct),
            _ => throw new MissingRecord()
        };
        audit.Log(access.BranchId, export ? "clima.relatorio_gerencial_exportar" : "clima.relatorio_gerencial_consultar",
            detail: $"{report.Title} · {contents.Total} registros");
        await db.SaveChangesAsync(ct);
        return new(report, filter with { Page = contents.Page }, today, contents.Columns, contents.Rows, contents.Metrics ?? [],
            Statuses(key), contents.Total, PageCount(contents.Total));
    }

    private static ClimateManagementFilter Normalize(ClimateManagementReport report, ClimateManagementFilter input, DateOnly today)
    {
        var status = CompanyService.Text(input.Status, "Situação", 30, false);
        if (status.Length != 0 && !Statuses(report.Key).Contains(status)) throw new InvalidData("Selecione uma situação válida.");
        DateOnly? from = null, to = null;
        int? days = null;
        if (report.Mode == Period)
        {
            var first = new DateOnly(today.Year, today.Month, 1);
            from = input.From ?? first;
            to = input.To ?? first.AddMonths(1).AddDays(-1);
            if (from.Value.Year < 2000 || to.Value.Year > 2100 || from > to || to.Value.DayNumber - from.Value.DayNumber >= 366)
                throw new InvalidData("Informe um período válido de até 366 dias.");
        }
        if (report.Mode is Window or Recency)
        {
            var choices = report.Mode == Window ? Windows : RecencyWindows;
            days = input.Days ?? choices[1];
            if (!choices.Contains(days.Value)) throw new InvalidData("Selecione uma janela válida.");
        }
        if (report.Mode == Inventory && (input.MinimumCapacity is <= 0 or > 10000000 ||
            input.MaximumCapacity is <= 0 or > 10000000 || input.MinimumCapacity > input.MaximumCapacity))
            throw new InvalidData("Confira a faixa de capacidade em BTU/h.");
        return input with
        {
            From = from, To = to, Days = days, Search = CompanyService.Text(input.Search, "Busca", 150, false), Status = NullIfBlank(status),
            EquipmentType = report.Mode == Inventory ? NullIfBlank(CompanyService.Text(input.EquipmentType, "Tipo", 80, false)) : null,
            Refrigerant = report.Mode == Inventory ? NullIfBlank(CompanyService.Text(input.Refrigerant, "Refrigerante", 50, false)) : null,
            MinimumCapacity = report.Mode == Inventory ? input.MinimumCapacity : null,
            MaximumCapacity = report.Mode == Inventory ? input.MaximumCapacity : null
        };
    }

    private static string? NullIfBlank(string input) => input.Length == 0 ? null : input;
    private IQueryable<T> Local<T>(IQueryable<T> source) where T : class, IBranchRecord =>
        source.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private static int PageCount(int total) => Math.Max(1, (int)Math.Ceiling(total / (decimal)PageSize));

    private static async Task<(int Page, T[] Rows)> SliceAsync<T>(IQueryable<T> ordered, int total, int page, bool export, CancellationToken ct)
    {
        if (export && total > ExportLimit) throw new InvalidData("Ajuste os filtros para exportar até 10.000 registros.");
        page = export ? 1 : Math.Clamp(page, 1, PageCount(total));
        return (page, await ordered.Skip((page - 1) * PageSize).Take(export ? ExportLimit : PageSize).ToArrayAsync(ct));
    }

    private static ClimateManagementCell Cell(string? value) => new(Text: value);
    private static ClimateManagementCell Cell(decimal? value) => new(Number: value);
    private static ClimateManagementCell Cell(DateOnly? value) => new(Date: value);
    private static DateOnly? LocalDay(DateTimeOffset? time) => time.HasValue ? ClimateAgenda.LocalDay(time.Value) : null;

    private sealed record Content(int Total, int Page, ClimateManagementColumn[] Columns, ClimateManagementRow[] Rows,
        ClimateManagementMetric[]? Metrics = null);
}
