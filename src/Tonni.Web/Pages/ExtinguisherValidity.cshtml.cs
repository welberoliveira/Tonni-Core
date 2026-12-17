using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherValidityModel(ExtinguisherValidity validity, Access access) : PageModel
{
    public ValidityReport Report { get; private set; } = null!;
    public IReadOnlyList<AllowedUnit> Branches { get; private set; } = [];
    public int PageNumber { get; private set; }
    public const int PageSize = 25;
    public bool CanOpenOrders => Report.Branch == access.BranchId && access.Unit.Can(Permission.Operations);
    public bool CanSchedule => CanOpenOrders && access.Unit.Administrator;
    public bool NeedsContextChange => Report.Branch != access.BranchId;

    public static string IsoDate(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Day(DateOnly? day) => day?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";

    public async Task<IActionResult> OnGetAsync(Guid? filial, string? q, DateOnly? data, int? dias, string? situacao, int? p,
        Guid? alerta, string? formato, DateOnly? inicio, DateOnly? fim, CancellationToken ct)
    {
        if (!ModelState.IsValid || formato is not (null or "csv" or "pdf" or "resumo"))
            throw new Tonni.Application.InvalidData("Confira a filial, a data de referência, o intervalo e o formato.");
        var filter = new ValidityFilter(filial, q, data, dias, situacao, alerta, inicio, fim);
        if (formato == "resumo")
        {
            Response.Headers.CacheControl = "no-store";
            return File(await validity.SummaryPdfAsync(filter, ct), "application/pdf", ExtinguisherValidity.SummaryFileName);
        }
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        Report = await validity.ReadAsync(filter, PageNumber, PageSize, formato is not null, ct);
        if (formato == "csv") return Csv();
        if (formato == "pdf") return Pdf();
        Branches = validity.Units();
        return Page();
    }

    private FileContentResult Csv()
    {
        var text = new StringBuilder("Número de série;Equipamento;Cliente;Local;Responsável pela inspeção;Próxima revisão;Situação;Resultado;Ordem;Recarga indicada em ordem aberta\r\n");
        foreach (var row in Report.Rows)
            text.AppendJoin(';', new[] { row.Serial, row.Equipment, row.Client, row.Site, row.Technician,
                row.NextReview is DateOnly date ? Day(date) : "", row.StateOn(Report.Reference), row.Result, row.OrderNumber,
                row.PendingRecharge ? "Sim" : "Não" }.Select(Ui.CsvCell)).Append("\r\n");
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray(), "text/csv; charset=utf-8", "validades-extintores.csv");
    }

    private FileContentResult Pdf()
    {
        var countLabel = Report.Total == 1 ? "extintor" : "extintores";
        var report = new List<string> { $"{access.Unit.Company} · {Report.BranchName}",
            $"Referência {Day(Report.Reference)} · Intervalo de {Report.Days} dias · {Report.Total} {countLabel}",
            ExtinguisherValidity.Statuses.Single(status => status.Key == Report.Status).Label, "" };
        if (Report.From.HasValue || Report.To.HasValue)
            report.Insert(2, $"Próxima revisão de {Day(Report.From)} até {Day(Report.To)}");
        foreach (var row in Report.Rows)
        {
            report.Add($"{row.Serial} · {row.Equipment} · {row.OrderNumber}");
            report.Add($"{row.Client} · {row.Site} · {row.Technician}");
            report.Add($"{Day(row.NextReview)} · {row.StateOn(Report.Reference)} · {row.Result}");
            report.Add("");
        }
        return File(PdfReport.Create("Painel de validades", report), "application/pdf", "validades-extintores.pdf");
    }
}
