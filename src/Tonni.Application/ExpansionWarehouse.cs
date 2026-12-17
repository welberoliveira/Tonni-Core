using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ExpansionDirectory
{
    public static bool WarehouseMaster(string key) => key is "produtos" or "armazens" or "enderecos" or "transportadoras" or "fornecedores";
    private static string WarehouseKey(string raw) => ImportSheet.Key(raw).Trim();

    private static string BusinessKey(string kind,Dictionary<string,string> values) => kind switch
    {
        "produtos"=>WarehouseKey(values["sku"]),
        "armazens"=>WarehouseKey(values["codigo"]),
        "enderecos"=>values["armazem"]+"/"+WarehouseKey(values["nome"]),
        "transportadoras" or "fornecedores" or "depositantes"=>string.Concat((values.GetValueOrDefault("documento")??"").Where(char.IsAsciiDigit)),
        _=>""
    };

    private static void NormalizeWarehouseMaster(string kind,Dictionary<string,string> data)
    {
        data.TryAdd("status","Ativo");
        void Limit(string field,string label,int length)
        {
            if (data.GetValueOrDefault(field)?.Length>length) throw new InvalidData($"{label} aceita até {length} caracteres.");
        }
        void Digits(string field,string label,params int[] lengths)
        {
            if (!data.TryGetValue(field,out var raw)) return;
            var value=string.Concat(raw.Where(char.IsAsciiDigit));
            if (!lengths.Contains(value.Length) || raw.Any(c=>!char.IsAsciiDigit(c) && !"./- ".Contains(c)))
                throw new InvalidData("Confira "+label+".");
            data[field]=value;
        }
        if (kind=="produtos")
        {
            Limit("sku","SKU",100);
            Limit("unidade","Unidade",10);
            Digits("ean","o EAN ou GTIN",8,12,13,14);
            Digits("ncm","o NCM",8);
            data["sku"]=data["sku"].ToUpperInvariant();
            data["unidade"]=data["unidade"].ToUpperInvariant();
            data.TryAdd("ordem","FIFO");
            if (data.ContainsKey("maximo") && DecimalValue(data,"maximo")<DecimalValue(data,"minimo"))
                throw new InvalidData("O estoque máximo deve ser maior ou igual ao mínimo.");
            if (DecimalValue(data,"vidaMinima")>0 && !data.ContainsKey("vidaUtil"))
                throw new InvalidData("Informe a vida útil total para calcular o percentual mínimo.");
            if (data["ordem"]=="FEFO" || DecimalValue(data,"vidaMinima")>0) data["controlaValidade"]="true";
        }
        else if (kind is "fornecedores" or "transportadoras")
        {
            Digits("documento","o CNPJ ou CPF",11,14);
            Digits("cep","o CEP",8);
            Digits("ibge","o código do município",7);
            Limit("ie","Inscrição estadual",20);
            Limit("telefone","Telefone",20);
            Limit("email","E-mail",200);
            Limit("fantasia","Nome fantasia",300);
            Limit("nome","Razão social",300);
            Limit("logradouro","Endereço",200);
            if (data.TryGetValue("uf",out var uf))
            {
                if (uf.Length!=2 || !uf.All(char.IsAsciiLetter)) throw new InvalidData("Informe a sigla da UF com duas letras.");
                data["uf"]=uf.ToUpperInvariant();
            }
        }
        else if (kind=="armazens")
        {
            Limit("codigo","Código",20);
            Limit("nome","Nome",200);
            data["codigo"]=data["codigo"].ToUpperInvariant();
        }
        else if (kind=="enderecos") Limit("nome","Código do endereço",80);
    }

    internal static decimal DecimalValue(Dictionary<string,string> data,string key) =>
        decimal.TryParse(data.GetValueOrDefault(key),NumberStyles.Number,CultureInfo.InvariantCulture,out var amount)?amount:0m;

    private static void CheckUnique(string kind,Dictionary<string,string> values,HashSet<string> codes,HashSet<string> barcodes)
    {
        var code=BusinessKey(kind,values);
        if (code.Length>0 && !codes.Add(code)) throw new InvalidData(kind switch {
            "produtos"=>"Já existe um produto com este SKU na filial.",
            "enderecos"=>"Este endereço já existe no armazém.",
            "armazens"=>"Este código de armazém já está cadastrado.",
            _=>"Este documento já está cadastrado na filial."
        });
        if (kind=="produtos" && values.TryGetValue("ean",out var barcode) && !barcodes.Add(barcode))
            throw new InvalidData("Este EAN ou GTIN já pertence a outro produto.");
    }

    private async Task SaveWarehouseMasterAsync(ExpansionRecord row,Dictionary<string,string> values,bool editing,CancellationToken ct)
    {
        NormalizeWarehouseMaster(row.Kind,values);
        var other=await Scope(row.Kind).AsNoTracking().Where(r=>r.Id!=row.Id && !r.Archived).ToListAsync(ct);
        var data=other.Select(Read).ToArray();
        CheckUnique(row.Kind,values,data.Select(v=>BusinessKey(row.Kind,v)).ToHashSet(),
            data.Select(v=>v.GetValueOrDefault("ean")??"").ToHashSet());
        if (editing && row.Kind is "produtos" or "armazens" or "enderecos")
        {
            var id=row.Id.ToString();
            var existing=Read(row);
            var inactive=values["status"]=="Inativo";
            var change=BusinessKey(row.Kind,values)!=BusinessKey(row.Kind,existing);
            if (row.Kind=="armazens" && (change || inactive) &&
                await Scope("enderecos").AnyAsync(e=>!e.Archived && e.Data.Contains(id) && (change || e.State=="Ativo"),ct))
                throw new InvalidData("O armazém possui endereços vinculados. Confira os endereços antes de alterar o código ou desativá-lo.");
            if (row.Kind!="armazens" && (inactive || change))
            {
                var lots=await Scope("lotes").AsNoTracking().Where(e=>!e.Archived && e.Data.Contains(id)).ToListAsync(ct);
                if (lots.Any(r=>DecimalValue(Read(r),"fisico")>0))
                    throw new InvalidData("Há estoque nesta referência. Mantenha o código e a situação até liberar o saldo.");
            }
        }
        row.State=values["status"];
    }

    private static string StockPlace(ExpansionRecord address,ExpansionRecord warehouse) =>
        Read(warehouse)["codigo"]+" / "+address.Name;

    internal async Task BindPlaceAsync(Dictionary<string,string> fields,string manual,CancellationToken ct)
    {
        if (!fields.TryGetValue("enderecoEstoque",out var value))
        {
            if (!fields.ContainsKey(manual)) throw new InvalidData("Selecione o endereço cadastrado ou informe a localização.");
            return;
        }
        var place=await GetAsync("enderecos",Guid.Parse(value),ct);
        var warehouse=await GetAsync("armazens",Guid.Parse(Read(place)["armazem"]),ct);
        if (place.State!="Ativo" || warehouse.State!="Ativo") throw new InvalidData("Selecione um endereço e armazém ativos.");
        fields[manual]=StockPlace(place,warehouse);
    }

    private async Task BindReceiptAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        if (data.TryGetValue("produto",out var productId))
        {
            var product=await GetAsync("produtos",Guid.Parse(productId),ct);
            var info=Read(product);
            data["nome"]=product.Name;
            data["sku"]=info["sku"];
            if (info.GetValueOrDefault("controlaValidade")=="true" && !data.ContainsKey("validade"))
                throw new InvalidData("Este produto exige a validade do lote.");
        }
        else if (!data.ContainsKey("nome")) throw new InvalidData("Selecione um SKU ou informe o produto avulso.");
        if (data.TryGetValue("validade",out var expiration) && (string.CompareOrdinal(expiration,data["data"])<0 ||
            data.TryGetValue("fabricacao",out var made) && string.CompareOrdinal(expiration,made)<0))
            throw new InvalidData("A validade não pode ser anterior à entrada ou à fabricação.");
        if (data.GetValueOrDefault("depois")!="true") await BindPlaceAsync(data,"local",ct);
    }

    internal static bool SuitableForPicking(Dictionary<string,string> product,Dictionary<string,string> lot,DateOnly date)
    {
        if (!DateOnly.TryParseExact(lot.GetValueOrDefault("validade"),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var until))
            return product.GetValueOrDefault("controlaValidade")!="true";
        var days=until.DayNumber-date.DayNumber;
        return days>=0 && days*100m>=DecimalValue(product,"vidaUtil")*DecimalValue(product,"vidaMinima");
    }

    internal async Task CheckPickingDateAsync(Dictionary<string,string> lot,string? day,CancellationToken ct)
    {
        var today=DateOnly.FromDateTime(DateTime.Today);
        if (!DateOnly.TryParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date) || date<today) date=today;
        var product=Guid.TryParse(lot.GetValueOrDefault("produto"),out var productId)
            ? await GetAsync("produtos",productId,ct) : null;
        if (product is {State:not "Ativo"} || !SuitableForPicking(product is null ? [] : Read(product),lot,date))
            throw new InvalidData("Produto inativo, vencido ou sem vida útil suficiente para a separação.");
    }

    private async Task<Guid[]> WarehouseMatchesAsync(IQueryable<ExpansionRecord> query,string term,CancellationToken ct)
    {
        var text=WarehouseKey(term);
        var digits=string.Concat(term.Where(char.IsAsciiDigit));
        var raw=await query.ToListAsync(ct);
        var fields=new[]{"nome","sku","ean","fantasia","documento","cidade","codigo","local","lote","zona","rua"};
        var warehouses=raw.Any(r=>r.Kind=="enderecos") ? (await Scope("armazens").AsNoTracking().ToListAsync(ct))
            .Where(w=>WarehouseKey(w.Name).Contains(text) || WarehouseKey(Read(w)["codigo"]).Contains(text))
            .Select(w=>w.Id.ToString()).ToHashSet() : [];
        return raw.Where(r=>{
            var data=Read(r);
            return WarehouseKey(r.Name).Contains(text) || fields.Any(k=>data.TryGetValue(k,out var v) && WarehouseKey(v).Contains(text)) ||
                warehouses.Contains(data.GetValueOrDefault("armazem")??"") ||
                digits.Length>=3 && term.All(c=>char.IsAsciiDigit(c) || "./- ".Contains(c)) && (data.GetValueOrDefault("documento")??"").Contains(digits);
        }).Select(r=>r.Id).ToArray();
    }

    private async Task<IReadOnlyList<ExpansionOption>> WarehouseOptionsAsync(string kind,IQueryable<ExpansionRecord> query,CancellationToken ct)
    {
        var warehouses=kind=="enderecos"?await Scope("armazens").AsNoTracking().Where(r=>!r.Archived).ToDictionaryAsync(r=>r.Id,ct):[];
        var rows=await query.OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToListAsync(ct);
        return rows.Select(r=>{
            var data=Read(r);
            var label=kind switch {
                "produtos"=>data["sku"]+" · "+r.Name,
                "armazens"=>data["codigo"]+" · "+r.Name,
                "enderecos" when Guid.TryParse(data.GetValueOrDefault("armazem"),out var id) && warehouses.TryGetValue(id,out var parent)=>StockPlace(r,parent),
                "lotes"=>r.Name+" · "+data.GetValueOrDefault("lote")+" · "+data.GetValueOrDefault("local")+" · Livre "+data.GetValueOrDefault("saldo"),
                _=>r.Name
            };
            return new ExpansionOption(r.Id.ToString(),label);
        }).ToArray();
    }
}
