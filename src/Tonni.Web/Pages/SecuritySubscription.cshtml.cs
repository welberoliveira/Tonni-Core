using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecuritySubscriptionModel(SecuritySubscriptionPortal portal, Access access) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "p")] public int? PageNumber { get; set; }
    [BindProperty] public SecuritySubscriptionInput Input { get; set; } = new(null, 0, 0, Guid.Empty);
    public string Company => access.Unit.Company;
    public SecuritySubscriptionPage Directory { get; private set; } = new(null, null, null, null, null, 0, [], 1, false);
    public SecuritySubscriptionQuote? Quote { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        Input = new(SecuritySubscriptionRules.Monthly, 0, Directory.TermsVersion, Guid.NewGuid());
    }

    public async Task<IActionResult> OnPostPreviewAsync(CancellationToken ct)
    {
        try
        {
            ValidateInput();
            Quote = await portal.PreviewAsync(Input, ct);
            await LoadAsync(ct);
            return Page();
        }
        catch (InvalidData error) { return await FailureAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailureAsync(error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostAdjustAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        ModelState.Clear();
        Input = Input with { TermsVersion = Directory.TermsVersion, OperationId = Guid.NewGuid() };
        return Page();
    }

    public async Task<IActionResult> OnPostRequestAsync(CancellationToken ct)
    {
        try
        {
            ValidateInput();
            var request = await portal.RequestAsync(Input, ct);
            TempData["RegistroSalvo"] = $"Solicitação {request.Code} registrada. Acompanhe a situação no histórico.";
            return RedirectToPage();
        }
        catch (InvalidData error) { return await FailureAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailureAsync(error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostCancelAsync(Guid id, int version, CancellationToken ct)
    {
        try
        {
            await portal.CancelAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Solicitação cancelada.";
            return RedirectToPage();
        }
        catch (ConcurrentEdit error) { return await FailureAsync(error.Message, 409, ct); }
    }

    private async Task LoadAsync(CancellationToken ct) => Directory = await portal.ListAsync(PageNumber ?? 1, ct);

    private void ValidateInput()
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira a modalidade e a quantidade de técnicos adicionais.");
    }

    private async Task<IActionResult> FailureAsync(string message, int status, CancellationToken ct)
    {
        await LoadAsync(ct);
        Error = message;
        Response.StatusCode = status;
        ModelState.Clear();
        Input = Input with { TermsVersion = Directory.TermsVersion, OperationId = Guid.NewGuid() };
        return Page();
    }
}
