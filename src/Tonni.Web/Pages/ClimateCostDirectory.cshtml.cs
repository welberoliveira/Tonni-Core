using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web.Pages;

public abstract class ClimateCostPage(ClimateCosts costs) : RecordForm
{
    protected ClimateCosts Costs => costs;
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "centro")] public string? Center { get; set; }
    public bool Manage => costs.Manage;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    protected static CultureInfo Portuguese { get; } = CultureInfo.GetCultureInfo("pt-BR");

    public string Link(string suffix = "", int? page = null, string? format = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/custos{suffix}",
        new Dictionary<string, string?> { ["q"] = Search, ["inicio"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["fim"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["categoria"] = Category, ["ordem"] = Order?.ToString("D"),
            ["centro"] = Center, ["arquivados"] = Archived ? "true" : null, ["formato"] = format,
            ["p"] = (page ?? Index) is > 1 and var number ? number.ToString(CultureInfo.InvariantCulture) : null });

    protected static decimal? ReadDecimal(string? raw, string label)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (raw.Length <= 18 && decimal.TryParse(raw.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value)) return value;
        throw new Tonni.Application.InvalidData($"Confira o valor de {label}.");
    }

    public static string DisplayQuantity(decimal? value, string? unit = null) =>
        value.HasValue ? $"{value.Value.ToString("0.###", Portuguese)} {unit}".TrimEnd() : "—";
}

public sealed class ClimateCostDirectoryModel(ClimateCosts costs, Access access) : ClimateCostPage(costs)
{
    public bool CanOpenStock => ClimatePermissions.CanReadStock(access.Unit);
    public ClimateCostReport? Report { get; private set; }
    public ClimateCostDetail? Detail { get; private set; }
    [BindProperty(SupportsGet = true, Name = "voltarComissoes")] public string? ReturnToCommissions { get; set; }
    public string? CommissionReturn => ReturnToCommissions is { Length: <= 2048 } target && Url.IsLocalUrl(target)
        && target.Split('?', 2)[0] == $"{Request.PathBase}/custos/comissoes" ? target : null;
    public string DetailLink(Guid id) => CommissionReturn is string target
        ? QueryHelpers.AddQueryString(Link($"/{id:D}"), "voltarComissoes", target) : Link($"/{id:D}");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, CancellationToken ct)
    {
        Costs.Require();
        if (!ModelState.IsValid || formato is not (null or "" or "csv" or "pdf"))
            throw new Tonni.Application.InvalidData("Confira os filtros e o formato do relatório.");
        if (id.HasValue)
        {
            Detail = await Costs.DetailAsync(id.Value, ct);
            return Page();
        }
        var filter = ClimateCosts.Filter(From, To, Category, Order, Center, Search, Archived);
        From = filter.From;
        To = filter.To;
        var download = !string.IsNullOrEmpty(formato);
        var report = Report = await Costs.ReportAsync(filter, download ? null : Index, download, ct);
        return formato switch
        {
            "csv" => File(Csv(report), "text/csv; charset=utf-8", "custos-climatizacao.csv"),
            "pdf" => File(Pdf(report), "application/pdf", "custos-climatizacao.pdf"),
            _ => Page()
        };
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool arquivar, string? motivo, CancellationToken ct)
    {
        Costs.Require(true);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados enviados.");
            await Costs.ArchiveAsync(id, version, arquivar, motivo, ct);
            TempData["RegistroSalvo"] = arquivar ? "Custo arquivado." : "Custo restaurado.";
            return LocalRedirect(DetailLink(id));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Costs.DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Costs.DetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRepasseAsync([FromRoute] Guid id, int version, DateOnly due, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o vencimento do repasse.");
            var expense = await Costs.ReleaseCommissionAsync(id, version, due, ct);
            TempData["RegistroSalvo"] = "Repasse lançado no financeiro.";
            return LocalRedirect($"{Request.PathBase}/recebimentos/{expense:D}");
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Costs.DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Costs.DetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    private static byte[] Csv(ClimateCostReport report)
    {
        var output = new StringBuilder("\uFEFFData;Código;Categoria;Descrição;Centro de custo;Beneficiário;Ordem;Quantidade;Unidade;Tarifa ou custo unitário;Valor;Situação;Responsável;Regra de comissão;Base da comissão\r\n");
        foreach (var row in report.Lines)
        {
            var fields = new[] { row.Day.ToString("dd/MM/yyyy", Portuguese), row.Code, row.Category, row.Description, row.Center, row.Beneficiary,
                row.OrderNumber, row.Quantity?.ToString("0.###", Portuguese), row.Unit, row.Rate?.ToString("0.00", Portuguese),
                row.Amount?.ToString("0.00", Portuguese), State(row), row.Author, row.CommissionMode, row.CommissionBasis?.ToString("0.00", Portuguese) };
            output.AppendJoin(';', fields.Select(field => Ui.CsvCell(field ?? ""))).AppendLine();
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    private byte[] Pdf(ClimateCostReport report)
    {
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"Período: {From:dd/MM/yyyy} a {To:dd/MM/yyyy}",
            $"Total com custo informado: {Ui.Money(report.Total)}", $"Registros: {report.Count} · Sem custo informado: {report.Missing}" };
        if (!string.IsNullOrEmpty(Category)) lines.Add($"Categoria: {Category}");
        if (!string.IsNullOrEmpty(Center)) lines.Add($"Centro de custo: {Center}");
        if (!string.IsNullOrEmpty(Search)) lines.Add($"Busca: {Search}");
        if (Order.HasValue) lines.Add($"Ordem: {report.Lines.FirstOrDefault()?.OrderNumber ?? "Sem lançamentos no período"}");
        if (Archived) lines.Add("Lançamentos arquivados");
        foreach (var category in report.Categories)
            lines.Add($"{category.Category} · {Ui.Money(category.Amount)} · {category.Count} registros");
        lines.Add("");
        foreach (var row in report.Lines)
        {
            lines.Add($"{row.Day:dd/MM/yyyy} · {row.Code} · {row.Category} · {row.OrderNumber ?? "Sem ordem"} · {State(row)}");
            lines.Add($"{row.Description} · {(row.Amount.HasValue ? Ui.Money(row.Amount) : "Sem custo informado")}");
            if (row.Center.Length > 0 || row.Beneficiary.Length > 0)
                lines.Add(string.Join(" · ", new[] { row.Center, row.Beneficiary }.Where(item => item.Length > 0)));
            if (row.CommissionMode is string mode && row.Rate is decimal rate)
                lines.Add($"{mode} · {ClimateCommissionsModel.RateLabel(mode, rate)} · Base {Ui.Money(row.CommissionBasis)}");
        }
        return PdfReport.Create("Custos, deslocamento e comissões", lines);
    }

    public static string State(ClimateCostLine row) => row.Archived ? "Arquivado" : row.Amount.HasValue ? "Registrado" : "Sem custo informado";
}
