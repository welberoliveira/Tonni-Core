using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopPurchaseFormModel(WorkshopPurchasing service, WorkshopSuppliers suppliers, WorkshopInventory stock,
    PurchaseFormDrafts drafts) : RecordForm
{
    public const int MaxItemsLength = 4500;
    [BindProperty] public Guid? SupplierId { get; set; }
    [BindProperty] public DateOnly? OrderedOn { get; set; }
    [BindProperty] public DateOnly? ExpectedOn { get; set; }
    [BindProperty] public string? Items { get; set; }
    [BindProperty] public string? Total { get; set; }
    [BindProperty] public string? Freight { get; set; }
    [BindProperty] public string? Payment { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty(SupportsGet = true, Name = "fornecedor")] public Guid? PreferredSupplier { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public WorkshopPurchaseDetail? Detail { get; private set; }
    public IReadOnlyList<WorkshopSupplierOption> Suppliers { get; private set; } = [];
    public bool ShowFinance => service.ShowFinance;
    public string? MaterialNotice { get; private set; }
    public string Back => Link(Detail?.Header.Id);
    private string Form => WorkshopPurchasesModel.Address(Request, Detail is { } row ? $"/{row.Header.Id:D}/editar" : "/nova",
        Search, Status, PreferredSupplier, From, To, PageNumber);
    public string NewSupplier => QueryHelpers.AddQueryString(Form, "handler", "NovoFornecedor");
    public string NewMaterial => QueryHelpers.AddQueryString(Form, "handler", "NovoMaterial");

    private string Link(Guid? id) => WorkshopPurchasesModel.Address(Request, id is Guid key ? $"/{key:D}" : "",
        Search, Status, PreferredSupplier, From, To, PageNumber);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? rascunhoCompra, Guid? fornecedorCriado, Guid? materialCriado,
        CancellationToken ct)
    {
        stock.Require(manage: true);
        if (id.HasValue)
        {
            var detail = Detail = await service.GetAsync(id.Value, ct);
            if (detail.Header.Status != WorkshopPurchasing.Pending) return LocalRedirect(Back);
            SupplierId = detail.Header.SupplierId;
            OrderedOn = detail.Header.OrderedOn;
            ExpectedOn = detail.Header.ExpectedOn;
            Items = string.Join('\n', detail.Items.Select(row => $"{row.Code}: {WorkshopStockModel.Quantity(row.Ordered)}"));
            Total = detail.Header.Total?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
            Freight = detail.Header.Freight?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
            Payment = detail.Header.Payment;
            Version = detail.Header.Version;
        }
        else
        {
            OrderedOn = ExtinguisherAgendaModelDate.Today;
            SupplierId = PreferredSupplier;
        }
        await LoadSuppliersAsync(ct);
        if (rascunhoCompra.HasValue)
        {
            var draft = drafts.Restore(ModelState, rascunhoCompra.Value, id, Version, fornecedorCriado, nameof(SupplierId),
                Suppliers.Any(row => row.Id == fornecedorCriado));
            if (materialCriado.HasValue)
            {
                if (draft.Destination != PurchaseDraftDestination.Material) throw new MissingRecord();
                var material = await stock.GetAsync(materialCriado.Value, ct);
                if (!material.Active) throw new Tonni.Application.InvalidData("Use um lote ativo da filial.");
                RestoreMaterial(draft.Values.GetValueOrDefault(nameof(Items), ""), material.Code);
            }
        }
        return Page();
    }

    public Task<IActionResult> OnPostNovoFornecedorAsync([FromRoute] Guid? id, CancellationToken ct) =>
        StartDraftAsync(id, PurchaseDraftDestination.Supplier, ct);

    public Task<IActionResult> OnPostNovoMaterialAsync([FromRoute] Guid? id, CancellationToken ct) =>
        StartDraftAsync(id, PurchaseDraftDestination.Material, ct);

    private async Task<IActionResult> StartDraftAsync(Guid? id, PurchaseDraftDestination destination, CancellationToken ct)
    {
        stock.Require(manage: true);
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
        try
        {
            if (Detail is { } row && (row.Header.Status != WorkshopPurchasing.Pending || row.Header.Version != Version))
                throw new ConcurrentEdit();
            return LocalRedirect(drafts.Start(Request, Form, id, Version, await Request.ReadFormAsync(ct), destination: destination));
        }
        catch (ConcurrentEdit error) { await LoadSuppliersAsync(ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { await LoadSuppliersAsync(ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        stock.Require(manage: true);
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
        try
        {
            if (!ModelState.IsValid || !SupplierId.HasValue || !OrderedOn.HasValue)
                throw new Tonni.Application.InvalidData("Informe o fornecedor, a data e os itens da compra.");
            decimal? Amount(string? text) => string.IsNullOrWhiteSpace(text) ? null : WorkshopStockModel.ReadQuantity(text);
            var saved = await service.SaveAsync(id, new(SupplierId.Value, OrderedOn.Value, ExpectedOn, ReadItems(Items),
                Amount(Total), Amount(Freight), Payment, Version), ct);
            TempData["RegistroSalvo"] = "Compra salva.";
            return LocalRedirect(Link(saved));
        }
        catch (Tonni.Application.InvalidData error) { await LoadSuppliersAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadSuppliersAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadSuppliersAsync(CancellationToken ct) => Suppliers = await suppliers.OptionsAsync(ct);

    private void RestoreMaterial(string items, string code)
    {
        var lines = ItemLines(items);
        if (lines.Any(line => string.Equals(line.Split(':', 2)[0].Trim(), code, StringComparison.OrdinalIgnoreCase)))
        {
            MaterialNotice = $"O lote {code} já está na lista. Confira a quantidade.";
            return;
        }
        var separator = items.Length == 0 || items.EndsWith('\n') ? "" : "\n";
        var updated = $"{items}{separator}{code}: ";
        if (lines.Length >= WorkshopPurchasing.MaximumItems || updated.Length > MaxItemsLength)
        {
            MaterialNotice = $"Lote {code} cadastrado. Libere espaço na lista da compra para incluí-lo.";
            return;
        }
        ModelState.SetModelValue(nameof(Items), updated, updated);
        MaterialNotice = $"Lote {code} incluído. Informe a quantidade a comprar.";
    }

    private static string[] ItemLines(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    internal static WorkshopPurchaseQuantity[] ReadItems(string? text, bool receipt = false)
    {
        if (text is not { Length: > 0 and <= MaxItemsLength })
            throw new Tonni.Application.InvalidData("Informe os lotes e as quantidades.");
        return ItemLines(text).Select(line =>
        {
            var parts = line.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length != 2 && !(receipt && parts.Length == 3))
                throw new Tonni.Application.InvalidData(receipt ? "Informe código, quantidade e custo unitário opcional, separados por dois-pontos."
                    : "Informe um lote por linha com código e quantidade separados por dois-pontos.");
            var cost = parts.Length == 3 && parts[2].Length > 0 ? WorkshopStockModel.ReadQuantity(parts[2], "um custo unitário") : (decimal?)null;
            return new WorkshopPurchaseQuantity(parts[0].ToUpperInvariant(), WorkshopStockModel.ReadQuantity(parts[1]), cost);
        }).OrderBy(row => row.Code, StringComparer.Ordinal).ToArray();
    }
}
