using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalPurchaseFormModel(RentalPurchasing service, WorkshopSuppliers suppliers, PurchaseFormDrafts drafts) : RecordForm
{
    public sealed class ItemField
    {
        public string? Description { get; set; }
        public int Quantity { get; set; } = 1;
        public string? UnitPrice { get; set; }
        public bool AddToAcervo { get; set; }
    }

    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid SupplierId { get; set; }
        public DateOnly? OrderedOn { get; set; }
        public DateOnly? DueOn { get; set; }
        public string? Reference { get; set; }
        public List<ItemField> Items { get; set; } = [new()];
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public IReadOnlyList<WorkshopSupplierOption> Suppliers { get; private set; } = [];
    public RentalPurchaseDetails? Existing { get; private set; }
    public RentalPurchaseDraft? Preview { get; private set; }
    public string Base => $"{Request.PathBase}/compras";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Existing is { } row ? $"{Base}/{row.Purchase.Id:D}/editar" : Base + "/nova", "voltar", Back);
    public string NewSupplier => QueryHelpers.AddQueryString(FormAddress, "handler", "NovoFornecedor");

    private async Task LoadAsync(Guid? id, string? voltar, CancellationToken ct)
    {
        service.Require(manage: true);
        if (id.HasValue) Existing = await service.GetAsync(id.Value, ct);
        Suppliers = await suppliers.OptionsAsync(ct);
        Back = LocalReturn(voltar, "/compras", "/fornecedores", "/financeiro") ?? (id.HasValue ? $"{Base}/{id:D}" : Base);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? fornecedor, string? voltar, Guid? rascunhoCompra,
        Guid? fornecedorCriado, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        if (Existing is { } row)
        {
            if (row.Purchase.Status != RentalPurchasing.Draft) return LocalRedirect(Back);
            Input = new() { SupplierId = row.Purchase.SupplierId, OrderedOn = row.Purchase.OrderedOn, DueOn = row.Purchase.DueOn,
                Reference = row.Purchase.Reference, Version = row.Purchase.Version, Items = row.Items.Select(item => new ItemField
                {
                    Description = item.Description, Quantity = item.Quantity, UnitPrice = WorkshopPayableFormModel.UiAmount(item.UnitPrice),
                    AddToAcervo = item.AddToAcervo
                }).ToList() };
        }
        else
        {
            if (fornecedor.HasValue && !Suppliers.Any(row => row.Id == fornecedor)) throw new MissingRecord();
            Input.SupplierId = fornecedor.GetValueOrDefault();
            Input.OrderedOn = WorkshopPayables.Today;
            Input.DueOn = WorkshopPayables.Today;
        }
        if (rascunhoCompra.HasValue)
        {
            var draft = drafts.Restore(ModelState, rascunhoCompra.Value, id, Input.Version, fornecedorCriado,
                "Input.SupplierId", Suppliers.Any(row => row.Id == fornecedorCriado));
            Input.Items = Enumerable.Range(0, draft.ItemCount).Select(index => new ItemField
            {
                AddToAcervo = draft.Values.GetValueOrDefault($"Input.Items[{index}].AddToAcervo") == "true"
            }).ToList();
        }
        return Page();
    }

    public async Task<IActionResult> OnPostNovoFornecedorAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (Existing is { } row && (row.Purchase.Status != RentalPurchasing.Draft || row.Purchase.Version != Input.Version))
                throw new ConcurrentEdit();
            return LocalRedirect(drafts.Start(Request, FormAddress, id, Input.Version, await Request.ReadFormAsync(ct), Input.Items.Count));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct) => SubmitAsync(id, voltar, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct) => SubmitAsync(id, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, string? voltar, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid || Input.OrderedOn is null || Input.DueOn is null)
                throw new InvalidData("Confira as datas e os itens da compra.");
            var input = new RentalPurchaseInput(Input.Operation, Input.Version, Input.SupplierId, Input.OrderedOn.Value, Input.DueOn.Value,
                Input.Reference, Input.Items.Select(row => new RentalPurchaseItemInput(row.Description, row.Quantity,
                    WorkshopStockModel.ReadQuantity(row.UnitPrice), row.AddToAcervo)).ToArray());
            if (preview) { Preview = await service.PreviewDraftAsync(id, input, ct); return Page(); }
            var saved = await service.SaveAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Rascunho da compra salvo.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{saved:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
