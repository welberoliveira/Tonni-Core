using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateOrderPartFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? PartId { get; set; }
    public string? Name { get; set; }
    public string? Quantity { get; set; }
    public string? Unit { get; set; } = "un";
    public string? Note { get; set; }
}

public sealed class ClimateOrderPartsPageModel(ClimateOrderParts service) : RecordForm
{
    [BindProperty] public ClimateOrderPartFields Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "estoquePagina")] public int StockPage { get; set; } = 1;
    public bool MayReadStock => service.MayReadStock;
    public ClimateOrderPartPage Result { get; private set; } = null!;
    public IReadOnlyList<ClimateOrderPartChoice> Choices { get; private set; } = [];
    public string OrderPath => $"{Request.PathBase}/ordens/{Result.OrderId:D}";
    public string Address(int? history = null, int? stock = null) => QueryHelpers.AddQueryString(OrderPath + "/pecas",
        new Dictionary<string, string?> { ["q"] = Search, ["p"] = history?.ToString(), ["estoquePagina"] = (stock ?? StockPage).ToString() });

    public async Task OnGetAsync(Guid id, CancellationToken ct)
    {
        Result = await service.ReadAsync(id, PageNumber ?? 1, ct);
        if (Result.Open && MayReadStock) Choices = await service.OptionsAsync(id, Search, Math.Clamp(StockPage, 1, 10000), ct);
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || !decimal.TryParse(Input.Quantity?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var quantity))
                throw new Tonni.Application.InvalidData("Informe a quantidade da peça.");
            await service.OpenAsync(id, new(Input.Operation, Input.PartId, Input.Name, quantity, Input.Unit, Input.Note), ct);
            return Confirmation(id, "Pendência de peça registrada.");
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostResolverAsync(Guid id, Guid need, Guid operation, int version, string? outcome, string? note, CancellationToken ct)
    {
        try
        {
            await service.CloseAsync(id, need, new(operation, version, outcome, note), ct);
            return Confirmation(id, outcome == ClimateOrderParts.Received ? "Disponibilidade confirmada." : "Pendência cancelada.");
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    private IActionResult Confirmation(Guid id, string message)
    {
        TempData["RegistroSalvo"] = message;
        return LocalRedirect($"{Request.PathBase}/ordens/{id:D}/pecas");
    }

    public static string Quantity(decimal value) => value.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"));
}
