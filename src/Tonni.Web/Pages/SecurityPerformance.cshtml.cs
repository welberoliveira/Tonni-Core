using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityPerformanceModel(SecurityAnalytics analytics, Access access) : PageModel
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public IReadOnlyList<SecurityPerformanceRow> Rows { get; private set; } = [];
    public IReadOnlyList<AllowedUnit> Branches { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Technicians { get; private set; } = [];
    public Guid Branch { get; private set; }
    public Guid? Site { get; private set; }
    public Guid? Technician { get; private set; }
    public string? Category { get; private set; }
    public DateOnly Start { get; private set; }
    public DateOnly End { get; private set; }

    public static string Minutes(double? value) => value?.ToString("0.0", Portuguese) ?? "—";

    public async Task<IActionResult> OnGetAsync(Guid? filial, Guid? unidade, Guid? tecnico, string? categoria, DateOnly? inicio, DateOnly? fim,
        string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a filial, a unidade, o técnico e o período.");
        End = fim ?? SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        if (End.Year < 2000) throw new Tonni.Application.InvalidData("Informe um período a partir de 2000.");
        Start = inicio ?? End.AddDays(-29);
        Technician = tecnico;
        Site = unidade;
        Category = categoria;
        Branch = filial ?? access.BranchId;
        Branches = analytics.ReportBranches();
        var export = formato == "csv";
        Rows = await analytics.PerformanceAsync(Branch, Site, Technician, Category, Start, End, export, ct);
        if (!export)
        {
            Technicians = await analytics.ReportTechniciansAsync(Branch, ct);
            Sites = await analytics.ReportSitesAsync(Branch, ct);
            return Page();
        }
        var csv = new StringBuilder("Unidade;Técnico;Ocorrências;Abertas;Resolvidas;No prazo;Resolvidas com prazo;Visitas registradas;Minutos até a visita;Ocorrências reabertas\r\n");
        foreach (var row in Rows)
            csv.AppendLine($"{Ui.CsvCell(row.Site)};{Ui.CsvCell(row.Technician)};{row.Occurrences};{row.Open};{row.Resolved};{row.WithinDeadline};{row.ResolvedWithDeadline};{row.Visits};{row.AverageMinutes?.ToString("0.0", Portuguese)};{row.Reopened}");
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "desempenho-seguranca.csv");
    }
}
