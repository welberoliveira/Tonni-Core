using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web.Pages;

public abstract class ClimateBillPage(ClimateBilling service) : RecordForm
{
    protected ClimateBilling Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "contrato")] public Guid? Contract { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "recorrencia")] public Guid? Recurrence { get; set; }
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? ClientFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem")] public string? Origin { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public Guid? CategoryFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "fornecedor")] public Guid? SupplierFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "centro")] public Guid? CostCenterFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "periodo")] public string? Period { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? Size { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? Start { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? End { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool Manage => Service.Manage;
    public bool ViewOrders => Service.MayViewOrders;
    protected ClimateBillFilter DirectoryFilter => new(Search, Kind, State, Contract, Order, Recurrence, ClientFilter, Origin, Start, End,
        Period, Index, Size ?? 25, CategoryFilter, SupplierFilter, CostCenterFilter);
    public string Link(string suffix = "", int? page = null, string? period = null, bool clearClient = false, bool clearLink = false,
        bool clearSupplier = false) =>
        QueryHelpers.AddQueryString($"{Request.PathBase}/recebimentos{suffix}", new Dictionary<string, string?>
        {
            ["q"] = Search, ["tipo"] = Kind, ["situacao"] = State, ["cliente"] = clearClient ? null : ClientFilter?.ToString("D"),
            ["origem"] = Origin, ["periodo"] = period ?? Period, ["categoria"] = CategoryFilter?.ToString("D"),
            ["fornecedor"] = clearSupplier ? null : SupplierFilter?.ToString("D"), ["centro"] = CostCenterFilter?.ToString("D"),
            ["contrato"] = clearLink ? null : Contract?.ToString("D"), ["ordem"] = clearLink ? null : Order?.ToString("D"),
            ["recorrencia"] = clearLink ? null : Recurrence?.ToString("D"),
            ["inicio"] = period is null ? Start?.ToString("yyyy-MM-dd") : null,
            ["fim"] = period is null ? End?.ToString("yyyy-MM-dd") : null,
            ["tamanho"] = Size?.ToString(CultureInfo.InvariantCulture),
            ["p"] = (page ?? PageNumber) is > 1 and { } i ? i.ToString(CultureInfo.InvariantCulture) : null
        });
    public static CultureInfo Pt { get; } = CultureInfo.GetCultureInfo("pt-BR");
    public static string Money(decimal amount) => amount.ToString("C", Pt);
    protected static decimal ReadAmount(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 15
        && decimal.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var money)
        ? money : throw new Tonni.Application.InvalidData("Informe um valor numérico em reais.");
}

public sealed class ClimateBillsModel(ClimateBilling service, Access access, AccessService audit, TonniDb db) : ClimateBillPage(service)
{
    public bool MayPrepareFiscal => ClimatePermissions.CanFiscal(access.Unit, ClimatePermissions.FiscalIssue);
    public bool MayCloseOrders => Service.MayCloseOrders;
    public ClimateBillView? Detail { get; private set; }
    public ClimateBillDirectoryPage? Directory { get; private set; }
    [BindProperty(SupportsGet = true, Name = "conta")] public Guid? SelectedAccount { get; set; }
    public Guid Operation { get; } = Guid.NewGuid();
    public DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, Guid? baixa, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do financeiro.");
        if (id is Guid key)
        {
            Detail = await Service.GetAsync(key, ct);
            if (formato == "pdf") return await PdfAsync(baixa, ct);
            if (!string.IsNullOrEmpty(formato)) return BadRequest();
        }
        else
        {
            var csv = formato == "csv";
            if (!csv && !string.IsNullOrEmpty(formato)) return BadRequest();
            if (csv)
            {
                var rows = await Service.ReadListAsync(DirectoryFilter, true, ct);
                var body = new StringBuilder("\uFEFFCódigo;Tipo;Cliente;Descrição;Competência;Vencimento;Valor;Baixas;Saldo;Situação;Categoria;Origem;Fornecedor;Centro de custo;Parcela;Observação\r\n");
                foreach (var row in rows)
                    body.AppendJoin(';', new[] { row.Number, row.Kind, row.Client, row.Description, row.Competence?.ToString("MM/yyyy") ?? "",
                        row.DueOn.ToString("dd/MM/yyyy"), row.Amount.ToString("0.00", Pt), row.Settled.ToString("0.00", Pt),
                        row.Balance.ToString("0.00", Pt), row.Status, row.Category, row.OriginLabel, row.SupplierName, row.CostCenterName,
                        row.InstallmentLabel ?? "", row.Note ?? "" }.Select(Ui.CsvCell)).AppendLine();
                return File(Encoding.UTF8.GetBytes(body.ToString()), "text/csv; charset=utf-8", "financeiro-climatizacao.csv");
            }
            Directory = await Service.DirectoryAsync(DirectoryFilter, ct);
            PageNumber = Directory.Filter.Page;
        }
        return Page();
    }

    public Task<IActionResult> OnPostBaixarAsync([FromRoute] Guid id, Guid operation, int version, DateOnly date, string? amount,
        string method, string? note, Guid? accountId, CancellationToken ct)
    {
        SelectedAccount = accountId;
        return ChangeAsync(id, async () =>
        {
            if (!accountId.HasValue) throw new Tonni.Application.InvalidData("Selecione a conta da baixa.");
            await Service.PayAsync(id, new(operation, version, date, ReadAmount(amount), method, note, accountId), ct);
        }, "Baixa registrada.", ct);
    }

    public Task<IActionResult> OnPostEstornarAsync([FromRoute] Guid id, Guid operation, int version, Guid payment, string? reason, CancellationToken ct) =>
        ChangeAsync(id, async () => { await Service.ReverseAsync(id, payment, operation, version, reason, ct); }, "Baixa estornada.", ct);

    public Task<IActionResult> OnPostCentroAsync([FromRoute] Guid id, int version, Guid? costCenterId, CancellationToken ct) =>
        ChangeAsync(id, () => Service.SetCostCenterAsync(id, version,
            costCenterId ?? throw new Tonni.Application.InvalidData("Informe o centro de custo."), ct), "Centro de custo atualizado.", ct);

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool cancel, string? reason, CancellationToken ct) =>
        ChangeAsync(id, () => Service.CancelAsync(id, version, cancel, reason, ct), cancel ? "Lançamento cancelado." : "Lançamento restaurado.", ct);

    public async Task<IActionResult> OnPostOrdemAsync(Guid ordem, CancellationToken ct)
    {
        var bill = await Service.RegisterOrderAsync(ordem, ct);
        TempData["RegistroSalvo"] = "Cobrança vinculada à ordem.";
        return LocalRedirect(Link($"/{bill:D}"));
    }

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> action, string notice, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do envio.");
            await action();
            TempData["RegistroSalvo"] = notice;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Service.GetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Service.GetAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task<IActionResult> PdfAsync(Guid? payment, CancellationToken ct)
    {
        var bill = Detail!.Bill;
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"{bill.Number} · {bill.Kind} · {bill.Description}",
            bill.Client, $"Vencimento: {bill.DueOn:dd/MM/yyyy}", $"Valor: {Money(bill.Amount)}" };
        if (bill.SupplierId.HasValue) lines.Add($"Fornecedor: {bill.SupplierName}");
        if (bill.CostCenterId.HasValue) lines.Add($"Centro de custo: {bill.CostCenterName}");
        if (bill.Competence.HasValue) lines.Add($"Competência: {bill.Competence:MM/yyyy}");
        if (bill.Category.Length > 0) lines.Add($"Categoria: {bill.Category}");
        if (bill.InstallmentLabel is string installment) lines.Add(installment);
        if (!payment.HasValue && bill.Note is { Length: > 0 } note) lines.Add($"Observação: {note}");
        if (Detail.Closing is { } closing)
        {
            lines.Add($"Total de origem: {Money(closing.OriginalTotal)}");
            lines.Add("Ordens do fechamento");
            lines.AddRange(closing.Orders.Select(row => $"{row.Code} · {row.Title} · {row.Day:dd/MM/yyyy} · {Money(row.Amount)}"));
        }
        if (payment is Guid key)
        {
            var receipt = Detail.Payments.SingleOrDefault(row => row.Id == key) ?? throw new MissingRecord();
            lines.Add($"{receipt.Number} · {receipt.Date:dd/MM/yyyy} · {receipt.Method} · {Money(receipt.Amount)}");
            lines.Add($"Conta: {receipt.Account}");
            lines.Add($"Registrado por {receipt.Actor} em {Ui.Date(receipt.Created)}");
            if (receipt.Note.Length > 0) lines.Add(receipt.Note);
            if (receipt.Reversed) lines.Add("Baixa estornada no histórico do lançamento.");
        }
        else lines.Add($"Situação: {bill.Status} · Saldo: {Money(bill.Balance)}");
        audit.Log(bill.Id, "clima.financeiro_pdf");
        await db.SaveChangesAsync(ct);
        return File(PdfReport.Create(payment.HasValue ? "Comprovante de baixa" : "Prévia do lançamento", lines), "application/pdf");
    }
}
