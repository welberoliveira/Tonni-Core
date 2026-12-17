using Tonni.Modules;

namespace Tonni.Application;

public static partial class ExpansionOpticalViews
{
    private sealed record Position(Entry Product, decimal Physical, decimal Reserved)
    {
        public decimal Available => Physical-Reserved;
        public bool Below => Product.Num("minimo")>0 && Available<Product.Num("minimo");
    }

    private static IEnumerable<Position> Positions(Store s)
    {
        var positions=s.All("estoque").ToLookup(row=>row.Text("produto"));
        return s.All("produtos").Where(p=>p.Active && p.Text("semEstoque")!="true").Select(product=>
        {
            var stock=positions[product.Id.ToString()];
            return new Position(product,stock.Sum(r=>r.Num("fisico")),stock.Sum(r=>r.Num("reservado")));
        });
    }

    private static void Inventory(Store s)
    {
        var v=s.View;
        s.Input("q","Produto, SKU ou código de barras");
        var group=s.Reference("grupo","Grupo","grupos-produto");
        var supplier=v.Key is "estoque" or "relatorio-estoque" ? s.Reference("fornecedor","Fornecedor","fornecedores") : "";
        bool Match(Entry item) => s.Matches(item.Name,item.Text("barra"),item.Text("sku")) &&
            (group=="" || item.Text("grupo")==group) && (supplier=="" || item.Text("fornecedor")==supplier ||
                item.Items("fornecedores").Any(r=>r.GetValueOrDefault("fornecedor")==supplier));
        var positions=Positions(s).Where(r=>Match(r.Product)).ToArray();
        if (v.Key is "vitrine" or "etiquetas" or "pdv")
        {
            var point=v.Key=="pdv";
            v.Columns=point ? ["Produto","SKU","Código de barras","Preço","Disponível","Venda"] :
                ["Produto","SKU","Código de barras","Marca","Modelo","Preço"];
            var free=positions.ToDictionary(p=>p.Product.Id,p=>p.Available);
            if (point)
            {
                v.Hint="Escolha o produto para iniciar a venda. Confira cliente e pagamento antes de confirmar a baixa na ficha da venda.";
                s.Link("vendas","Minhas vendas");
                s.Link("ordens-servico");
            }
            foreach(var item in s.All("produtos").Where(r=>r.Active && Match(r)))
            {
                if (v.Key=="vitrine" && item.Text("vitrine")!="true") continue;
                if (point)
                {
                    var service=item.Text("semEstoque")=="true";
                    var requiresOrder=item.Text("somenteOs")=="true";
                    var canSell=!requiresOrder && (service || free.GetValueOrDefault(item.Id)>0);
                    s.Row(canSell?"vendas/novo?produto="+item.Id:item.Link("produtos"),item.Name,item.Text("sku"),item.Text("barra"),
                        Money(item.Num("valor")),service?"Sem controle":Qty(free.GetValueOrDefault(item.Id)),
                        requiresOrder?"Exige OS":canSell?"Iniciar venda":"Sem saldo");
                }
                else s.Row(item.Link("produtos"),item.Name,item.Text("sku"),item.Text("barra"),item.Text("marca"),item.Text("modelo"),Money(item.Num("valor")));
            }
            return;
        }
        if (v.Key=="validade-produtos")
        {
            var horizon=s.Select("horizonte","Validade",[new("vencido","Vencidos"),new("30","Em até 30 dias"),
                new("60","Em até 60 dias"),new("90","Em até 90 dias")]);
            var period=s.Range();
            v.Columns=["Produto","Validade","Físico","Disponível","Situação"];
            foreach(var stock in positions.Where(p=>p.Physical>0).OrderBy(p=>p.Product.Date("validade")))
            {
                var product=stock.Product;
                if (product.Date("validade") is not { } date || !InPeriod(date,period)) continue;
                if (horizon=="vencido" && date>=s.Today ||
                    int.TryParse(horizon,out var days) && (date<s.Today || date>s.Today.AddDays(days))) continue;
                s.Row(product.Link("produtos"),product.Name,Day(date),Qty(stock.Physical),Qty(stock.Available),
                    date<s.Today?"Vencido":date==s.Today?"Vence hoje":"A vencer");
            }
            v.Hint="Validade de referência do produto ativo com saldo físico positivo na loja.";
            return;
        }
        var showMoves=v.Key=="movimentos";
        var report=v.Key=="relatorio-estoque";
        var range = report || showMoves ? s.Range() : default;
        var movements=s.All("movimentos").Where(m=>InPeriod(m.Date("data"),range)).ToArray();
        if(showMoves)
        {
            var selected=s.Reference("produto","Produto","produtos");
            var types=s.Select("tipo","Tipo",movements.Select(x=>x.State).Distinct().Order().Select(t=>new ExpansionOption(t,t)));
            var matching=s.All("produtos").Where(Match).Select(r=>r.Id.ToString()).ToHashSet();
            v.Columns=["Movimento","Produto","Data","Tipo","Variação física","Variação de reserva"];
            foreach(var move in movements.OrderByDescending(r=>r.Registered))
            {
                var product=move.Text("produto");
                if(!matching.Contains(product) || selected!="" && selected!=product || types!="" && move.State!=types) continue;
                s.Row(move.Link("movimentos"),move.Name,s.Name(product),Day(move.Registered),move.State,
                    Qty(move.Num("quantidade")),Qty(move.Num("reserva")));
            }
            return;
        }
        var state=s.Select("situacao","Disponibilidade",[new("minimo","Abaixo do mínimo"),new("zerado","Sem saldo disponível"),new("livre","Com saldo disponível")]);
        var filtered=positions.Where(p=>state switch {
            "minimo"=>p.Below,"zerado"=>p.Available<=0,"livre"=>p.Available>0,_=>true
        }).ToArray();
        v.Columns=["Produto","Físico","Reservado","Disponível","Mínimo","Situação"];
        if (report)
        {
            v.Columns=[..v.Columns,"Custo unitário","Valor em estoque","Entradas","Saídas"];
            v.Hint="O saldo é atual. O intervalo filtra os movimentos físicos. O custo usa a referência do cadastro.";
        }
        else v.Hint="O estoque mínimo é comparado ao saldo disponível depois das reservas.";
        var byProduct=movements.ToLookup(m=>m.Text("produto"));
        foreach(var item in filtered)
        {
            var product=item.Product;
            string[] cells=[product.Name,Qty(item.Physical),Qty(item.Reserved),Qty(item.Available),Qty(product.Num("minimo")),item.Below?"Abaixo do mínimo":"Regular"];
            if (report)
            {
                var moves=byProduct[product.Id.ToString()].Select(r=>r.Num("quantidade")).ToArray();
                cells=[..cells,Money(product.Num("custo")),Money(product.Num("custo")*item.Physical),
                    Qty(moves.Where(q=>q>0).Sum()),Qty(-moves.Where(q=>q<0).Sum())];
            }
            s.Row(product.Link("produtos"),cells);
        }
        s.Link("movimentos");
        s.Link("validade-produtos");
        s.Link("relatorio-estoque");
    }
}
