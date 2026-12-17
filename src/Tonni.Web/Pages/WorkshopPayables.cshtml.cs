using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopPayablesModel(WorkshopPayables service) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? ListPage { get; set; }
    public int PageNumber => Math.Clamp(ListPage ?? 1, 1, 10000);
    public const int PageSize = 25;
    public bool MayManage => service.MayManage;
    public bool CanVisitPurchase => service.CanVisitPurchase;
    public bool IsWater => service.IsWater;
    public bool IsWorkshop => service.IsWorkshop;
    public bool IsRental => service.IsRental;
    public IReadOnlyList<PayableListRow> Rows { get; private set; } = [];
    public PayableDetail? Detail { get; private set; }
    public string? Error { get; private set; }

    public static string Address(HttpRequest request, string suffix, string? search = null, string? status = null, DateOnly? from = null,
        DateOnly? to = null, int? page = null, bool export = false)
        => QueryHelpers.AddQueryString($"{request.PathBase}/contas-a-pagar{suffix}", new Dictionary<string, string?>
        {
            ["q"] = search, ["situacao"] = status, ["inicio"] = Iso(from), ["fim"] = Iso(to),
            ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null, ["formato"] = export ? "csv" : null
        });

    public string Link(string suffix = "", int? page = null, bool export = false) =>
        Address(Request, suffix, Search, Status, From, To, page ?? ListPage, export);

    public static string? Iso(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<IActionResult> OnGetAsync(Guid? id, string? formato, CancellationToken ct)
    {
        service.Require();
        if (!ModelState.IsValid || formato is not (null or "csv") || id.HasValue && formato is not null)
            throw new Tonni.Application.InvalidData("Confira os filtros de contas a pagar.");
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
        else Rows = await service.ListAsync(Search, Status, From, To, PageNumber, PageSize, formato == "csv", ct);
        return formato == "csv" ? Export() : Page();
    }

    public Task<IActionResult> OnPostCancelarAsync(Guid id, int version, string? reason, CancellationToken ct) =>
        ChangeAsync(id, () => service.CancelAsync(id, version, reason, ct), "Conta cancelada.", ct);

    public Task<IActionResult> OnPostRestaurarAsync(Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, () => service.RestoreAsync(id, version, ct), "Conta restaurada.", ct);

    public Task<IActionResult> OnPostClassificarDreAsync(Guid id, int version, string? dreLine, CancellationToken ct) =>
        ChangeAsync(id, () => service.ClassifyDreAsync(id, version, dreLine, ct), "Classificação do DRE atualizada.", ct);

    public Task<IActionResult> OnPostEstornarAsync(Guid id, Guid payment, Guid operation, int version, string? reason, CancellationToken ct) =>
        ChangeAsync(id, async () => { await service.ReverseAsync(id, payment, new(operation, version, reason), ct); }, "Estorno registrado.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> action, string message, CancellationToken ct)
    {
        try
        {
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> RetryAsync(Guid id, string message, int status, CancellationToken ct)
    {
        Detail = await service.GetAsync(id, ct);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }

    private FileContentResult Export()
    {
        var csv = new StringBuilder("Conta;Fornecedor;Descrição;Origem;Parcela;Vencimento;Valor;Pago;Saldo;Situação;Último pagamento;Forma\r\n");
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        foreach (var row in Rows)
            csv.AppendJoin(';', new[] { row.Header.Number, row.Header.Supplier, row.Header.Description, row.Header.PurchaseNumber ?? "Manual",
                $"{row.Part.Number}/{row.Parts}", Iso(row.Part.DueOn)!, row.Part.Amount.ToString("0.00", culture),
                row.Part.Paid.ToString("0.00", culture), row.Part.Balance.ToString("0.00", culture), row.Part.Status,
                Iso(row.LastPayment) ?? "", row.Method ?? "" }.Select(Ui.CsvCell)).Append("\r\n");
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "contas-a-pagar.csv");
    }
}
