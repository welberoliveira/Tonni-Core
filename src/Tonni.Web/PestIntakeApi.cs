using Tonni.Application;

namespace Tonni.Web;

internal static class PestIntakeApi
{
    private sealed record LinkChange(int Version, bool Active, bool Rotate);
    private sealed record Refusal(int Version, string? Reason);

    public static void MapPestIntakeApi(this WebApplication app)
    {
        var root = app.MapGroup("/api/v1" + PestIntake.Path).RequireAuthorization();
        var forms = root.MapGroup("/formularios");
        forms.MapGet("", (PestIntake intake, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            intake.FormsAsync(q, arquivados ?? false, p ?? 1, ct));
        forms.MapGet("/{id:guid}", (PestIntake intake, Guid id, CancellationToken ct) => intake.FormAsync(id, ct));
        forms.MapPost("", async (PestIntake intake, PestIntakeFormInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await intake.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{PestIntake.Path}/formularios/{id:D}", new { id });
        });
        forms.MapPut("/{id:guid}", async (PestIntake intake, Guid id, PestIntakeFormInput input, CancellationToken ct) =>
        {
            await intake.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        forms.MapPut("/{id:guid}/link", async (PestIntake intake, Guid id, LinkChange input, CancellationToken ct) =>
        {
            await intake.SetLinkAsync(id, input.Version, input.Active, input.Rotate, ct);
            return Results.NoContent();
        });
        var inbox = root.MapGroup("/solicitacoes");
        inbox.MapGet("", (PestIntake intake, string? q, string? situacao, Guid? formulario, int? p, string? origem, CancellationToken ct) =>
            intake.InboxAsync(q, situacao, formulario, p ?? 1, ct, origem));
        inbox.MapGet("/{id:guid}", (PestIntake intake, Guid id, CancellationToken ct) => intake.RequestAsync(id, ct));
        inbox.MapPost("/{id:guid}/aproveitar", async (PestIntake intake, Guid id, PestIntakeAcceptance input, CancellationToken ct) =>
            Results.Ok(new { opportunity = await intake.AcceptAsync(id, input, ct) }));
        inbox.MapPost("/{id:guid}/recusar", async (PestIntake intake, Guid id, Refusal input, CancellationToken ct) =>
        {
            await intake.RefuseAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });

        var portal = app.MapGroup("/api/v1" + PestIntake.PublicPath).AllowAnonymous().RequireRateLimiting("captacao-dedetizacao");
        portal.MapGet("/{key}", async Task<IResult> (PestIntake intake, string key, CancellationToken ct) =>
        {
            try { return Results.Ok(await intake.PublicFormAsync(key, ct)); }
            catch (MissingRecord) { return Results.NotFound(); }
        });
        portal.MapPost("/{key}", async Task<IResult> (PestIntake intake, string key, PestIntakePost input, CancellationToken ct) =>
        {
            try { return Results.Ok(new { protocol = await intake.SubmitAsync(key, input, ct) }); }
            catch (MissingRecord) { return Results.NotFound(); }
            catch (InvalidData error) { return Results.Problem(statusCode: 400, title: error.Message); }
            catch (ConcurrentEdit error) { return Results.Problem(statusCode: 409, title: error.Message); }
        });
    }
}
