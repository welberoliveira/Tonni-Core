using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class WorkshopReceivablePage : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "visao")] public string? ViewMode { get; set; }
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? ClientFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem")] public string? ChargeOrigin { get; set; }
    [BindProperty(SupportsGet = true, Name = "emissao")] public bool ByIssueDate { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public string? RentalSort { get; set; }
    public bool Aging => ViewMode == "inadimplencia";
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public static string? Iso(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string Link(string suffix = "", int? page = null, string? format = null, string? handler = null)
    {
        var number = page ?? CurrentPage;
        return QueryHelpers.AddQueryString($"{Request.PathBase}/contas-a-receber{suffix}", new Dictionary<string, string?>
        {
            ["q"] = Search, ["situacao"] = Status, ["inicio"] = Iso(From), ["fim"] = Iso(To),
            ["p"] = number > 1 ? number.ToString(CultureInfo.InvariantCulture) : null, ["formato"] = format,
            ["visao"] = ViewMode, ["categoria"] = Category, ["cliente"] = ClientFilter?.ToString("D"), ["handler"] = handler,
            ["origem"] = ChargeOrigin, ["emissao"] = ByIssueDate ? "true" : null, ["ordem"] = RentalSort
        });
    }
}

public sealed class WorkshopReceivablesModel(WorkshopReceivables service, Access access, Product product) : WorkshopReceivablePage
{
    public const int PageSize = 25;
    public IReadOnlyList<ReceivableRow> Rows { get; private set; } = [];
    public IReadOnlyList<ReceivableAgingBand> Bands { get; private set; } = [];
    public ReceivableDetail? Detail { get; private set; }
    public bool MayManage => service.MayManage;
    public bool MayCreate => service.MayCreate;
    public bool MayReadOrders => service.MayReadOrders;
    public bool IsPest => service.IsPest;
    public bool IsWater => service.IsWater;
    public bool SupportsPix => ReceivablePix.Supports(product.Slug);
    public bool IsRental => service.IsRental;
    public bool ShowRentalReminders => IsRental && access.RentalModuleEnabled(RentalModules.Reminders);
    public bool HasAging => IsRental || IsPest;
    public bool HasClientBalance => service.HasClientBalance;
    public bool IsWorkshop => service.IsWorkshop;
    public bool MayPrepareWorkshopFiscal => product.Slug == "extintores" && FiscalDocuments.CanManage(access.Unit);
    public bool IsSecurity => service.IsSecurity;
    public bool IsSst => service.IsSst;
    public bool MayViewSecurityReport => IsSecurity && access.Unit.Can(Permission.Reports);
    public ReceivableClientBalance? ClientBalance { get; private set; }
    public string BillingStage => service.BillingStage;
    public RentalReceivablePortfolio? RentalPortfolio { get; private set; }
    public bool HasMore { get; private set; }

    public string RentalPeriodLink(DateOnly month) =>
        RentalViewLink(Status, month, month.AddMonths(1).AddDays(-1));

    public string RentalViewLink(string? status, DateOnly? from = null, DateOnly? to = null) =>
        QueryHelpers.AddQueryString($"{Request.PathBase}/contas-a-receber", new Dictionary<string, string?>
        {
            ["q"] = Search, ["situacao"] = status, ["inicio"] = Iso(from), ["fim"] = Iso(to),
            ["cliente"] = ClientFilter?.ToString("D"), ["ordem"] = RentalSort
        });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, string? mes, CancellationToken ct)
    {
        service.Require();
        if (Request.Path.Equals("/inadimplencia", StringComparison.OrdinalIgnoreCase)) ViewMode = "inadimplencia";
        if (!ModelState.IsValid || formato is not (null or "csv" or "pdf") || formato == "pdf" && !IsRental ||
            id.HasValue && formato is not null)
            throw new Tonni.Application.InvalidData("Confira os filtros de contas a receber.");
        if (Aging && !HasAging) throw new MissingRecord();
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
        else
        {
            if (IsRental && !string.IsNullOrEmpty(mes))
            {
                From = RentalReceivableOrder.Month(mes, WorkshopPayables.Today);
                To = From.Value.AddMonths(1).AddDays(-1);
            }
            if (Aging && formato is null) Bands = await service.AgingAsync(Search, Category, From, To, ct);
            if (HasClientBalance && ClientFilter is Guid client && formato is null) ClientBalance = await service.ClientBalanceAsync(client, ct);
            var rows = await service.ListAsync(Search, Aging ? WorkshopPayables.Overdue : Status, From, To, CurrentPage, PageSize,
                formato is "csv" or "pdf", ct, byPart: true, category: Category, client: ClientFilter,
                workshop: IsWorkshop ? new(ChargeOrigin, ByIssueDate) : null, lookAhead: IsRental && formato is null,
                rentalSort: IsRental ? RentalSort : null);
            HasMore = IsRental ? rows.Count > PageSize : rows.Count == PageSize;
            Rows = IsRental && formato is null ? rows.Take(PageSize).ToArray() : rows;
            if (IsRental && !Aging && formato is null)
            {
                var anchor = From ?? To ?? WorkshopPayables.Today;
                if (anchor.Year is < 1001 or > 9998) throw new Tonni.Application.InvalidData("Confira o período de vencimento.");
                RentalPortfolio = await service.RentalPortfolioAsync(Search, ClientFilter, anchor, ct);
            }
        }
        return formato switch { "csv" => Export(), "pdf" => ExportRentalPdf(), _ => Page() };
    }

    public Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct) =>
        ChangeAsync(id, () => service.SetCancelledAsync(id, version, true, reason, ct), "Cobrança cancelada.", ct);

    public Task<IActionResult> OnPostRestaurarAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, () => service.SetCancelledAsync(id, version, false, null, ct), "Cobrança restaurada.", ct);

    public Task<IActionResult> OnPostEstornarAsync([FromRoute] Guid id, Guid payment, Guid operation, int version, string? reason, CancellationToken ct) =>
        ChangeAsync(id, () => service.ReverseAsync(id, payment, new(operation, version, reason), ct), "Estorno registrado.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> action, string notice, CancellationToken ct)
    {
        try
        {
            await action();
            TempData["RegistroSalvo"] = notice;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await service.GetAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Detail = await service.GetAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }

    private FileContentResult ExportRentalPdf()
    {
        var lines = new List<string>
        {
            $"{access.Unit.Company} · {access.Unit.Branch}",
            $"Vencimento de {ExtinguisherValidityModel.Day(From)} a {ExtinguisherValidityModel.Day(To)}",
            $"Situação · {(Aging ? WorkshopPayables.Overdue : string.IsNullOrEmpty(Status) ? "Todas" : Status)}",
            $"Parcelas · {Rows.Count} | Saldo principal · {Ui.Money(Rows.Sum(row => row.Balance))}"
        };
        if (!string.IsNullOrWhiteSpace(Search)) lines.Add($"Busca · {Search}");
        if (Rows.Count == 0) lines.Add("Nenhuma parcela neste recorte.");
        foreach (var row in Rows)
        {
            lines.Add("");
            lines.Add($"{row.Number} · Parcela {row.PartNumber}/{row.PartCount} · {row.Client} · {row.OrderNumber ?? row.Reference}");
            lines.Add(row.Description);
            lines.Add($"{ExtinguisherValidityModel.Day(row.DueOn)} · {row.Status} · Valor {Ui.Money(row.Amount)} · Recebido {Ui.Money(row.Received)} · Saldo {Ui.Money(row.Balance)}");
            if (row.LastPayment.HasValue) lines.Add($"Último recebimento · {ExtinguisherValidityModel.Day(row.LastPayment)} · {row.LastMethod}");
        }
        return File(PdfReport.Create("Parcelas e recebimentos", lines), "application/pdf", "parcelas-e-recebimentos.pdf");
    }

    private FileContentResult Export()
    {
        var principal = IsRental ? "Saldo principal" : "Saldo";
        var csv = new StringBuilder($"Cobrança;Cliente;Descrição;Origem;Emissão;Vencimento;Valor;Recebido;{principal};Situação;Último recebimento;Forma;Parcela");
        if (IsPest) csv.Append(";Categoria;Contrato;Competência;Dias em atraso");
        if (IsSecurity) csv.Append(";Unidade monitorada;Competência");
        csv.Append("\r\n");
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        foreach (var row in Rows)
        {
            string[] columns = [row.Number, row.Client, row.Description, row.SstMonth?.Code ?? row.SecurityOrigin?.Code ?? row.OrderNumber ?? row.CounterSale?.Code ?? row.Reference,
                Iso(row.IssuedOn)!, Iso(row.DueOn)!, row.Amount.ToString("0.00", culture), row.Received.ToString("0.00", culture),
                row.Balance.ToString("0.00", culture), row.Status, Iso(row.LastPayment) ?? "", row.LastMethod ?? "", $"{row.PartNumber}/{row.PartCount}"];
            if (IsPest) columns = [.. columns, row.Origin?.Period is null ? WorkshopReceivables.Categories[0] : WorkshopReceivables.Categories[1],
                row.Origin?.Contract ?? "", row.Origin?.Period?.ToString("MM/yyyy", culture) ?? "", row.DaysLate.ToString(culture)];
            if (IsSecurity) columns = [.. columns, row.SecurityOrigin?.Site ?? "", row.SecurityOrigin?.Period?.ToString("MM/yyyy", culture) ?? ""];
            csv.AppendJoin(';', columns.Select(Ui.CsvCell)).Append("\r\n");
        }
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "contas-a-receber.csv");
    }
}
