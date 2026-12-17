using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalLateChargeSettingsModel(RentalLateCharges charges, Access access) : RecordForm
{
    [BindProperty] public string? PenaltyRate { get; set; }
    [BindProperty] public string? MonthlyInterestRate { get; set; }
    [BindProperty] public int Version { get; set; }
    public string Branch => access.Unit.Branch;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var terms = await charges.ReadAsync(ct);
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        PenaltyRate = terms.PenaltyRate.ToString("0.####", culture);
        MonthlyInterestRate = terms.MonthlyInterestRate.ToString("0.####", culture);
        Version = terms.Version;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        charges.Require();
        if (!ModelState.IsValid || !TryRate(PenaltyRate, out var penalty) || !TryRate(MonthlyInterestRate, out var interest))
            return FormError("Informe os percentuais de multa e juros.");
        try
        {
            await charges.SaveAsync(new(penalty, interest, Version), ct);
            TempData["RegistroSalvo"] = "Encargos financeiros salvos.";
            return RedirectToPage();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    private static bool TryRate(string? value, out decimal rate) => decimal.TryParse(value?.Trim().Replace(',', '.'),
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out rate);
}
