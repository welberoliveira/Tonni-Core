using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record PortalOrder(string Reference,string Lot,string Date,string Quantity,string Receiver);
public sealed record PortalSelection(string? Section=null,string? Search=null,string? From=null,string? To=null,
    bool Pending=false,bool Late=false,int Page=1);
public sealed record PortalLine(string[] Cells,string Day="",bool Pending=false,bool Late=false);
public sealed record PortalStock(string Key,string Name,string Batch,decimal Free);
public sealed record PortalOverview(string Owner,string Expiration,Dictionary<string,string> Sections,
    string Section,string[] Columns,PortalLine[] Rows,int Count,int Page,PortalStock[] Stock,int Requests,
    decimal Physical,decimal Reserved,int OpenOrders,int Shipped,int Accepted);

public static class DepositorPortal
{
    public const string Key="portal-depositante";
    public const string Requests="solicitacoes-portal";
    public const int PageSize=20;
    private static readonly CultureInfo Br=CultureInfo.GetCultureInfo("pt-BR");
    private sealed record Source(ExpansionRecord Row,Dictionary<string,string> Data)
    {
        public string this[string key]=>Data.GetValueOrDefault(key,"");
        public string Id=>Row.Id.ToString();
        public decimal Number(string key)=>decimal.TryParse(this[key],NumberStyles.Number,CultureInfo.InvariantCulture,out var n)?n:0;
    }
    private static string Display(decimal n)=>n.ToString("N0",Br);
    private static string Currency(decimal n)=>n.ToString("C2",Br);
    private static string Day(string day)=>DateOnly.TryParseExact(day,"yyyy-MM-dd",out var date)?date.ToString("dd/MM/yyyy",Br):"—";
    private static bool Active(ExpansionRecord record,Dictionary<string,string> data) =>
        !record.Archived && record.State=="Ativo" && data.GetValueOrDefault("chavePortal")?.Length==48 &&
        DateOnly.TryParseExact(data.GetValueOrDefault("validade"),"yyyy-MM-dd",out var day) && day>=ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);

    private static async Task<ExpansionRecord?> InitialAsync(TonniDb db,string? token,CancellationToken ct)
    {
        if(db.ProductSlug!="logistica" || token is not {Length:81} || token[32]!='.' ||
            !Guid.TryParseExact(token[..32],"N",out var id) || !token[33..].All(char.IsAsciiHexDigit))return null;
        var row=await db.ExpansionRecords.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(r=>r.Id==id && r.Kind==Key && !r.Archived,ct);
        if(row==null)return null;
        var data=Read(row);
        return Active(row,data) && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token[33..]),
            Encoding.ASCII.GetBytes(data["chavePortal"]))?row:null;
    }

    public static async Task<bool> CheckAccessAsync(TonniDb db,string? token,CancellationToken ct)=>await InitialAsync(db,token,ct)!=null;

    public static async Task<string?> TicketAsync(ExpansionDirectory d,Guid id,CancellationToken ct)
    {
        if(d.Slug!="logistica")throw new MissingRecord();
        d.Resolve(Key);
        var row=await d.Scope(Key).AsNoTracking().SingleOrDefaultAsync(r=>r.Id==id,ct);
        if(row==null)return null;
        var values=Read(row);
        if(!Active(row,values))return null;
        return id.ToString("N")+"."+values["chavePortal"];
    }

    public static async Task<PortalOverview?> VisitAsync(TonniDb db,string? token,PortalSelection selection,
        IReadOnlyList<PortalOrder> orders,bool export,CancellationToken ct)
    {
        var initial=await InitialAsync(db,token,ct);
        if(initial==null)return null;
        var candidate=db.ExpansionRecords.IgnoreQueryFilters().Where(r=>r.Id==initial.Id && r.Kind==Key && !r.Archived);
        if(db.Database.CurrentTransaction==null)throw new InvalidOperationException("O portal exige uma transação.");
        if(!await DbScope.LockCompanyAsync(db,initial.CompanyId,ct,true) ||
            !await DbScope.LockActiveBranchAsync(db,initial.CompanyId,initial.BranchId,ct))return null;
        // Conferir novamente com a filial bloqueada. Uma revogação anterior à leitura prevalece.
        var access=await candidate.SingleOrDefaultAsync(r=>r.CompanyId==initial.CompanyId && r.BranchId==initial.BranchId,ct);
        if(access==null)return null;
        var fields=Read(access);
        if(!Active(access,fields) || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token![33..]),
            Encoding.ASCII.GetBytes(fields["chavePortal"])))return null;
        var scope=db.ExpansionRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(r=>!r.Archived && r.CompanyId==access.CompanyId && r.BranchId==access.BranchId);
        if(!Guid.TryParse(fields.GetValueOrDefault("depositante"),out var ownerId))return null;
        var owner=await scope.SingleOrDefaultAsync(r=>r.Id==ownerId && r.Kind=="depositantes" && r.State=="Ativo",ct);
        if(owner==null)return null;
        var today=ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        var ownerKey=ownerId.ToString();
        bool billing=fields.GetValueOrDefault("financeiro")=="true";
        var tabs=new Dictionary<string,string> {
            ["estoque"]="Estoque",["produtos"]="Por produto",["pedidos"]="Pedidos",["solicitacoes"]="Solicitações",
            ["recebimento"]="Recebimento",["docas"]="Docas",["expedicao"]="Expedição",["movimentos"]="Movimentações",
            ["validade"]="Validade",["devolucoes"]="Devoluções"
        };
        if(billing){tabs["faturamento"]="Faturamento";tabs["precos"]="Preços";tabs["faturas"]="Faturas";}
        var section=string.IsNullOrEmpty(selection.Section)?"estoque":selection.Section;
        if(!tabs.ContainsKey(section) || orders.Count>0 && (section!="solicitacoes" || export))return null;
        var query=selection.Search?.Trim()??"";
        var from=selection.From??"";
        var to=selection.To??"";
        if(query.Length>120 || from!="" && Day(from)=="—" || to!="" && Day(to)=="—" ||
            to!="" && string.CompareOrdinal(from,to)>0)throw new InvalidData("Confira a pesquisa e o intervalo de datas.");
        async Task<Source[]> Owned(string kind)
        {
            var found=await scope.Where(x=>x.Kind==kind && x.Data.Contains(ownerKey)).OrderByDescending(x=>x.Changed)
                .ThenBy(x=>x.Id).ToListAsync(ct);
            return found.Select(x=>new Source(x,Read(x))).Where(x=>x["depositante"]==ownerKey).ToArray();
        }
        var lots=await Owned("lotes");
        var stock=lots.ToDictionary(x=>x.Id);
        async Task<Source[]> ByLot(string kind)
        {
            if(stock.Count==0)return [];
            var records=await scope.Where(x=>x.Kind==kind).OrderByDescending(x=>x.Changed).ThenBy(x=>x.Id).ToListAsync(ct);
            return records.Select(x=>new Source(x,Read(x))).Where(x=>stock.ContainsKey(x["lote"])).ToArray();
        }
        var productIds=lots.Select(x=>Guid.TryParse(x["produto"],out var product)?product:Guid.Empty).Distinct().ToArray();
        var products=(await scope.Where(x=>x.Kind=="produtos" && productIds.Contains(x.Id)).ToListAsync(ct))
            .ToDictionary(x=>x.Id.ToString(),x=>Read(x).GetValueOrDefault("sku",""));
        string Sku(Source x)=>products.GetValueOrDefault(x["produto"],"");
        var options=lots.Where(x=>x.Row.State=="Alocado" && x.Number("saldo")>0)
            .Select(x=>new PortalStock(x.Id,x.Row.Name,x["lote"],x.Number("saldo"))).ToArray();
        var placed=await ByLot("pedidos");
        var shipments=await ByLot("entregas");
        var requested=await Owned(Requests);
        var accepted=0;
        if(orders.Count>0)
        {
            var additions=PrepareOrders(orders,lots,requested,access,ownerKey,today);
            db.ExpansionRecords.AddRange(additions);
            accepted=additions.Length;
            requested=[..additions.Select(r=>new Source(r,Read(r))),..requested];
        }
        var rows=new List<PortalLine>();
        string[] header;
        switch(section)
        {
            case "produtos":
                header=["SKU","Produto","Lotes","Posições","Físico","Reservado","Livre"];
                foreach(var group in lots.GroupBy(x=>x["produto"]!=""?x["produto"]:x.Row.Name))
                    rows.Add(new([Sku(group.First()),group.First().Row.Name,Display(group.Count()),
                        Display(group.Select(x=>x["local"]).Where(s=>s!="").Distinct().Count()),Display(group.Sum(x=>x.Number("fisico"))),
                        Display(group.Sum(x=>x.Number("reservado"))),Display(group.Sum(x=>x.Number("saldo")))]));
                break;
            case "validade":
                header=["Produto","Lote","Entrada","Validade","Situação","Físico"];
                foreach(var x in lots.Where(x=>x.Number("fisico")>0).OrderBy(x=>x["validade"]==""?"9999":x["validade"]))
                    rows.Add(new([x.Row.Name,x["lote"],Day(x["data"]),Day(x["validade"]),x["validade"]==""?"Não informada":
                        string.CompareOrdinal(x["validade"],today)<0?"Vencido":"No prazo",Display(x.Number("fisico"))],x["validade"]));
                break;
            case "pedidos" or "solicitacoes":
                header=["Referência","Produto","Lote","Data pedida","Quantidade","Situação"];
                foreach(var x in section=="pedidos"?placed:requested)
                {
                    if(!stock.TryGetValue(x["lote"],out var lot))continue;
                    bool pending=x.Row.State is not ("Entregue" or "Cancelado" or "Recusada" or "Aprovada");
                    rows.Add(new([x.Row.Name,lot.Row.Name,lot["lote"],Day(x["data"]),x["quantidade"],x.Row.State],x["data"],pending,
                        pending && x["data"]!="" && string.CompareOrdinal(x["data"],today)<0));
                }
                break;
            case "recebimento":
                header=["Entrada","Produto","Lote","Documento","Quantidade","Situação"];
                foreach(var x in lots)rows.Add(new([Day(x["data"]),x.Row.Name,x["lote"],x["documento"],x["quantidade"],x.Row.State],x["data"]));
                break;
            case "docas":
                header=["Agenda","Data","Tipo","Situação"];
                foreach(var x in await Owned("docas"))rows.Add(new([x.Row.Name,Day(x["data"]),x["tipo"],x.Row.State],x["data"]));
                break;
            case "expedicao":
                header=["Romaneio","Produto","Lote","Saída","Entrega","Quantidade","Situação"];
                foreach(var x in shipments)rows.Add(new([x.Row.Name,stock[x["lote"]].Row.Name,stock[x["lote"]]["lote"],Day(x["expedidoEm"]),
                    Day(x["entregueEm"]),x["quantidade"],x.Row.State],x["expedidoEm"]));
                break;
            case "movimentos":
                header=["Data","Produto","Lote","Operação","Variação física","Reserva"];
                foreach(var x in await ByLot("movimentacoes"))rows.Add(new([Day(x["data"]),stock[x["lote"]].Row.Name,stock[x["lote"]]["lote"],
                    x.Row.State.StartsWith("Transferência para ",StringComparison.Ordinal)?"Transferência":x.Row.State,x["quantidade"],x["reserva"]],x["data"]));
                break;
            case "devolucoes":
                header=["Referência","Produto","Data","Quantidade","Situação"];
                foreach(var x in await ByLot("devolucoes"))rows.Add(new([x.Row.Name,stock[x["lote"]].Row.Name,Day(x["data"]),x["quantidade"],x.Row.State],x["data"]));
                break;
            case "faturamento":
                header=["Serviço","Competência","Quantidade","Valor","Situação"];
                foreach(var x in (await Owned("faturamento")).Where(x=>x.Row.State is "Aprovado" or "Faturado"))
                    rows.Add(new([x.Row.Name,x["competencia"],x["quantidade"],Currency(x.Number("valor")),x.Row.State],x["competencia"]+"-01"));
                break;
            case "precos":
                header=["Regra","Modo","Início","Fim","Preço","Franquia","Mínimo"];
                foreach(var x in (await Owned("regras-armazenagem")).Where(x=>x.Row.State=="Ativo"))
                    rows.Add(new([x.Row.Name,x["modo"],Day(x["inicio"]),Day(x["fim"]),Currency(x.Number("custo")),x["franquia"],
                        Currency(x.Number("minimo"))],x["inicio"]));
                break;
            case "faturas":
                header=["Fatura","Competência","Vencimento","Total","Saldo","Situação"];
                foreach(var x in (await Owned("faturas-transporte")).Where(x=>x.Row.State is "Em aberto" or "Parcial" or "Quitada"))
                    rows.Add(new([x.Row.Name,x["competencia"],Day(x["vencimento"]),Currency(x.Number("valor")),Currency(x.Number("saldo")),x.Row.State],x["vencimento"]));
                break;
            default:
                header=["SKU","Produto","Lote","Local","Físico","Reservado","Livre","Situação"];
                foreach(var x in lots)rows.Add(new([Sku(x),x.Row.Name,x["lote"],x["local"],Display(x.Number("fisico")),
                    Display(x.Number("reservado")),Display(x.Number("saldo")),x.Row.State],x["data"]));
                break;
        }
        var filtered=rows.Where(r=>(query=="" || r.Cells.Any(c=>c.Contains(query,StringComparison.OrdinalIgnoreCase))) &&
            (section=="produtos" || (from=="" || string.CompareOrdinal(r.Day,from)>=0) && (to=="" || r.Day!="" && string.CompareOrdinal(r.Day,to)<=0)) &&
            (section is not ("pedidos" or "solicitacoes") || (!selection.Pending || r.Pending) && (!selection.Late || r.Late))).ToArray();
        var page=Math.Clamp(selection.Page,1,Math.Max(1,(filtered.Length+PageSize-1)/PageSize));
        fields["acessos"]=(long.Parse(fields["acessos"],CultureInfo.InvariantCulture)+1).ToString(CultureInfo.InvariantCulture);
        fields["ultimaConsulta"]=DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy HH:mm",Br);
        access.Data=System.Text.Json.JsonSerializer.Serialize(fields);
        await db.SaveChangesAsync(ct);
        return new(owner.Name,Day(fields["validade"]),tabs,section,header,
            export?filtered:filtered.Skip((page-1)*PageSize).Take(PageSize).ToArray(),filtered.Length,page,
            section=="solicitacoes"?options:[],requested.Count(x=>x.Row.State=="Pendente"),
            lots.Sum(x=>x.Number("fisico")),lots.Sum(x=>x.Number("reservado")),
            placed.Count(x=>x.Row.State is not ("Entregue" or "Cancelado")),shipments.Count(x=>x.Row.State=="Em rota"),accepted);
    }

    public static async Task<PortalOrder[]> ParseAsync(byte[] csv,CancellationToken ct)
    {
        if(csv.Length is 0 or >98304)throw new InvalidData("O limite da planilha é 96 KB.");
        using var stream=new MemoryStream(csv,false);
        var (rows,_)=await ImportSheet.ReadAsync(new("pedidos.csv",stream,csv.Length),50,98304,ct);
        if(rows.Count is <2 or >51 || rows.Any(x=>x.Error!=null || x.Cells.Count!=5 || x.Cells.Values.Any(c=>c.Formula)))
            throw new InvalidData("Confira as cinco colunas e use de 1 a 50 linhas sem fórmulas.");
        var keys=rows[0].Cells.Keys.Order().ToArray();
        if(!keys.Select(k=>ImportSheet.Key(rows[0].Cells[k].Value)).SequenceEqual(
            new[]{"REFERENCIA","LOTE","DATA","QUANTIDADE","DESTINATARIO"}))
            throw new InvalidData("Use os títulos e a ordem do modelo CSV.");
        return rows.Skip(1).Select(row=>{
            string Cell(int i)=>row.Cells.TryGetValue(keys[i],out var cell)?cell.Value.Trim():"";
            return new PortalOrder(Cell(0),Cell(1),Cell(2),Cell(3),Cell(4));
        }).ToArray();
    }

    // O pedido externo só entra na fila depois da revisão. Nunca assumir o depositante do arquivo.
    private static ExpansionRecord[] PrepareOrders(IReadOnlyList<PortalOrder> orders,Source[] lots,Source[] previous,
        ExpansionRecord access,string owner,string today)
    {
        if(orders.Count>50)throw new InvalidData("Envie até 50 linhas por vez.");
        var result=new List<ExpansionRecord>();
        var available=lots.ToDictionary(x=>x.Id,x=>x.Number("saldo"));
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var input in orders)
        {
            var name=input.Reference.Trim();
            var destination=input.Receiver.Trim();
            var date=input.Date.Trim();
            if(name.Length is <1 or >120 || destination.Length is <1 or >180 || name.Any(char.IsControl) || destination.Any(char.IsControl)
                || !seen.Add(name))throw new InvalidData("Informe uma referência distinta e o destinatário em cada linha.");
            if(!int.TryParse(input.Quantity.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out var amount) || amount is <1 or >99999999)
                throw new InvalidData("Use quantidades inteiras positivas.");
            if(!DateOnly.TryParseExact(date,"yyyy-MM-dd",out _) || string.CompareOrdinal(date,today)<0)
                throw new InvalidData("Escolha uma data de entrega de hoje em diante.");
            var key=input.Lot.Trim();
            var candidates=lots.Where(x=>key!="" && (x.Id==key || string.Equals(x["lote"],key,StringComparison.OrdinalIgnoreCase))).ToArray();
            if(candidates.Length!=1)throw new InvalidData("Lote indisponível ou ambíguo. Confira o lote ou selecione-o no formulário.");
            var lot=candidates[0];
            var existing=previous.FirstOrDefault(x=>string.Equals(x.Row.Name,name,StringComparison.OrdinalIgnoreCase));
            if(existing!=null)
            {
                if(existing["lote"]!=lot.Id || existing["data"]!=date || existing.Number("quantidade")!=amount || existing["destinatario"]!=destination)
                    throw new InvalidData("Uma referência já está em uso. Confira os pedidos e as solicitações.");
                continue;
            }
            if(lot.Row.State!="Alocado" || (available[lot.Id]-=amount)<0 || lot["validade"]!="" && string.CompareOrdinal(lot["validade"],date)<0)
                throw new InvalidData("Confira a quantidade livre, a alocação e a validade do lote. Nenhuma linha foi enviada.");
            var data=new Dictionary<string,string> {
                ["nome"]=name,["depositante"]=owner,["lote"]=lot.Id,["quantidade"]=amount.ToString(CultureInfo.InvariantCulture),
                ["data"]=date,["destinatario"]=destination,["origem"]=Read(access)["codigo"]
            };
            result.Add(new ExpansionRecord{CompanyId=access.CompanyId,BranchId=access.BranchId,Kind=Requests,Name=name,
                State="Pendente",AuthorId=access.AuthorId,Changed=DateTimeOffset.UtcNow,Data=System.Text.Json.JsonSerializer.Serialize(data)});
        }
        return result.ToArray();
    }
}

internal sealed partial class ExpansionWorkflow
{
    private async Task ReviewPortalOrderAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        if(action=="recusar-solicitacao")
        {
            data["motivo"]=fields["motivo"];
            row.State="Recusada";
            return;
        }
        var lot=await RefAsync("lotes",data,"lote",ct);
        var stock=Read(lot);
        Need(stock.GetValueOrDefault("depositante")==data["depositante"] && lot.State=="Alocado" &&
            Number(stock,"saldo")>=Number(data,"quantidade"),"Confira o depositante e o saldo livre do lote.");
        await directory.CheckPickingDateAsync(stock,data["data"],ct);
        var draft=new Dictionary<string,string>{
            ["nome"]=row.Name,["lote"]=data["lote"],["quantidade"]=data["quantidade"],["data"]=data["data"],
            ["obs"]="Destinatário do portal · "+data["destinatario"],["origemPortal"]=row.Id.ToString()
        };
        var order=Add("pedidos",row.Name,"Aguardando separação",draft);
        directory.RecordLinkedEvent(order,"Aprovação pelo armazém");
        data["pedido"]=order.Id.ToString();
        row.State="Aprovada";
    }
}
