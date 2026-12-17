using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record FreightLine(Guid Id,string Name,string State,string Date,string Environment,string Issuer,string Tax,
    string Series,string Number,string Origin,string Destination,string Plate,string AccessKey,string Protocol,string Profile,decimal Amount)
{
    public static readonly string[] Headers=["Referência","Situação local","Data","Ambiente","Emitente","CNPJ","Série","Número",
        "Origem","Destino","Placa","Chave informada","Protocolo informado","Valor da carga em reais"];
    public string[] Cells=>[Name,State,Date,Environment,Issuer,Tax,Series,Number,Origin,Destination,Plate,AccessKey,Protocol,
        Amount.ToString("F2",CultureInfo.GetCultureInfo("pt-BR"))];
}
public sealed record FreightBoard(string Kind,string Month,string Search,string State,string Environment,string Profile,
    string View,bool Paused,FreightLine[] Results,IReadOnlyList<ExpansionOption> Profiles);

public sealed record FreightDefaults(string Id,Dictionary<string,string> Fields);
public sealed record FreightInvoiceChoice(string Key,string Issuer,string Recipient,string Environment,string Customer,string Sender);
public sealed record FreightForm(FreightDefaults[] Profiles,FreightDefaults[] Trucks,FreightDefaults[] Drivers,
    FreightDefaults[] Issuers,FreightInvoiceChoice[] Invoices);

public sealed partial class ExpansionDirectory
{
    public async Task<FreightBoard> FreightBoardAsync(string key,string month,string search,string state,string environment,
        string profile,string view,bool paused,CancellationToken ct)
    {
        if(product.Slug!="logistica" || key is not (FreightDocuments.CteBoard or FreightDocuments.ManifestBoard))throw new MissingRecord();
        Resolve(key);
        var kind=FreightDocuments.Register(key);
        var schema=Resolve(kind);
        if(search.Length>120 || month!="" && !DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _)
            || state!="" && !FreightDocuments.States(key).Contains(state) || environment is not ("" or "Homologação" or "Produção"))
            throw new InvalidData("Confira os filtros dos documentos de transporte.");
        var profiles=await OptionsAsync(schema.Fields.Single(f=>f.Key=="perfilFiscal"),ct);
        if(profile!="" && !profiles.Any(p=>p.Value==profile))throw new InvalidData("Escolha um perfil fiscal desta filial.");
        var query=Scope(kind).AsNoTracking().Where(r=>!r.Archived);
        if(state!="")query=query.Where(r=>r.State==state);
        if(profile!="")query=query.Where(r=>r.Data.Contains(profile));
        var rows=await query.OrderByDescending(r=>r.Changed).ThenBy(r=>r.Id).ToArrayAsync(ct);
        var results=new List<FreightLine>();
        foreach(var row in rows)
        {
            var data=Read(row);
            string Get(string name)=>data.GetValueOrDefault(name,"");
            if(!data["data"].StartsWith(month,StringComparison.Ordinal) || environment!="" && data["ambiente"]!=environment
                || profile!="" && data["perfilFiscal"]!=profile)continue;
            var line=new FreightLine(row.Id,row.Name,row.State,Get("data"),Get("ambiente"),Get("emissor"),Get("cnpjEmissor"),
                Get("serie"),Get("numero"),Get("municipioOrigem")+" / "+Get("ufOrigem"),Get("municipioDestino")+" / "+Get("ufDestino"),
                Get("placa"),Get("chave"),Get("protocolo"),Get("perfilFiscal"),decimal.Parse(data["carga"],CultureInfo.InvariantCulture));
            if(search.Length==0 || line.Cells.Concat([Get("nome_remetente"),Get("nome_destinatario"),Get("romaneio"),Get("cargaVinculada")])
                .Any(value=>value.Contains(search,StringComparison.OrdinalIgnoreCase)))results.Add(line);
        }
        return new(kind,month,search,state,environment,profile,view is "grade" or "cartoes"?view:"tabela",paused,results.ToArray(),profiles);
    }

    public async Task<FreightForm> FreightChoicesAsync(string key,CancellationToken ct)
    {
        if(product.Slug!="logistica" || !ExpansionResource.FreightResource(key))throw new MissingRecord();
        Resolve(key);
        async Task<FreightDefaults[]> Choices(string kind,params string[] fields)
        {
            Resolve(kind);
            var rows=await Scope(kind).AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name).ToArrayAsync(ct);
            return rows.Select(r=>{
                var d=Read(r);
                return new FreightDefaults(r.Id.ToString(),fields.Where(d.ContainsKey).ToDictionary(k=>k,k=>d[k]));
            }).ToArray();
        }
        if(key is FreightDocuments.CteProfile or FreightDocuments.ManifestProfile)
            return new([],[],[],await Choices("cadastro-fiscal","cnpj","razao"),[]);
        var setups=await Choices(FreightDocuments.Profile(key),"ambiente","serie","rntrc","cfopLocal","cfopFora","modal",
            "cst","aliquota","natureza","servico","operacao","unidade","obs","ultimo");
        if(key==FreightDocuments.Range)return new(setups,[],[],[],[]);
        Resolve(WarehouseInvoice.Key);
        var invoices=await Scope(WarehouseInvoice.Key).AsNoTracking().Where(r=>!r.Archived).OrderByDescending(r=>r.Changed).ToListAsync(ct);
        var people=await Choices("depositantes","documento");
        var senders=people.ToLookup(p=>BrazilianTaxDocument.Normalize(p.Fields.GetValueOrDefault("documento","")));
        var notes=invoices.Where(r=>NfeXml.ValidKey(r.Name)).Select(r=>{
            var fields=Read(r);
            var matches=senders[r.Name.Substring(6,14)].Take(2).ToArray();
            return new FreightInvoiceChoice(r.Name,fields["emitente"],fields["nomeDepositante"],fields["ambiente"],
                fields["depositante"],matches.Length==1?matches[0].Id:"");
        }).ToArray();
        return new(setups,await Choices("frota","placa"),await Choices("motoristas","cpf","nome"),[],notes);
    }
}
