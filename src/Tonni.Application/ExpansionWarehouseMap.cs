using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record WarehousePlace(Guid Id,string Label);
public sealed record WarehouseLot(Guid Id,string Sku,string Product,string Lot,string Location,string? Validity,
    decimal Physical,decimal Reserved,decimal Available);
public sealed record WarehouseSlot(Guid? Id,string Depot,string Code,string Zone,decimal Capacity,bool Active,WarehouseLot[] Lots)
{
    public string State => !Active?"Inativo":Lots.Length>0?"Ocupado":"Livre";
}

public sealed record WarehouseMap(Guid? Depot,string Status,string Search,WarehousePlace[] Stores,WarehouseSlot[] Addresses)
{
    public int Total=>Addresses.Count(a=>a.Active && a.Id.HasValue);
    public int Occupied=>Addresses.Count(a=>a.Active && a.Id.HasValue && a.Lots.Length>0);
}

public sealed partial class ExpansionDirectory
{
    public async Task<WarehouseMap> WarehouseMapAsync(Guid? depot,string? status,string? query,CancellationToken ct)
    {
        if (Slug!="logistica") throw new MissingRecord();
        Resolve("mapa-armazem");
        Resolve("estoque");
        var term=query?.Trim()??"";
        if (term.Length>120 || status is not (null or "" or "Ocupado" or "Livre" or "Inativo"))
            throw new InvalidData("Confira a busca e a situação dos endereços.");
        var warehouses=await Scope("armazens").AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name).ToListAsync(ct);
        var stores=warehouses.Select(r=>new WarehousePlace(r.Id,Read(r)["codigo"]+" · "+r.Name)).ToArray();
        if(depot.HasValue && !stores.Any(w=>w.Id==depot)) throw new MissingRecord();
        var lookup=stores.ToDictionary(w=>w.Id.ToString());
        var records=await Scope("lotes").AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name).ToListAsync(ct);
        var stock=records.Select(r=>(Row:r,Data:Read(r))).Where(x=>DecimalValue(x.Data,"fisico")>0)
            .ToLookup(x=>x.Data.GetValueOrDefault("enderecoEstoque")??"",x=>new WarehouseLot(x.Row.Id,
                x.Data.GetValueOrDefault("sku")??"Avulso",x.Row.Name,x.Data.GetValueOrDefault("lote")??"—",
                x.Data.GetValueOrDefault("local")??"Alocação pendente",x.Data.GetValueOrDefault("validade"),
                DecimalValue(x.Data,"fisico"),DecimalValue(x.Data,"reservado"),DecimalValue(x.Data,"saldo")));
        var positions=new List<WarehouseSlot>();
        var addresses=await Scope("enderecos").AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name).ToListAsync(ct);
        foreach(var r in addresses)
        {
            var info=Read(r);
            if (!lookup.TryGetValue(info["armazem"],out var warehouse) || depot.HasValue && depot!=warehouse.Id) continue;
            positions.Add(new(r.Id,warehouse.Label,r.Name,info.GetValueOrDefault("zona")??"—",DecimalValue(info,"capacidade"),
                r.State=="Ativo",stock[r.Id.ToString()].ToArray()));
        }
        if (!depot.HasValue)
            foreach(var group in stock[""].GroupBy(l=>l.Location))
                positions.Add(new(null,"Sem vínculo de endereço",group.Key,"—",0,true,group.ToArray()));
        var text=WarehouseKey(term);
        var selected=positions.Where(a=>(string.IsNullOrEmpty(status)||a.State==status) &&
            (text=="" || WarehouseKey(a.Code+" "+a.Depot+" "+a.Zone).Contains(text) ||
            a.Lots.Any(l=>WarehouseKey(l.Product+" "+l.Sku+" "+l.Lot).Contains(text))))
            .OrderBy(a=>a.Id==null).ThenBy(a=>a.Depot).ThenBy(a=>a.Code).ToArray();
        return new(depot,status??"",term,stores,selected);
    }
}
