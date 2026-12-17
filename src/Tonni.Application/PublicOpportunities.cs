using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Microsoft.Extensions.Caching.Memory;

namespace Tonni.Application;

public sealed record OpportunityQuery(string Group, int Page=1, string? Object=null, string? Process=null,
    string? Organization=null, string? State=null, string? City=null, string? Order=null);
public sealed record PortalCity(string Value, string Label);
public sealed record PublicOpportunity(string Number, string Status, string Summary, string Opening, string Modality,
    string Buyer, string State, string Link, bool Exclusive, bool LocalBenefit);
public sealed record OpportunityPage(IReadOnlyList<PublicOpportunity> Items, int Total, int Pages, string Link, DateTimeOffset CheckedAt);

public sealed partial class PublicProcurement
{
    private const string PortalRoot = "https://www.portaldecompraspublicas.com.br";
    public static IReadOnlyDictionary<string,int> States { get; } = new Dictionary<string,int>
    {
        ["AC"]=12,["AL"]=27,["AM"]=13,["AP"]=16,["BA"]=29,["CE"]=23,["DF"]=53,["ES"]=32,
        ["GO"]=52,["MA"]=21,["MG"]=31,["MS"]=50,["MT"]=51,["PA"]=15,["PB"]=25,["PE"]=26,
        ["PI"]=22,["PR"]=41,["RJ"]=33,["RN"]=24,["RO"]=11,["RR"]=14,["RS"]=43,["SC"]=42,
        ["SE"]=28,["SP"]=35,["TO"]=17
    };
    public static IReadOnlyDictionary<string,string> Filters { get; } = new Dictionary<string,string>
    {
        ["me"]="Exclusivo ME",["baixa"]="Baixa concorrência",["recebendo"]="Recebendo propostas",
        ["todos"]="Todos",["proximos"]="Próximos dias",["ultimos"]="Últimos 30 dias"
    };

    private static string StateCode(string state) => States.TryGetValue(state,out var code)
        ? "1001" + code : throw new InvalidData("Selecione uma UF da lista.");

    public async Task<PortalCity[]> CitiesAsync(string state,CancellationToken ct)
    {
        var code=StateCode(state);
        if(cache.TryGetValue<PortalCity[]>("cidades:"+code,out var cities)) return cities!;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(18));
        try
        {
            using var response=await client.GetAsync(PortalRoot+"/api/municipios/"+code,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(response.StatusCode!=HttpStatusCode.OK || response.Content.Headers.ContentLength>350_000)
                throw new ExternalUnavailable(Unavailable);
            await response.Content.LoadIntoBufferAsync(350_000,timeout.Token);
            await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
            var result=await JsonSerializer.DeserializeAsync<PortalCity[]>(stream,JsonSerializerOptions.Web,timeout.Token);
            if(result is not { Length: >0 and <= 1500 } || result.Any(row=>row is null || string.IsNullOrWhiteSpace(row.Label)
                || row.Label.Length>120 || row.Value is not { Length:9 } || !row.Value.StartsWith(code,StringComparison.Ordinal)
                || !row.Value.All(char.IsAsciiDigit)) || result.Select(city=>city.Value).Distinct().Count()!=result.Length)
                throw new ExternalUnavailable(Unavailable);
            cache.Set("cidades:"+code,result,TimeSpan.FromHours(8));
            return result;
        }
        catch(Exception ex) when (ex is HttpRequestException or IOException or JsonException ||
                                  ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new ExternalUnavailable(Unavailable);
        }
    }

    public async Task<OpportunityPage> SearchOpportunitiesAsync(OpportunityQuery query,CancellationToken ct)
    {
        if(!Filters.ContainsKey(query.Group) || query.Page is <1 or > 10000 || query.Object?.Length>251 ||
            query.Process?.Length>25 || query.Organization?.Length>100 ||
            query.Order is not (null or "" or "recentes" or "antigos"))
            throw new InvalidData("Confira a classificação, os campos de busca e a página informada.");
        var code=query.Group switch {"me"=>5,"baixa"=>4,"recebendo"=>3,"proximos"=>1,"ultimos"=>2,_=>0};
        var parameters=new List<string> { "filtroEspecial="+code,"pagina="+query.Page };
        foreach (var (name, value) in new[]{("objeto",query.Object),("processo",query.Process),("orgao",query.Organization)})
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (value.Any(char.IsControl)) throw new InvalidData("Confira os caracteres da pesquisa.");
            parameters.Add(name+"="+Uri.EscapeDataString(value.Trim()));
        }
        if(!string.IsNullOrEmpty(query.Order)) parameters.Add("filtroOrdenacao="+(query.Order=="recentes"?"3":"4"));
        if(!string.IsNullOrEmpty(query.State))
            parameters.Add("uf="+StateCode(query.State));
        if(!string.IsNullOrEmpty(query.City))
        {
            if(query.City.Length!=9 || !query.City.All(char.IsAsciiDigit) || string.IsNullOrEmpty(query.State) ||
                !query.City.StartsWith(StateCode(query.State),StringComparison.Ordinal) ||
                !(await CitiesAsync(query.State,ct)).Any(c=>c.Value==query.City))
                throw new InvalidData("Selecione um município da UF indicada.");
            parameters.Add("municipio="+query.City);
        }
        var url=Portal+"?"+string.Join("&",parameters);
        if(cache.TryGetValue<OpportunityPage>(url,out var hit)) return hit!;
        using var request=new HttpRequestMessage(HttpMethod.Get,url);
        using var html=await ReadHtmlAsync(request,ct);
        var result=ParseOpportunities(html,query,url);
        cache.Set(url,result,TimeSpan.FromMinutes(2));
        return result;
    }

    internal static OpportunityPage ParseOpportunities(IDocument doc, OpportunityQuery query, string link)
    {
        // A classificação pertence ao Portal de Compras Públicas. Uma quantidade de itens ou
        // uma palavra no objeto não autoriza inferir exclusividade nem baixa concorrência.
        var chosen = Text(doc.QuerySelector("[role=tab][aria-selected=true]"));
        var selections = doc.QuerySelectorAll("[data-slot=select-value]").Select(Text).ToArray();
        if (query.Group is "proximos" or "ultimos") chosen=selections.FirstOrDefault(s=>s==Filters[query.Group]) ?? "";
        if (!Filters.TryGetValue(query.Group,out var expected) || chosen != expected ||
            query.Order=="recentes" && !selections.Contains("Mais recentes") ||
            query.Order=="antigos" && !selections.Contains("Mais antigos"))
            throw new ExternalUnavailable("O portal não confirmou o filtro solicitado. Tente novamente.");
        var count = doc.QuerySelectorAll("p").Select(el=>TotalRecords().Match(Text(el))).FirstOrDefault(m=>m.Success);
        if (count==null || !int.TryParse(count.Groups[1].Value.Replace(".",""),NumberStyles.None,CultureInfo.InvariantCulture,out var total))
            throw new ExternalUnavailable(Unavailable);
        var cards = doc.QuerySelectorAll("[data-slot=card]").Where(card=>card.QuerySelector("a[href^='/processos/']")!=null).ToList();
        var pages = total==0 ? 1 : (total-1)/12+1;
        if(query.Page>pages) throw new InvalidData("A página não está mais disponível. Pesquise a partir da primeira página.");
        var current=Text(doc.QuerySelector("button[aria-current=page]"));
        if ((pages>1 && current!=query.Page.ToString(CultureInfo.InvariantCulture)) ||
            cards.Count != Math.Min(12,total-(query.Page-1)*12) ||
            total==0 && !Text(doc.Body).Contains("Não encontramos processos",StringComparison.OrdinalIgnoreCase))
            throw new ExternalUnavailable(Unavailable);
        var items=new List<PublicOpportunity>();
        foreach (var card in cards)
        {
            var paragraphs=card.QuerySelectorAll("p");
            string Field(string label) => Text(paragraphs.FirstOrDefault(p=>Text(p).StartsWith(label,StringComparison.OrdinalIgnoreCase))?.QuerySelector("span"));
            var number=Field("Nº do Processo");
            var title=Text(paragraphs.ElementAtOrDefault(1));
            var status=Text(card.QuerySelector("[data-slot=badge]"));
            var buyer=Field("Comprador");
            var modality=Field("Modalidade");
            var opening=Field("Abertura");
            var relative=card.QuerySelector("a[href^='/processos/']")?.GetAttribute("href") ?? "";
            var path=ProcessLink().Match(relative);
            var state=path.Groups[1].Value.ToUpperInvariant();
            var tags=card.QuerySelectorAll("[data-slot=badge]").Select(Text).ToArray();
            var exclusive=tags.Contains("Exclusivo ME");
            if (!path.Success || relative.Split('/').Any(part=>Uri.UnescapeDataString(part) is ".." or ".")
                || !States.ContainsKey(state) || (!string.IsNullOrEmpty(query.State) && state!=query.State)
                || title.Length==0 || number.Length==0 || status.Length==0 || buyer.Length==0 || modality.Length==0
                || query.Group=="me" && !exclusive || items.Any(item=>item.Link==PortalRoot+relative))
                throw new ExternalUnavailable("A fonte devolveu dados incompletos ou diferentes dos filtros. Repita a pesquisa.");
            items.Add(new(number,status,title,opening,modality,buyer,state,PortalRoot+relative,exclusive,tags.Contains("Benefício Local")));
        }
        return new OpportunityPage(items,total,pages,link,DateTimeOffset.UtcNow);
    }

    [GeneratedRegex(@"^([\d.]+) registros?$",RegexOptions.NonBacktracking)]
    private static partial Regex TotalRecords();

    [GeneratedRegex(@"^/processos/([a-z]{2})/[\p{L}\d._%-]+/[\p{L}\d._%-]+-\d+$",RegexOptions.NonBacktracking)]
    private static partial Regex ProcessLink();
}
