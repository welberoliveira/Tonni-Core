using System.Text.Json;
using System.Text.Json.Serialization;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Worker;

internal static class SecuritySubscriptionCommand
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private sealed record Command(string? Action, Guid Company, SecuritySubscriptionConfiguration? Terms,
        Guid? RequestId, SecuritySubscriptionDecision? Decision);

    internal static async Task RunAsync(CancellationToken ct)
    {
        var file = new FileInfo(Need("TONNI_SECURITY_PLAN_INPUT"));
        if (file.Length > 65_536) throw new InvalidOperationException("O arquivo de instrução deve ter até 64 KB.");
        await using var input = file.OpenRead();
        var request = await JsonSerializer.DeserializeAsync<Command>(input, Json, ct);
        if (request is null || request.Company == Guid.Empty) throw new InvalidOperationException("Informe a empresa de Segurança Eletrônica.");
        await using var db = LocalBootstrap.Connect(Need("TONNI_SECURITY_PLAN_DATABASE"), Products.Find("seguranca")!);
        var service = new SecuritySubscriptionAdministration(db);
        object response = request.Action switch
        {
            "configurar" when request.Terms is { } terms =>
                new { version = await service.ConfigureAsync(request.Company, terms, Need("TONNI_SECURITY_PLAN_OPERATOR"), ct) },
            "consultar" => await service.RequestsAsync(request.Company, ct),
            "revisar" when request.RequestId is Guid id && request.Decision is { } decision =>
                await service.ReviewAsync(request.Company, id, decision, Need("TONNI_SECURITY_PLAN_OPERATOR"), ct),
            _ => throw new InvalidOperationException("Confira a ação solicitada e seus campos.")
        };
        Console.WriteLine(JsonSerializer.Serialize(response, Json));
    }

    private static string Need(string name) => Environment.GetEnvironmentVariable(name) is { } value && !string.IsNullOrWhiteSpace(value)
        ? value : throw new InvalidOperationException($"Configure {name}.");
}
