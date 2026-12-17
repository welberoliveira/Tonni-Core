using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalPurchasesModel(RentalPurchasing service, WorkshopSuppliers suppliers) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "fornecedor")] public Guid? Supplier { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public RentalPurchaseDetails? Detail { get; private set; }
    public IReadOnlyList<RentalPurchaseSummary> Rows { get; private set; } = [];
    public RentalPurchaseCounts? Counts { get; private set; }
    public IReadOnlyList<WorkshopSupplierOption> Suppliers { get; private set; } = [];
    public bool MayManage => service.MayManage;
    public bool More { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Base => $"{Request.PathBase}/compras";
    public string Back { get; private set; } = "";
    public bool HasFilters => !string.IsNullOrWhiteSpace(Search) || !string.IsNullOrWhiteSpace(Status) || Supplier.HasValue || From.HasValue || To.HasValue || CurrentPage > 1;
    public string List(int? page = null) => DirectoryLink(Status, page ?? CurrentPage);
    public string Metric(string? status) => DirectoryLink(status, 1);
    private string DirectoryLink(string? status, int page) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["fornecedor"] = Supplier?.ToString("D"), ["q"] = Search, ["situacao"] = status, ["inicio"] = WorkshopReceivablePage.Iso(From),
        ["fim"] = WorkshopReceivablePage.Iso(To), ["p"] = page > 1 ? page.ToString() : null
    });
    public string New => QueryHelpers.AddQueryString(Base + "/nova", new Dictionary<string, string?>
        { ["fornecedor"] = Supplier?.ToString("D"), ["voltar"] = List() });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List() : Back);
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));
    public string Receive(Guid id, Guid item) => QueryHelpers.AddQueryString($"{Base}/{id:D}/itens/{item:D}/receber", "voltar", Open(id));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        service.Require();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros de compras.");
            if (id.HasValue) await LoadDetailAsync(id.Value, voltar, ct);
            else
            {
                Suppliers = await suppliers.OptionsAsync(ct);
                if (Supplier is Guid selected && !Suppliers.Any(row => row.Id == selected))
                    Suppliers = [.. Suppliers, new(selected, (await suppliers.GetAsync(selected, ct)).Name)];
                var directory = await service.DirectoryAsync(Search, Status, Supplier, From, To, CurrentPage, 25, ct);
                Rows = directory.Items;
                Counts = directory.Counts;
                More = directory.More;
            }
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadDetailAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await service.GetAsync(id, ct);
        Back = LocalReturn(voltar, "/compras", "/fornecedores", "/financeiro") ?? Base;
    }

    public Task<IActionResult> OnPostConfirmarAsync([FromRoute] Guid id, int version, string? voltar, CancellationToken ct) =>
        ChangeAsync(id, voltar, () => service.ConfirmAsync(id, version, ct), "Pedido confirmado. Registre o recebimento por item.", ct);

    public Task<IActionResult> OnPostEncerrarAsync([FromRoute] Guid id, int version, string? reason, string? voltar, CancellationToken ct) =>
        ChangeAsync(id, voltar, () => service.StopAsync(id, version, reason, ct), "Compra encerrada. Consulte o histórico na ficha.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, string? voltar, Func<Task> change, string notice, CancellationToken ct)
    {
        await LoadDetailAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da compra.");
            await change();
            TempData["RegistroSalvo"] = notice;
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
