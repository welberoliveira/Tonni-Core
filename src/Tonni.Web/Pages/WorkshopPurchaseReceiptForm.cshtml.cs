using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopPurchaseReceiptFormModel(WorkshopPurchasing service, WorkshopInventory stock) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public DateOnly? Day { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public string? Items { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Review { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "fornecedor")] public Guid? Supplier { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public WorkshopPurchaseDetail Detail { get; private set; } = null!;
    public IReadOnlyList<WorkshopReceiptPreview>? Preview { get; private set; }
    public bool Open => Detail.Header.Status is WorkshopPurchasing.Pending or WorkshopPurchasing.Partial;
    public bool Finance => stock.MayReadCosts;
    public string Back => WorkshopPurchasesModel.Address(Request, $"/{Detail.Header.Id:D}", Search, Status, Supplier, From, To, PageNumber);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        stock.Require(manage: true);
        Detail = await service.GetAsync(id, ct);
        if (!Open) return LocalRedirect(Back);
        Day = ExtinguisherAgendaModelDate.Today;
        Version = Detail.Header.Version;
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        Items = string.Join('\n', Detail.Items.Where(row => row.Pending > 0).Select(row =>
        {
            var quantity = $"{row.Code}: {WorkshopStockModel.Quantity(row.Pending)}";
            return row.PurchasePrice is decimal price ? $"{quantity}: {price.ToString("0.00##", culture)}" : quantity;
        }));
        return Page();
    }

    public async Task<IActionResult> OnPostPreverAsync([FromRoute] Guid id, CancellationToken ct)
    {
        stock.Require(manage: true);
        Detail = await service.GetAsync(id, ct);
        try
        {
            var input = BuildInput();
            Preview = await service.PreviewAsync(id, input, ct);
            Review = ReviewOf(input);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return Failed(error.Message, 400); }
        catch (ConcurrentEdit error) { return Failed(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync([FromRoute] Guid id, CancellationToken ct)
    {
        stock.Require(manage: true);
        Detail = await service.GetAsync(id, ct);
        try
        {
            var input = BuildInput();
            if (Review != ReviewOf(input)) throw new Tonni.Application.InvalidData("Faça nova prévia ao alterar o recebimento.");
            await service.ReceiveAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Recebimento registrado no estoque.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { return Failed(error.Message, 400); }
        catch (ConcurrentEdit error) { return Failed(error.Message, 409); }
    }

    private WorkshopReceiptInput BuildInput() => ModelState.IsValid && Day.HasValue && Operation != Guid.Empty
        ? new(Operation, Day.Value, WorkshopPurchaseFormModel.ReadItems(Items, receipt: true), Reference, Version)
        : throw new Tonni.Application.InvalidData("Informe a data e as quantidades do recebimento.");

    private static string ReviewOf(WorkshopReceiptInput input) => JsonSerializer.Serialize(new
    {
        input.Operation, input.Version, input.ReceivedOn, input.Reference,
        lines = input.Items!.Select(item => new { item.Code, Quantity = item.Quantity.ToString("0.###", CultureInfo.InvariantCulture),
            Cost = item.UnitCost?.ToString("0.####", CultureInfo.InvariantCulture) })
    });

    private IActionResult Failed(string message, int status)
    {
        Version = Detail.Header.Version;
        Review = null;
        return FormError(message, status);
    }
}
