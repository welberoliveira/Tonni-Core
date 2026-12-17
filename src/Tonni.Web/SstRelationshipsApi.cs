using System.Text.Json;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstRelationshipsApi
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private sealed record ProfessionalStatus(int Version, bool Active);
    private sealed record ProfessionalStatusBatch(bool? Active, SstProfessionalSelection[]? Selection);

    public static void MapSstRelationshipsApi(this WebApplication app)
    {
        var people = app.MapGroup("/api/v1/profissionais").RequireAuthorization();
        people.MapGet("", async (SstRelationships service, string? q, string? categoria, Guid? empregador, string? credencial,
            bool? vencidos, bool? arquivados, int? page, string? visao, CancellationToken ct) =>
        {
            var rows = await service.PeopleAsync(q, categoria, empregador, credencial, vencidos ?? false, arquivados ?? false, page ?? 1, ct, visao);
            return new { rows = rows.Take(SstRelationships.PageSize), hasNext = rows.Count > SstRelationships.PageSize };
        });
        people.MapGet("/{id:guid}", (SstRelationships service, Guid id, CancellationToken ct) => service.PersonAsync(id, ct));
        people.MapPost("", async (SstRelationships service, SstProfessionalInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SavePersonAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/profissionais/{id:D}", new { id });
        });
        people.MapPut("/{id:guid}", async (SstRelationships service, Guid id, SstProfessionalInput input, CancellationToken ct) =>
        {
            await service.SavePersonAsync(id, input, ct);
            return Results.NoContent();
        });
        people.MapPost("/{id:guid}/situacao", async (SstRelationships service, Guid id, ProfessionalStatus input, CancellationToken ct) =>
        {
            await service.SetPersonActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });

        people.MapPost("/situacao-em-lote", async (SstRelationships service, ProfessionalStatusBatch input, CancellationToken ct) =>
        {
            service.RequireAdmin();
            if (input.Active is not bool active) throw new InvalidData("Informe a situação de destino dos profissionais.");
            return Results.Ok(new { updated = await service.SetPeopleActiveAsync(input.Selection, active, ct) });
        });

        var projects = app.MapGroup("/api/v1/contratos").RequireAuthorization();
        projects.MapGet("", (SstRelationships service, string? q, Guid? empregador, string? situacao, int? page, int? tamanho, CancellationToken ct) =>
            service.ProjectsAsync(q, empregador, situacao, page ?? 1, ct, tamanho ?? SstRelationships.PageSize));
        projects.MapGet("/negociacoes", (SstRelationships service, string? q, Guid? empregador, string? situacao, string? negociacao,
            int? page, int? tamanho, CancellationToken ct) =>
            service.ProjectsAsync(q, empregador, situacao, page ?? 1, ct, tamanho ?? SstRelationships.PageSize, true, negociacao));
        projects.MapGet("/{id:guid}", (SstRelationships service, Guid id, CancellationToken ct) => service.ProjectAsync(id, ct));
        projects.MapPost("", async (SstRelationships service, SstProjectInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveProjectAsync(null, input, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/contratos/{id:D}", new { id });
        });
        projects.MapPut("/{id:guid}", async (SstRelationships service, Guid id, SstProjectInput input, CancellationToken ct) =>
        {
            await service.SaveProjectAsync(id, input, null, ct);
            return Results.NoContent();
        });
        projects.MapPost("/com-anexos", async (SstRelationships service, HttpRequest request, CancellationToken ct) =>
        {
            var id = await SaveWithFilesAsync(service, request, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/contratos/{id:D}", new { id });
        });
        projects.MapPut("/{id:guid}/com-anexos", async (SstRelationships service, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            await SaveWithFilesAsync(service, request, id, ct);
            return Results.NoContent();
        });
        projects.MapPost("/{id:guid}/situacao", async (SstRelationships service, Guid id, SstProjectTransition input, CancellationToken ct) =>
        {
            await service.ChangeProjectAsync(id, input, ct);
            return Results.NoContent();
        });
        projects.MapPost("/{id:guid}/negociacao", async (SstRelationships service, Guid id, SstNegotiationInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.RecordNegotiationAsync(id, input, ct) }));
        projects.MapGet("/{id:guid}/arquivos/{file:guid}", async (SstRelationships service, HttpResponse response, Guid id, Guid file, CancellationToken ct) =>
        {
            var content = await service.ProjectFileAsync(id, file, ct);
            response.Headers.CacheControl = "no-store";
            return Results.File(content.Bytes, content.MediaType, content.Name);
        });
    }

    private static async Task<Guid> SaveWithFilesAsync(SstRelationships service, HttpRequest request, Guid? id, CancellationToken ct)
    {
        service.RequireAdmin();
        if (!service.Reports) throw new AccessDenied();
        if (!request.HasFormContentType) throw new InvalidData("Envie os arquivos e dados do projeto em um formulário.");
        var form = await request.ReadFormAsync(ct);
        var values = form["dados"];
        var document = form.Files.GetFile("documento");
        var photo = form.Files.GetFile("foto");
        if (values.Count != 1 || values[0] is not { Length: > 0 and <= 16384 } json || form.Files.Count == 0
            || form.Files.Count != (document is null ? 0 : 1) + (photo is null ? 0 : 1))
            throw new InvalidData("Envie os dados, um PDF no campo documento ou uma imagem no campo foto.");
        SstProjectInput input;
        try { input = JsonSerializer.Deserialize<SstProjectInput>(json, JsonOptions) ?? throw new JsonException(); }
        catch (JsonException) { throw new InvalidData("Confira os dados do contrato."); }
        await using var documentStream = document?.OpenReadStream();
        await using var photoStream = photo?.OpenReadStream();
        return await service.SaveProjectAsync(id, input, document is not null && documentStream is not null
            ? new Upload(document.FileName, documentStream, document.Length) : null, ct, photo is not null && photoStream is not null
            ? new Upload(photo.FileName, photoStream, photo.Length) : null);
    }
}
