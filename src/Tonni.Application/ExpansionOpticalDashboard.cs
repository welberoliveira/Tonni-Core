using Tonni.Modules;

namespace Tonni.Application;

public static partial class ExpansionOpticalViews
{
    private sealed record Reminder(string Type,string Group,string Name,DateOnly? Due,string State,string Url);
    private static DateOnly Birthday(DateOnly birth,int year) =>
        new(year,birth.Month,Math.Min(birth.Day,DateTime.DaysInMonth(year,birth.Month)));

    private static IEnumerable<(Entry Client, DateOnly Date)> Birthdays(Store s,DateOnly start,DateOnly end)
    {
        foreach (var person in s.All("clientes").Where(row=>row.Active))
        {
            if (person.Date("nasc") is not { } birth) continue;
            for(var year=Math.Max(birth.Year,start.Year);year<=end.Year;year++)
            {
                var birthday=Birthday(birth,year);
                if (birthday>=start && birthday<=end) yield return (person,birthday);
            }
        }
    }

    private static void Dashboard(Store s)
    {
        var view=s.View;
        var panel=view.Key=="painel-loja";
        var today=s.Today;
        var next=today.AddDays(6);
        if (panel)
        {
            var month=s.Month();
            static decimal Net(Entry sale)=>sale.Num("valor")-sale.Num("valorDevolvido");
            var sales=s.All("vendas").Where(row=>row.State is "Confirmada" or "Devolução parcial").ToArray();
            foreach(var (label,period) in new[]{("Mês selecionado",month),("Mês anterior",month.AddMonths(-1)),
                ("Mesmo mês do ano anterior",month.AddYears(-1))})
            {
                var set=sales.Where(row=>row.Registered>=period && row.Registered<period.AddMonths(1)).ToArray();
                view.Periods.Add(new(label,set.Sum(Net),set.Length,
                    "relatorio-vendas?de="+Iso(period)+"&ate="+Iso(period.AddMonths(1).AddDays(-1))));
            }
            view.Goal=s.All("metas").Where(row=>row.Text("alcance")=="Loja" && row.Text("competencia")==month.ToString("yyyy-MM",Invariant))
                .Sum(row=>row.Num("valor"));
            var year=sales.Where(row=>row.Registered>=month.AddMonths(-11) && row.Registered<month.AddMonths(1)).ToArray();
            if (s.Can("relatorio-vendas"))
            {
                string Count(int n)=>n==1?"1 venda confirmada":n+" vendas confirmadas";
                var day=sales.Where(row=>row.Registered==today).ToArray();
                s.Card("hoje","Vendas de hoje",Money(day.Sum(Net)),Count(day.Length),
                    "relatorio-vendas?de="+Iso(today)+"&ate="+Iso(today));
                s.Card("ano","Últimos 12 meses",Money(year.Sum(Net)),Count(year.Length),
                    "relatorio-vendas?de="+Iso(month.AddMonths(-11))+"&ate="+Iso(month.AddMonths(1).AddDays(-1))+"&agrupar=Mês");
            }
            else
            {
                view.Periods.Clear();
                view.Goal=0;
            }
            foreach (var (type,label) in new[]{("receber","A receber"),("pagar","A pagar")})
            {
                if (!s.Can("relatorio-"+type)) continue;
                var open=s.All(type).Where(item=>item.Open).ToArray();
                void Titles(string code,string name,string filter,IEnumerable<Entry> records)
                {
                    var list=records.ToArray();
                    s.Card(type+code,name,Money(list.Sum(row=>row.Num("saldo"))),list.Length==1?"1 título":list.Length+" títulos",
                        "relatorio-"+type+"?situacao="+filter);
                }
                Titles("",label+" em aberto","abertos",open);
                Titles("-semana",label+" em sete dias","semana",open.Where(x=>x.Date("prazo")>=today && x.Date("prazo")<=next));
                Titles("-vencido",type=="receber"?"Recebimentos atrasados":"Pagamentos atrasados","vencidos",open.Where(x=>x.Date("prazo")<today));
            }
            s.Link("pdv");
            s.Link("producao");
            s.Link("relatorios");
            s.Link("notificacoes");
        }

        var reminders=new List<Reminder>();
        var kinds=new List<ExpansionOption>();
        void Include(string code,string label,string source, IEnumerable<Entry> items,Func<Entry,DateOnly?> due,string? route=null)
        {
            if (!s.Can(source)) return;
            kinds.Add(new(code,label));
            var count=reminders.Count;
            foreach(var item in items)
                reminders.Add(new(code,label,item.Name,due(item),item.State,item.Link(source)));
            if (panel)
                s.Card(code,label,(reminders.Count-count).ToString(Invariant),"Ver registros",route??"notificacoes?tipo="+code);
        }
        var orders=s.All("ordens-servico").Where(r=>r.State is not ("Cancelada" or "Entregue")).ToArray();
        Include("abertas","Ordens em aberto","ordens-servico",orders,r=>r.Date("prazo"));
        Include("entrega","Ordens a entregar","ordens-servico",orders.Where(r=>r.State=="Pronta"),r=>r.Date("prazo"),"producao?situacao=Pronta");
        Include("atraso","Ordens em atraso","ordens-servico",orders.Where(r=>r.Date("prazo")<today),r=>r.Date("prazo"),"producao?situacao=atrasadas");
        Include("pos","Pós-venda de hoje","pos-venda",s.All("pos-venda").Where(r=>r.State=="Pendente" && r.Date("prazo")==today),r=>r.Date("prazo"));
        Include("pendente","Pós-venda atrasado","pos-venda",s.All("pos-venda").Where(r=>r.State=="Pendente" && r.Date("prazo")<today),r=>r.Date("prazo"));
        Include("agenda","Agenda de hoje","agenda",s.All("agenda").Where(r=>r.Text("status") is "Agendada" or "Confirmada" &&
            r.Text("inicio").StartsWith(Iso(today),StringComparison.Ordinal)),_=>today);
        Include("tarefa","Tarefas até hoje","tarefas",s.All("tarefas").Where(r=>r.Text("status")=="Pendente" && r.Date("data")<=today),r=>r.Date("data"));
        var birthdays=Birthdays(s,today,next).ToDictionary(x=>x.Client,x=>x.Date);
        Include("aniversario","Aniversários em sete dias","clientes",birthdays.Keys,r=>birthdays[r],"aniversarios?de="+Iso(today)+"&ate="+Iso(next));
        Include("receita","Receitas vencidas","receitas",Expired(s,false),r=>r.Date("validade"),"receitas-vencidas");
        var stock=Positions(s).ToArray();
        var dated=stock.Where(p=>p.Physical>0).ToArray();
        Include("vencido","Produtos vencidos","produtos",dated.Where(p=>p.Product.Date("validade")<today).Select(p=>p.Product),
            r=>r.Date("validade"),"validade-produtos?horizonte=vencido");
        Include("proximo","Vencem em até 30 dias","produtos",dated.Where(p=>p.Product.Date("validade")>=today &&
            p.Product.Date("validade")<=today.AddDays(30)).Select(p=>p.Product),r=>r.Date("validade"),"validade-produtos?horizonte=30");
        Include("minimo","Abaixo do mínimo","produtos",stock.Where(p=>p.Below).Select(p=>p.Product),_=>null,"estoque?situacao=minimo");
        if (panel) return;
        var typeFilter=s.Select("tipo","Origem",kinds);
        s.Input("q","Pesquisar");
        view.Columns=["Registro","Origem","Data","Situação"];
        foreach(var item in reminders.Where(x=>(typeFilter=="" || x.Type==typeFilter) && s.Matches(x.Name,x.Group))
            .OrderBy(x=>x.Due).ThenBy(x=>x.Name))
            s.Row(item.Url,item.Name,item.Group,Day(item.Due),item.State);
    }

    private static IEnumerable<Entry> Expired(Store s,bool skipRenewals)
    {
        var recipes=s.All("receitas");
        var recent=recipes.Where(r=>r.Text("status")=="Ativa").GroupBy(r=>r.Text("cliente"))
            .ToDictionary(g=>g.Key,g=>g.Max(r=>r.Registered));
        return recipes.Where(r=>r.Text("status")=="Ativa" && r.Date("validade")<s.Today &&
            (!skipRenewals || recent.GetValueOrDefault(r.Text("cliente"))<=r.Registered));
    }

    private static void Appointments(Store s)
    {
        var v=s.View;
        s.Input("q","Pesquisar");
        if (v.Key=="aniversarios")
        {
            var interval=s.Range(s.Today,s.Today.AddDays(30));
            if (interval.To!.Value.DayNumber-interval.From!.Value.DayNumber>366)
                throw new InvalidData("Escolha um período de até um ano para os aniversários.");
            v.Columns=["Cliente","Nascimento","Aniversário no período"];
            foreach(var (person,day) in Birthdays(s,interval.From.Value,interval.To.Value).Where(x=>s.Matches(x.Client.Name)).OrderBy(x=>x.Date))
                s.Row(person.Link("clientes"),person.Name,Day(person.Date("nasc")),Day(day));
            return;
        }
        var range=s.Range();
        if (v.Key=="receitas-vencidas")
        {
            var skip=s.Select("ocultar","Renovações",[new("1","Ocultar receitas substituídas")]);
            v.Columns=["Receita","Cliente","Validade"];
            v.Hint="Somente receitas ativas cuja validade terminou antes de hoje.";
            foreach(var rx in Expired(s,skip=="1").Where(r=>InPeriod(r.Date("validade"),range)).OrderBy(r=>r.Date("validade")))
            {
                var name=s.Name(rx.Text("cliente"));
                if (s.Matches(rx.Name,name)) s.Row(rx.Link("receitas"),rx.Name,name,Day(rx.Date("validade")));
            }
            return;
        }
        var orders=s.All("ordens-servico");
        if (v.Key=="livro-receitas")
        {
            var mode=s.Select("evento","Data de referência",[new("prazo","Entrega prometida"),new("entregueEm","Entrega efetiva")]);
            v.Hint="Sem filtro de evento, vale a data de registro da ordem.";
            v.Columns=["Ordem","Receita","Cliente","Data"];
            foreach(var order in orders.Where(r=>r.Text("receita")!=""))
            {
                var date=mode==""?order.Registered:order.Date(mode);
                var name=s.Name(order.Text("cliente"));
                var rx=s.Name(order.Text("receita"));
                if (InPeriod(date,range) && s.Matches(order.Name,name,rx))
                    s.Row(order.Link("ordens-servico"),order.Name,rx,name,Day(date));
            }
            return;
        }
        var state=s.Select("situacao","Situação",new[]{new ExpansionOption("atrasadas","Em atraso")}
            .Concat(orders.Select(r=>r.State).Append("Pronta").Distinct().Select(value=>new ExpansionOption(value,value))));
        v.Columns=["Ordem","Cliente","Laboratório","Entrega prometida","Situação"];
        foreach(var order in orders.OrderBy(r=>r.Date("prazo")))
        {
            var name=s.Name(order.Text("cliente"));
            var lab=s.Name(order.Text("laboratorio"));
            var late=order.State is not ("Entregue" or "Cancelada") && order.Date("prazo")<s.Today;
            if (!InPeriod(order.Date("prazo"),range) || !s.Matches(order.Name,name,lab)) continue;
            if (state=="atrasadas" ? !late : state!="" && order.State!=state) continue;
            s.Row(order.Link("ordens-servico"),order.Name,name,lab,Day(order.Date("prazo")),order.State+(late?" · Em atraso":""));
        }
    }
}
