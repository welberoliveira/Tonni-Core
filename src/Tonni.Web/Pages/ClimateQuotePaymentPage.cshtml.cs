using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateQuotePaymentFields
{
    public int Version { get; set; }
    public string? KeyType { get; set; }
    public string? Key { get; set; }
    public string? Receiver { get; set; }
    public string? City { get; set; }
    public bool ShowCard { get; set; }
    public int Installments { get; set; } = 1;
    public string?[] Rates { get; set; } = [];
}

public sealed class ClimateQuotePaymentPageModel(ClimateQuotePayments payments) : RecordForm
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    [BindProperty] public ClimateQuotePaymentFields Input { get; set; } = new();
    public ClimatePaymentSettingsView Settings { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Settings = await payments.SettingsAsync(ct);
        Input = new() { Version = Settings.Version, KeyType = Settings.KeyType, Receiver = Settings.Receiver,
            City = Settings.City, ShowCard = Settings.ShowCard, Installments = Math.Max(1, Settings.Rates.Count),
            Rates = Settings.Rates.Select(rate => rate.ToString("0.##", Pt)).ToArray() };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || Input.ShowCard && Input.Installments is < 1 or > ClimateQuotePayments.MaxParts)
                throw new InvalidData("Confira a configuração e a quantidade de parcelas.");
            var rates = Input.ShowCard ? Enumerable.Range(0, Input.Installments).Select(index => ParseRate(Input.Rates.ElementAtOrDefault(index))).ToArray() : [];
            await payments.SaveAsync(new(Input.Version, Input.KeyType, Input.Key, Input.Receiver, Input.City, Input.ShowCard, rates), ct);
            TempData["RegistroSalvo"] = "Configuração salva.";
            return LocalRedirect($"{Request.PathBase}{ClimateQuotePayments.Path}");
        }
        catch (InvalidData error)
        {
            Input.Key = null;
            ModelState.Remove("Input.Key");
            Settings = await payments.SettingsAsync(ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            ModelState.Clear();
            await OnGetAsync(ct);
            return FormError(error.Message, 409);
        }
    }

    private static decimal ParseRate(string? value) => string.IsNullOrWhiteSpace(value) ? 0
        : decimal.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate) ? rate
        : throw new InvalidData("Informe uma taxa percentual válida.");
}
