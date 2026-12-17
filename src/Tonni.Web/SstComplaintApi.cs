using Tonni.Application;

namespace Tonni.Web;

internal static class SstComplaintApi
{
    internal static void MapSstComplaintApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1/denuncias").RequireAuthorization();
        routes.MapGet("", async (SstComplaints service, string? q, string? categoria, string? situacao, Guid? estabelecimento, int? p, CancellationToken ct) =>
        {
            var page = Math.Clamp(p ?? 1, 1, 10000);
            var view = await service.ListAsync(new(q, categoria, situacao, estabelecimento), page, ct);
            return Results.Ok(new { registros = view.Rows, indicadores = view.Counts, pagina = page, proxima = view.HasNext });
        });
        routes.MapGet("/{id:guid}", (SstComplaints service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        routes.MapPost("/previa", (SstComplaints service, SstComplaintInput input, CancellationToken ct) => service.PreviewAsync(null, input, ct));
        routes.MapPost("", async (SstComplaints service, SstComplaintInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/denuncias/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (SstComplaints service, Guid id, SstComplaintInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.SaveAsync(id, input, null, ct) }));
        routes.MapPost("/{id:guid}/etapas/{acao}", async (SstComplaints service, Guid id, string acao, SstComplaintAction input, CancellationToken ct) =>
        {
            await service.ActAsync(id, acao, input, null, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/evidencias", async (SstComplaints service, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            await service.RequireReviewAsync(ct);
            if (!request.HasFormContentType) throw new Tonni.Application.InvalidData("Envie os dados da evidência como formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || !Guid.TryParse(form["operacao"], out var operation) || !int.TryParse(form["versao"], out var version)
                || !bool.TryParse(form["confirmado"], out var confirmed))
                throw new Tonni.Application.InvalidData("Envie arquivo, operação, versão e confirmação.");
            var attachment = form.Files[0];
            await using var stream = attachment.OpenReadStream();
            await service.ActAsync(id, SstComplaints.AddEvidence, new(operation, version, null, confirmed), new(attachment.FileName, stream, attachment.Length), ct);
            return Results.NoContent();
        });
        routes.MapGet("/{id:guid}/evidencias/{arquivo:guid}", async (SstComplaints service, Guid id, Guid arquivo, CancellationToken ct) =>
        {
            var file = await service.EvidenceAsync(id, arquivo, ct);
            return Results.File(file.Content, file.MediaType, file.Name);
        });
        routes.MapGet("/configuracao", async (SstComplaints service, CancellationToken ct) =>
        {
            var settings = await service.ConfigurationAsync(ct);
            return Results.Ok(new { configuracao = settings.Config, equipe = settings.Staff });
        });
        routes.MapPut("/configuracao", async (SstComplaints service, SstComplaintConfig input, CancellationToken ct) =>
            Results.Ok(new { canal = await service.ConfigureAsync(input, ct) }));
    }
}
