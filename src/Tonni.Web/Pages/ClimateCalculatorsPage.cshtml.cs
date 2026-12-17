using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCalculatorsPageModel(ClimateCalculators calculators, ClimateAssets assets, ClimateCalculatorSettings settings) : PageModel
{
    public string Scenario { get; private set; } = "capacidade";
    public string Address => $"{Request.PathBase}/calculadoras";
    public string? Room { get; private set; }
    public Guid? RoomId { get; private set; }
    public string? Error { get; private set; }
    public ClimateCapacityResult? Capacity { get; private set; }
    public ClimateAirSizingResult? AirSizing { get; private set; }
    public ClimateColdRoomResult? ColdRoom { get; private set; }
    public ClimateConsumptionResult? Consumption { get; private set; }
    public ClimateTravelResult? Travel { get; private set; }
    public ClimateSaturationResult? Saturation { get; private set; }
    public ClimateRefrigerationResult? Refrigeration { get; private set; }
    public string PressureUnit => ClimateMeasurementUnits.Pressure.GetValueOrDefault(ReadText("unidadePressao") ?? "", "bar");
    public string TemperatureUnit => ClimateMeasurementUnits.Temperature.GetValueOrDefault(ReadText("unidadeTemperatura") ?? "", "°C");
    public bool CanUseBranchRate => calculators.CanUseBranchRate;
    [BindProperty] public Dictionary<string, string?> Values { get; set; } = [];

    public async Task OnGetAsync(string? tipo, Guid? ambiente, CancellationToken ct)
    {
        calculators.Require();
        Scenario = Select(tipo);
        await LoadMeasurementDefaultsAsync(ct);
        if (ambiente is Guid room && Scenario is ("capacidade" or "btu"))
        {
            var context = await assets.GetAsync("ambientes", room, ct);
            Room = context.Name;
            RoomId = room;
            Values["area"] = ClimateMonitoringFields.Number(context.Form.Area);
            Values["ocupacao"] = context.Form.Occupants?.ToString();
        }
    }

    public async Task<IActionResult> OnPostAsync(string? tipo, Guid? ambiente, bool idaEVolta, CancellationToken ct)
    {
        calculators.Require();
        Scenario = Select(tipo);
        await LoadMeasurementDefaultsAsync(ct);
        if (ambiente is Guid room && Scenario is ("capacidade" or "btu"))
        {
            Room = (await assets.GetAsync("ambientes", room, ct)).Name;
            RoomId = room;
        }
        try
        {
            switch (Scenario)
            {
                case "capacidade":
                    Capacity = await calculators.CapacityAsync(new(Read("area"), Whole("ocupacao"), Read("carga")), ct);
                    break;
                case "btu":
                    AirSizing = await calculators.EstimateAirAsync(new(Read("area"), Read("comprimento"), Read("largura"), Read("peDireito"),
                        Whole("ocupacao"), ReadText("sol"), Whole("equipamentos"), Read("potenciaUnitaria"), Read("outroCalor")), ct);
                    break;
                case "camara-fria":
                    ColdRoom = calculators.EstimateColdRoom(ReadColdRoom());
                    break;
                case "consumo":
                    Consumption = calculators.Consumption(new(Read("potencia"), Read("alternativa"), Read("horas"), Whole("dias"), Read("tarifa")));
                    break;
                case "deslocamento":
                    Travel = await calculators.TravelAsync(new(Read("distancia"), Read("alternativa"), Read("tarifa"), Read("despesas"), idaEVolta), ct);
                    break;
                case "saturacao":
                    Saturation = calculators.Saturation(new(ReadText("fluido"), ReadText("sentido"), ReadText("unidadePressao"),
                        ReadText("unidadeTemperatura"), ReadText("referencia"), Read("valor"), Read("altitude")));
                    break;
                case "refrigeracao":
                    Refrigeration = calculators.Refrigeration(new(ReadText("fluido"), ReadText("unidadePressao"), ReadText("unidadeTemperatura"),
                        ReadText("referencia"), Read("pressaoSuccao"), Read("temperaturaSuccao"), Read("pressaoLiquido"), Read("temperaturaLiquido"), Read("altitude")));
                    break;
            }
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        Values["retorno"] = idaEVolta ? "sim" : null;
        return Page();
    }

    private async Task LoadMeasurementDefaultsAsync(CancellationToken ct)
    {
        if (Scenario is not ("saturacao" or "refrigeracao")) return;
        var units = await settings.ReadAsync(ct);
        Values.TryAdd("fluido", ClimateCalculators.Refrigerants[0]);
        Values.TryAdd("unidadePressao", units.Pressure);
        Values.TryAdd("unidadeTemperatura", units.Temperature);
        Values.TryAdd("referencia", "manometrica");
        Values.TryAdd("sentido", "pressao");
    }

    private ClimateColdRoomInput ReadColdRoom()
    {
        var settings = new ClimateColdRoomSettings(Read("espessura"), Read("condutividade"), Read("temperaturaPiso"), Read("umidadeExterna"),
            Read("umidadeInterna"), ReadText("usoPorta"), Read("trocasAr"), Read("horasCompressor"), Read("margem"));
        var product = new ClimateColdProductInput(ReadText("produto"), Read("massaRecebida"), Read("massaEstocada"), Read("temperaturaChegada"),
            Read("temperaturaFinal"), Read("prazoProduto"), Read("pontoCongelamento"), Read("calorAcimaCongelamento"),
            Read("calorAbaixoCongelamento"), Read("calorLatente"), Read("taxaRespiracao"));
        var sources = new ClimateColdInternalInput(Read("potenciaVentilador"), ReadText("unidadeVentilador"), Read("horasVentilador"),
            Read("potenciaLuz"), Read("horasLuz"), Whole("pessoas"), Read("horasPessoas"));
        return new(Read("comprimento"), Read("largura"), Read("altura"), ReadText("isolamento"), Read("temperaturaExterna"),
            Read("temperaturaInterna"), settings, product, sources);
    }

    private static string Select(string? value) => value is "consumo" or "deslocamento" or "saturacao" or "refrigeracao" or "btu" or "camara-fria"
        ? value : "capacidade";
    private string? ReadText(string key) => Values.GetValueOrDefault(key);
    private decimal? Read(string key) => ClimateMonitoringFields.Decimal(Values.GetValueOrDefault(key), key);
    private int? Whole(string key) => Read(key) is decimal value
        ? value == decimal.Truncate(value) && value is >= 0 and <= int.MaxValue ? (int)value
            : throw new InvalidData($"Informe um número inteiro para {key}.")
        : null;
}
