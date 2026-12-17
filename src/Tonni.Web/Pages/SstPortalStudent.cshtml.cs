using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("portal-cursos")]
public sealed class SstPortalStudentModel(SstPortalLearning learning, Product product) : RecordForm
{
    public SstPortalStudy? Study { get; private set; }
    public string StudentAddress => Request.PathBase + SstPortal.StudentPath;

    public IActionResult OnGet() => Start() ? Page() : NotFound();

    public async Task<IActionResult> OnPostAbrirAsync(string? codigo, CancellationToken ct)
    {
        if (!Start()) return NotFound();
        try { Study = await learning.OpenAsync(codigo, ct); return Page(); }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public Task<IActionResult> OnPostAulaAsync(string? ticket, int versao, int aula, CancellationToken ct) =>
        ChangeAsync(ticket, () => learning.MarkLessonAsync(ticket, versao, aula, ct), ct);

    public Task<IActionResult> OnPostAvaliacaoAsync(string? ticket, int versao, int[] respostas, CancellationToken ct) =>
        ChangeAsync(ticket, () => learning.GradeAsync(ticket, versao, respostas, ct), ct);

    private async Task<IActionResult> ChangeAsync(string? ticket, Func<Task<SstPortalStudy>> update, CancellationToken ct)
    {
        if (!Start()) return NotFound();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos antes de enviar.");
            Study = await update();
            return Page();
        }
        catch (InvalidData error)
        {
            await ReloadAsync(ticket, ct);
            return FormError(error.Message);
        }
        catch (Exception error) when (error is ConcurrentEdit or DbUpdateConcurrencyException or MySqlException { Number: 1205 or 1213 }
            || error is DbUpdateException { InnerException: MySqlException { Number: 1205 or 1213 } })
        {
            await ReloadAsync(ticket, ct);
            return FormError("A matrícula foi atualizada. Confira o progresso e tente novamente.", 409);
        }
    }

    private async Task ReloadAsync(string? ticket, CancellationToken ct)
    {
        try { Study = await learning.ReopenAsync(ticket, ct); }
        catch (InvalidData) { }
    }

    private bool Start()
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return product.Slug == "sst";
    }
}
