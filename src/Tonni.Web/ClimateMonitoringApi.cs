using System.Data;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class ClimateMonitoringApi
{
    private sealed record GatewayReading(Guid Operation, decimal? Temperature, DateTimeOffset? Measured, string? Hardware, string? Firmware, int? SignalDbm,
        bool? EquipmentRunning);
    private sealed record Acknowledgement(int Version, string? Note);
    private sealed record OrderRequest(int Version, Guid Assignee);
    private sealed record BoardKeyRequest(int Version);
    private sealed record DeviceState(bool? Active, int Version);

    internal static bool GatewayConfigured(IConfiguration config, Guid sensor) =>
        GatewayScope(config.GetSection($"Tonni:Monitoramento:Conexoes:{sensor:D}")) is not null;

    internal static void MapClimateMonitoringApi(this WebApplication app)
    {
        var sensors = app.MapGroup("/api/v1/sensores").RequireAuthorization();
        sensors.MapGet("", (ClimateMonitoring service, string? q, string? conexao, bool? inativos, int? page, CancellationToken ct) =>
            service.ListSensorsAsync(q, conexao, inativos ?? false, page ?? 1, ct));
        sensors.MapGet("/{sensor:guid}", (ClimateMonitoring service, Guid sensor, CancellationToken ct) => service.ReadSensorAsync(sensor, ct));
        sensors.MapGet("/{sensor:guid}/leituras", (ClimateMonitoring service, Guid sensor, DateTimeOffset? inicio, DateTimeOffset? fim,
            int? page, CancellationToken ct) => service.ReadingsAsync(sensor, inicio, fim, page ?? 1, ct));
        sensors.MapGet("/{sensor:guid}/regras", (ClimateMonitoring service, Guid sensor, CancellationToken ct) => service.RulesAsync(sensor, ct));
        sensors.MapPost("", async (ClimateMonitoring service, ClimateSensorInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveSensorAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/sensores/{id:D}", new { id });
        });
        sensors.MapPut("/{sensor:guid}", (ClimateMonitoring service, Guid sensor, ClimateSensorInput input, CancellationToken ct) =>
            service.SaveSensorAsync(sensor, input, ct));
        sensors.MapPost("/{sensor:guid}/situacao", async (ClimateMonitoring service, Guid sensor, DeviceState state, CancellationToken ct) =>
        {
            await service.SetSensorActiveAsync(sensor, state.Active ?? throw new InvalidData("Informe a situação do dispositivo."), state.Version, ct);
            return Results.NoContent();
        });
        sensors.MapPost("/{sensor:guid}/leituras", (ClimateMonitoring service, Guid sensor, ClimateReadingInput input, CancellationToken ct) =>
            service.RecordLocalAsync(sensor, input, ct));
        sensors.MapPost("/{sensor:guid}/regras", (ClimateMonitoring service, Guid sensor, ClimateAlarmRuleInput input, CancellationToken ct) =>
            service.SaveRuleAsync(null, input with { Sensor = sensor }, ct));
        sensors.MapPut("/{sensor:guid}/regras/{id:guid}", (ClimateMonitoring service, Guid sensor, Guid id, ClimateAlarmRuleInput input, CancellationToken ct) =>
            service.SaveRuleAsync(id, input with { Sensor = sensor }, ct));
        var boards = app.MapGroup("/api/v1/placas").RequireAuthorization();
        boards.MapGet("", (ClimateMonitoring service, string? q, string? modelo, Guid? cliente, int? pagina, int? tamanho, CancellationToken ct) =>
            service.ListBoardsAsync(q, modelo, cliente, pagina ?? 1, tamanho ?? 25, ct));
        boards.MapGet("/{id:guid}", (ClimateMonitoring service, Guid id, CancellationToken ct) => service.ReadBoardAsync(id, ct));
        boards.MapPost("", async (ClimateMonitoring service, ClimateBoardInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveBoardAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/placas/{id:D}", new { id });
        });
        boards.MapPut("/{id:guid}", (ClimateMonitoring service, Guid id, ClimateBoardInput input, CancellationToken ct) =>
            service.SaveBoardAsync(id, input, ct));
        boards.MapPost("/{id:guid}/situacao", async (ClimateMonitoring service, Guid id, DeviceState state, CancellationToken ct) =>
        {
            await service.SetBoardActiveAsync(id, state.Active ?? throw new InvalidData("Informe a situação do dispositivo."), state.Version, ct);
            return Results.NoContent();
        });
        boards.MapPost("/{id:guid}/credencial", async (ClimateMonitoring service, Guid id, BoardKeyRequest input,
            HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { chave = await service.ChangeBoardKeyAsync(id, input.Version, true, ct) });
        });
        boards.MapPost("/{id:guid}/credencial/revogar", async (ClimateMonitoring service, Guid id, BoardKeyRequest input, CancellationToken ct) =>
        {
            await service.ChangeBoardKeyAsync(id, input.Version, false, ct);
            return Results.NoContent();
        });
        var alarms = app.MapGroup("/api/v1/alarmes").RequireAuthorization();
        alarms.MapGet("", async (ClimateMonitoring service, Guid? sensor, DateTimeOffset? inicio, DateTimeOffset? fim, string? situacao, int? page, string? cenario,
            CancellationToken ct) =>
        {
            var result = await service.ListAlarmsAsync(sensor, inicio, fim, situacao, page ?? 1, ct, cenario);
            return new { rows = result.Rows.Select(Describe), result.More };
        });
        alarms.MapGet("/{id:guid}", async (ClimateMonitoring service, Guid id, CancellationToken ct) => Describe(await service.ReadAlarmAsync(id, ct)));
        alarms.MapPost("/{id:guid}/reconhecer", async (ClimateMonitoring service, Guid id, Acknowledgement input, CancellationToken ct) =>
        {
            await service.AcknowledgeAsync(id, input.Version, input.Note, ct);
            return Results.NoContent();
        });
        alarms.MapPost("/{id:guid}/ordem", (ClimateMonitoring service, Guid id, OrderRequest input, CancellationToken ct) =>
            service.OpenOrderAsync(id, input.Version, input.Assignee, ct));
        app.MapGet("/api/v1/ordens/{id:guid}/alarme-origem", async (ClimateMonitoring service, Guid id, CancellationToken ct) =>
            await service.AlarmSourceForOrderAsync(id, ct) is { } source ? Results.Ok(source) : Results.NotFound()).RequireAuthorization();
        app.MapPost("/api/v1/telemetria/{sensor:guid}/contato", ReceiveContactAsync).AllowAnonymous().RequireRateLimiting("leituras-climatizacao");
        app.MapPost("/api/v1/telemetria/{sensor:guid}", ReceiveAsync).AllowAnonymous().RequireRateLimiting("leituras-climatizacao")
            .Accepts<GatewayReading>("application/json").Produces<ClimateReadingReceipt>();
    }

    private static object Describe(ClimateAlarmRow row)
    {
        var alarm = row.Alarm;
        return new { alarm.Id, row.SensorId, row.Sensor, row.Room, alarm.RuleId, alarm.RuleName, alarm.RuleVersion, alarm.Direction,
            alarm.Minimum, alarm.Maximum, alarm.Temperature, alarm.Unit, alarm.Simulated, alarm.OutsideSince, alarm.Triggered,
            alarm.Ended, alarm.EndReason, alarm.Acknowledged, alarm.Note, orderId = row.MayOpenOrder ? alarm.OrderId : null,
            row.OrderNumber, alarm.AutomaticOrderDecision, alarm.OrderIssue, alarm.Scenario, alarm.ScenarioEvidence, alarm.OrderDiagnosis, alarm.Version };
    }

    private static (Guid Company, Guid Branch, Guid Actor, byte[] Hash)? GatewayScope(IConfiguration entry)
    {
        var hash = entry["ChaveSha256"];
        if (hash?.Length != 64 || !Guid.TryParse(entry["Empresa"], out var company) || !Guid.TryParse(entry["Filial"], out var branch)
            || !Guid.TryParse(entry["Responsavel"], out var actor) || !hash.All(Uri.IsHexDigit))
            return null;
        return (company, branch, actor, Convert.FromHexString(hash));
    }

    private static async Task<IResult> ReceiveAsync(HttpRequest request, Guid sensor, IConfiguration config, IHostEnvironment environment,
        TonniDb db, ClimateMonitoring service, CancellationToken ct)
    {
        if (!AllowsTelemetry(request, environment)) return RequireTelemetryHttps();
        if (ReadGatewayDigest(request) is not { } digest) return InvalidGatewayKey();
        var board = await service.FindBoardGatewayAsync(sensor, ct);
        var scope = board is null ? GatewayScope(config.GetSection($"Tonni:Monitoramento:Conexoes:{sensor:D}")) : null;
        if (board is not null ? !board.Accepts(digest)
            : scope is not { } configured || !CryptographicOperations.FixedTimeEquals(configured.Hash, digest))
            return InvalidGatewayKey();
        if (request.ContentLength is > 4096) return Results.Problem(statusCode: 413, title: "A leitura excede o tamanho permitido.");
        if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = 4096;
        if (!request.HasJsonContentType()) return Results.Problem(statusCode: 415, title: "Envie a leitura em JSON.");
        try
        {
            var input = await request.ReadFromJsonAsync<GatewayReading>(ct) ?? throw new InvalidData("Informe os dados da leitura.");
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            var company = board?.Company ?? scope!.Value.Company;
            var branch = board?.Branch ?? scope!.Value.Branch;
            var actor = board?.Owner ?? scope!.Value.Actor;
            var receipt = await service.ReceiveGatewayAsync(sensor, company, branch, actor, input.Hardware,
                new(input.Operation, input.Temperature, input.Measured, input.EquipmentRunning), ct, digest, board is not null, input.Firmware, input.SignalDbm);
            await transaction.CommitAsync(ct);
            return Results.Ok(receipt);
        }
        catch (BadHttpRequestException error) when (error.StatusCode == 413) { return Results.Problem(statusCode: 413, title: "A leitura excede o tamanho permitido."); }
        catch (JsonException) { return Results.Problem(statusCode: 400, title: "Informe os dados da leitura em JSON válido."); }
        catch (InvalidData error) { return Results.Problem(statusCode: 400, title: error.Message); }
        catch (ClimateGatewayKeyRejected) { return InvalidGatewayKey(); }
        catch (AccessDenied) { return Results.Problem(statusCode: 403, title: "A conexão não tem autorização para registrar leituras."); }
        catch (MissingRecord) { return Results.Problem(statusCode: 404, title: "Sensor indisponível para esta conexão."); }
        catch (ConcurrentEdit error) { return Results.Problem(statusCode: 409, title: error.Message); }
        catch (Exception error) when (error is DbUpdateConcurrencyException or MySqlException { Number: 1205 or 1213 }
            || error is DbUpdateException { InnerException: MySqlException { Number: 1062 or 1205 or 1213 } })
        { return Results.Problem(statusCode: 409, title: "O sensor recebeu um registro simultâneo. Reenvie a mesma operação."); }
    }

    private static async Task<IResult> ReceiveContactAsync(HttpRequest request, Guid sensor, IHostEnvironment environment,
        TonniDb db, ClimateMonitoring service, CancellationToken ct)
    {
        if (!AllowsTelemetry(request, environment)) return RequireTelemetryHttps();
        if (ReadGatewayDigest(request) is not { } digest) return InvalidGatewayKey();
        var board = await service.FindBoardGatewayAsync(sensor, ct);
        if (board?.Owner is not Guid owner || !board.Accepts(digest)) return InvalidGatewayKey();
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await service.ReceiveBoardContactAsync(sensor, board.Company, board.Branch, owner, digest, ct);
            await transaction.CommitAsync(ct);
            return Results.NoContent();
        }
        catch (ClimateGatewayKeyRejected) { return InvalidGatewayKey(); }
        catch (MissingRecord) { return InvalidGatewayKey(); }
        catch (AccessDenied) { return Results.Problem(statusCode: 403, title: "A conexão não tem autorização para registrar contato."); }
        catch (Exception error) when (error is DbUpdateConcurrencyException or MySqlException { Number: 1205 or 1213 })
        { return Results.Problem(statusCode: 409, title: "O dispositivo recebeu um registro simultâneo. Reenvie o contato."); }
    }

    private static bool AllowsTelemetry(HttpRequest request, IHostEnvironment environment) =>
        request.IsHttps || environment.IsDevelopment() && request.HttpContext.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote);

    private static IResult RequireTelemetryHttps() => Results.Problem(statusCode: 400, title: "A conexão de telemetria exige HTTPS.");

    private static byte[]? ReadGatewayDigest(HttpRequest request)
    {
        var header = request.Headers.Authorization;
        var authorization = header.Count == 1 ? header.ToString() : "";
        return authorization.Length is >= 39 and <= 263 && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? SHA256.HashData(Encoding.UTF8.GetBytes(authorization[7..]))
            : null;
    }

    private static IResult InvalidGatewayKey() => Results.Problem(statusCode: 401, title: "Credencial de conexão inválida");
}
