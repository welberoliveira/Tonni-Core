using Tonni.Application;

namespace Tonni.Web;

internal static class SstCipaApi
{
    internal static void MapSstCipaApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/cipa").RequireAuthorization();
        api.MapGet("/candidaturas", (SstCipa service, string? q, Guid? empregador, Guid? estabelecimento, string? situacao,
            bool? arquivados, int? p, CancellationToken ct) =>
            service.CandidateDirectoryAsync(new(q, empregador, estabelecimento, situacao, arquivados == true), p ?? 1, ct));
        api.MapGet("", async (SstCipa service, string? q, string? trabalhador, Guid? empregador, Guid? estabelecimento,
            string? situacao, bool? arquivados, int? p, CancellationToken ct) =>
        {
            var page = await service.ListAsync(new(q, trabalhador, empregador, estabelecimento, situacao, arquivados == true), p ?? 1, ct);
            return new { page.Rows, page.HasNext };
        });
        api.MapGet("/{id:guid}", (SstCipa service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("", async (SstCipa service, SstCipaInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/cipa/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstCipa service, Guid id, SstCipaInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/etapas/{etapa}", async (SstCipa service, Guid id, string etapa, SstCipaAction input, CancellationToken ct) =>
        {
            await (etapa switch
            {
                "inscricoes" => service.OpenRegistrationAsync(id, input, ct),
                "votacao" => service.PrepareVotingAsync(id, input, ct),
                "encerrar-dia" => service.FinishRoundAsync(id, input, ct),
                "cancelar" => service.CancelAsync(id, input, ct),
                _ => throw new MissingRecord()
            });
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/inscricoes", async (SstCipa service, Guid id, SstCipaRegistration input, CancellationToken ct) =>
            Results.Ok(new { candidato = await service.RegisterAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/inscricoes/{candidato:guid}/retirada", async (SstCipa service, Guid id, Guid candidato, SstCipaAction input, CancellationToken ct) =>
        {
            await service.WithdrawAsync(id, candidato, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/codigos", async (SstCipa service, Guid id, SstCipaAction input, CancellationToken ct) =>
            File(await service.IssueCodesAsync(id, input, ct)));
        api.MapGet("/{id:guid}/apuracao/previa", (SstCipa service, Guid id, CancellationToken ct) => service.PreviewCountAsync(id, ct));
        api.MapPost("/{id:guid}/resultado", async (SstCipa service, Guid id, SstCipaCountInput input, CancellationToken ct) =>
        {
            await service.PublishCountAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/mandato", async (SstCipa service, Guid id, SstCipaTermInput input, CancellationToken ct) =>
        {
            await service.SetMandateAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstCipa service, Guid id, StatusInput input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/documentos/{tipo}", async (SstCipa service, Guid id, string tipo, Guid? candidato, bool? previa, CancellationToken ct) =>
            File(await service.ExportAsync(id, tipo, candidato, previa == true, ct)));
        api.MapGet("/{id:guid}/arquivos/{arquivo:guid}", async (SstCipa service, Guid id, Guid arquivo, CancellationToken ct) =>
            File(await service.FileAsync(id, arquivo, ct)));
        api.MapPost("/{id:guid}/arquivos", async (SstCipa service, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) throw new Tonni.Application.InvalidData("Envie o documento no formulário de anexos.");
            var form = await request.ReadFormAsync(ct);
            if (!Guid.TryParse(form["operacao"], out var operation) || form.Files.Count != 1)
                throw new Tonni.Application.InvalidData("Identifique a operação e envie um documento de até 3 MB.");
            var file = form.Files[0];
            await using var stream = file.OpenReadStream();
            return Results.Ok(new { arquivo = await service.AddFileAsync(id, operation, form["tipo"], new(file.FileName, stream, file.Length), ct) });
        });
    }

    private static IResult File(SstPreventionFile file) => Results.File(file.Content, file.MediaType, file.Name);
    private sealed record StatusInput(int Version, bool Active);
}
