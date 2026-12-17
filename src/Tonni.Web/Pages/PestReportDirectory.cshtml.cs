using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class PestReportDirectoryModel(PestReports reports) : PageModel
{
    public PestReport Data { get; private set; } = null!;
    public IReadOnlyList<PestReportTab> Tabs { get; private set; } = [];
    public bool Preview { get; private set; }
    public bool Finance => reports.CanReadFinance;
    public bool ClientReport => reports.MayReadClients;
    public bool OriginReport => reports.MayReadOrigins;
    public bool ProductCosts => reports.MayReadProductCosts;
    public string Root => $"{Request.PathBase}/relatorios/atendimento";

    public async Task<IActionResult> OnGetAsync(string? visao, DateOnly? inicio, DateOnly? fim, string? cliente, string? origem, string? servico,
        string? responsavel, Guid? vendedor, Guid? ordem, string? cidade, string? uf, string? tipoLocal, string? local, string? situacao,
        string? data, int? p, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid || formato is not (null or "" or "previa" or "csv" or "pdf"))
            throw new Tonni.Application.InvalidData("Confira os filtros, a ordem e o formato do relatório.");
        Tabs = reports.Tabs();
        var download = formato is "csv" or "pdf";
        Preview = formato == "previa";
        Data = await reports.ReadAsync(new(visao, inicio, fim, cliente, origem, servico, responsavel, ordem, vendedor,
            cidade, uf, tipoLocal, local, situacao, data), p, download, ct);
        return formato switch
        {
            "csv" => File(PestReportOutput.Csv(Data, Finance), "text/csv; charset=utf-8", $"dedetizacao-{Data.Filter.View}.csv"),
            "pdf" => File(PestReportOutput.Pdf(Data, Finance), "application/pdf", $"dedetizacao-{Data.Filter.View}.pdf"),
            _ => Page()
        };
    }

    public string Link(string? tab = null, int? page = null, string? format = null)
    {
        var filter = Data.Filter;
        var view = tab ?? filter.View;
        var places = PestReports.ListsPlaces(view);
        return QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
        {
            ["visao"] = view, ["inicio"] = PestReportOutput.Iso(filter.From), ["fim"] = PestReportOutput.Iso(filter.To),
            ["cliente"] = EmptyToNull(filter.Client), ["origem"] = EmptyToNull(filter.Origin), ["servico"] = EmptyToNull(filter.Service),
            ["responsavel"] = EmptyToNull(filter.Person), ["ordem"] = filter.Order?.ToString("D"),
            ["vendedor"] = PestReports.ListsSellers(view) ? filter.SellerId?.ToString("D") : null,
            ["cidade"] = places ? EmptyToNull(filter.City) : null, ["uf"] = places ? filter.State : null,
            ["tipoLocal"] = places ? filter.SiteType : null, ["local"] = places ? EmptyToNull(filter.Site) : null,
            ["situacao"] = view == filter.View && places ? EmptyToNull(filter.Status) : null,
            ["data"] = view == PestReports.Operations && filter.DateBasis == PestReports.CompletedDate ? filter.DateBasis : null,
            ["p"] = page > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null, ["formato"] = format
        });
    }

    private static string? EmptyToNull(string? value) => string.IsNullOrEmpty(value) ? null : value;

    public string? RecordLink(PestReportRow row)
    {
        var path = row.Kind switch
        {
            PestReports.Visit when reports.CanOpenOperations => $"/{(row.Return ? "retornos" : "visitas")}/{row.Id:D}",
            PestReports.Inspection when reports.CanOpenOperations => $"/mip/{row.Id:D}",
            PestReports.Opportunity => $"/oportunidades/{row.Id:D}",
            PestReports.Quote => $"/orcamentos/{row.Id:D}",
            PestReports.Revenue => $"/contas-a-receber/{row.Id:D}",
            PestReports.Expense or PestReports.ProductCost => $"/financeiro/{row.Id:D}",
            PestInventory.Entrance or PestInventory.PurchaseReceipt or PestInventory.PurchaseReversal
                when row.Lot.HasValue && reports.CanOpenOperations => $"/produtos/{row.Lot.Value:D}",
            PestInventory.Application when row.Order.HasValue && reports.CanOpenOperations => $"/operacao/aplicacoes/{row.Order.Value:D}",
            _ => null
        };
        return path is null ? null : Request.PathBase + path;
    }
}
