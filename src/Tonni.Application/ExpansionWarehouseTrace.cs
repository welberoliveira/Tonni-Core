using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WarehouseResult(string Category,string Code,string Title,string Detail,string Status,string Location,string Path);
public sealed record WarehouseTrace(string Key,string Query,string Type,string Status,string View,bool Paused,
    string[] Headers,WarehouseResult[] Results,string? Warning)
{
    public const string Labels="ler-etiquetas";
    public const string Documents="rastreio-documentos";
    public bool Scanning=>Key==Labels;
    public IEnumerable<string[]> Export()=>Results.Select(r=>new[]{r.Category,r.Code,r.Title,r.Detail,r.Status,r.Location});
}

public sealed partial class ExpansionDirectory
{
    public async Task<WarehouseTrace> TraceAsync(string key,string? query,string? type,string? status,string? view,
        bool paused,CancellationToken ct)
    {
        if(product.Slug!="logistica" || key is not (WarehouseTrace.Labels or WarehouseTrace.Documents))
            throw new MissingRecord();
        Resolve(key);
        var scanning=key==WarehouseTrace.Labels;
        var term=query?.Trim()??"";
        var filter=!scanning && type is "NF-e" or "CT-e" or "MDF-e" or "Entrada"?type:"";
        var stage=!scanning && status is "Estoque" or "Em rota" or "Entregue"?status:"";
        var display=scanning?"cards":view is "grade" or "cards"?view:"tabela";
        var results=new List<WarehouseResult>();
        WarehouseTrace Report(string? warning=null)=>new(key,term,filter,stage,display,paused,
            scanning?["Origem","Código","Cadastro","Detalhes","Situação","Localização"]:
                ["Documento","Número","Operação","Referência","Situação","Movimentação"],results.ToArray(),warning);
        if(term.Length>80)return Report("Use até 80 caracteres na busca.");
        if(scanning && term.Length==0)return Report();
        if(!scanning && term.Length is 1 or 2)return Report("Digite pelo menos três caracteres para pesquisar.");
        async Task<ExpansionRecord[]> Load(string page)
        {
            var resource=Resolve(page);
            return await Scope(resource.Kind).AsNoTracking().Where(r=>!r.Archived)
                .OrderByDescending(r=>r.Changed).ThenBy(r=>r.Id).ToArrayAsync(ct);
        }
        static string Date(string value)=>DateOnly.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var day)
            ? day.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture):"—";
        bool Exact(string? value)=>string.Equals(term,value?.Trim(),StringComparison.OrdinalIgnoreCase);
        bool Matches(string value)=>value.Contains(term,StringComparison.OrdinalIgnoreCase);
        if(scanning)
        {
            foreach(var item in await Load("paletes"))
            {
                if(!Exact(item.Name))continue;
                var data=Read(item);
                results.Add(new("Palete",item.Name,item.Name,"Identificação do palete",item.State,
                    data.GetValueOrDefault("local")??"—","paletes/"+item.Id));
            }
            var warehouses=(await Load("armazens")).ToDictionary(w=>w.Id.ToString());
            foreach(var address in await Load("enderecos"))
            {
                var fields=Read(address);
                if(!warehouses.TryGetValue(fields.GetValueOrDefault("armazem")??"",out var warehouse))continue;
                var position=StockPlace(address,warehouse);
                if(!Exact(address.Name) && !Exact(position))continue;
                results.Add(new("Endereço",address.Name,warehouse.Name,"Zona "+(fields.GetValueOrDefault("zona")??"—"),
                    address.State,position,"enderecos/"+address.Id));
            }
            var products=new HashSet<string>();
            foreach(var item in await Load("produtos"))
            {
                var data=Read(item);
                if(!Exact(data["sku"]) && !Exact(data.GetValueOrDefault("ean")))continue;
                products.Add(item.Id.ToString());
                results.Add(new("Produto",data["sku"],item.Name,"Unidade "+data["unidade"],item.State,"—","produtos/"+item.Id));
            }
            foreach(var lot in await Load("estoque"))
            {
                var data=Read(lot);
                if(!Exact(data.GetValueOrDefault("lote")) && !products.Contains(data.GetValueOrDefault("produto")??""))continue;
                results.Add(new("Lote",data.GetValueOrDefault("lote")??"—",lot.Name,
                    "Livre "+(data.GetValueOrDefault("saldo")??"0"),lot.State,data.GetValueOrDefault("local")??"A alocar","estoque/"+lot.Id));
            }
            return Report();
        }

        if((filter is "" or "Entrada") && (stage is "" or "Estoque"))
        {
            foreach(var lot in await Load("estoque"))
            {
                var data=Read(lot);
                if(!data.TryGetValue("documento",out var doc) || !Matches(doc))continue;
                var number=NfeXml.ValidKey(doc)?doc.Substring(25,9).TrimStart('0'):doc;
                results.Add(new("Entrada",number,lot.Name,"Lote "+data.GetValueOrDefault("lote")+" · "+doc,
                    lot.State,Date(data.GetValueOrDefault("data")??"")+" · "+(data.GetValueOrDefault("local")??"A alocar"),"estoque/"+lot.Id));
            }
        }
        if(filter!="Entrada" && stage!="Estoque")
        {
            var shipments=(await Load("entregas")).ToDictionary(r=>r.Id.ToString());
            foreach(var kind in new[]{FreightDocuments.Cte,FreightDocuments.Manifest})
            {
                var typeLabel=FreightDocuments.Model(kind);
                if(filter!="" && filter!=typeLabel || Module.Resource(kind) is not { } schema || !MayRead(schema,product.Slug,access.Unit))continue;
                foreach(var record in (await Load(kind)).Where(r=>r.State is "Autorizado" or "Encerrado" or "Cancelado"))
                {
                    var fields=Read(record);
                    if(!shipments.TryGetValue(fields.GetValueOrDefault("entrega",""),out var shipment)
                        || stage!="" && shipment.State!=stage || !Matches(record.Name) && !Matches(fields["chave"]) && !Matches(fields["numero"]))continue;
                    results.Add(new(typeLabel,fields["numero"],shipment.Name,"Série "+fields["serie"]+" · "+fields["chave"],
                        shipment.State,fields["ambiente"]+" · "+record.State+" (retorno informado)",kind+"/"+record.Id));
                }
            }
            foreach(var document in await Load("transporte"))
            {
                var data=Read(document);
                if(!shipments.TryGetValue(data.GetValueOrDefault("entrega")??"",out var delivery))continue;
                var category=data.GetValueOrDefault("tipo")??"";
                var accessKey=data.GetValueOrDefault("documento")??"";
                if(filter!="" && category!=filter || stage!="" && delivery.State!=stage ||
                    !Matches(document.Name) && !Matches(accessKey))continue;
                var trip=Read(delivery);
                var movement="Saída "+Date(trip.GetValueOrDefault("expedidoEm")??"");
                if(trip.TryGetValue("entregueEm",out var delivered))movement+=" · Entrega "+Date(delivered);
                if(trip.TryGetValue("devolvido",out var returned))movement+=" · Devolvido "+returned;
                var detail="Série "+(data.GetValueOrDefault("serie")??"—");
                if(accessKey.Length>0)detail+=" · "+accessKey;
                results.Add(new(category,document.Name,delivery.Name,detail,delivery.State,movement,"entregas/"+delivery.Id));
            }
        }
        return Report();
    }
}
