using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed class ExpansionProcurementTests
{
    private const string Sample = "12345678.12345678.12345678.12345678.ABCDEF01";
    private const string Found = """<script>window.open("/siasgnet-sp/consultarAta.do;jsessionid=sample?method=visualizarAta&codigoAta=185","_blank")</script>""";
    private const string One = "<p>1<!-- --> registro</p>";
    private const string Exclusive = "<button role='tab' aria-selected='true'>Exclusivo ME</button>";
    private const string Low = "<button role='tab' aria-selected='true'>Baixa concorrência</button>";
    private const string Card = """
        <div data-slot="card"><p>Nº do Processo:<!-- --> <span>101/2026</span></p>
        <span data-slot="badge"><span>Recebendo propostas</span></span><p>Material &amp; equipamentos</p>
        <span data-slot="badge">Exclusivo ME</span><span data-slot="badge">Benefício Local</span>
        <div><p>Abertura das Propostas<!-- -->: <span>11/12/2026 às 13:00</span></p>
        <p>Modalidade: <span>Pregão</span></p><p>Comprador: <span>Município de Teste</span></p></div>
        <a href="/processos/mg/orgao-33/pe-101-2026-11">Acessar processo</a></div>
        """;

    private sealed class Source(params string[] replies) : HttpMessageHandler
    {
        public List<Uri> Links { get; } = [];
        public string? Posted { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Links.Add(request.RequestUri!);
            if(request.Method==HttpMethod.Post) Posted=await request.Content!.ReadAsStringAsync(ct);
            var next=replies[Links.Count-1];
            return new HttpResponseMessage(next=="503" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
                { Content=new StringContent(next,Encoding.UTF8,next.StartsWith('[')?"application/json":"text/html") };
        }
    }

    private sealed class Fixture(params string[] replies) : IDisposable
    {
        private readonly MemoryCache cache=new(new MemoryCacheOptions());
        public Source Server { get; }=new(replies);
        private HttpClient? client;
        public PublicProcurement App => new(client??=new HttpClient(Server),cache);
        public void Dispose(){client?.Dispose(); Server.Dispose();cache.Dispose();}
    }

    [Fact]
    public async Task ExpansionProcurementConfirmsTheReturnedIdentifierAndUsesOnlyOfficialAddress()
    {
        using var f=new Fixture(Found,"<title>Ata oficial</title><div id='hash'>"+Sample+"</div><div id='cabecalho'>Município de Teste</div>");
        var result=await f.App.FindSessionAsync(Sample.ToLowerInvariant().Split('.'),default);
        Assert.Equal(Sample,result!.Identifier);
        Assert.Equal("Município de Teste",result.Organization);
        Assert.Equal("Ata oficial",result.Title);
        Assert.Equal(PublicProcurement.SessionForm+"?method=visualizarAta&codigoAta=185",result.Link);
        Assert.Equal(result,await f.App.FindSessionAsync(Sample.Split('.'),default));
        Assert.Equal(2,f.Server.Links.Count);
        Assert.Equal(result.Link,f.Server.Links[1].AbsoluteUri);
        Assert.Equal("hashParte1=12345678&hashParte2=12345678&hashParte3=12345678&hashParte4=12345678&hashParte5=ABCDEF01",f.Server.Posted);
    }

    [Fact]
    public async Task ExpansionProcurementRequiresAllFiveHexadecimalPartsBeforeSubmitting()
    {
        using var f=new Fixture();
        foreach(var input in new[]{Sample[1..], Sample+"A", Sample.Replace("AB","ZX"), Sample+"."+Sample,Sample[..35]})
            await Assert.ThrowsAsync<InvalidData>(()=>f.App.FindSessionAsync(input.Split('.'),default));
        Assert.Empty(f.Server.Links);
    }

    [Fact]
    public async Task ExpansionProcurementDistinguishesMissingSessionFromUnavailabilityAndMismatch()
    {
        using var f=new Fixture("503","<p>Não foi encontrada nenhuma ata com a identificação informada.</p>",
            "<body>Indisponível</body>",Found,"<div id='hash'>00000000</div>");
        var parts=Sample.Split('.');
        await Assert.ThrowsAsync<ExternalUnavailable>(()=>f.App.FindSessionAsync(parts,default));
        Assert.Null(await f.App.FindSessionAsync(parts,default));
        await Assert.ThrowsAsync<ExternalUnavailable>(()=>f.App.FindSessionAsync(parts,default));
        await Assert.ThrowsAsync<ExternalUnavailable>(()=>f.App.FindSessionAsync(parts,default));
        Assert.Equal(5,f.Server.Links.Count);
    }

    [Fact]
    public async Task ExpansionProcurementCombinesFiltersAndBindsTheCityToTheSelectedState()
    {
        using var f=new Fixture("""[{"value":"100131067","label":"Belo Horizonte"}]""",
            Exclusive+One+"<span data-slot='select-value'>Mais antigos</span>"+Card);
        var q=new OpportunityQuery("me",1,"A & B","101/2026","Órgão","MG","100131067","antigos");
        var page=await f.App.SearchOpportunitiesAsync(q,default);
        Assert.Equal(page,await f.App.SearchOpportunitiesAsync(q,default));
        Assert.Equal(2,f.Server.Links.Count);
        Assert.Equal("https://www.portaldecompraspublicas.com.br/api/municipios/100131",f.Server.Links[0].AbsoluteUri);
        Assert.Equal(PublicProcurement.Portal+"?filtroEspecial=5&pagina=1&objeto=A%20%26%20B&processo=101%2F2026&orgao=%C3%93rg%C3%A3o&filtroOrdenacao=4&uf=100131&municipio=100131067",page.Link);
        var row=Assert.Single(page.Items);
        Assert.True(row.Exclusive && row.LocalBenefit);
        Assert.Equal("Material & equipamentos",row.Summary);
        Assert.Equal("101/2026",row.Number);
        Assert.Equal("Recebendo propostas",row.Status);
        Assert.Equal("11/12/2026 às 13:00",row.Opening);
        Assert.Equal("Pregão",row.Modality);
        Assert.Equal("Município de Teste",row.Buyer);
        Assert.Equal("MG",row.State);
        Assert.Equal(PublicProcurement.Portal+"/mg/orgao-33/pe-101-2026-11",row.Link);
        await Assert.ThrowsAsync<InvalidData>(()=>f.App.SearchOpportunitiesAsync(q with { City="100131999" },default));
        Assert.Equal(2,f.Server.Links.Count);
    }

    [Fact]
    public async Task ExpansionProcurementKeepsThePortalClassificationAcrossPagesAndOverlappingBenefits()
    {
        using var f=new Fixture(Low+"<p>13 registros</p><button aria-current='page'>2</button>"+Card,
            Low+One+Card.Replace("Exclusivo ME","Sem tratamento"));
        var last=await f.App.SearchOpportunitiesAsync(new("baixa",2),default);
        Assert.Equal(13,last.Total);
        Assert.Equal(2,last.Pages);
        Assert.True(Assert.Single(last.Items).Exclusive);
        Assert.EndsWith("filtroEspecial=4&pagina=2",last.Link);
        Assert.False(Assert.Single((await f.App.SearchOpportunitiesAsync(new("baixa"),default)).Items).Exclusive);
    }

    [Fact]
    public async Task ExpansionProcurementRejectsWrongClassificationIncompletePagesAndUntrustedLinks()
    {
        foreach(var page in new[]{Low+One+Card, Exclusive+One+Card.Replace("Exclusivo ME","Sem indicação"),
            Exclusive+"<p>2 registros</p>"+Card,Exclusive+One+Card.Replace("/processos/mg","//example.com/mg"),
            Exclusive+One+Card.Replace("orgao-33",".."),Exclusive+One+Card.Replace("Comprador","Outra informação"),
            Exclusive+"<p>0 registros</p>","503"})
        {
            using var f=new Fixture(page);
            await Assert.ThrowsAsync<ExternalUnavailable>(()=>f.App.SearchOpportunitiesAsync(new("me"),default));
        }
    }

    [Fact]
    public async Task ExpansionProcurementEmptyResultsMustBeConfirmedAndInvalidQueriesDoNotReachSource()
    {
        using var f=new Fixture(Low+"<p>0 registros</p><h2>Não encontramos processos para a sua busca.</h2>");
        foreach(var q in new OpportunityQuery[]{new("invalida"),new("me",0),new("me",10001),new("me",Organization:new string('a',101)),
            new("me",Process:new string('a',26)),new("me",Object:new string('a',252)),new("me",Order:"avulso"),
            new("me",State:"../"),new("me",City:"100131067"),new("me",State:"SP",City:"100131067")})
            await Assert.ThrowsAsync<InvalidData>(()=>f.App.SearchOpportunitiesAsync(q,default));
        Assert.Empty(f.Server.Links);
        var page=await f.App.SearchOpportunitiesAsync(new("baixa"),default);
        Assert.Empty(page.Items);
        Assert.Equal(0,page.Total);
    }

    [Fact]
    public async Task ExpansionProcurementStopsOnMismatchedMunicipalCatalogAndAllowsRetry()
    {
        using var f=new Fixture("""[{"value":"100135010","label":"Outra UF"}]""","""[{"value":"100131067","label":"Belo Horizonte"}]""");
        await Assert.ThrowsAsync<ExternalUnavailable>(()=>f.App.CitiesAsync("MG",default));
        Assert.Equal("Belo Horizonte",Assert.Single(await f.App.CitiesAsync("MG",default)).Label);
    }
}
