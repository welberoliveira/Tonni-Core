using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterRouteCostForm
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public string? Distance { get; set; }
    public int? Stops { get; set; }
    public string? Diesel { get; set; }
    public string? Consumption { get; set; }
    public string? Revenue { get; set; }
    public int? Units { get; set; }
    public string? UnitPrice { get; set; }
    public string? UnitCost { get; set; }
    public string? OtherCosts { get; set; }
    public string? AlternativeDiesel { get; set; }

    public static WaterRouteCostForm Initial(WaterRouteCostInput data) => new()
    {
        Distance = Display(data.Distance), Stops = data.Stops, Diesel = Display(data.Diesel), Consumption = Display(data.Consumption),
        Revenue = Display(data.Revenue), Units = data.Units, UnitPrice = Display(data.UnitPrice), UnitCost = Display(data.UnitCost),
        OtherCosts = Display(data.OtherCosts), AlternativeDiesel = Display(data.AlternativeDiesel)
    };

    public static string? Display(decimal? value) => value?.ToString("0.###", Portuguese);
    public static string DieselPrice(decimal value) => "R$ " + value.ToString("0.00#", Portuguese);

    public WaterRouteCostInput Read() => new(
        Required(Distance, "quilometragem"), Stops ?? throw new Tonni.Application.InvalidData("Informe a quantidade de paradas."),
        Required(Diesel, "preço do diesel"), Required(Consumption, "consumo do veículo"), ReadValue(Revenue, "receita prevista"), Units,
        ReadValue(UnitPrice, "preço de venda por unidade"), ReadValue(UnitCost, "custo de compra por unidade"),
        ReadValue(OtherCosts, "outros custos"), ReadValue(AlternativeDiesel, "preço alternativo do diesel"));

    private static decimal Required(string? text, string label) => ReadValue(text, label)
        ?? throw new Tonni.Application.InvalidData($"Informe {label}.");

    private static decimal? ReadValue(string? text, string label)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (text.Length <= 18 && decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            return value;
        throw new Tonni.Application.InvalidData($"Informe um número válido para {label}.");
    }
}

public sealed class WaterRouteCostModel(WaterRouteCosts costs) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pedido")] public Guid? OrderId { get; set; }
    [BindProperty] public int? SourceVersion { get; set; }
    [BindProperty] public WaterRouteCostForm Input { get; set; } = new();
    [BindProperty] public string? Confirmation { get; set; }
    public WaterRouteCostSource? Source { get; private set; }
    public WaterRouteCostResult? Result { get; private set; }

    public async Task OnGetAsync([FromQuery] decimal? quilometragem, [FromQuery] int? paradas, CancellationToken ct)
    {
        costs.Require();
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid || quilometragem is < 0 or > 100_000 || paradas is < 1 or > 10_000)
            throw new Tonni.Application.InvalidData("Confira o pedido, a distância e o número de paradas.");
        if (OrderId is Guid id)
        {
            Source = await costs.SourceAsync(id, ct);
            SourceVersion = Source.Version;
        }
        if (Source is null && !quilometragem.HasValue && !paradas.HasValue)
        {
            Input = WaterRouteCostForm.Initial(WaterRouteCosts.Example);
            return;
        }
        Input = new() { Distance = WaterRouteCostForm.Display(quilometragem), Stops = paradas ?? (Source is null ? null : 1),
            Revenue = WaterRouteCostForm.Display(Source?.Revenue), Units = Source?.Units };
    }

    public Task<IActionResult> OnPostAsync(CancellationToken ct) => ProcessAsync(false, ct);
    public Task<IActionResult> OnPostResumoAsync(CancellationToken ct) => ProcessAsync(true, ct);

    private async Task<IActionResult> ProcessAsync(bool download, CancellationToken ct)
    {
        costs.Require();
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados numéricos e a referência do pedido.");
            var input = Input.Read();
            if (download)
                return File(await costs.ExportAsync(input, OrderId, SourceVersion, Confirmation, ct), "application/pdf", WaterRouteCosts.SummaryFileName);
            Result = await costs.PreviewAsync(input, OrderId, SourceVersion, ct);
            Source = Result.Source;
            Confirmation = Result.Confirmation;
            ModelState.Remove(nameof(Confirmation));
            return Page();
        }
        catch (ConcurrentEdit error) { return await ReviewAsync(error.Message, StatusCodes.Status409Conflict, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(error.Message, StatusCodes.Status400BadRequest, ct); }
    }

    private async Task<IActionResult> ReviewAsync(string message, int status, CancellationToken ct)
    {
        if (OrderId is Guid id)
        {
            try { Source = await costs.SourceAsync(id, ct); }
            catch (Tonni.Application.InvalidData) { Source = null; }
        }
        return FormError(message, status);
    }
}
