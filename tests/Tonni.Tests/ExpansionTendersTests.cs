using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed class ExpansionTendersTests
{
    [Fact]
    public async Task ExpansionTenderMergesSourcesBeforeFilteringByMunicipalSphere()
    {
        using var handler = new TenderSources();
        using var client = new HttpClient(handler);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var tenders = new ExpansionTenders(client,cache);
        var day = new DateOnly(2026,12,10);
        var found = await tenders.SearchAsync(new(day,day,6,"MG","M","manutencao",1),CancellationToken.None);

        Assert.False(found.Partial);
        var item = Assert.Single(found.Rows);
        Assert.Equal("PNCP · Compras.gov.br",item.Sources);
        Assert.Equal("M",item.Sphere);
        Assert.Equal("Município de Teste",item.Organization);
        Assert.Equal("2026-12-21T12:00:00Z",item.Closing);
        Assert.Equal("https://pncp.gov.br/app/editais/00000000000191/2026/1",item.Link);
    }

    [Fact]
    public async Task ExpansionTenderSignalsWhenOneSourceIsUnavailable()
    {
        using var client = new HttpClient(new TenderSources { ComprasUnavailable = true });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var day = new DateOnly(2026,12,10);
        var found = await new ExpansionTenders(client,cache).SearchAsync(new(day,day,6,null,null,null,1),CancellationToken.None);

        Assert.True(found.Partial);
        Assert.False(found.Stale);
        Assert.Equal("PNCP",Assert.Single(found.Rows).Sources);
    }

    [Fact]
    public async Task ExpansionTenderDetailUsesPublicConsultationAndKeepsActiveDocuments()
    {
        using var client = new HttpClient(new TenderSources());
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var detail = await new ExpansionTenders(client,cache).DetailAsync("00000000000191",2026,1,CancellationToken.None);

        Assert.Equal("Manutenção",detail.Title);
        Assert.False(detail.Partial);
        Assert.Empty(detail.Items);
        var file = Assert.Single(detail.Documents);
        Assert.Equal("Edital",file.Title);
        Assert.Equal("https://pncp.gov.br/api/pncp/v1/orgaos/00000000000191/compras/2026/1/arquivos/4",file.Link);
    }

    [Fact]
    public async Task ExpansionTenderAcceptsAlphaNumericTaxIdsInSearchAndDetail()
    {
        using var client = new HttpClient(new TenderSources { TaxId = "A0B00123456789" });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var tenders = new ExpansionTenders(client,cache);
        var day = new DateOnly(2026,12,10);
        var found = await tenders.SearchAsync(new(day,day,6,null,null,null,1),CancellationToken.None);

        var item = Assert.Single(found.Rows);
        Assert.Equal("https://pncp.gov.br/app/editais/A0B00123456789/2026/1",item.Link);
        var detail = await tenders.DetailAsync("a0b00123456789",2026,1,CancellationToken.None);
        Assert.Equal(item.Link,detail.Link);
        await Assert.ThrowsAsync<MissingRecord>(() => tenders.DetailAsync("A0B0012345678X",2026,1,CancellationToken.None));
    }

    [Theory]
    [InlineData(TenderKind.PriceRecord, "atas", "cnpj")]
    [InlineData(TenderKind.Contract, "contratos", "cnpjOrgao")]
    public async Task ExpansionTenderSearchesOfficialPublications(TenderKind kind, string route, string taxParameter)
    {
        using var handler = new TenderSources();
        using var client = new HttpClient(handler);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var tenders = new ExpansionTenders(client,cache);
        var day = new DateOnly(2026,6,1);

        var result = await tenders.SearchAsync(new(day,day,0,null,null,"manutencao",2,kind,"00000000000191"),CancellationToken.None);

        Assert.Equal("/api/consulta/v1/" + route, handler.LastRequest?.AbsolutePath);
        Assert.Contains("&" + taxParameter + "=00000000000191", handler.LastRequest?.Query);
        Assert.Contains("pagina=2", handler.LastRequest?.Query);
        Assert.Equal(3,result.Pages);
        Assert.False(result.Partial);
        var item = Assert.Single(result.Rows);
        Assert.Equal("Órgão de teste",item.Organization);
        var publication = Assert.IsType<TenderPublication>(item.Publication);
        Assert.Equal("2026-06-01",publication.ValidFrom);
        Assert.Equal(7,Assert.IsType<TenderPurchase>(publication.Purchase).Sequence);
        if (kind == TenderKind.PriceRecord)
        {
            Assert.Equal("Cancelada",publication.Status);
            Assert.Equal("https://pncp.gov.br/api/pncp/v1/orgaos/00000000000191/compras/2026/7/atas/2", item.Link);
        }
        else
        {
            Assert.Equal(5492.30m,publication.Total);
            Assert.Equal("https://pncp.gov.br/app/contratos/00000000000191/2026/4", item.Link);
        }
    }

    [Fact]
    public async Task ExpansionTenderCombinesPageFiltersAndKeepsSourceStatusSeparateFromClosingTime()
    {
        using var client = new HttpClient(new TenderSources { Advanced = true });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var tenders = new ExpansionTenders(client, cache, new TenderClock());
        var date = new DateOnly(2026,12,14);
        var filters = new TenderNoticeFilters("manutencao","17/26","prefeitura","sao jose","divulgada","encerrado","prazo");
        var query = new TenderQuery(date.AddDays(-3),date,6,null,"M","licitacao",1,Notices:filters);
        var item = Assert.Single((await tenders.SearchAsync(query,CancellationToken.None)).Rows);
        Assert.Equal("A",item.Id);
        Assert.Equal("Divulgada",item.Status);
        Assert.Equal("17/26",item.Process);
        Assert.Empty((await tenders.SearchAsync(query with { Notices=filters with { Status="Suspensa" } },CancellationToken.None)).Rows);
        Assert.Empty((await tenders.SearchAsync(query with { Notices=filters with { Municipality="Outra" } },CancellationToken.None)).Rows);
        var open = query with { Sphere=null, Text=null, Notices=new(Deadline:"vigente") };
        Assert.Equal("B",Assert.Single((await tenders.SearchAsync(open,CancellationToken.None)).Rows).Id);
    }

    [Fact]
    public async Task ExpansionTenderOrdersTheCurrentPageAndRejectsUnknownCriteria()
    {
        using var client = new HttpClient(new TenderSources { Advanced = true });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var tenders = new ExpansionTenders(client, cache);
        var date = new DateOnly(2026,12,14);
        var query = new TenderQuery(date.AddDays(-3),date,6,null,null,null,1);
        async Task<string> Results(string order) => string.Concat((await tenders.SearchAsync(
            query with { Notices=new(Order:order) }, CancellationToken.None)).Rows.Select(item=>item.Id));
        Assert.Equal("BAC",await Results("recente"));
        Assert.Equal("ABC",await Results("antiga"));
        Assert.Equal("ABC",await Results("prazo"));
        Assert.Equal("BCA",await Results("orgao"));
        await Assert.ThrowsAsync<InvalidData>(() => Results("desconhecida"));
        await Assert.ThrowsAsync<InvalidData>(() => tenders.SearchAsync(query with { Notices=new(Deadline:"outro") },CancellationToken.None));
        await Assert.ThrowsAsync<InvalidData>(() => tenders.SearchAsync(query with { Notices=new(Object:new string('a',251)) },CancellationToken.None));
    }

    private sealed class TenderClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026,12,14,15,0,0,TimeSpan.Zero);
    }

    private sealed class TenderSources : HttpMessageHandler
    {
        public bool Advanced { get; init; }
        public bool ComprasUnavailable { get; init; }
        public string TaxId { get; init; } = "00000000000191";
        public Uri? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            LastRequest = request.RequestUri;
            if (path == "/api/consulta/v1/atas")
                return Response("""
                    {"data":[{"numeroControlePNCPAta":"00000000000191-1-000007/2026-000002","numeroControlePNCPCompra":"00000000000191-1-000007/2026",
                    "numeroAtaRegistroPreco":"2","anoAta":2026,"cancelado":true,"objetoContratacao":"Manutenção","nomeOrgao":"Órgão de teste",
                    "cnpjOrgao":"00000000000191","vigenciaInicio":"2026-06-01","vigenciaFim":"2027-06-01"}],"totalPaginas":3}
                    """);
            if (path == "/api/consulta/v1/contratos")
                return Response("""
                    {"data":[{"numeroControlePNCP":"00000000000191-2-000004/2026","numeroControlePncpCompra":"00000000000191-1-000007/2026",
                    "numeroContratoEmpenho":"4","anoContrato":2026,"sequencialContrato":4,"objetoContrato":"Manutenção",
                    "orgaoEntidade":{"cnpj":"00000000000191","razaoSocial":"Órgão de teste"},"valorGlobal":5492.30,
                    "dataVigenciaInicio":"2026-06-01","dataVigenciaFim":"2027-06-01"}],"totalPaginas":3}
                    """);
            if (path.StartsWith("/api/consulta/v1/orgaos/",StringComparison.Ordinal))
                return Response("""{"objetoCompra":"Manutenção","orgaoEntidade":{"razaoSocial":"Município de Teste"}}""");
            if (path.EndsWith("/itens",StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            if (path.EndsWith("/arquivos",StringComparison.Ordinal))
                return Response("""
                    [{"tipoDocumentoNome":"Edital","statusAtivo":true,"uri":"https://pncp.gov.br/api/pncp/v1/orgaos/00000000000191/compras/2026/1/arquivos/4"},
                    {"statusAtivo":false,"titulo":"Arquivo excluído","uri":"https://pncp.gov.br/arquivo-excluido"}]
                    """);
            if (path.StartsWith("/api/pncp/v1/orgaos/",StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.MovedPermanently));
            var pncp = request.RequestUri?.Host == "pncp.gov.br";
            if (Advanced) return Response(pncp ? """
                {"data":[
                {"numeroControlePNCP":"C","objetoCompra":"Atendimento","orgaoEntidade":{"razaoSocial":"Município"},"dataEncerramentoProposta":"inválido"},
                {"numeroControlePNCP":"B","objetoCompra":"Obra","orgaoEntidade":{"razaoSocial":"Câmara"},"dataPublicacaoPncp":"2026-12-13T11:30:00-03:00","dataEncerramentoProposta":"2026-12-14T15:00:01Z"},
                {"numeroControlePNCP":"A","objetoCompra":"Licitação para manutenção","processo":"17/26","situacaoCompraNome":"Divulgada",
                  "dataPublicacaoPncp":"2026-12-13T14:00:00Z","dataEncerramentoProposta":"2026-12-14T12:00:00"}],"totalPaginas":2}
                """ : """
                {"resultado":[{"numeroControlePNCP":"A","objetoCompra":"Licitação para manutenção","orgaoEntidadeEsferaId":"M",
                  "orgaoEntidadeRazaoSocial":"Prefeitura","unidadeOrgaoMunicipioNome":"São José"}],"totalPaginas":1}
                """);
            if (!pncp && ComprasUnavailable) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            var response = pncp ? """
                {"data":[{"numeroControlePNCP":"00000000000191-1-000001/2026","objetoCompra":"Manutenção"}],"totalPaginas":1}
                """ : """
                {"resultado":[{"numeroControlePNCP":"00000000000191-1-000001/2026","objetoCompra":"Manutenção",
                "orgaoEntidadeCnpj":"00000000000191","orgaoEntidadeEsferaId":"M","orgaoEntidadeRazaoSocial":"Município de Teste",
                "anoCompraPncp":2026,"sequencialCompraPncp":1,"dataEncerramentoPropostaPncp":"2026-12-21T12:00:00Z"}],"totalPaginas":1}
                """;
            return Response(response.Replace("00000000000191",TaxId,StringComparison.Ordinal));
        }

        private static Task<HttpResponseMessage> Response(string json)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(json,Encoding.UTF8,"application/json") });
    }
}
