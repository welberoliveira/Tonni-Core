using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestCashPositionFormModel(PestCashPositions positions) : RecordForm
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public Guid? Selected { get; private set; }
    public string Back => Request.PathBase + PestCashPositions.Path;
    public string FormAddress => Back + (Selected is Guid id ? $"/{id:D}/editar" : "/novo");
    public string Today => WorkshopPayables.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    [BindProperty] public Guid Operation { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public DateOnly? Day { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public string? Note { get; set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        positions.Require();
        Selected = id;
        Operation = Guid.NewGuid();
        Day = WorkshopPayables.Today;
        if (id is not Guid key) return Page();
        var row = await positions.ReadAsync(key, ct);
        if (!row.Active) return LocalRedirect(Back + "?arquivados=true");
        (Day, Amount, Note, Version) = (row.Day, row.Amount.ToString("0.00", Portuguese), row.Note, row.Version);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        positions.Require();
        Selected = id;
        try
        {
            if (!ModelState.IsValid || Amount is not { Length: <= 20 }
                || !decimal.TryParse(Amount.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var amount)) throw new InvalidData("Informe o saldo em reais.");
            await positions.SaveAsync(id, new(Operation, Day, amount, Note, Version), ct);
            TempData["RegistroSalvo"] = "Posição de caixa salva.";
            return LocalRedirect(Back);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
