using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestRecurringClosureFormModel(PestRecurringContracts contracts) : RecordForm
{
    [BindProperty] public PestRecurringClosureInput Input { get; set; } = new(Guid.Empty, null, null);
    [BindProperty] public string? Fingerprint { get; set; }
    public PestRecurringContract Record { get; private set; } = null!;
    public PestRecurringClosurePreview? Preview { get; private set; }
    public string Back => Request.PathBase + PestRecurringContracts.Path + $"/{Record.Order:D}";
    public string FormAddress(string handler) => Back + "/encerrar?handler=" + handler;
    public static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Record.Closure is not null) return LocalRedirect(Back);
        Input = new(Guid.NewGuid(), PestMonitoring.Today, null);
        return Page();
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Record.Closure is not null) return LocalRedirect(Back);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos do encerramento.");
            Preview = await contracts.PreviewAsync(id, Input, ct);
            return Page();
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos do encerramento.");
            await contracts.EndAsync(id, Input, Fingerprint, ct);
            TempData["RegistroSalvo"] = "Recorrência encerrada.";
            return LocalRedirect(Back);
        }
        catch (ConcurrentEdit error)
        {
            if (Record.Closure is not null) return LocalRedirect(Back);
            return FormError(error.Message, 409);
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        if (!contracts.MayEnd) throw new AccessDenied();
        Record = await contracts.ReadAsync(id, ct);
    }
}
