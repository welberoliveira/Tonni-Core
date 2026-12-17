using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherBookingHistoryModel(ExtinguisherBoard board) : RecordForm
{
    [BindProperty] public ExtinguisherAttemptInput Input { get; set; } = new(Guid.NewGuid(), null, null, null);
    public ExtinguisherAttemptHistory History { get; private set; } = null!;

    public async Task OnGetAsync(Guid id, CancellationToken ct) => History = await board.HistoryAsync(id, ct);

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        History = await board.HistoryAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da tentativa.");
            await board.AddAttemptAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Tentativa registrada.";
            return LocalRedirect(Request.PathBase + $"/ordens/{id:D}/tentativas-agenda");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
