using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstEncountersApi
{
    internal sealed class Filters
    {
        [FromQuery(Name = "trabalhador")] public Guid? Worker { get; init; }
        [FromQuery(Name = "ordem")] public Guid? Order { get; init; }
        [FromQuery(Name = "pai")] public Guid? Site { get; init; }
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "situacao")] public string? Status { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
        [FromQuery(Name = "nome")] public string? WorkerName { get; init; }
        [FromQuery(Name = "etiqueta")] public string? Label { get; init; }
        [FromQuery(Name = "buscaCpf")] public string? CpfFilter { get; init; }
        [FromQuery(Name = "todoPeriodo")] public bool? EntireHistory { get; init; }
    }

    public static void MapSstEncountersApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/clinica").RequireAuthorization();
        api.MapGet("", (SstEncounters service, [AsParameters] Filters filters, CancellationToken ct) => service.ListAsync(
            new(filters.Worker, filters.Order, filters.Site, filters.Search, filters.Status, filters.From, filters.To, filters.WorkerName,
                filters.Label, filters.CpfFilter, filters.EntireHistory ?? false), filters.Page ?? 1, ct));
        api.MapPost("/busca-cpf", async (SstEncounters service, CpfInput input, CancellationToken ct) =>
            Results.Ok(new { buscaCpf = await service.CreateCpfFilterAsync(input.Cpf, ct) }));
        api.MapPost("/situacao-em-lote", async (SstEncounters service, SstEncounterBatch input, CancellationToken ct) =>
            Results.Ok(new { atualizados = await service.ChangeBatchAsync(input, ct) }));
        api.MapGet("/{id:guid}", (SstEncounters service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (SstEncounters service, SstEncounterInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/clinica/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstEncounters service, Guid id, SstEncounterInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstEncounters service, Guid id, SstEncounterTransition input, CancellationToken ct) =>
        {
            await service.ChangeAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cobranca", async (SstEncounters service, Guid id, SstEncounterCharge input, HttpRequest request, CancellationToken ct) =>
        {
            var bill = await service.BillAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contas-a-receber/{bill:D}", new { id = bill });
        });
        api.MapPost("/{id:guid}/arquivos", async (SstEncounters service, Guid id, int version, Guid? operation, HttpRequest request, CancellationToken ct) =>
        {
            service.Require();
            var content = await service.ReadAsync(id, ct);
            if (!request.HasFormContentType) throw new InvalidData("Envie um arquivo em formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files.GetFile("arquivo") is not { } file) throw new InvalidData("Selecione um arquivo.");
            await using var stream = file.OpenReadStream();
            var row = content.Record;
            await service.SaveAsync(id, new(row.WorkerId, row.OrderId, row.ProfessionalId, row.Title, row.Day, row.Note, version, operation),
                new Upload(file.FileName, stream, file.Length), ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/arquivos/{file:guid}", async (SstEncounters service, Guid id, Guid file, CancellationToken ct) =>
            Download(await service.DownloadAsync(id, file, ct)));
        api.MapGet("/{id:guid}/pdf", async (SstEncounters service, Guid id, CancellationToken ct) => Download(await service.ReportAsync(id, ct)));
    }

    private sealed record CpfInput(string? Cpf);
    private static IResult Download(SstPreventionFile file) => Results.File(file.Content, file.MediaType, file.Name);
}
