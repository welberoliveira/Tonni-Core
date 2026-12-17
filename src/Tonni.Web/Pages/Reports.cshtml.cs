using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web.Pages;
public sealed class ReportsModel(CompanyService reports, Access access, Tonni.Modules.Product product, TonniDb db, WaterOperationalReports water) : PageModel
{
    public Access Access => access;
    public IReadOnlyList<ReportRow> Rows { get; private set; } = [];
    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public bool Consolidated { get; private set; }
    public bool CompanyView => Request.Path.StartsWithSegments("/indicadores");
    public bool DownloadsView => Request.Path.StartsWithSegments("/exportacoes");
    public IReadOnlyList<ClimateManagementReport> ClimateReports => product.Slug == "climatizacao" && !CompanyView && !DownloadsView
        ? ClimateManagementReports.Available(access.Unit) : [];
    public IReadOnlyList<WaterReportDefinition> WaterReports => product.Slug == "agua-e-gas" && !CompanyView && !DownloadsView
        ? WaterOperationalReports.Available(access.Unit) : [];
    public WaterReportSummary? WaterSummary { get; private set; }
    public bool PestDetail => product.Slug == "dedetizacao";
    public bool PestClients => PestDetail && PestReports.CanReadClients(access.Unit);
    public bool SolarRadar => product.Slug == "energia-solar" && SolarSales.CanReadRadar(access.Unit) && access.SolarModuleEnabled(SolarPlanModules.Radar);
    public bool RentalDetail => product.Slug == "locacao" && RentalManagementReports.CanRead(access.Unit);
    public bool WorkshopDetail => product.Slug == "extintores" && WorkshopManagementReports.CanRead(access.Unit);
    public bool SecurityDetail => product.Slug == "seguranca";
    public bool HasNetReceipts => product.Slug is "seguranca" or "locacao" or "sst";
    public string Heading => CompanyView ? "Indicadores da empresa" : DownloadsView ? "Exportações" : "Relatórios";
    public Guid? Branch { get; private set; }

    public async Task<IActionResult> OnGetAsync(DateOnly? from, DateOnly? to, bool? consolidado, Guid? filial, string? formato, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        From = from ?? new DateOnly(today.Year, today.Month, 1);
        To = to ?? today;
        if (CompanyView || DownloadsView) access.RequireAdmin();
        Consolidated = CompanyView || consolidado == true;
        Branch = filial;
        var export = formato is "csv" or "pdf";
        Rows = await reports.ReportAsync(From, To, Branch, Consolidated, export, ct);
        if (formato == "pdf")
        {
            var lines = new List<string> { access.Unit.Company,
                $"Período de {From:dd/MM/yyyy} a {To:dd/MM/yyyy}", "" };
            foreach (var row in Rows)
            {
                lines.Add(row.Branch);
                lines.Add($"Ordens abertas {row.Orders} · No prazo {row.InTime} · Concluídas {row.Closed}");
                lines.Add($"Faturamento {Ui.Money(row.Revenue)} · Pendências {row.Pending}");
                if (HasNetReceipts) lines.Add($"Recebido líquido {Ui.Money(row.NetReceipts)}");
                lines.Add("");
            }
            var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, access.CompanyId, ct);
            return File(PdfReport.Create(Heading, lines, brand: identity.Brand), "application/pdf", "relatorio-tonni.pdf");
        }
        if (formato != "csv")
        {
            if (WaterReports.Any(report => report.Key == WaterOperationalReports.Cash))
                WaterSummary = await water.SummaryAsync(ct);
            return Page();
        }
        var csv = new StringBuilder("Filial;Ordens;No prazo;Concluídas;Faturamento;Pendências");
        if (HasNetReceipts) csv.Append(";Recebido líquido");
        csv.Append("\r\n");
        foreach (var row in Rows)
        {
            csv.Append($"{Ui.CsvCell(row.Branch)};{row.Orders};{row.InTime};{row.Closed};{row.Revenue?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"))};{row.Pending}");
            if (HasNetReceipts) csv.Append(';').Append(row.NetReceipts?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")));
            csv.Append("\r\n");
        }
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "relatorio-tonni.csv");
    }
}
