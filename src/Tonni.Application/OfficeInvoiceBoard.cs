using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record OfficeParty(Guid Id,string Name,string Document,string? Owner,string? Environment=null,string? Series=null,
    string? Regime=null,string? Municipal=null);
public sealed record OfficeOptions(OfficeParty[] Companies,OfficeParty[] Issuers,OfficeParty[] Customers);
public sealed record OfficeBill(Guid Id,string Name,string Type,string Client,string Issuer,string Environment,
    string Number,string Day,decimal Net,string State,string Reference,string? Company,string IssuerId,string? Email,string? ReplyTo)
{
    public static readonly string[] Columns=["Nota","Data","Emitente","Ambiente","Destinatário","Tipo","Número","Valor líquido","Situação","Retorno informado"];
    public string[] Cells => [Name,Day,Issuer,Environment,Client,Type,Number,Net.ToString("F2",CultureInfo.GetCultureInfo("pt-BR")),State,Reference];
}
public sealed record OfficeBoard(OfficeOptions Choices,OfficeBill[] Notes,string Month,string Company,string Profile,string State,
    string Query,string Environment,bool Pending,string CompanySearch);

public sealed partial class ExpansionDirectory
{
    public async Task<OfficeOptions> OfficeOptionsAsync(CancellationToken ct)
    {
        Resolve(OfficeInvoices.Board);
        async Task<OfficeParty[]> Parties(string key)
        {
            var kind=Resolve(key).Kind;
            var rows=await Scope(kind).AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToArrayAsync(ct);
            return rows.Select(r=>{
                var d=Read(r);
                return new OfficeParty(r.Id,r.Name,d.GetValueOrDefault("cnpj")??d.GetValueOrDefault("documento",""),
                    d.GetValueOrDefault("empresa"),d.GetValueOrDefault("ambiente"),d.GetValueOrDefault("serie"),
                    d.GetValueOrDefault("regime"),d.GetValueOrDefault("municipal"));
            }).ToArray();
        }
        return new(Slug=="contabilidade"?await Parties("empresas"):[],await Parties(OfficeInvoices.Issuers),
            await Parties(Slug=="contabilidade"?"terceiros":"clientes"));
    }

    public async Task<OfficeBoard> OfficeBoardAsync(string month,string company,string profile,string state,string search,
        string environment,bool pending,string companySearch,CancellationToken ct)
    {
        var options=await OfficeOptionsAsync(ct);
        if(month!="" && !DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
            throw new InvalidData("Confira o mês da operação.");
        if(company!="" && !options.Companies.Any(c=>c.Id.ToString()==company) ||
            profile!="" && !options.Issuers.Any(c=>c.Id.ToString()==profile && (company=="" || c.Owner==company)))
            throw new InvalidData("Selecione um emitente da empresa ativa.");
        if(state!="" && !OfficeInvoices.States.Contains(state) || environment is not ("" or "Homologação" or "Produção")
            || search.Length>120 || companySearch.Length>120)throw new InvalidData("Revise os filtros do painel de emissão.");
        var query=Scope(OfficeInvoices.Notes).AsNoTracking().Where(r=>!r.Archived);
        if(profile!="")query=query.Where(r=>r.Data.Contains(profile));
        if(company!="")query=query.Where(r=>r.Data.Contains(company));
        if(state!="")query=query.Where(r=>r.State==state);
        if(pending)query=query.Where(r=>r.State!="Emitida" && r.State!="Cancelada");
        var selected=options.Companies.Where(c=>Match(c.Name,c.Document,companySearch)).Select(c=>c.Id.ToString()).ToHashSet();
        var notes=new List<OfficeBill>();
        await foreach(var row in query.AsAsyncEnumerable().WithCancellation(ct))
        {
            var d=Read(row);
            if(!d["data"].StartsWith(month,StringComparison.Ordinal) || company!="" && d.GetValueOrDefault("empresa")!=company ||
                profile!="" && d["emitente"]!=profile || environment!="" && d["ambiente"]!=environment ||
                companySearch!="" && !selected.Contains(d.GetValueOrDefault("empresa","")))continue;
            if(search!="" && !new[]{"nome","destinatario","documentoCliente","numero","emissor","cnpjEmissor","protocolo"}
                .Any(k=>d.GetValueOrDefault(k,"").Contains(search,StringComparison.OrdinalIgnoreCase)))continue;
            var frozen=FrozenIssuer(d);
            notes.Add(new(row.Id,row.Name,d["tipo"],d["destinatario"],d["emissor"],d["ambiente"],
                d.GetValueOrDefault("numero",""),d["data"],OfficeInvoices.Amount(d,"valor"),row.State,
                d.GetValueOrDefault("cancelamento")??d.GetValueOrDefault("protocolo",""),d.GetValueOrDefault("empresa"),
                d["emitente"],frozen.GetValueOrDefault("contador"),frozen.GetValueOrDefault("remetente")));
        }
        return new(options,notes.OrderByDescending(x=>x.Day).ThenByDescending(x=>x.Id).ToArray(),month,company,profile,state,search,
            environment,pending,companySearch);
    }

    public static bool Match(string name,string document,string key) =>
        name.Contains(key,StringComparison.OrdinalIgnoreCase) || document.Contains(key,StringComparison.OrdinalIgnoreCase);

    public static Dictionary<string,string> FrozenIssuer(Dictionary<string,string> fields)=>
        fields.TryGetValue("perfilConferido",out var raw)?JsonSerializer.Deserialize<Dictionary<string,string>>(raw)??[]:[];
}
