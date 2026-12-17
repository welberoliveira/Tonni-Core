using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.Caching.Memory;

namespace Tonni.Application;

public sealed record SessionMinutes(string Identifier, string Title, string Organization, string Link);

public sealed partial class PublicProcurement(HttpClient client, IMemoryCache cache)
{
    public const string SessionForm = "https://www2.comprasnet.gov.br/siasgnet-sp/consultarAta.do";
    public const string Portal = "https://www.portaldecompraspublicas.com.br/processos";
    private const string Unavailable = "Não foi possível confirmar a resposta da fonte. Tente novamente em alguns minutos.";

    public async Task<SessionMinutes?> FindSessionAsync(IReadOnlyList<string?> parts, CancellationToken ct)
    {
        if (parts.Count != 5 || parts.Any(value => value is not { Length: 8 } || !value.All(char.IsAsciiHexDigit)))
            throw new InvalidData("Preencha cinco partes de oito caracteres, de 0 a 9 e de A a F.");
        var id = string.Join(".",parts).ToUpperInvariant();
        if (cache.TryGetValue<SessionMinutes>("siasg:" + id, out var hit)) return hit;
        using var submit = new HttpRequestMessage(HttpMethod.Post,SessionForm + "?method=consultarAta")
        {
            Content = new FormUrlEncodedContent(id.Split('.').Select((part,index) =>
                new KeyValuePair<string,string>("hashParte" + (index+1),part)))
        };
        using var reply = await ReadHtmlAsync(submit,ct);
        if (Text(reply.Body).Contains("Não foi encontrada nenhuma ata com a identificação informada.",StringComparison.OrdinalIgnoreCase))
            return null;

        // A resposta inclui uma ação JavaScript. Extraímos só o código numérico e montamos a URL oficial.
        var codes = reply.QuerySelectorAll("script").SelectMany(script => SessionCode().Matches(script.TextContent))
            .Select(match=>match.Groups[1].Value).Distinct().ToArray();
        if (codes.Length != 1 || !long.TryParse(codes[0],NumberStyles.None,CultureInfo.InvariantCulture,out var code) || code < 1)
            throw new ExternalUnavailable(Unavailable);
        var link = SessionForm + "?method=visualizarAta&codigoAta=" + code.ToString(CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Get,link);
        using var minutes = await ReadHtmlAsync(request,ct);
        if (!id.Equals(Text(minutes.QuerySelector("#hash")),StringComparison.OrdinalIgnoreCase))
            throw new ExternalUnavailable("A identificação da ata devolvida pelo SIASGnet não confere. Consulte a fonte novamente.");
        var title = Text(minutes.QuerySelector("title"));
        var org = Text(minutes.QuerySelector("#cabecalho"));
        var row = new SessionMinutes(id,title.Length is > 0 and < 180 ? title : "Ata da sessão pública",
            org.Length > 280 ? org[..280] + "…" : org,link);
        cache.Set("siasg:"+id,row,TimeSpan.FromMinutes(2));
        return row;
    }

    [GeneratedRegex(@"[?&]method=visualizarAta&codigoAta=([0-9]{1,18})[""']", RegexOptions.NonBacktracking)]
    private static partial Regex SessionCode();

    // O analisador não executa scripts, não carrega subrecursos nem reaproveita HTML na página.
    private async Task<IDocument> ReadHtmlAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Accept.ParseAdd("text/html");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            using var response = await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > 3_000_000 ||
                !string.Equals(response.Content.Headers.ContentType?.MediaType,"text/html",StringComparison.OrdinalIgnoreCase))
                throw new ExternalUnavailable(Unavailable);
            await response.Content.LoadIntoBufferAsync(3_000_000,timeout.Token);
            var html = await response.Content.ReadAsStringAsync(timeout.Token);
            return await new HtmlParser().ParseDocumentAsync(html,timeout.Token);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidOperationException ||
            error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new ExternalUnavailable(Unavailable);
        }
    }

    private static string Text(IElement? element) =>
        string.Join(" ",(element?.TextContent ?? "").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
}
