using System.Text.Json;
using Microsoft.Net.Http.Headers;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstArchiveApi
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private sealed record StatusInput(int Version, bool Active);

    internal static void MapSstArchiveApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/arquivo-digital").RequireAuthorization();
        api.MapGet("", (SstArchive service, HttpResponse response, string? q, Guid? empregador, Guid? estabelecimento, Guid? trabalhador,
            string? categoria, string? situacao, DateOnly? vigente, string? vinculo, Guid? cipa, Guid? terceiro, int? p, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ListAsync(new(q, empregador, estabelecimento, trabalhador, categoria, situacao, vigente, vinculo, cipa, terceiro), p ?? 1, ct);
        });
        api.MapGet("/painel", (SstArchive service, HttpResponse response, string? q, Guid? empregador, Guid? estabelecimento, Guid? trabalhador,
            string? categoria, string? situacao, DateOnly? vigente, string? vinculo, Guid? cipa, Guid? terceiro, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.DashboardAsync(new(q, empregador, estabelecimento, trabalhador, categoria, situacao, vigente, vinculo, cipa, terceiro), ct);
        });
        api.MapGet("/ciclos-cipa", (SstArchive service, HttpResponse response, bool? ativos, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.CipaChoicesAsync(ativos != false, ct);
        });
        api.MapGet("/{id:guid}", (SstArchive service, HttpResponse response, Guid id, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.DetailAsync(id, ct);
        });
        api.MapPost("", async (SstArchive service, HttpRequest request, CancellationToken ct) =>
        {
            var id = await SaveAsync(service, request, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/arquivo-digital/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstArchive service, HttpRequest request, Guid id, CancellationToken ct) =>
        {
            await SaveAsync(service, request, id, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstArchive service, Guid id, StatusInput input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/revisar", async (SstArchive service, Guid id, SstArchiveReview input, CancellationToken ct) =>
        {
            await service.ReviewRevisionAsync(id, input, ct);
            return Results.NoContent();
        });
        var rules = api.MapGroup("/regras");
        rules.MapGet("", (SstArchive service, string? q, Guid? empregador, string? vinculo, bool? arquivados, int? p, CancellationToken ct) =>
            service.RulesAsync(q, empregador, vinculo, arquivados == true, p ?? 1, ct));
        rules.MapGet("/destinatarios", (SstArchive service, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.RecipientOptionsAsync(ct);
        });
        rules.MapGet("/{id:guid}", (SstArchive service, HttpResponse response, Guid id, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.RuleAsync(id, ct);
        });
        rules.MapPost("", async (SstArchive service, SstArchiveRuleInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveRuleAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/arquivo-digital/regras/{id:D}", new { id });
        });
        rules.MapPut("/{id:guid}", async (SstArchive service, Guid id, SstArchiveRuleInput input, CancellationToken ct) =>
        {
            await service.SaveRuleAsync(id, input, ct);
            return Results.NoContent();
        });
        rules.MapPost("/{id:guid}/situacao", async (SstArchive service, Guid id, StatusInput input, CancellationToken ct) =>
        {
            await service.SetRuleActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/revisoes/{revision:int}/arquivo", async (SstArchive service, HttpResponse response,
            Guid id, int revision, bool? previa, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            var file = await service.FileAsync(id, revision, previa == true, ct);
            return previa == true ? Results.File(file.Bytes, PreviewType(response, file))
                : Results.File(file.Bytes, file.MediaType, file.Name);
        });
    }

    private static async Task<Guid> SaveAsync(SstArchive service, HttpRequest request, Guid? id, CancellationToken ct)
    {
        service.Require();
        if (!request.HasFormContentType) throw new InvalidData("Envie os dados e o arquivo em um formulário.");
        var form = await request.ReadFormAsync(ct);
        var values = form["dados"];
        if (values.Count != 1 || values[0] is not { Length: > 0 and <= 4096 } json || form.Files.Count > 1)
            throw new InvalidData("Confira os dados do documento e selecione um único arquivo.");
        SstArchiveInput input;
        try { input = JsonSerializer.Deserialize<SstArchiveInput>(json, JsonOptions) ?? throw new JsonException(); }
        catch (JsonException) { throw new InvalidData("Confira os dados do documento."); }
        var file = form.Files.GetFile("arquivo");
        if (file is null && form.Files.Count > 0) throw new InvalidData("Envie o arquivo no campo arquivo.");
        await using var stream = file?.OpenReadStream();
        return await service.SaveAsync(id, input, file is not null && stream is not null ? new Upload(file.FileName, stream, file.Length) : null, ct);
    }

    internal static string PreviewType(HttpResponse response, SstArchiveFile file)
    {
        response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; frame-ancestors 'none'";
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(file.Name);
        response.Headers.ContentDisposition = disposition.ToString();
        return file.MediaType.StartsWith("text/", StringComparison.Ordinal) ? "text/plain; charset=utf-8" : file.MediaType;
    }
}
