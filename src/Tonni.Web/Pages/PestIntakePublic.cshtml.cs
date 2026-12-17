using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("captacao-dedetizacao")]
public sealed class PestIntakePublicModel(PestIntake intake) : RecordForm
{
    [BindProperty] public PestIntakePost Input { get; set; } = new(Guid.Empty, 0, null, null, null, null, null);
    public PestIntakePublicForm? Form { get; private set; }
    public string? Protocol { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] string key, CancellationToken ct)
    {
        Headers();
        try
        {
            Form = await intake.PublicFormAsync(key, ct);
            Input = new(Guid.NewGuid(), Form.Version, null, null, null, null, null);
            return Page();
        }
        catch (MissingRecord) { return Unavailable(); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string key, CancellationToken ct)
    {
        Headers();
        try
        {
            Form = await intake.PublicFormAsync(key, ct);
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da solicitação.");
            Protocol = await intake.SubmitAsync(key, Input, ct);
            return Page();
        }
        catch (MissingRecord) { return Unavailable(); }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private IActionResult Unavailable()
    {
        Form = null;
        return FormError("Formulário indisponível. Solicite um novo link à empresa.", 404);
    }

    private void Headers()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
