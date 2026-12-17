using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WorkshopCashPage(WorkshopCash service) : RecordForm
{
    protected WorkshopCash Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? KindFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? CategoryFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "conta")] public Guid? AccountFilter { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool MayManage => Service.MayManage;
    public bool IsRental => Service.IsRental;
    public string Link(string suffix = "", string? format = null, int? page = null) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}{(IsRental && suffix.Length == 0 ? "/financeiro" : "/caixa")}{suffix}",
        new Dictionary<string, string?> { ["inicio"] = WorkshopReceivablePage.Iso(From), ["fim"] = WorkshopReceivablePage.Iso(To),
            ["tipo"] = KindFilter, ["categoria"] = CategoryFilter, ["conta"] = AccountFilter?.ToString("D"), ["q"] = Search,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["formato"] = format });
}

public sealed class WorkshopCashDirectoryModel(WorkshopCash service, Access access, RentalCashAccounts accounts,
    RentalFinancialCategories categories) : WorkshopCashPage(service)
{
    public const int PageSize = 25;
    public WorkshopCashReport Report { get; private set; } = null!;
    public RentalCashOverview? RentalOverview { get; private set; }
    public IReadOnlyList<RentalCashAccountChoice> Accounts { get; private set; } = [];
    public IReadOnlyList<RentalCashAccountRow> AccountBalances { get; private set; } = [];
    public IReadOnlyList<RentalFinancialChoice> Categories { get; private set; } = [];
    public string AccountJournal(Guid id) => $"{Request.PathBase}/financeiro?conta={id:D}";
    public WorkshopCashEntryDetail? Detail { get; private set; }
    public IReadOnlyList<WorkshopCashLine> Cancelled { get; private set; } = [];
    public int Count { get; private set; }
    public bool IsWater => Service.IsWater;
    public IReadOnlyList<string> Kinds => Service.VisibleKinds;
    public string Title => IsRental ? "Despesas, caixa e resultado" : IsWater ? "Caixa, despesas e pagamentos" : "Fluxo de caixa";
    public string DayLink(DateOnly day) => QueryHelpers.AddQueryString($"{Request.PathBase}/financeiro", new Dictionary<string,string?>
        { ["inicio"] = WorkshopReceivablePage.Iso(day), ["fim"] = WorkshopReceivablePage.Iso(day) });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid || formato is not (null or "csv" or "pdf") || id.HasValue && formato is not null)
            throw new Tonni.Application.InvalidData("Confira os filtros do caixa.");
        if (id.HasValue) Detail = await Service.EntryAsync(id.Value, ct);
        else
        {
            var report = await Service.ReportAsync(From, To, KindFilter, Search, formato is not null, ct, CategoryFilter, AccountFilter);
            From = report.From;
            To = report.To;
            if (formato == "csv") return File(WorkshopCashExport.Csv(report, IsRental), "text/csv; charset=utf-8", "fluxo-de-caixa.csv");
            if (IsRental && !AccountFilter.HasValue && string.IsNullOrEmpty(CategoryFilter)) RentalOverview = await Service.RentalOverviewAsync(report.From, report.To, ct);
            if (formato == "pdf") return File(WorkshopCashExport.Pdf(report, Title, access.Unit.Company + " · " + access.Unit.Branch, RentalOverview),
                "application/pdf", "fluxo-de-caixa.pdf");
            Count = report.Lines.Count;
            Report = report with { Lines = report.Lines.Skip((Index - 1) * PageSize).Take(PageSize).ToArray() };
            Cancelled = await Service.CancelledAsync(report.From, report.To, ct, AccountFilter, CategoryFilter);
            if (IsRental)
            {
                Categories = await categories.FiltersAsync(ct);
                if (AccountFilter.HasValue || !string.IsNullOrEmpty(CategoryFilter)) Accounts = await accounts.OptionsAsync(true, ct);
                else
                {
                    AccountBalances = await accounts.ListAsync(ct);
                    Accounts = AccountBalances.Select(row => new RentalCashAccountChoice(row.Id, row.Name, row.Active)).ToArray();
                }
            }
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool cancel, string? reason, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a versão e a situação do lançamento.");
            await Service.CancelAsync(id, version, cancel, reason, ct);
            TempData["RegistroSalvo"] = cancel ? "Lançamento cancelado." : "Lançamento restaurado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await Service.EntryAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Detail = await Service.EntryAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }
}
