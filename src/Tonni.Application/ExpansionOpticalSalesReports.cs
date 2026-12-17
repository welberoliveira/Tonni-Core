using Tonni.Modules;

namespace Tonni.Application;

public static partial class ExpansionOpticalViews
{
    private sealed record Sold(Entry Sale,string Product,string Name,string Group,decimal Quantity,decimal Total);

    private static IEnumerable<Sold> SoldItems(Store s,Entry sale)
    {
        var lines=sale.Items("itensConfirmados");
        if (lines.Count==0)
        {
            // Antigas vendas simples ainda têm um valor histórico. Nunca recalcular pelo preço atual.
            var id=sale.Text("produto");
            if (id!="" && sale.Text("os")=="" && sale.Text("itensRascunho")=="")
                yield return new(sale,id,s.Name(id),"",sale.Num("quantidade"),sale.Num("valor"));
            yield break;
        }
        var sheet=OpticalSaleSheet.Read(sale.Data)!;
        foreach(var line in sheet.Items.Where(i=>i.Remaining>0))
        {
            var original=lines[line.Line-1];
            var value=line.Subtotal-OpticalSaleSheet.Part(line.Subtotal,line.Returned,line.Quantity);
            yield return new(sale,original["produto"],line.Name,original["grupo"],line.Remaining,value);
        }
    }

    private static void SalesReport(Store s)
    {
        var v=s.View;
        var confirmed=s.All("vendas").Where(row=>row.State is "Confirmada" or "Devolução parcial").ToArray();
        s.Input("q","Pesquisar");
        if (v.Key=="relatorio-comissoes")
        {
            Commissions(s,confirmed);
            return;
        }
        if (v.Key=="produtos-sem-giro")
        {
            var today=s.Today;
            if (!int.TryParse(s.Input("dias","Dias sem giro","number","30"),out var days) || days is <0 or >36500)
                throw new InvalidData("Confira o número de dias sem giro.");
            var group=s.Reference("grupo","Grupo","grupos-produto");
            var last=confirmed.SelectMany(r=>SoldItems(s,r)).GroupBy(x=>x.Product)
                .ToDictionary(g=>g.Key,g=>g.Max(row=>row.Sale.Registered));
            v.Columns=["Produto","Última venda","Dias sem giro","Físico"];
            foreach(var pos in Positions(s).Where(p=>p.Physical>0 && s.Matches(p.Product.Name,p.Product.Text("sku"))
                && (group=="" || p.Product.Text("grupo")==group)))
            {
                var found=last.TryGetValue(pos.Product.Id.ToString(),out var date);
                var elapsed=today.DayNumber-date.DayNumber;
                if(found && elapsed<days) continue;
                s.Row(pos.Product.Link("produtos"),pos.Product.Name,found?Day(date):"Sem vendas",found?elapsed.ToString(Invariant):"—",Qty(pos.Physical));
            }
            v.Hint="Produtos com saldo físico. Sem vendas indica que não há item vendido identificado no histórico.";
            return;
        }
        var range=s.Range();
        var sales=confirmed.Where(row=>InPeriod(row.Registered,range)).ToArray();
        if (v.Key=="produtos-vendidos")
        {
            var group=s.Reference("grupo","Grupo","grupos-produto");
            var product=s.Reference("produto","Produto","produtos");
            v.Columns=["Produto","Unidades","Valor dos itens"];
            v.Hint="Itens mantidos após devoluções e trocas, com ajustes de cada linha e antes dos ajustes gerais. Vendas antigas sem itens identificáveis ficam fora desta consulta.";
            foreach(var lines in sales.SelectMany(r=>SoldItems(s,r)).Where(x=>(group=="" || x.Group==group) &&
                (product=="" || x.Product==product) && s.Matches(x.Name,x.Sale.Name)).GroupBy(x=>x.Product))
            {
                var first=lines.First();
                s.Row("produtos/"+first.Product,first.Name,Qty(lines.Sum(x=>x.Quantity)),Money(lines.Sum(x=>x.Total)));
            }
            return;
        }
        var staff=s.Reference("vendedor","Vendedor","equipe");
        var method=s.Select("meio","Pagamento",confirmed.Select(row=>row.Text("meio")).Where(value=>value!="")
            .Distinct().Order().Select(value=>new ExpansionOption(value,value)));
        var groupBy=s.Choice("agrupar","Agrupar por","Data","Mês","Vendedor","Meio");
        var chosen=sales.Where(item=>(staff=="" || staff==item.Text("vendedor")) && (method=="" || method==item.Text("meio"))
            && s.Matches(item.Name,item.Text("meio"),s.Name(item.Text("vendedor")))).OrderByDescending(r=>r.Registered).ToArray();
        v.Hint="Vendas confirmadas e parcialmente devolvidas na data original. O líquido desconta devoluções e trocas. O crédito aplicado reduz a cobrança.";
        v.Columns=["Venda","Data","Vendedor","Meio","Subtotal","Descontos","Acréscimos","Devoluções","Líquido","Crédito usado","A cobrar"];
        if(groupBy!="") v.Columns=[groupBy,"Vendas",..v.Columns.Skip(4)];
        string[] Totals(IEnumerable<Entry> list)
        {
            decimal Sum(string key) => list.Sum(row=>row.Num(key));
            var discount=list.Sum(r=>r.Num(r.Data.ContainsKey("descontoAplicado")?"descontoAplicado":"desconto"));
            var addition=list.Sum(r=>r.Num(r.Data.ContainsKey("acrescimoAplicado")?"acrescimoAplicado":"acrescimo"));
            var credit=list.Where(r=>r.Data.ContainsKey("recebivel"))
                .Sum(r=>Math.Min(r.Num("credito"),Math.Max(0,r.Num("valor")-r.Num("valorDevolvido"))));
            var returns=Sum("valorDevolvido");
            var net=Sum("valor")-returns;
            return [Money(net+returns+discount-addition),Money(discount),Money(addition),Money(returns),Money(net),Money(credit),
                Money(net-credit)];
        }
        if(groupBy=="")
            foreach(var item in chosen)
                s.Row(item.Link("vendas"),[item.Name,Day(item.Registered),s.Name(item.Text("vendedor")),item.Text("meio"),..Totals([item])]);
        else
            foreach(var list in chosen.GroupBy(row=>groupBy switch {
                "Vendedor"=>s.Name(row.Text("vendedor")),"Meio"=>row.Text("meio"),
                "Mês"=>row.Registered.ToString("MM/yyyy",Invariant),_=>Day(row.Registered)
            }))
                s.Row(null,[list.Key,list.Count().ToString(Invariant),..Totals(list)]);
        if (chosen.Length>0) s.Row(null,[groupBy==""?"Total ("+chosen.Length+")":"Total",groupBy==""?"":chosen.Length.ToString(Invariant),
            ..Enumerable.Repeat("",groupBy==""?2:0),..Totals(chosen)]);
    }

    private static void Commissions(Store s,Entry[] sales)
    {
        var period=s.Month();
        var end=period.AddMonths(1);
        var selected=s.Reference("equipe","Equipe","equipes-comissao");
        var teams=s.All("equipes-comissao").Where(item=>item.Active).Select(item=>
            (Id:item.Id.ToString(), Members:item.Items("membros").Select(m=>m.GetValueOrDefault("responsavel")).Append(item.Text("gerente")).ToHashSet())).ToArray();
        var rules=s.All("regras-comissao").Where(item=>item.Active)
            .OrderByDescending(r=>new[]{"responsavel","equipe","grupo","meio"}.Count(k=>r.Text(k)!="")).ThenByDescending(r=>r.Date("inicio")).ToArray();
        var origin=s.All("receber").ToDictionary(title=>title.Id.ToString(),title=>title.Text("origem"));
        var received=s.All("caixa").Where(row=>row.State=="Confirmado" && row.Text("tipo")=="Entrada" &&
                row.Registered>=period && row.Registered<end && row.Text("origem")!="")
            .GroupBy(row=>origin.GetValueOrDefault(row.Text("origem"),row.Text("origem")))
            .ToDictionary(g=>g.Key,g=>g.Sum(row=>row.Num("valor")));
        s.View.Columns=["Colaborador","Equipe","Sobre vendas","Sobre recebimentos","Comissão"];
        s.View.Hint="Simulação pela regra ativa mais específica na data da venda. Sem regra, vale a taxa individual. A base por recebimento acompanha as entradas confirmadas da competência. Itens devolvidos ficam fora do cálculo.";
        foreach(var person in s.All("equipe").Where(e=>s.Matches(e.Name)))
        {
            var id=person.Id.ToString();
            var membership=teams.Where(t=>t.Members.Contains(id)).Select(t=>t.Id).ToHashSet();
            if (selected!="" && !membership.Contains(selected)) continue;
            decimal bySale=0, byCash=0;
            foreach(var sale in sales.Where(r=>r.Text("vendedor")==id && r.Num("valor")>0))
            {
                var share=Math.Min(1m,received.GetValueOrDefault(sale.Id.ToString())/sale.Num("valor"));
                foreach(var line in SoldItems(s,sale))
                {
                    var rule=rules.FirstOrDefault(r=>(r.Date("inicio") is null || r.Date("inicio")<=sale.Registered)
                        && (r.Text("responsavel")=="" || r.Text("responsavel")==id)
                        && (r.Text("equipe")=="" || membership.Contains(r.Text("equipe")))
                        && (r.Text("grupo")=="" || r.Text("grupo")==line.Group)
                        && (r.Text("meio")=="" || r.Text("meio")==sale.Text("meio")));
                    var commission=line.Total*(rule?.Num("taxa")??person.Num("comissao"))/100;
                    if(rule?.Text("base")=="Recebimento") byCash+=decimal.Round(commission*share,2,MidpointRounding.AwayFromZero);
                    else if(sale.Registered>=period && sale.Registered<end) bySale+=decimal.Round(commission,2,MidpointRounding.AwayFromZero);
                }
            }
            s.Row(s.Can("equipe")?person.Link("equipe"):null,person.Name,selected==""?"Todas":s.Name(selected),Money(bySale),Money(byCash),Money(byCash+bySale));
        }
    }
}
