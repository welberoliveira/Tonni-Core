using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalDreAdjustmentFormModel(RentalManagementReports reports) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public DateOnly? Day { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public bool Direct { get; set; } = true;
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? Amount { get; set; }
    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? "Editar ajuste" : "Novo ajuste";
    public string Back => DirectoryAddress(Request, RentalManagementReports.DreAdjustmentsPath, Id, Search, PageNumber, Archived);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        reports.RequireDreAdjustments(manage: true);
        Id = id;
        Day = RentalAvailability.Today;
        if (id is not Guid key) return Page();
        var row = await reports.ReadDreAdjustmentAsync(key, ct);
        if (!row.Active) return LocalRedirect(Back);
        (Day, Kind, Direct, Description, Version) = (row.Day, row.Kind, row.Direct, row.Description, row.Version);
        Amount = row.Amount.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        try
        {
            if (!ModelState.IsValid || !Day.HasValue) throw new InvalidData("Informe a data de competência e confira os dados do ajuste.");
            if (!decimal.TryParse(Amount?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
                throw new InvalidData("Informe um valor numérico para o ajuste.");
            var saved = await reports.SaveDreAdjustmentAsync(id, new(Operation, Day.Value, Kind, Direct, Description, amount, Version), ct);
            TempData["RegistroSalvo"] = "Ajuste salvo.";
            return LocalRedirect(DirectoryAddress(Request, RentalManagementReports.DreAdjustmentsPath, saved, Search, PageNumber, Archived));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
