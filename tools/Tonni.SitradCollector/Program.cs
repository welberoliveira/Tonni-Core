using System.Text.Json;
using Tonni.SitradCollector;

if (args is not ([] or ["--once"]))
{
    Console.Error.WriteLine("Use --once para executar uma consulta.");
    return 2;
}
var once = args.Length == 1;
var rawId = Environment.GetEnvironmentVariable("TONNI_SITRAD_CONEXAO");
var key = Environment.GetEnvironmentVariable("TONNI_SITRAD_CHAVE");
if (!Guid.TryParse(rawId, out var connection) || connection == Guid.Empty || key is not { Length: 64 } || !key.All(Uri.IsHexDigit))
{
    Console.Error.WriteLine("Configure TONNI_SITRAD_CONEXAO e TONNI_SITRAD_CHAVE.");
    return 2;
}
Uri tonni;
Uri source;
try
{
    tonni = SitradCollector.HttpsBase(Environment.GetEnvironmentVariable("TONNI_SITRAD_TONNI_URL"), "/climatizacao");
    source = SitradCollector.HttpsBase(Environment.GetEnvironmentVariable("TONNI_SITRAD_FONTE"), "/api/v1");
}
catch (InvalidOperationException error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}

using var stopping = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    stopping.Cancel();
};
using var http = SitradCollector.CreateHttpClient();
var collector = new SitradCollector(http, tonni, connection, key, source, SitradCollector.CreateHttpClient);
try
{
    do
    {
        try
        {
            using var cycle = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
            cycle.CancelAfter(TimeSpan.FromMinutes(3));
            var result = await collector.CollectAsync(DateTimeOffset.UtcNow, cycle.Token);
            Console.WriteLine($"Leituras aceitas: {result.Registered:N0}. Pontos sem resposta: {result.Unavailable:N0}.");
            if (once) return result.Unavailable == 0 ? 0 : 1;
        }
        catch (Exception error) when (!stopping.IsCancellationRequested
            && error is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException or IOException)
        {
            Console.Error.WriteLine(error is InvalidOperationException ? error.Message : "Consulta indisponível. Confira a conexão do coletor.");
            if (once) return 1;
        }
        await Task.Delay(TimeSpan.FromMinutes(1), stopping.Token);
    }
    while (!stopping.IsCancellationRequested);
}
catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
return 0;
