using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterCounterFormModel(WaterCounterSales sales, WaterInventory inventory, CompanyService company) : WaterCounterPageModel
{
    [BindProperty(SupportsGet = true, Name = "produto")] public Guid? ProductSource { get; set; }
    [BindProperty] public WaterCounterInput Input { get; set; } = new(Guid.NewGuid(), Guid.Empty, null, 1, null, null, null);
    public IReadOnlyList<WaterStockChoice> Products { get; private set; } = [];
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public WaterCounterPreview? Preview { get; private set; }
    public string Form(string? handler = null) => ProductSource is Guid product
        ? QueryHelpers.AddQueryString(Link("/novo", handler: handler), "produto", product.ToString("D")) : Link("/novo", handler: handler);
    public string Back => ProductSource is Guid product ? $"{Request.PathBase}/cadastros?id={product:D}" : Link();

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        if (ProductSource is Guid product)
        {
            if (!Products.Any(row => row.Id == product)) throw new MissingRecord();
            Input = Input with { Product = product };
        }
    }

    public Task<IActionResult> OnPostPreviaAsync(CancellationToken ct) => ProcessAsync(true, ct);
    public Task<IActionResult> OnPostAsync(CancellationToken ct) => ProcessAsync(false, ct);

    private async Task<IActionResult> ProcessAsync(bool preview, CancellationToken ct)
    {
        await LoadAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da venda.");
            if (preview)
            {
                Preview = await sales.PreviewAsync(Input, ct);
                Input = Input with { Confirmation = Preview.Signature };
                ModelState.Remove("Input.Confirmation");
                return Page();
            }
            var id = await sales.ConfirmAsync(Input, ct);
            TempData["RegistroSalvo"] = "Venda de balcão confirmada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        sales.Require();
        Products = await inventory.ProductsAsync(activeOnly: true, ct);
        Clients = await company.OperationClientsAsync(ct);
    }
}
