using Tonni.Application;

namespace Tonni.Web;

internal static class SolarProjectsApi
{
    private sealed record TermShareChange(int Version, string? Action);
    private sealed record RevokeSignature(int Version);

    private sealed record ConfirmInput(int Version, Guid Operation);
    private sealed record HandoverState(int Version, bool Active);

    internal static void MapSolarProjectsApi(this WebApplication app)
    {
        var acceptances = app.MapGroup("/api/v1/aceite").RequireAuthorization();
        acceptances.MapGet("", (SolarEngineering service, Guid? ordem, string? q, bool? confirmados, int? p, CancellationToken ct) =>
            service.ListAcceptancesAsync(ordem, q, confirmados, p ?? 1, ct));
        acceptances.MapGet("/{id:guid}", (SolarEngineering service, Guid id, CancellationToken ct) => service.ReadAcceptanceAsync(id, ct));
        acceptances.MapPost("/previa", (SolarEngineering service, SolarAcceptanceInput input, CancellationToken ct) => service.PreviewAcceptanceAsync(input, ct));
        acceptances.MapPost("", async (SolarEngineering service, HttpRequest request, CancellationToken ct) =>
        {
            var (input, file) = await SolarSalesApi.ReadAsync<SolarAcceptanceInput>(request, ct);
            var id = await service.SaveAcceptanceAsync(null, input, file, ct);
            return Results.Created($"{request.PathBase}/api/v1/aceite/{id:D}", new { id });
        }).Accepts<SolarAcceptanceInput>("application/json", "multipart/form-data");
        acceptances.MapPut("/{id:guid}", async (SolarEngineering service, HttpRequest request, Guid id, CancellationToken ct) =>
        {
            var (input, file) = await SolarSalesApi.ReadAsync<SolarAcceptanceInput>(request, ct);
            await service.SaveAcceptanceAsync(id, input, file, ct);
            return Results.NoContent();
        }).Accepts<SolarAcceptanceInput>("application/json", "multipart/form-data");
        acceptances.MapPost("/{id:guid}/confirmar", (SolarEngineering service, Guid id, ConfirmInput input, CancellationToken ct) =>
            service.ConfirmAcceptanceAsync(id, input.Version, input.Operation, ct));
        acceptances.MapGet("/{id:guid}/comprovante", async (SolarEngineering service, Guid id, CancellationToken ct) =>
        {
            var file = await service.AcceptanceProofAsync(id, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });

        var projects = app.MapGroup("/api/v1/projetos").RequireAuthorization();
        projects.MapGet("", (SolarEngineering service, Guid? ordem, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            service.ListProjectsAsync(ordem, q, arquivados ?? false, p ?? 1, ct));
        projects.MapGet("/{id:guid}", (SolarEngineering service, Guid id, CancellationToken ct) => service.ReadProjectAsync(id, ct));
        projects.MapPost("/previa", (SolarEngineering service, SolarProjectInput input, CancellationToken ct) => service.PreviewProjectAsync(null, input, ct));
        projects.MapPost("/{id:guid}/previa", (SolarEngineering service, Guid id, SolarProjectInput input, CancellationToken ct) =>
            service.PreviewProjectAsync(id, input, ct));
        projects.MapPost("", async (SolarEngineering service, SolarProjectInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveProjectAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/projetos/{id:D}", new { id });
        });
        projects.MapPut("/{id:guid}", async (SolarEngineering service, Guid id, SolarProjectInput input, CancellationToken ct) =>
        {
            await service.SaveProjectAsync(id, input, ct);
            return Results.NoContent();
        });
        var deliveries = app.MapGroup("/api/v1" + SolarEngineering.DeliveryPath).RequireAuthorization();
        var signatures = deliveries.MapGroup("/{id:guid}/assinatura");
        signatures.MapGet("", (SolarHandoverSignatures service, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            Pages.SolarTermSignatureFormModel.SetHeaders(response);
            return service.HistoryAsync(id, ct);
        });
        signatures.MapPost("", async (SolarHandoverSignatures service, Guid id, SolarSigningInput input, HttpRequest request, CancellationToken ct) =>
        {
            var invite = await service.CreateAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{SolarEngineering.DeliveryPath}/{id:D}/assinatura/{invite:D}/endereco", new { id = invite });
        });
        signatures.MapGet("/{invite:guid}/endereco", async (SolarHandoverSignatures service, Guid id, Guid invite,
            ProductSession session, HttpRequest request, HttpResponse response, CancellationToken ct) =>
        {
            Pages.SolarTermSignatureFormModel.SetHeaders(response);
            var secret = await service.ShareCodeAsync(id, invite, ct);
            return Results.Ok(new { address = Pages.SolarTermSignatureFormModel.Address(session, request, secret) });
        });
        signatures.MapPost("/{invite:guid}/revogar", async (SolarHandoverSignatures service, Guid id, Guid invite, RevokeSignature input, CancellationToken ct) =>
        {
            await service.RevokeAsync(id, invite, input.Version, ct);
            return Results.NoContent();
        });
        signatures.MapGet("/{invite:guid}/comprovante", async (SolarHandoverSignatures service, Guid id, Guid invite,
            HttpResponse response, CancellationToken ct) =>
        {
            Pages.SolarTermSignatureFormModel.SetHeaders(response);
            var file = await service.ReceiptAsync(id, invite, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });
        var sharing = deliveries.MapGroup("/{id:guid}/compartilhamento");
        sharing.MapGet("", (SolarEngineering service, Guid id, CancellationToken ct) => service.HandoverShareAsync(id, ct));
        sharing.MapPost("", async (SolarEngineering service, Guid id, TermShareChange input, CancellationToken ct) =>
        {
            await service.ChangeHandoverShareAsync(id, input.Version, input.Action, ct);
            return Results.NoContent();
        });
        sharing.MapGet("/endereco", async (SolarEngineering service, Guid id, ProductSession session, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";
            var code = await service.HandoverShareCodeAsync(id, ct);
            var origin = session.PublicOrigin ?? throw new InvalidOperationException("Configure o endereço público de Energia Solar.");
            return Results.Ok(new { address = SolarEngineering.HandoverPublicAddress(origin, session.Product.Prefix, code) });
        });
        deliveries.MapGet("", (SolarEngineering service, Guid? projeto, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            service.ListHandoversAsync(projeto, q, arquivados ?? false, p ?? 1, ct));
        deliveries.MapGet("/projetos", (SolarEngineering service, CancellationToken ct) => service.HandoverProjectsAsync(ct));
        deliveries.MapGet("/{id:guid}", (SolarEngineering service, Guid id, CancellationToken ct) => service.ReadHandoverAsync(id, ct));
        deliveries.MapPost("", async (SolarEngineering service, HttpRequest request, CancellationToken ct) =>
        {
            var (input, file) = await SolarSalesApi.ReadAsync<SolarHandoverInput>(request, ct);
            var id = await service.SaveHandoverAsync(null, input, file, ct);
            return Results.Created(request.PathBase + "/api/v1" + SolarEngineering.DeliveryPath + $"/{id:D}", new { id });
        }).Accepts<SolarHandoverInput>("application/json", "multipart/form-data");
        deliveries.MapPut("/{id:guid}", async (SolarEngineering service, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            var (input, file) = await SolarSalesApi.ReadAsync<SolarHandoverInput>(request, ct);
            await service.SaveHandoverAsync(id, input, file, ct);
            return Results.NoContent();
        }).Accepts<SolarHandoverInput>("application/json", "multipart/form-data");
        deliveries.MapPost("/{id:guid}/confirmar", (SolarEngineering service, Guid id, ConfirmInput input, CancellationToken ct) =>
            service.ConfirmHandoverAsync(id, input.Version, input.Operation, ct));
        deliveries.MapPost("/{id:guid}/situacao", async (SolarEngineering service, Guid id, HandoverState input, CancellationToken ct) =>
        {
            await service.SetHandoverActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        deliveries.MapGet("/{id:guid}/comprovante", async (SolarEngineering service, Guid id, CancellationToken ct) =>
        {
            var file = await service.HandoverProofAsync(id, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });
        deliveries.MapGet("/{id:guid}/previa", async (SolarEngineering service, Guid id, CancellationToken ct) =>
        {
            var file = await service.PreviewHandoverAsync(id, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });
    }
}
