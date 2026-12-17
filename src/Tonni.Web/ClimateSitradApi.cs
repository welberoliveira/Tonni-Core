using System.Data;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class ClimateSitradApi
{
    private sealed record KeyChange(int Version, bool Issue);
    private sealed record ConnectionState(bool? Active, int Version);
    private const string CollectorPath = "/api/v1/sitrad/coletor/{id:guid}";

    internal static void MapClimateSitradApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1" + ClimateSitradConnections.Path).RequireAuthorization();
        routes.MapGet("", (ClimateSitradConnections service, string? q, bool? inativas, int? p, CancellationToken ct) =>
            service.ListAsync(q, inativas ?? false, p ?? 1, ct));
        routes.MapGet("/{id:guid}", (ClimateSitradConnections service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        routes.MapPost("", async (ClimateSitradConnections service, ClimateSitradInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateSitradConnections.Path}/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (ClimateSitradConnections service, Guid id, ClimateSitradInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        routes.MapGet("/{id:guid}/sensores-disponiveis", (ClimateSitradConnections service, Guid id, CancellationToken ct) => service.SensorsAsync(id, ct));
        routes.MapPost("/{id:guid}/pontos", async (ClimateSitradConnections service, Guid id, ClimateSitradPointInput input, CancellationToken ct) =>
        {
            await service.SavePointAsync(id, null, input, ct);
            return Results.NoContent();
        });
        routes.MapPut("/{id:guid}/pontos/{sensor:guid}", async (ClimateSitradConnections service, Guid id, Guid sensor,
            ClimateSitradPointInput input, CancellationToken ct) =>
        {
            await service.SavePointAsync(id, sensor, input, ct);
            return Results.NoContent();
        });
        routes.MapDelete("/{id:guid}/pontos/{sensor:guid}", async (ClimateSitradConnections service, Guid id, Guid sensor, int versao, CancellationToken ct) =>
        {
            await service.RemovePointAsync(id, sensor, versao, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/situacao", async (ClimateSitradConnections service, Guid id, ConnectionState state, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, state.Active ?? throw new InvalidData("Informe a situação da conexão."), state.Version, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/credencial", async (ClimateSitradConnections service, Guid id, KeyChange input,
            HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var key = await service.ChangeKeyAsync(id, input.Version, input.Issue, ct);
            return key is null ? Results.NoContent() : Results.Ok(new { chave = key });
        });

        app.MapGet(CollectorPath + "/configuracao", (HttpRequest request, IHostEnvironment host, TonniDb db,
            ClimateSitradConnections service, Guid id, CancellationToken ct) =>
            CollectorAsync(request, host, db, async digest => Results.Ok(await service.CollectorConfigurationAsync(id, digest, ct)), ct))
            .AllowAnonymous().RequireRateLimiting("leituras-climatizacao");
        app.MapPost(CollectorPath + "/contato", (HttpRequest request, IHostEnvironment host, TonniDb db,
            ClimateSitradConnections service, Guid id, CancellationToken ct) =>
            CollectorAsync(request, host, db, async digest =>
            {
                await service.ReceiveCollectorContactAsync(id, digest, ct);
                return Results.NoContent();
            }, ct)).AllowAnonymous().RequireRateLimiting("leituras-climatizacao");
        app.MapPost(CollectorPath + "/sensores/{sensor:guid}/leituras", (HttpRequest request, IHostEnvironment host, TonniDb db,
            ClimateSitradConnections service, ClimateMonitoring monitoring, Guid id, Guid sensor, CancellationToken ct) =>
            CollectorAsync(request, host, db, async digest =>
            {
                const int limit = 4096;
                if (request.ContentLength > limit) return Results.Problem(statusCode: 413, title: "A leitura excede o tamanho permitido.");
                if (!request.HasJsonContentType()) return Results.Problem(statusCode: 415, title: "Envie a leitura em JSON.");
                if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
                    size.MaxRequestBodySize = limit;
                var input = await request.ReadFromJsonAsync<ClimateReadingInput>(ct)
                    ?? throw new InvalidData("Informe os dados da leitura.");
                return Results.Ok(await service.ReceiveAsync(id, sensor, digest, input, monitoring, ct));
            }, ct)).AllowAnonymous().RequireRateLimiting("leituras-climatizacao").Accepts<ClimateReadingInput>("application/json");
    }

    private static async Task<IResult> CollectorAsync(HttpRequest request, IHostEnvironment host, TonniDb db,
        Func<byte[], Task<IResult>> operation, CancellationToken ct)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!request.IsHttps && !(host.IsDevelopment() && request.HttpContext.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote)))
            return Results.Problem(statusCode: 400, title: "A conexão do coletor exige HTTPS.");
        var header = request.Headers.Authorization.ToString();
        if (header.Length != 71 || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || !header[7..].All(Uri.IsHexDigit))
            return Results.Problem(statusCode: 401, title: "Credencial do coletor inválida.");
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(header[7..]));
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            var response = await operation(digest);
            await transaction.CommitAsync(ct);
            return response;
        }
        catch (ClimateGatewayKeyRejected) { return Results.Problem(statusCode: 401, title: "Credencial do coletor inválida."); }
        catch (AccessDenied) { return Results.Problem(statusCode: 403, title: "Coletor sem acesso à filial."); }
        catch (MissingRecord) { return Results.Problem(statusCode: 404, title: "Sensor indisponível para esta conexão."); }
        catch (ConcurrentEdit error) { return Results.Problem(statusCode: 409, title: error.Message); }
        catch (Exception error) when (error is DbUpdateConcurrencyException or MySql.Data.MySqlClient.MySqlException { Number: 1205 or 1213 }
            || error is DbUpdateException { InnerException: MySql.Data.MySqlClient.MySqlException { Number: 1062 or 1205 or 1213 } })
        { return Results.Problem(statusCode: 409, title: "A leitura teve uma gravação simultânea. Reenvie a mesma operação."); }
        catch (InvalidData error) { return Results.Problem(statusCode: 400, title: error.Message); }
        catch (BadHttpRequestException error) when (error.StatusCode == 413) { return Results.Problem(statusCode: 413, title: "A leitura excede o tamanho permitido."); }
        catch (JsonException) { return Results.Problem(statusCode: 400, title: "Informe os dados da leitura em JSON válido."); }
        catch (ExternalUnavailable error) { return Results.Problem(statusCode: 503, title: error.Message); }
    }
}
