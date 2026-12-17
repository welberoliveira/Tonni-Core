using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record OpticalRefundLine(int Line, decimal Quantity, decimal Amount);
public sealed record OpticalRefund(DateTimeOffset Created, string Type, string Reason, OpticalRefundLine[] Items,
    decimal Cash, decimal Credit, decimal Installments, decimal Bonus, Guid[] Exchanges);
public sealed record OpticalSaleItem(int Line, Guid Product, string Name, bool Tracked, decimal Quantity, decimal Price,
    decimal Subtotal, decimal Net, decimal Returned)
{
    public decimal Remaining => Quantity - Returned;

    // O valor acumulado inclui o eventual centavo residual na última unidade.
    public decimal Portion(decimal units) => OpticalSaleSheet.Part(Net, Returned + units, Quantity)
        - OpticalSaleSheet.Part(Net, Returned, Quantity);
}

public sealed record OpticalSaleSheet(OpticalSaleItem[] Items, OpticalRefund[] History, decimal Total)
{
    public decimal Reversed => History.Sum(h => h.Items.Sum(i => i.Amount));
    public decimal Current => Total - Reversed;

    internal static decimal Part(decimal amount, decimal count, decimal total) =>
        count == total ? amount : decimal.Round(amount * count / total, 2, MidpointRounding.AwayFromZero);

    public static OpticalSaleSheet? Read(IReadOnlyDictionary<string,string> data)
    {
        if (!data.TryGetValue("itensConfirmados", out var json)) return null;
        var entries = JsonSerializer.Deserialize<Dictionary<string,string>[]>(json) ?? [];
        if (entries.Length == 0) return null;
        var history = data.TryGetValue("retornosVenda", out var saved)
            ? JsonSerializer.Deserialize<OpticalRefund[]>(saved) ?? [] : Array.Empty<OpticalRefund>();
        var prior = history.SelectMany(h=>h.Items).GroupBy(i=>i.Line).ToDictionary(g=>g.Key,g=>g.Sum(i=>i.Quantity));
        decimal Amount(string value) => decimal.Parse(value,CultureInfo.InvariantCulture);
        var total = Amount(data["valor"]);
        var weight = entries.Sum(e=>Amount(e["total"]));
        // Uma venda com todos os itens gratuitos pode ter um acréscimo geral.
        var basis = weight > 0 ? weight : entries.Sum(e=>Amount(e["quantidade"]));
        var items = new List<OpticalSaleItem>();
        decimal accumulated = 0, assigned = 0;
        foreach (var entry in entries)
        {
            var quantity = Amount(entry["quantidade"]);
            var subtotal = Amount(entry["total"]);
            accumulated += weight > 0 ? subtotal : quantity;
            var value = Part(total,accumulated,basis);
            var line = items.Count + 1;
            items.Add(new(line,Guid.Parse(entry["produto"]),entry["nome"],entry["estoque"]=="1",
                quantity,Amount(entry["preco"]),subtotal,value-assigned,prior.GetValueOrDefault(line)));
            assigned = value;
        }
        return new(items.ToArray(),history,total);
    }
}

internal sealed partial class ExpansionWorkflow
{
    private static OpticalSaleSheet SaleSheet(Dictionary<string,string> data) => OpticalSaleSheet.Read(data)
        ?? throw new InvalidData("A venda não tem o registro original dos itens. Confira o histórico antes de alterar o estoque.");

    private static OpticalRefundLine[] SelectRefund(OpticalSaleSheet sheet, Dictionary<string,string> fields,
        List<Dictionary<string,string>>? rows, bool cancel)
    {
        var chosen = new Dictionary<int,decimal>();
        if (cancel)
        {
            foreach (var item in sheet.Items) chosen.Add(item.Line,item.Quantity);
        }
        else if (rows is { Count: > 0 })
        {
            Need(!fields.ContainsKey("produto") && !fields.ContainsKey("quantidade") && rows.Count <= sheet.Items.Length,
                "Escolha os itens da venda uma única vez.");
            foreach (var row in rows)
            {
                if (Value(row,"selecionado") != "true") continue;
                if (!int.TryParse(Value(row,"linha"),NumberStyles.None,CultureInfo.InvariantCulture,out var index)
                    || index < 1 || index > sheet.Items.Length || Key(row,"produto")!=sheet.Items[index-1].Product
                    || !decimal.TryParse(Value(row,"quantidade"),NumberStyles.None,CultureInfo.InvariantCulture,out var qty)
                    || !chosen.TryAdd(index,qty))
                    throw new InvalidData("Confira as linhas e as quantidades selecionadas.");
            }
        }
        else if (fields.ContainsKey("produto"))
        {
            var product = Key(fields,"produto");
            var matches = sheet.Items.Where(item=>item.Product==product && item.Remaining>0
                && (!fields.ContainsKey("linha") || Number(fields,"linha")==item.Line)).ToArray();
            Need(matches.Length == 1,"Escolha uma linha da venda com quantidade disponível para o produto.");
            chosen.Add(matches[0].Line,Number(fields,"quantidade"));
        }
        Need(chosen.Count>0,"Selecione ao menos um item da venda para devolver.");
        return chosen.OrderBy(x=>x.Key).Select(pair=>{
            var item = sheet.Items[pair.Key-1];
            Need(pair.Value>0 && pair.Value==decimal.Truncate(pair.Value) && pair.Value<=item.Remaining,
                "A quantidade supera o saldo do item ou é inválida. Confira a linha "+pair.Key+".");
            return new OpticalRefundLine(item.Line,pair.Value,item.Portion(pair.Value));
        }).ToArray();
    }

    private void DuplicateOpticalSale(ExpansionRecord sale, Dictionary<string,string> data)
    {
        var sheet=SaleSheet(data);
        var lines=sheet.Items.Select(i=>{
            var difference=i.Subtotal - i.Price*i.Quantity;
            var line=new Dictionary<string,string> { ["produto"]=i.Product.ToString(),["quantidade"]=Format(i.Quantity),
                ["preco"]=Format(i.Price) };
            if(difference!=0) line[difference>0?"acrescimo":"desconto"]=Format(Math.Abs(difference));
            return line;
        }).ToArray();
        var copy=new Dictionary<string,string> {
            ["nome"]="Cópia · "+sale.Name[..Math.Min(220,sale.Name.Length)],
            ["quantidade"]=lines[0]["quantidade"], ["itensRascunho"]=JsonSerializer.Serialize(lines)
        };
        foreach(var key in new[]{"cliente","origemCliente","vendedor","meio","obs","desconto","acrescimo","descontoPct","acrescimoPct","parcelas"})
            if(data.TryGetValue(key,out var value)) copy[key]=value;
        var draft=Add("vendas",copy["nome"],"Rascunho",copy);
        data["ultimaCopia"]=draft.Id.ToString();
    }

    private async Task<List<ExpansionRecord>> SaleRowsAsync(string kind, string field, Guid id, CancellationToken ct)
    {
        var reference=id.ToString();
        var rows=await directory.Scope(kind).Where(r=>!r.Archived && r.Data.Contains(reference)).ToListAsync(ct);
        return rows.Where(r=>Value(Read(r),field)==reference).ToList();
    }

    private async Task ReverseSaleAsync(ExpansionRecord sale, Dictionary<string,string> data, string action,
        Dictionary<string,string> fields, List<Dictionary<string,string>>? rows, CancellationToken ct, ExpansionRecord? trade=null)
    {
        directory.Access.Require(Permission.Finance);
        var cancel=action=="cancelar-venda";
        var exchange=trade!=null || Value(fields,"destino")=="Crédito de troca";
        Need(sale.State=="Confirmada" || !cancel && sale.State=="Devolução parcial","A venda não permite esta operação.");
        var reason=Value(fields,trade==null?"motivo":"obs").Trim();
        Need(reason.Length is >0 and <=1000,"Informe o motivo da operação em até 1.000 caracteres.");
        if (cancel)
        {
            var documents=await SaleRowsAsync("fiscal","venda",sale.Id,ct);
            Need(documents.Count==0 || reason.Length>=15,"Há documento fiscal vinculado. Informe um motivo de pelo menos 15 caracteres.");
            Need(documents.All(document=>document.State is "Rascunho" or "Cancelado" or "Inutilizado" or "Rejeitado"),
                "Confira a situação fiscal e regularize o documento vinculado antes de cancelar a venda.");
        }
        var sheet=SaleSheet(data);
        var selection=SelectRefund(sheet,fields,rows,cancel);
        var total=selection.Sum(i=>i.Amount);
        var remaining=sheet.Current-total;
        var complete=selection.Sum(i=>i.Quantity)==sheet.Items.Sum(i=>i.Remaining);
        Need(remaining>=0 && (!complete || remaining==0),"Confira o valor restante da venda.");
        var credit=Number(data,"credito");
        var originalCharge=Number(data,"recebivel");
        Need(sheet.Total==originalCharge+credit,"A cobrança original não confere com os créditos da venda.");
        var onAccount=Value(data,"meio")=="Crediário" && originalCharge>0;
        if(!cancel && !exchange)
        {
            Need(!onAccount,"Para crediário, cancele a venda integralmente se as parcelas estiverem abertas ou use troca após a quitação.");
            Need(credit==0,"Para restituir o cashback usado, cancele a venda integralmente. Para trocar itens, gere crédito de troca.");
        }
        var titles=await SaleRowsAsync("receber","origem",sale.Id,ct);
        if(onAccount)
        {
            Need(titles.Count>0 && titles.Sum(t=>Number(Read(t),"valor"))==originalCharge,
                "As parcelas originais da venda foram alteradas.");
            if(exchange) Need(titles.All(t=>t.State=="Quitado" && Number(Read(t),"saldo")==0 && !Read(t).ContainsKey("saldoTransferido")),
                "Quite o crediário antes de gerar crédito de troca.");
            else Need(titles.All(t=>t.State=="Em aberto" && Number(Read(t),"saldo")==Number(Read(t),"valor")),
                "Há parcelas com baixa ou renegociação. O cancelamento exige as parcelas originais em aberto.");
        }
        else Need(titles.Count==0,"Há títulos associados à venda. Confira o financeiro.");
        var cash=exchange || onAccount ? 0 : cancel ? originalCharge : total;
        if(cash>0)
        {
            var entries=await SaleRowsAsync("caixa","origem",sale.Id,ct);
            var receipts=entries.Where(e=>e.State=="Confirmado").Select(Read)
                .Sum(e=>Number(e,"valor")*(Value(e,"tipo")=="Entrada"?1:-1));
            Need(receipts>=cash,"A saída excede o valor disponível no caixa desta venda.");
        }
        var due=Value(fields,"prazo",DateTime.Today.AddDays(90).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
        if(exchange)
        {
            Need(selection.All(i=>i.Amount>0),"O item precisa ter valor líquido positivo para gerar crédito.");
            Need(string.CompareOrdinal(due,Today())>=0,"O crédito de troca não pode nascer vencido.");
            if(trade!=null) Need(Value(fields,"cliente",data["cliente"])==data["cliente"],"A troca deve pertencer ao cliente da venda.");
        }
        var restored=new List<(ExpansionRecord Row,Dictionary<string,string> Values)>();
        if(cancel && credit>0)
        {
            var uses=JsonSerializer.Deserialize<Dictionary<Guid,decimal>>(Value(data,"creditosAplicados","{}")) ?? [];
            Need(uses.Values.Sum()==credit,"Os créditos originais não conferem com a venda.");
            foreach(var (id,amount) in uses)
            {
                var source=await directory.GetAsync("cashback",id,ct);
                var original=Read(source);
                var balance=Number(original,"saldo")+amount;
                Need(source.State is "Disponível" or "Usado" or "Vencido" && original["cliente"]==data["cliente"]
                    && balance<=Number(original,"valor"),"O crédito utilizado foi alterado. Confira a conta do cliente.");
                original["saldo"]=Format(balance);
                original["status"]=string.CompareOrdinal(Value(original,"validade"),Today())<0?"Vencido":"Disponível";
                restored.Add((source,original));
            }
        }
        // Um crédito promocional já gasto não pode ficar descoberto após a devolução.
        var newBonus=Number(data,"novoCashback");
        var bonus=OpticalSaleSheet.Part(newBonus,sheet.Total-remaining,sheet.Total)-sheet.History.Sum(h=>h.Bonus);
        var earned=bonus==0 ? null : (await SaleRowsAsync("cashback","venda",sale.Id,ct)).SingleOrDefault();
        if(bonus>0) Need(earned!=null && Number(Read(earned),"saldo")>=bonus,
            "O cashback gerado pela venda já foi utilizado. Regularize o crédito antes do estorno.");
        var order=cancel && data.ContainsKey("os") ? await RefAsync("ordens-servico",data,"os",ct) : null;
        if(order!=null) Need(order.State=="Entregue" && Value(Read(order),"venda")==sale.Id.ToString(),
            "A ordem de serviço já foi alterada.");
        foreach(var (source,values) in restored)
        {
            source.State=values["status"];
            directory.Write(source,values,true);
            await UpdateExchangeBalanceAsync(values,sale.Id,ct);
        }
        if(earned!=null)
        {
            var values=Read(earned);
            var available=Number(values,"saldo")-bonus;
            values["saldo"]=Format(available);
            values["valor"]=Format(Number(values,"valor")-bonus);
            if(available==0) earned.State=values["status"]=Number(values,"valor")==0 ? "Cancelado" : "Usado";
            directory.Write(earned,values,true);
        }
        if(cancel)
        {
            foreach(var title in titles)
            {
                var values=Read(title);
                values["saldo"]="0";
                title.State="Cancelado";
                directory.Write(title,values,true);
            }
        }
        var exchanges=new List<Guid>();
        foreach(var line in selection)
        {
            var item=sheet.Items[line.Line-1];
            if(item.Tracked)
                await AdjustOpticalAsync(sale.Id,item.Product,line.Quantity,order==null?0:line.Quantity,
                    cancel?"Estorno da venda":exchange?"Retorno por troca":"Devolução",ct);
            if(exchange)
            {
                var values=trade==null ? new Dictionary<string,string> {
                    ["nome"]="Troca · "+item.Name,["data"]=Today(),["venda"]=sale.Id.ToString(),
                    ["produto"]=item.Product.ToString(),["quantidade"]=Format(line.Quantity),["obs"]=reason
                } : fields;
                var entry=trade??Add("trocas",values["nome"],"Disponível",values);
                values["prazo"]=due;
                values["cliente"]=data["cliente"];
                if(string.IsNullOrWhiteSpace(Value(values,"data"))) values["data"]=Today();
                values["linha"]=Format(line.Line);
                values["saldo"]=values["valor"]=Format(line.Amount);
                var token=Add("cashback","Crédito de troca · "+entry.Name,"Disponível",new(){
                    ["cliente"]=data["cliente"],["tipo"]="Crédito",["status"]="Disponível",["prazo"]=due,["validade"]=due,
                    ["valor"]=values["valor"],["saldo"]=values["valor"],["troca"]=entry.Id.ToString()
                });
                values["credito"]=token.Id.ToString();
                entry.State="Disponível";
                if(trade==null) directory.Write(entry,values);
                exchanges.Add(entry.Id);
            }
        }
        if(cash>0)
        {
            var payment=new Dictionary<string,string>(data){["data"]=Today()};
            AddCash(sale,cash,payment,"Saída");
        }
        if(order!=null)
        {
            var service=Read(order);
            service.Remove("venda");
            service.Remove("entregueEm");
            service["reservas"]=JsonSerializer.Serialize(sheet.Items.Where(i=>i.Tracked).Select(i=>new{
                produto=i.Product.ToString(),quantidade=Format(i.Quantity)
            }));
            order.State="Pronta";
            directory.Write(order,service,true);
            await SyncTrackingAsync(order,ct);
        }
        if(complete)
            foreach(var followup in await SaleRowsAsync("pos-venda","venda",sale.Id,ct))
            {
                if(followup.State!="Pendente") continue;
                followup.State="Cancelado";
                directory.Write(followup,Read(followup),true);
            }
        var kind=cancel?"Cancelamento":exchange?"Troca":"Devolução";
        var entryLog=new OpticalRefund(DateTimeOffset.UtcNow,kind,reason,selection,cash,exchange?total:cancel?credit:0,
            cancel && onAccount?originalCharge:0,bonus,exchanges.ToArray());
        data["retornosVenda"]=JsonSerializer.Serialize(sheet.History.Append(entryLog));
        data["valorDevolvido"]=Format(sheet.Total-remaining);
        data["valorAtual"]=Format(remaining);
        sale.State=cancel?"Cancelada":complete?"Devolvida":"Devolução parcial";
    }

    private async Task ActExchangeAsync(ExpansionRecord trade,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        directory.Access.Require(Permission.Finance);
        if(action=="inutilizar-credito")
        {
            var credit=await RefAsync("cashback",data,"credito",ct);
            var token=Read(credit);
            Need(Value(token,"troca")==trade.Id.ToString() && credit.State=="Disponível" &&
                Number(token,"saldo")==Number(data,"valor"),"Este crédito já foi usado ou está indisponível.");
            token["status"]=credit.State=trade.State="Inutilizado";
            token["saldo"]=data["saldo"]="0";
            token["motivoInutilizacao"]=data["motivoInutilizacao"]=fields["motivo"];
            directory.Write(credit,token,true);
            return;
        }
        var sale=await RefAsync("vendas",data,"venda",ct);
        var values=Read(sale);
        if(fields.TryGetValue("linha",out var index)) data["linha"]=index;
        await ReverseSaleAsync(sale,values,action,data,null,ct,trade);
        directory.Write(sale,values,true);
    }

    private async Task UpdateExchangeBalanceAsync(Dictionary<string,string> credit, Guid sale, CancellationToken ct)
    {
        if(!credit.ContainsKey("troca")) return;
        var exchange=await RefAsync("trocas",credit,"troca",ct);
        var values=Read(exchange);
        var delta=Number(values,"saldo")-Number(credit,"saldo");
        var uses=OpticalExchangeUse.Read(values);
        uses.Add(new(Today(),sale,delta));
        values["usos"]=JsonSerializer.Serialize(uses);
        values["saldo"]=credit["saldo"];
        exchange.State=credit["status"]=="Disponível" && Number(credit,"saldo")<Number(values,"valor")
            ? "Parcialmente utilizado" : credit["status"];
        directory.Write(exchange,values,true);
    }
}
