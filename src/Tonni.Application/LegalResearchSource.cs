using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tonni.Application;

public sealed record ResearchQuery(string Type,string Term,string? State=null);
public sealed record ResearchCase(string Number,string Court,string Relationship);
public sealed record ResearchVehicle(string Plate,string Model);
public sealed record ResearchReply(Guid RequestId,string Reference,ResearchCase[]? Cases,ResearchVehicle[]? Vehicles);

// Contrato de consulta do escritório. A URL e a chave são configuração do servidor por filial.
// O provedor recebe o critério da pesquisa, sem acesso ao conteúdo dos processos.
public sealed partial class LegalResearchSource
{
    private readonly HttpClient client;
    private readonly Uri? target;
    private readonly string? credential;
    public string? Name { get; }
    public Guid Branch { get; }

    public LegalResearchSource(HttpClient client,Guid branch,string? url,string? token,string? label,bool local=false)
    {
        this.client=client;
        Branch=branch;
        if(branch==Guid.Empty || !Uri.TryCreate(url,UriKind.Absolute,out var uri) ||
            !string.IsNullOrEmpty(uri.UserInfo+uri.Fragment+uri.Query) ||
            !(local ? uri.Scheme=="http" && uri.Host=="127.0.0.1" : uri.Scheme=="https" && !uri.IsLoopback) ||
            !Field(label,80) || string.IsNullOrWhiteSpace(token) || token.Any(c=>c<33 || c>126))return;
        Name=label;
        credential=token;
        target=uri;
    }

    private const string Failure="A fonte não confirmou a consulta. Confira a disponibilidade e tente novamente.";
    internal static bool Field(string? value,int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Length<=max && !value.Any(char.IsControl);

    [GeneratedRegex(@"^[A-Z]{3}\d[0-9A-Z]\d{2}$",RegexOptions.NonBacktracking)]
    private static partial Regex PlatePattern();

    internal static ResearchVehicle[] CheckVehicles(IEnumerable<ResearchVehicle> entries)
    {
        var vehicles=new List<ResearchVehicle>();
        foreach(var item in entries)
        {
            var plate=item?.Plate?.Trim().Replace("-","").ToUpperInvariant() ?? "";
            if(item==null || !PlatePattern().IsMatch(plate) || !plate.All(char.IsAsciiLetterOrDigit)
                || !Field(item.Model,100) || vehicles.Any(v=>v.Plate==plate) || vehicles.Count>=100)
                throw new InvalidData("Confira placa e modelo de cada veículo. Não repita placas. Limite de 100 veículos.");
            vehicles.Add(new(plate,item.Model.Trim()));
        }
        return vehicles.ToArray();
    }

    internal async Task<ResearchReply> FetchAsync(Guid branch,Guid requestId,ResearchQuery search,CancellationToken ct)
    {
        if(target==null || branch!=Branch || requestId==Guid.Empty)throw new AccessDenied();
        using var message=new HttpRequestMessage(HttpMethod.Post,target){
            Content=JsonContent.Create(new{requestId,search.Type,search.Term,search.State})};
        message.Headers.Authorization=new AuthenticationHeaderValue("Bearer",credential);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var reply=await client.SendAsync(message,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(reply.StatusCode!=HttpStatusCode.OK || reply.Content.Headers.ContentType?.MediaType!="application/json")
                throw new ExternalUnavailable(Failure);
            await reply.Content.LoadIntoBufferAsync(256_000,timeout.Token);
            var body=await reply.Content.ReadFromJsonAsync<ResearchReply>(timeout.Token);
            if(body==null || body.RequestId!=requestId || !Field(body.Reference,100))throw new ExternalUnavailable(Failure);
            if(search.Type=="veiculos")
            {
                if(body.Vehicles==null || body.Cases!=null)throw new ExternalUnavailable(Failure);
                return body with { Vehicles=CheckVehicles(body.Vehicles) };
            }
            if(body.Cases==null || body.Vehicles!=null || body.Cases.Length>150 ||
                body.Cases.Any(c=>c==null || !Field(c.Number,64) || !Field(c.Court,120) || !Field(c.Relationship,120)))
                throw new ExternalUnavailable(Failure);
            return body with { Cases=body.Cases.Distinct().ToArray() };
        }
        catch(Exception ex) when(ex is HttpRequestException or IOException or JsonException or InvalidData or
            InvalidOperationException or NotSupportedException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        { throw new ExternalUnavailable(Failure); }
    }
}
