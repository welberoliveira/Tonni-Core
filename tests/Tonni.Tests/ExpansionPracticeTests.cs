using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string PracticeBook="fechamento-escritorio";
    private static async Task<Guid> PracticeLawyerAsync(ExpansionDirectory d,string key)=>
        await AddExpanded(d,"advogados",("nome","Advogado "+key),("email",key+"@example.test"),("uf","mg"),
            ("oab","1-"+key),("status","Ativo"));
    private static Task<Guid> WatchAsync(ExpansionDirectory d,Guid client,Guid process,Guid lawyer,string name)=>
        AddExpanded(d,"monitoramentos",("nome",name),("cliente",client.ToString()),("processo",process.ToString()),
            ("advogado",lawyer.ToString()),("inicio","2026-11-01"),("termo","audiencia"));
    private static async Task<Guid> PracticeSettingsAsync(ExpansionDirectory d)
    {
        var input=ExpansionValues(("nome","Escritório "+Fresh()),("sigla","QA"),("contador","Exemplo"),
            ("email","teste@example.test"),("status","Ativo")) with
        { Grids=new(){["regrasMes"]=[new(){["padrao"]="Consulta",["categoria"]="Atendimento"}]} };
        return await d.SaveAsync("config-fechamento",null,input,[],ExpansionCt);
    }
    private static Task<Guid> StatementAsync(ExpansionDirectory d,Guid config,string month,string balance)=>
        AddExpanded(d,PracticeBook,("nome","Fechamento "+Fresh()),("configuracao",config.ToString()),("competencia",month),("extrato",balance));

    private static async Task UpdatePracticeAsync(ExpansionDirectory d,string key,Guid id,params (string Key,string Value)[] changes)
    {
        var item=await d.ReadAsync(key,id,ExpansionCt);
        foreach(var (k,v) in changes)item.Fields[k]=v;
        await d.SaveAsync(key,id,new(Guid.NewGuid(),item.Record.Version,item.Fields),[],ExpansionCt);
    }

    [Fact]
    public async Task ExpansionLawPracticeMovesPortfolioWithoutExposingNarrative()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var law=await Expanded(db,"advocacia");
        var stamp=Fresh();
        var client=await AddExpanded(law,"clientes",("nome","João "+stamp),("relato","Sigilo "+stamp));
        await ActExpanded(law,"clientes",client,"mover-cliente",("etapa","Contrato"),("situacao","Em espera"),
            ("responsavel","Equipe"),("retorno","2026-10-01"));
        var desk=await PracticeDesk.ReadAsync(law,"carteira-clientes",new("joao "+stamp,Stage:"Contrato",Situation:"Em espera"),ExpansionCt);
        Assert.Equal(client,Assert.Single(desk.Items).Id);
        Assert.DoesNotContain("Sigilo",JsonSerializer.Serialize(desk));
        var index=await PracticeDesk.ReadAsync(law,"dados-sensiveis",new(stamp),ExpansionCt);
        Assert.Equal(client,Assert.Single(index.Items).Id);
        Assert.DoesNotContain("Sigilo",JsonSerializer.Serialize(index));
        Assert.Empty((await PracticeDesk.ReadAsync(law,"carteira-clientes",new(stamp,Stage:"Análise"),ExpansionCt)).Items);
        await Assert.ThrowsAsync<InvalidData>(()=>PracticeDesk.ReadAsync(law,"resumo-semanal",new(Date:"2025-02-29"),ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>PracticeDesk.ReadAsync(law,"caixa-entrada",new(Tab:"inválido"),ExpansionCt));
    }

    [Fact]
    public async Task ExpansionLawPracticeWatchScopesClientDateTermAndAttorney()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var law=await Expanded(db,"advocacia");
        var stamp=Fresh();
        var (customer,process)=await LawCase(law,stamp);
        var (other,second)=await LawCase(law,Fresh());
        var person=await PracticeLawyerAsync(law,stamp);
        Assert.Equal(person,Assert.Single((await law.ListAsync("advogados","1"+stamp+"MG",1,ExpansionCt)).Items).Id);
        await Assert.ThrowsAsync<InvalidData>(()=>PracticeLawyerAsync(law,stamp));
        await Assert.ThrowsAsync<InvalidData>(()=>WatchAsync(law,other,process,person,stamp));
        var watch=await WatchAsync(law,customer,process,person,stamp);
        await ActExpanded(law,"monitoramentos",watch,"solicitar-revisao");
        Assert.Equal(watch,Assert.Single((await PracticeDesk.ReadAsync(law,"aprovacoes",new(stamp),ExpansionCt)).Items).Id);
        await ActExpanded(law,"monitoramentos",watch,"aprovar-pedido");
        var repeat=await WatchAsync(law,customer,process,person,"Outro "+stamp);
        await ActExpanded(law,"monitoramentos",repeat,"solicitar-revisao");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(law,"monitoramentos",repeat,"aprovar-pedido"));
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(law,"advogados",person,("status","Inativo")));
        Task<Guid> Publish(Guid linked,string text,string day="2026-11-03")=>AddExpanded(law,"publicacoes",
            ("nome","Pauta "+Fresh()),("processo",linked.ToString()),("texto",text),("data",day));
        await Publish(second,"audiência");
        await Publish(process,"audiência","2026-10-31");
        await Publish(process,"citação");
        var valid=await Publish(process,"Audiência designada");
        Task<PracticeDesk> Board()=>PracticeDesk.ReadAsync(law,"acompanhamento-processos",new(Watch:watch.ToString()),ExpansionCt);
        var desk=await Board();
        Assert.Equal(2,desk.Items.Count);
        Assert.Equal(valid,Assert.Single(desk.Items,x=>x.Kind=="publicacoes").Id);
        await ActExpanded(law,"monitoramentos",watch,"pausar-monitoramento",("motivo","Conferir"));
        Assert.Empty((await Board()).Items);
        await ActExpanded(law,"monitoramentos",watch,"retomar-monitoramento");
        Assert.Equal(2,(await Board()).Items.Count);
        await ActExpanded(law,"monitoramentos",watch,"encerrar-monitoramento",("motivo","Encerrado"));
        Assert.Empty((await Board()).Items);
    }

    [Fact]
    public async Task ExpansionLawPracticeBulletinRequiresApprovalAndSeparatesRoles()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var staff=await SignIn(db,"tecnico");
        var product=Products.Find("advocacia")!;
        var admin=new ExpansionDirectory(db,await SignIn(db,"admin",staff.CompanyId,staff.BranchId),product,new(null,0,false));
        var worker=new ExpansionDirectory(db,staff,product,new(null,0,false));
        var stamp=Fresh();
        foreach(var key in new[]{"dados-sensiveis","equipe","config-escritorio","aprovacoes","menu-escritorio","planilhas-escritorio"})
            Assert.Throws<AccessDenied>(()=>worker.Resolve(key));
        await Assert.ThrowsAsync<AccessDenied>(()=>PracticeLawyerAsync(worker,stamp));
        var notice=await AddExpanded(worker,"avisos",("nome","Aviso "+stamp),("texto","Audiência próxima"),("urgente","true"));
        await ActExpanded(worker,"avisos",notice,"solicitar-revisao");
        await Assert.ThrowsAsync<AccessDenied>(()=>ActExpanded(worker,"avisos",notice,"aprovar-pedido"));
        await ActExpanded(admin,"avisos",notice,"recusar-pedido",("motivo","Rever data"));
        await UpdatePracticeAsync(worker,"avisos",notice,("texto","Atendimento"));
        await ActExpanded(worker,"avisos",notice,"solicitar-revisao");
        await ActExpanded(admin,"avisos",notice,"aprovar-pedido");
        var inbox=await PracticeDesk.ReadAsync(worker,"caixa-entrada",new(stamp,Tab:"Urgentes"),ExpansionCt);
        Assert.Equal(notice,Assert.Single(inbox.Items).Id);
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(worker,"avisos",notice,("texto","Outra")));
        await ActExpanded(admin,"avisos",notice,"encerrar-aviso",("motivo","Fim"));
        Assert.Empty((await PracticeDesk.ReadAsync(worker,"caixa-entrada",new(stamp),ExpansionCt)).Items);
        var another=await AddExpanded(admin,"avisos",("nome","Outro "+stamp),("texto","Em preparação"));
        await Assert.ThrowsAsync<MissingRecord>(()=>worker.ReadAsync("avisos",another,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionLawPracticeProjectsKeepConversationLinksAndWeekBoundaries()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var law=await Expanded(db,"advocacia");
        var stamp=Fresh();
        var (customer,process)=await LawCase(law,stamp);
        var project=await AddExpanded(law,"projetos",("nome","Projeto "+stamp),("processo",process.ToString()),
            ("data","2026-12-10"),("responsavel","Secretaria"),("status","Em andamento"));
        Assert.Equal(customer.ToString(),(await law.ReadAsync("projetos",project,ExpansionCt)).Fields["cliente"]);
        await ActExpanded(law,"projetos",project,"lembrar-projeto");
        Assert.Equal(DateTime.Today.AddDays(14).ToString("yyyy-MM-dd"),(await law.ReadAsync("projetos",project,ExpansionCt)).Fields["lembrete"]);
        await ActExpanded(law,"projetos",project,"dispensar-lembrete");
        var chat=await AddExpanded(law,"conversas",("nome","Recurso "+stamp),("projeto",project.ToString()),("texto","Rever"),
            ("categoria","Sugestão"));
        await ActExpanded(law,"conversas",chat,"responder-conversa",("texto","Em andamento"));
        var messages=await PracticeDesk.ReadAsync(law,"painel-conversas",new(Project:project.ToString()),ExpansionCt);
        Assert.Equal(2,messages.Items.Count);
        var reply=Assert.Single(messages.Items,m=>m.Id!=chat);
        await UpdatePracticeAsync(law,"conversas",reply.Id,("texto","Ajustado"));
        Assert.Equal(chat.ToString(),(await law.ReadAsync("conversas",reply.Id,ExpansionCt)).Fields["origem"]);
        await ActExpanded(law,"conversas",chat,"resolver-conversa");
        Assert.Equal(chat,Assert.Single((await PracticeDesk.ReadAsync(law,"caixa-entrada",new(stamp,Tab:"Concluídos"),ExpansionCt)).Items).Id);
        await ActExpanded(law,"conversas",chat,"retomar-conversa");
        foreach(var day in new[]{"2026-12-13","2026-12-14","2026-12-20","2026-12-21"})
            await AddExpanded(law,"tarefas",("nome","Prazo "+stamp),("projeto",project.ToString()),("responsavel",stamp),
                ("data",day),("prioridade","Alta"));
        var week=await PracticeDesk.ReadAsync(law,"resumo-semanal",new("Prazo "+stamp,Date:"2026-12-17"),ExpansionCt);
        Assert.Equal(["2026-12-14","2026-12-20"],week.Items.Select(i=>i.Date).ToArray());
    }

    [Fact]
    public async Task ExpansionLawPracticePreferencesPreserveOverridesAndVariables()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var law=await Expanded(db,"advocacia");
        var stamp=Fresh();
        var setup=await AddExpanded(law,"config-escritorio",("nome",stamp),("validadeDias","12"),("status","Ativo"));
        await ActExpanded(law,"config-escritorio",setup,"criar-padroes");
        var first=await law.ListAsync("variaveis-escritorio","validadeDias",1,ExpansionCt);
        var key=Assert.Single(first.Items).Id;
        await UpdatePracticeAsync(law,"variaveis-escritorio",key,("valorTexto","14"));
        await ActExpanded(law,"config-escritorio",setup,"criar-padroes");
        Assert.Equal("14",(await law.ReadAsync("variaveis-escritorio",key,ExpansionCt)).Fields["valorTexto"]);
        Task<Guid> Menu(string scope,string field)=>AddExpanded(law,"menu-escritorio",("nome",stamp),("perfil",scope),
            (field,"true"),("status","Ativo"));
        await Menu("Todos","ocultarFinanceiro");
        Assert.Contains("caixa",await PracticeDesk.HiddenAsync(law,ExpansionCt));
        Assert.True(law.Resolve("caixa").Create);
        await Assert.ThrowsAsync<InvalidData>(()=>Menu("Todos","ocultarPrazos"));
        await Menu("Administração","ocultarProjetos");
        var hidden=await PracticeDesk.HiddenAsync(law,ExpansionCt);
        Assert.DoesNotContain("caixa",hidden);
        Assert.Contains("tarefas",hidden);
        await Assert.ThrowsAsync<InvalidData>(()=>AddExpanded(law,"equipe",("nome",stamp),("perfil","Administrador"),
            ("email","teste@example.test"),("funcao","Outra")));
    }

    [Fact]
    public async Task ExpansionLawPracticeClosingRejectsMismatchAndStaleRowsThenLocksMonth()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var law=await Expanded(db,"advocacia");
        var config=await PracticeSettingsAsync(law);
        var account=await AddExpanded(law,"contas-escritorio",("nome",Fresh()),("tipo","Caixa"),
            ("inicio","1981-02-01"),("inicial","100"),("status","Ativo"));
        const string month="1981-02";
        var sheet=await StatementAsync(law,config,month,"98");
        Task<Guid> Close()=>ActExpanded(law,PracticeBook,sheet,"fechar-mes");
        await Assert.ThrowsAsync<InvalidData>(Close);
        await Assert.ThrowsAsync<InvalidData>(()=>StatementAsync(law,config,month,"100"));
        await UpdatePracticeAsync(law,PracticeBook,sheet,("extrato","100"));
        Task<Guid> Cash(string date)=>AddExpanded(law,"caixa",("nome","Consulta "+Fresh()),("valor","25"),
            ("tipo","Entrada"),("data",date),("contaEscritorio",account.ToString()));
        var movement=await Cash("1981-02-04");
        await ActExpanded(law,"caixa",movement,"confirmar");
        await Assert.ThrowsAsync<InvalidData>(Close);
        await UpdatePracticeAsync(law,PracticeBook,sheet,("extrato","125"));
        var recheck=await law.ReadAsync(PracticeBook,sheet,ExpansionCt);
        Assert.Equal(125m,LawMoney(recheck,"saldo"));
        Assert.Equal("Atendimento",Assert.Single(LawMonth.From(recheck.Fields).Lines).Category);
        var input=ExpansionValues() with{Version=recheck.Record.Version};
        Assert.Equal(sheet,await law.ActAsync(PracticeBook,sheet,"fechar-mes",input,[],ExpansionCt));
        Assert.Equal(sheet,await law.ActAsync(PracticeBook,sheet,"fechar-mes",input,[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(law,PracticeBook,sheet,("extrato","255")));
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(law,"contas-escritorio",account,("inicial","200")));
        var pending=await Cash("1981-02-10");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(law,"caixa",pending,"confirmar"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(law,"caixa",movement,"estornar",("data","1981-02-12"),("motivo","Ajuste")));
        await ActExpanded(law,PracticeBook,sheet,"reabrir-mes",("motivo","Incluir lançamento"));
        await ActExpanded(law,"caixa",pending,"confirmar");
        await Assert.ThrowsAsync<InvalidData>(Close);
    }

    [Fact]
    public async Task ExpansionLawPracticeClosingIncludesReceiptsAndReversalsInOrder()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var law=await Expanded(db,"advocacia");
        var config=await PracticeSettingsAsync(law);
        var title=await AddExpanded(law,"receber",("nome",Fresh()),("valor","100"),("data","1980-02-10"));
        var jan=await StatementAsync(law,config,"1980-01","0");
        await ActExpanded(law,PracticeBook,jan,"fechar-mes");
        Task<Guid> Settle(string day)=>ActExpanded(law,"receber",title,"liquidar",("liquidacao",day),("baixa","75"),("meio","Pix"));
        await Assert.ThrowsAsync<InvalidData>(()=>Settle("1980-01-04"));
        await Settle("1980-02-04");
        var cash=Guid.Parse((await law.ReadAsync("receber",title,ExpansionCt)).Fields["ultimaBaixa"]);
        var feb=await StatementAsync(law,config,"1980-02","75");
        await ActExpanded(law,PracticeBook,feb,"fechar-mes");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(law,PracticeBook,jan,"reabrir-mes",("motivo","Ajuste")));
        await ActExpanded(law,"caixa",cash,"estornar",("data","1980-03-01"),("motivo","Ajuste"));
        var mar=await StatementAsync(law,config,"1980-03","0");
        var detail=await law.ReadAsync(PracticeBook,mar,ExpansionCt);
        Assert.Equal(75m,LawMoney(detail,"inicial"));
        Assert.Equal(75m,LawMoney(detail,"saidas"));
        Assert.Equal(0m,LawMoney(detail,"saldo"));
        Assert.Equal(75m,LawMoney(await law.ReadAsync(PracticeBook,feb,ExpansionCt),"saldo"));
        Assert.Equal(100m,LawMoney(await law.ReadAsync("receber",title,ExpansionCt),"saldo"));
    }
}
