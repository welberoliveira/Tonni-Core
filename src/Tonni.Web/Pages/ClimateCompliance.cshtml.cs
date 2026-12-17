using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web.Pages;

public sealed class ClimateComplianceModel(ClimateReport reports, Access access, TonniDb db) : PageModel
{
    public ClimateReportFilter Filter { get; private set; } = null!;
    public ClimateReportView Report { get; private set; } = null!;
    public int Index { get; private set; }
    public bool Pmoc => ClimateReport.IsPmoc(Filter.Mode);
    public bool MayOpenOrders => access.Unit.Can(Tonni.Modules.Permission.Operations);
    public static CultureInfo Portuguese { get; } = CultureInfo.GetCultureInfo("pt-BR");

    public string Link(int? page = null, string? format = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/relatorio-pmoc",
        new Dictionary<string, string?> { ["modo"] = Filter.Mode, ["inicio"] = Filter.From.ToString("yyyy-MM-dd"), ["fim"] = Filter.To.ToString("yyyy-MM-dd"),
            ["local"] = Filter.Place, ["equipamento"] = Filter.Equipment, ["status"] = Filter.Status,
            ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null, ["formato"] = format });

    public async Task<IActionResult> OnGetAsync(string? modo, DateOnly? inicio, DateOnly? fim, string? local, string? equipamento, string? status,
        int? p, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do relatório.");
        if (formato is not (null or "" or "csv" or "pdf")) throw new Tonni.Application.InvalidData("Selecione um formato de relatório válido.");
        Filter = ClimateReport.Filter(modo, inicio, fim, local, equipamento, status);
        Index = Math.Clamp(p ?? 1, 1, 10000);
        var export = !string.IsNullOrEmpty(formato);
        Report = await reports.ReadAsync(Filter, export ? null : Index, export, ct);
        if (!export) return Page();
        if (formato == "pdf")
        {
            var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, access.CompanyId, ct);
            return File(Preview(identity.Brand), "application/pdf");
        }
        var body = new StringBuilder("\uFEFFData prevista;Situação;Ordem;Descrição;Cliente;Local;Equipamento;Data da execução;Resultado;Temperatura (°C)");
        if (Pmoc) body.Append(";Aprovado por");
        body.AppendLine();
        foreach (var row in Report.Rows)
        {
            string?[] fields = [row.Due.ToString("dd/MM/yyyy"), row.Status, row.Number, row.Title, row.Client, row.Place, row.Equipment,
                row.Performed?.ToString("dd/MM/yyyy"), row.Result, row.Temperature?.Replace('.', ',')];
            if (Pmoc) fields = [.. fields, row.Reviewer];
            body.AppendJoin(';', fields.Select(value => Ui.CsvCell(value ?? ""))).AppendLine();
        }
        return File(Encoding.UTF8.GetBytes(body.ToString()), "text/csv; charset=utf-8", Pmoc ? "conformidade-pmoc.csv" : "carteira-de-ordens.csv");
    }

    private byte[] Preview(ReportBrand? brand)
    {
        var title = Pmoc ? "Conformidade do PMOC" : "Carteira de ordens";
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"Período: {Filter.From:dd/MM/yyyy} a {Filter.To:dd/MM/yyyy}" };
        if (!string.IsNullOrEmpty(Filter.Place)) lines.Add($"Local: {Filter.Place}");
        if (!string.IsNullOrEmpty(Filter.Equipment)) lines.Add($"Equipamento: {Filter.Equipment}");
        if (!string.IsNullOrEmpty(Filter.Status)) lines.Add($"Situação: {Filter.Status}");
        lines.Add($"Registros: {Report.Total} · Equipamentos: {Report.EquipmentCount}");
        lines.AddRange(Report.Counts.Select(cell => $"{cell.Status}: {cell.Total}"));
        lines.Add("");
        foreach (var row in Report.Rows)
        {
            lines.Add($"{row.Due:dd/MM/yyyy} · {row.Status} · {row.Number ?? "Sem ordem"} · {row.Title}");
            lines.Add(string.Join(" · ", new[] { row.Client, row.Place, row.Equipment }.Where(value => !string.IsNullOrEmpty(value))));
            if (row.Performed.HasValue) lines.Add($"Execução: {row.Performed.Value:dd/MM/yyyy} · {row.Result}");
            if (row.Temperature is not null) lines.Add($"Temperatura: {row.Temperature.Replace('.', ',')} °C");
            if (row.Reviewer is not null) lines.Add($"Aprovada por {row.Reviewer}");
            lines.Add("");
        }
        return PdfReport.Create(title, lines, brand: brand);
    }
}
