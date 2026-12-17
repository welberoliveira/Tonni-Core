using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Tonni.Modules;
using Tonni.SitradCollector;
using Xunit;
using Collector = Tonni.SitradCollector.SitradCollector;

namespace Tonni.Tests;

public sealed class SitradCollectorTests
{
    [Fact]
    public async Task ReadsOnlyTheAuthorizedInstrumentAndReplaysTheSameLatestMeasurementWithTheSameOperation()
    {
        var connection = Guid.NewGuid();
        var sensor = Guid.NewGuid();
        var tonniBase = Collector.HttpsBase("https://tonni.example/climatizacao/", "/climatizacao");
        var source = Collector.HttpsBase("https://sitrad.example:8002/api/v1/", "/api/v1");
        var instant = DateTimeOffset.Parse("2026-11-25T11:13:15Z");
        var config = new SitradCollectorConfiguration(source.AbsoluteUri, "leitor", "credencial-ficticia", null,
            [new(sensor, 7, "T1", "°C", 5)]);
        var accepted = new List<JsonElement>();
        var contacts = 0;
        using var tonni = new HttpClient(new Stub(async (request, ct) =>
        {
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("chave-de-teste", request.Headers.Authorization?.Parameter);
            Assert.Equal("tonni.example", request.RequestUri?.Host);
            if (request.Method == HttpMethod.Get)
            {
                Assert.EndsWith($"/{connection:D}/configuracao", request.RequestUri!.AbsolutePath);
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(config) };
            }
            if (request.RequestUri!.AbsolutePath.EndsWith($"/{connection:D}/contato", StringComparison.Ordinal))
            {
                contacts++;
                Assert.Null(request.Content);
                return new(HttpStatusCode.NoContent);
            }
            Assert.EndsWith($"/{connection:D}/sensores/{sensor:D}/leituras", request.RequestUri!.AbsolutePath);
            accepted.Add(await request.Content!.ReadFromJsonAsync<JsonElement>(ct));
            return new(HttpStatusCode.OK);
        }));
        var pulls = 0;
        HttpClient Vendor(string? pin) => new(new Stub((request, _) =>
        {
            Assert.Null(pin);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            Assert.Equal(source.Host, request.RequestUri?.Host);
            Assert.Equal("/api/v1/instruments/7/values?codes=T1", request.RequestUri?.PathAndQuery);
            pulls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""
                {"results":[{"code":"T1","values":[
                    {"date":"2026-11-25T08:12:52.382-03:00","value":77.0,"isFailPayload":false,"measurementUnityId":2},
                    {"date":"2026-11-25T08:13:00-03:00","value":99.0,"isFailPayload":true,"measurementUnityId":2},
                    {"date":"2026-11-25T08:11:01-03:00","value":14.0,"isFailPayload":false,"measurementUnityId":1}
                ]}]}
                """, System.Text.Encoding.UTF8, "application/json") });
        }));
        var runner = new Collector(tonni, tonniBase, connection, "chave-de-teste", source, Vendor);
        Assert.Equal(new CollectorResult(1, 0), await runner.CollectAsync(instant, default));
        Assert.Equal(new CollectorResult(0, 0), await runner.CollectAsync(instant.AddMinutes(1), default));
        Assert.Equal(new CollectorResult(1, 0), await runner.CollectAsync(instant.AddMinutes(5), default));
        Assert.Equal(2, pulls);
        Assert.Equal(2, contacts);
        Assert.Equal(25m, accepted[0].GetProperty("temperature").GetDecimal());
        Assert.Equal(DateTimeOffset.Parse("2026-11-25T11:12:52Z"), accepted[0].GetProperty("measured").GetDateTimeOffset());
        Assert.Equal(accepted[0].GetProperty("operation").GetGuid(), accepted[1].GetProperty("operation").GetGuid());

        config = config with { Server = "https://outro-servidor.example/api/v1/" };
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.CollectAsync(instant.AddMinutes(10), default));
        Assert.Equal(2, pulls);
    }

    private sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request, cancellationToken);
    }
}
