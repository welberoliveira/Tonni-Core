namespace Tonni.Application;

public static partial class ExpansionOpticalViews
{
    private sealed record Flow(Entry Item,DateOnly Date,decimal Amount,bool Expected);

    private static void Finance(Store s)
    {
        var view=s.View;
        var key=view.Key;
        s.Input("q","Descrição ou referência");
        var range=s.Range();
        var account=s.Reference("conta","Conta","contas");
        var plan=s.Can("plano-contas") ? s.Reference("plano","Plano de contas","plano-contas") : "";
        bool Selected(Entry r) => (account=="" || r.Text("conta")==account) && (plan=="" || r.Text("plano")==plan)
            && s.Matches(r.Name,r.Text("referencia"),r.Text("historico"));
        if (key is "relatorio-receber" or "relatorio-pagar")
        {
            var income=key=="relatorio-receber";
            var kind=income?"receber":"pagar";
            var party=income?"cliente":"fornecedor";
            var label=income?"Cliente":"Fornecedor";
            var source=income?"clientes":"fornecedores";
            var other=s.Can(source)?s.Reference(party,label,source):"";
            var filterKey=income?"cobranca":"tipoDocumento";
            var filterSource=income?"cobrancas-bancarias":"tipos-documento";
            var category=s.Can(filterSource)?s.Reference(filterKey,income?"Cobrança":"Documento",filterSource):"";
            var order=s.Choice("ordenar","Ordenar por","Vencimento","Descrição","Maior saldo");
            var status=s.Select("situacao","Situação",[
                new("abertos","Em aberto e parciais"),new("semana","Próximos sete dias"),new("vencidos","Em atraso"),
                new("Em aberto","Em aberto"),new("Parcial","Parcial"),new("Quitado","Quitado"),
                new("Renegociado","Renegociado"),new("Cancelado","Cancelado")]);
            var items=s.All(kind).Where(r=>Selected(r) && InPeriod(r.Date("prazo"),range) && (category=="" || r.Text(filterKey)==category) &&
                (other=="" || r.Text(party)==other) && (status switch {
                    ""=>true, "abertos"=>r.Open, "semana"=>r.Open && r.Date("prazo")>=s.Today && r.Date("prazo")<=s.Today.AddDays(6),
                    "vencidos"=>r.Open && r.Date("prazo")<s.Today, _=>r.State==status
                }));
            var titles=(order switch {
                "Descrição"=>items.OrderBy(r=>r.Name),
                "Maior saldo"=>items.OrderByDescending(r=>r.Num("saldo")),
                _=>items.OrderBy(r=>r.Date("prazo"))
            }).ToArray();
            view.Columns=["Título",label,"Vencimento","Situação","Valor","Saldo","Conta","Plano"];
            foreach(var r in titles)
                s.Row(r.Link(kind),r.Name,s.Name(r.Text(party)),Day(r.Date("prazo")),r.State,Money(r.Num("valor")),
                    Money(r.Num("saldo")),s.Name(r.Text("conta")),s.Name(r.Text("plano")));
            view.Hint="Por vencimento · "+titles.Length+" títulos · Em aberto "+Money(titles.Where(r=>r.Open).Sum(r=>r.Num("saldo")))+
                " · Em atraso "+Money(titles.Where(r=>r.Open && r.Date("prazo")<s.Today).Sum(r=>r.Num("saldo")));
            s.Link(kind);
            s.Link("fluxo-financeiro");
            return;
        }

        var cash=s.All("caixa").Where(r=>r.State=="Confirmado" && Selected(r) && InPeriod(r.Registered,range))
            .Select(r=>new Flow(r,r.Registered,r.Num("valor")*(r.Text("tipo") is "Entrada" or "Suprimento"?1:-1),false));
        if (key is "relatorio-caixas" or "extrato-financeiro")
        {
            var session=s.Reference("sessao","Caixa","sessoes-caixa");
            var method=s.Choice("meio","Meio",s.All("caixa").Where(r=>r.State=="Confirmado").Select(r=>r.Text("meio"))
                .Where(t=>t.Length>0).Distinct().Order().ToArray());
            var type=s.Choice("tipo","Movimento","Entrada","Saída","Suprimento","Sangria");
            var model=key=="relatorio-caixas" ? s.Choice("modelo","Modelo","Diário detalhado","Resumo diário por caixa","Consolidado por data","Consolidado por forma de pagamento") : "";
            var lines=cash.Where(f=>(session=="" || f.Item.Text("sessao")==session) && (method=="" || f.Item.Text("meio")==method)
                && (type=="" || f.Item.Text("tipo")==type)).OrderBy(f=>f.Date).ThenBy(f=>f.Item.Name).ToArray();
            decimal balance=0;
            if (model is "" or "Diário detalhado")
            {
                view.Columns=["Lançamento","Data","Caixa","Tipo","Meio","Conta","Plano","Valor","Acumulado"];
                foreach(var line in lines)
                {
                    var r=line.Item;
                    balance+=line.Amount;
                    s.Row(r.Link("caixa"),r.Name,Day(line.Date),s.Name(r.Text("sessao")),r.Text("tipo"),r.Text("meio"),
                        s.Name(r.Text("conta")),s.Name(r.Text("plano")),Money(line.Amount),Money(balance));
                }
            }
            else
            {
                view.Columns=[model=="Consolidado por forma de pagamento"?"Meio":"Data","Caixa","Movimentos","Entradas","Saídas","Líquido"];
                foreach (var set in lines.GroupBy(f=>(Label:model=="Consolidado por forma de pagamento"?f.Item.Text("meio"):Day(f.Date),
                    Session:model=="Resumo diário por caixa"?f.Item.Text("sessao"):"")))
                {
                    balance+=set.Sum(f=>f.Amount);
                    s.Row(null,set.Key.Label,s.Name(set.Key.Session),set.Count().ToString(Invariant),
                        Money(set.Where(f=>f.Amount>0).Sum(f=>f.Amount)),Money(-set.Where(f=>f.Amount<0).Sum(f=>f.Amount)),Money(set.Sum(f=>f.Amount)));
                }
            }
            view.Hint="Movimentos confirmados · Entradas "+Money(lines.Where(f=>f.Amount>0).Sum(f=>f.Amount))+
                " · Saídas "+Money(-lines.Where(f=>f.Amount<0).Sum(f=>f.Amount))+" · Líquido do filtro "+Money(balance);
            s.Link("caixa");
            s.Link("sessoes-caixa");
            return;
        }

        IEnumerable<Flow> Pending(string kind,int sign) => s.All(kind)
            .Where(r=>r.Open && Selected(r) && InPeriod(r.Date("prazo"),range))
            .Select(r=>new Flow(r,r.Date("prazo")!.Value,sign*r.Num("saldo"),true));
        var result=key=="resultado";
        var flows=cash.Where(f=>!result || (f.Item.Text("contrapartida")=="" && f.Item.Text("tipo") is "Entrada" or "Saída"))
            .Concat(Pending("receber",1)).Concat(Pending("pagar",-1)).OrderBy(r=>r.Date).ToArray();
        var group=result ? "" : s.Choice("agrupar","Agrupar por","Dia","Semana","Mês","Ano");
        string Bucket(Flow f) => result ? s.Name(f.Item.Text("plano")) : group switch
        {
            "Ano"=>f.Date.ToString("yyyy",Invariant), "Mês"=>f.Date.ToString("MM/yyyy",Invariant),
            "Semana"=>"Semana de "+Day(f.Date.AddDays(-(((int)f.Date.DayOfWeek+6)%7))), _=>Day(f.Date)
        };
        view.Columns=[result?"Plano de contas":"Período","Entradas","Saídas","Realizado","A receber","A pagar","Projeção"];
        foreach(var set in flows.GroupBy(Bucket))
        {
            var paid=set.Where(f=>!f.Expected).ToArray();
            var pending=set.Where(f=>f.Expected).ToArray();
            s.Row(null,set.Key,Money(paid.Where(f=>f.Amount>0).Sum(f=>f.Amount)),Money(-paid.Where(f=>f.Amount<0).Sum(f=>f.Amount)),
                Money(paid.Sum(f=>f.Amount)),Money(pending.Where(f=>f.Amount>0).Sum(f=>f.Amount)),
                Money(-pending.Where(f=>f.Amount<0).Sum(f=>f.Amount)),Money(set.Sum(f=>f.Amount)));
        }
        view.Hint=(result?"Resultado de caixa sem transferências, suprimentos e sangrias":"Caixa confirmado e títulos por vencimento")+
            " · Realizado "+Money(flows.Where(f=>!f.Expected).Sum(f=>f.Amount))+" · Com saldos em aberto "+Money(flows.Sum(f=>f.Amount));
        s.Link("extrato-financeiro");
        s.Link("relatorio-receber");
        s.Link("relatorio-pagar");
    }
}
