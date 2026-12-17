using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestExpensePageModel(PestExpenses expenses) : RecordForm
{
    protected PestExpenses Expenses { get; } = expenses;
    public bool CanManage => Expenses.CanManage;
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "cobranca")] public Guid? Receivable { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? Origin { get; set; }
    [BindProperty(SupportsGet = true, Name = "fornecedor")] public Guid? SupplierFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public Guid? CategoryFilter { get; set; }
    public string Root => $"{Request.PathBase}/financeiro";
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Link(string suffix = "", int? page = null, string? handler = null, string? format = null) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["q"] = Search, ["tipo"] = Kind, ["situacao"] = State, ["ordem"] = Order?.ToString("D"), ["cobranca"] = Receivable?.ToString("D"),
            ["inicio"] = PestVisitPageModel.Iso(From), ["fim"] = PestVisitPageModel.Iso(To), ["voltar"] = Origin,
            ["fornecedor"] = SupplierFilter?.ToString("D"), ["categoria"] = CategoryFilter?.ToString("D"),
            ["p"] = (page ?? PageIndex) > 1 ? (page ?? PageIndex).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["formato"] = format
        });

    public static string Day(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}

public sealed class PestExpenseDirectoryModel(PestExpenses expenses, Access access, PestExpenseCatalog catalog) : PestExpensePageModel(expenses)
{
    [BindProperty] public Guid Operation { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public DateOnly? PaidOn { get; set; }
    [BindProperty] public string? Value { get; set; }
    [BindProperty] public string? Method { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public int? PartNumber { get; set; }
    public bool PaymentError { get; private set; }
    public PestExpenseView? Detail { get; private set; }
    public PestExpenseList? Results { get; private set; }
    public PestExpenseSource? Scope { get; private set; }
    public IReadOnlyList<PestExpenseReferenceRow> SupplierOptions { get; private set; } = [];
    public IReadOnlyList<PestExpenseReferenceRow> CategoryOptions { get; private set; } = [];
    public bool CanPay => CanManage && Detail is { Row.Balance: > 0, Source.Waiting: false };
    public bool MayReport => access.Unit.Can(Tonni.Modules.Permission.Reports);

    public string PartLink(PestExpenseRow row) => QueryHelpers.AddQueryString(Link($"/{row.Id:D}"), "parcela",
        row.PartNumber.ToString(CultureInfo.InvariantCulture));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, int? parcela, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das despesas.");
        if (id.HasValue)
        {
            Detail = await Expenses.DetailAsync(id.Value, ct);
            if (parcela.HasValue && !Detail.Parts.Any(part => part.Number == parcela)) throw new MissingRecord();
            PaidOn = WorkshopPayables.Today;
            Operation = Guid.NewGuid();
            Version = Detail.Row.Version;
            PartNumber = parcela ?? Detail.Parts.FirstOrDefault(part => part.Balance > 0)?.Number;
            return Page();
        }
        var export = formato is "csv" or "xlsx";
        if ((Order.HasValue || Receivable.HasValue) && !export) Scope = await Expenses.SourceAsync(Order, Receivable, false, ct);
        Results = await Expenses.ListAsync(new(Search, Kind, State, From, To, Order, Receivable, SupplierFilter, CategoryFilter), PageIndex, export, ct);
        if (!export)
        {
            SupplierOptions = await catalog.OptionsAsync(PestExpenseCatalog.Suppliers, true, null, ct);
            CategoryOptions = await catalog.OptionsAsync(PestExpenseCatalog.Categories, true, null, ct);
            return Page();
        }
        if (formato == "xlsx") return File(PestExpenseSpreadsheet.Write(Results.Rows),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "despesas-dedetizacao.xlsx");
        var csv = new StringBuilder("Protocolo;Tipo;Favorecido;Descrição;Referência;Emissão;Vencimento;Valor;Pago;Saldo;Situação;Parcela;Categoria\r\n");
        foreach (var row in Results.Rows)
        {
            var fields = new[] { row.Code, row.Kind, row.Payee, row.Description, row.Reference, Day(row.IssuedOn), Day(row.DueOn),
                WorkshopPayableFormModel.UiAmount(row.Amount), WorkshopPayableFormModel.UiAmount(row.Paid),
                WorkshopPayableFormModel.UiAmount(row.Balance), row.Status, $"{row.PartNumber}/{row.PartCount}", row.CategoryName ?? "" };
            csv.AppendJoin(';', fields.Select(Ui.CsvCell)).Append("\r\n");
        }
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "despesas-dedetizacao.csv");
    }

    public Task<IActionResult> OnPostPagarAsync([FromRoute] Guid id, CancellationToken ct) =>
        ChangeAsync(id, async () =>
        {
            if (!PaidOn.HasValue) throw new Tonni.Application.InvalidData("Informe a data do pagamento.");
            await Expenses.PayAsync(id, new(Operation, Version, PaidOn.Value, WorkshopStockModel.ReadQuantity(Value), Method, Reference), ct, PartNumber);
        }, "Pagamento registrado.", true, ct);

    public Task<IActionResult> OnPostEstornarAsync([FromRoute] Guid id, Guid payment, string? reason, CancellationToken ct) =>
        ChangeAsync(id, () => Expenses.ReverseAsync(id, payment, new(Operation, Version, reason), ct), "Estorno registrado.", false, ct);

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool cancel, string? reason, CancellationToken ct) =>
        ChangeAsync(id, () => Expenses.SetCancelledAsync(id, cancel, Version, reason, ct), cancel ? "Despesa cancelada." : "Despesa restaurada.", false, ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> action, string message, bool payment, CancellationToken ct)
    {
        Expenses.Require(true);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos informados.");
            await action();
            TempData["RegistroSalvo"] = message;
            var destination = Link($"/{id:D}");
            if (payment && PartNumber is int part)
                destination = QueryHelpers.AddQueryString(destination, "parcela", part.ToString(CultureInfo.InvariantCulture));
            return LocalRedirect(destination);
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await Expenses.DetailAsync(id, ct);
            PaymentError = payment;
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Detail = await Expenses.DetailAsync(id, ct);
            PaymentError = payment;
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }
}
