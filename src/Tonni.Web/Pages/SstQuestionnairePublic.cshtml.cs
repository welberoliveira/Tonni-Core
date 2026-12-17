using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("responder-questionario")]
[RequestSizeLimit(512 * 1024)]
public sealed class SstQuestionnairePublicModel(SstQuestionnaireResponses responses, Product product) : RecordForm
{
    public SstQuestionnaireAnswerForm? Form { get; private set; }
    public Guid Id { get; private set; }
    public bool Recorded { get; private set; }
    public string FormAddress => $"{Request.PathBase}{SstQuestionnaires.AnswerPath}/{Id:D}";

    public IActionResult OnGet([FromRoute] Guid id)
    {
        if (!Start(id)) return NotFound();
        return Page();
    }

    public async Task<IActionResult> OnPostAbrirAsync([FromRoute] Guid id, string? codigo, CancellationToken ct)
    {
        if (!Start(id)) return NotFound();
        try { Form = await responses.OpenAsync(id, codigo, ct); return Page(); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostResponderAsync([FromRoute] Guid id, string? ticket, int[] respostas,
        [FromForm(Name = "textos")] Dictionary<int, string?>? textos, CancellationToken ct)
    {
        if (!Start(id)) return NotFound();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira as respostas antes de enviar.");
            await responses.RecordAsync(id, ticket, respostas, textos ?? [], ct);
            Recorded = true;
            return Page();
        }
        catch (Tonni.Application.InvalidData error)
        {
            try { Form = await responses.ReopenFormAsync(id, ticket, ct); }
            catch (Tonni.Application.InvalidData) { /* A entrada pública só é reaberta com um código disponível. */ }
            return FormError(error.Message);
        }
        catch (Exception error) when (error is DbUpdateConcurrencyException or MySqlException { Number: 1205 or 1213 }
            || error is DbUpdateException { InnerException: MySqlException { Number: 1205 or 1213 } })
        { return FormError("A coleta está ocupada. Use o código para abrir o questionário novamente.", 409); }
    }

    private bool Start(Guid id)
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.CacheControl = "no-store";
        Id = id;
        return product.Slug == "sst" && id != Guid.Empty;
    }
}
