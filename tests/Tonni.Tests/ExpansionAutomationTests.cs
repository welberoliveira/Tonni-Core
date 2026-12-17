using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static Task<Guid> AutomationProject(ExpansionDirectory service,string key) =>
        AddExpanded(service,"projetos",("nome","Projeto "+key),("responsavel","Secretaria"),("data","2026-12-10"),("status","Em andamento"));

    [Fact]
    public async Task ExpansionAutomationTaskClosesWithoutSendingAnAccountingMessage()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var service=await Expanded(db,"advocacia");
        var project=await AutomationProject(service,Fresh());
        var id=await AddExpanded(service,"tarefas",("nome","Revisar"),("projeto",project.ToString()),
            ("responsavel","Equipe"),("data","2026-12-14"),("prioridade","Normal"));
        await VerifyClosure(service,"tarefas",id,"concluir-tarefa");
    }

    [Fact]
    public async Task ExpansionAutomationDockCheckIsFinalAndKeepsItsHistory()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var service=await Expanded(db,"logistica");
        var owner=await AddExpanded(service,"depositantes",("nome","Cliente "+Fresh()));
        var id=await AddExpanded(service,"docas",("nome","Doca "+Fresh()),("depositante",owner.ToString()),
            ("data","2026-12-15"),("tipo","Recebimento"),("placa","ABC1D23"));
        await VerifyClosure(service,"docas",id,"conferir-doca");
    }

    private sealed record LegalSet(string Mark,Guid Project,Guid Agent,Guid Skill,Guid Flow,Guid App,Guid Library,Guid Table);
    private static Task<Guid> LegalEntry(ExpansionDirectory d,string key,string name,params (string Key,string Value)[] extra)=>
        AddExpanded(d,key,[("nome",name),("status","Ativo"),..extra]);
    private static Task<Guid> LegalGrid(ExpansionDirectory d,string key,string name,string grid,params Dictionary<string,string>[] rows)=>
        d.SaveAsync(key,null,ExpansionValues(("nome",name),("descricao","Manual fictício"),("status","Ativo")) with {
            Grids=new(){[grid]=[..rows]}
        },[],ExpansionCt);
    private static async Task<LegalSet> AutomationSources(ExpansionDirectory d,bool draft=false)
    {
        var mark=Fresh();
        var project=await AutomationProject(d,mark);
        var book=await LegalEntry(d,LegalAutomation.Library,"Manual "+mark,("conteudo","Revisar o cadastro"),("fonte","Passo 1"));
        var context=await LegalEntry(d,LegalAutomation.Context,"Contexto "+mark,("conteudo","Uso interno"),("versaoTexto","2026"));
        var dataset=await LegalGrid(d,LegalAutomation.Data,"Cidades "+mark,"itensConjunto",
            new Dictionary<string,string>{{"chave","cidade"},{"valor","Contagem"}});
        var table=await LegalGrid(d,LegalAutomation.Tables,"Controles "+mark,"regrasTarefa",
            new Dictionary<string,string>{{"chave","controle"},{"prazo","3"},{"prioridade","Alta"}});
        var agent=await LegalEntry(d,LegalAutomation.Agents,"Triagem "+mark,("responsavel","Equipe"),
            ("orientacoes","Compare o pedido com os documentos."),("base",book.ToString()),("contexto",context.ToString()));
        var skill=await LegalEntry(d,LegalAutomation.Skills,"Revisar "+mark,("tipo",draft?"Minuta":"Tarefa"),
            ("modelo","{{projeto}} · {{pedido}} · {{dados:cidade}} · {{base}} · {{contexto}} · {{responsavel}}"));
        var flow=await LegalEntry(d,LegalAutomation.Flows,"Conferência "+mark,("agente",agent.ToString()),("habilidade",skill.ToString()),
            ("conjunto",dataset.ToString()),("tabela",draft?"":table.ToString()),("regra",draft?"":"CONTROLE"));
        var app=await LegalEntry(d,LegalAutomation.Apps,"Atendimento "+mark,("fluxo",flow.ToString()),("categoria","Revisão"),("descricao","Preparar"));
        return new(mark,project,agent,skill,flow,app,book,table);
    }

    private static async Task<Guid> SubmitLegal(ExpansionDirectory d,LegalSet setup,string text="Conferir")
    {
        await ActExpanded(d,LegalAutomation.Apps,setup.App,"preparar-revisao",("projeto",setup.Project.ToString()),("pedido",text));
        return Guid.Parse((await d.ReadAsync(LegalAutomation.Apps,setup.App,ExpansionCt)).Fields["ultimaExecucao"]);
    }

    [Fact]
    public async Task ExpansionAutomationApprovesOneReviewedTaskAndPreservesPriorProposal()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var setup=await AutomationSources(d);
        var id=await SubmitLegal(d,setup,"{{base}} <Teste>");
        var pending=await d.ReadAsync(LegalAutomation.Runs,id,ExpansionCt);
        Assert.Equal("Em revisão",pending.Record.State);
        Assert.Contains("{{base}} <Teste> · Contagem · Revisar o cadastro · Uso interno · Equipe",pending.Fields["proposta"]);
        Assert.False(pending.Fields.ContainsKey("tarefa"));
        var sources=LegalAutomation.Sources(pending.Fields);
        Assert.Equal(new[]{LegalAutomation.Agents,LegalAutomation.Skills,LegalAutomation.Library,LegalAutomation.Context,
            LegalAutomation.Data,LegalAutomation.Tables,"projetos",LegalAutomation.Flows,LegalAutomation.Apps},
            sources.Select(source=>source.Kind));
        Assert.Equal(setup.Project,sources.Single(source=>source.Kind=="projetos").Id);
        Assert.Equal(setup.Flow,sources.Single(source=>source.Kind==LegalAutomation.Flows).Id);
        Assert.Equal(setup.App,sources.Single(source=>source.Kind==LegalAutomation.Apps).Id);
        Assert.All(sources,source=>Assert.Contains(setup.Mark,source.Name));
        await ActExpanded(d,LegalAutomation.Queue,id,"comentar-execucao",("mensagem","Verificar referência"));
        await ActExpanded(d,LegalAutomation.Runs,id,"ajustar-execucao",("revisao","Versão revista"),("mensagem","Conferido"));
        var changed=await d.ReadAsync(LegalAutomation.Runs,id,ExpansionCt);
        Assert.Equal(pending.Fields["proposta"],LegalAutomation.Messages(changed.Fields).Last().Previous);
        var approval=ExpansionValues(("confirmar","true")) with {Version=changed.Record.Version};
        await d.ActAsync(LegalAutomation.Runs,id,"aprovar-execucao",approval,[],ExpansionCt);
        await d.ActAsync(LegalAutomation.Runs,id,"aprovar-execucao",approval,[],ExpansionCt);
        var final=await d.ReadAsync(LegalAutomation.Runs,id,ExpansionCt);
        Assert.Equal("Aprovada",final.Record.State);
        var task=await d.ReadAsync("tarefas",Guid.Parse(final.Fields["tarefa"]),ExpansionCt);
        Assert.Equal(setup.Project.ToString(),task.Fields["projeto"]);
        Assert.Equal("Versão revista",task.Fields["obs"]);
        Assert.Equal("Alta",task.Fields["prioridade"]);
        Assert.Equal(DateOnly.ParseExact(pending.Fields["data"],"yyyy-MM-dd",CultureInfo.InvariantCulture).AddDays(3),
            DateOnly.ParseExact(task.Fields["data"],"yyyy-MM-dd",CultureInfo.InvariantCulture));
        Assert.Equal(4,LegalAutomation.Messages(final.Fields).Count);
        Assert.Equal(1,await db.ExpansionRecords.CountAsync(item=>item.Kind=="tarefas" && item.Data.Contains(id.ToString()),ExpansionCt));
        await VerifyClosure(d,"tarefas",task.Record.Id,"concluir-tarefa");
    }

    [Fact]
    public async Task ExpansionAutomationRejectsUnknownTokensDuplicateKeysAndMissingTaskRule()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        foreach(var invalid in new[]{"Texto","{{pedido}","{{cliente.relato}}","{{dados:../arquivo}}"})
            await Assert.ThrowsAsync<InvalidData>(()=>LegalEntry(d,LegalAutomation.Skills,"Nova",("tipo","Tarefa"),("modelo",invalid)));
        await Assert.ThrowsAsync<InvalidData>(()=>LegalGrid(d,LegalAutomation.Data,"Vazio","itensConjunto"));
        await Assert.ThrowsAsync<InvalidData>(()=>LegalGrid(d,LegalAutomation.Data,"Repetição","itensConjunto",
            new(){{"chave","Cidade"},{"valor","A"}},new(){{"chave","cidade"},{"valor","B"}}));
        var setup=await AutomationSources(d);
        await Assert.ThrowsAsync<InvalidData>(()=>LegalEntry(d,LegalAutomation.Flows,"Outro",
            ("agente",setup.Agent.ToString()),("habilidade",setup.Skill.ToString())));
        var skill=await LegalEntry(d,LegalAutomation.Skills,"Prova",("tipo","Tarefa"),("modelo","{{pedido}}"));
        await Assert.ThrowsAsync<InvalidData>(()=>LegalEntry(d,LegalAutomation.Flows,"Outro",
            ("agente",setup.Agent.ToString()),("habilidade",skill.ToString()),("tabela",setup.Table.ToString()),("regra","ausente")));
        Assert.False(db.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ExpansionAutomationClosedReviewNeverCreatesATaskOrReopens()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var setup=await AutomationSources(d);
        var id=await SubmitLegal(d,setup);
        Assert.Single((await d.ListAsync(LegalAutomation.Queue,setup.Mark,1,ExpansionCt)).Items);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,LegalAutomation.Queue,id,"aprovar-execucao",("confirmar","false")));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,LegalAutomation.Queue,id,"recusar-execucao"));
        await ActExpanded(d,LegalAutomation.Queue,id,"recusar-execucao",("mensagem","Solicitar dados"));
        Assert.Empty((await d.ListAsync(LegalAutomation.Queue,setup.Mark,1,ExpansionCt)).Items);
        Assert.Single((await d.ListAsync(LegalAutomation.Runs,setup.Mark,1,ExpansionCt,automationStatus:"Recusada")).Items);
        Assert.Empty((await d.ListAsync(LegalAutomation.Runs,setup.Mark,1,ExpansionCt,automationStatus:"Aprovada")).Items);
        await Assert.ThrowsAsync<InvalidData>(()=>d.ListAsync(LegalAutomation.Runs,setup.Mark,1,ExpansionCt,automationStatus:"Outra"));
        var item=await d.ReadAsync(LegalAutomation.Runs,id,ExpansionCt);
        Assert.False(item.Fields.ContainsKey("tarefa"));
        Assert.Empty(d.Actions(d.Resolve(LegalAutomation.Runs),item.Record));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,LegalAutomation.Queue,id,"aprovar-execucao",("confirmar","true")));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,LegalAutomation.Runs,id,"arquivar"));
    }

    [Fact]
    public async Task ExpansionAutomationRechecksKnowledgeBeforeApproval()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var setup=await AutomationSources(d);
        var id=await SubmitLegal(d,setup);
        await UpdatePracticeAsync(d,LegalAutomation.Library,setup.Library,("conteudo","Manual corrigido"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,LegalAutomation.Runs,id,"aprovar-execucao",("confirmar","true")));
        var saved=await d.ReadAsync(LegalAutomation.Runs,id,ExpansionCt);
        Assert.Contains("Revisar o cadastro",saved.Fields["proposta"]);
        Assert.Equal("Em revisão",saved.Record.State);
        Assert.False(db.ChangeTracker.HasChanges());
        await UpdatePracticeAsync(d,LegalAutomation.Library,setup.Library,("status","Inativo"));
        await Assert.ThrowsAsync<InvalidData>(()=>SubmitLegal(d,setup));
        Assert.Single((await d.ListAsync(LegalAutomation.Runs,setup.Mark,1,ExpansionCt)).Items);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,LegalAutomation.Library,setup.Library,"arquivar"));
    }

    [Fact]
    public async Task ExpansionAutomationSchedulesOnceAndSkipsMissedPeriods()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var setup=await AutomationSources(d,true);
        var today=DateOnly.FromDateTime(DateTime.Today);
        string Day(int delta)=>today.AddDays(delta).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        var id=await LegalEntry(d,LegalAutomation.Routines,"Ciclo",("projeto",setup.Project.ToString()),("pedido","Revisão mensal"),
            ("fluxo",setup.Flow.ToString()),("proxima",Day(-16)),("intervalo","7"));
        var input=ExpansionValues() with {Version=1};
        await d.ActAsync(LegalAutomation.Routines,id,"executar-rotina",input,[],ExpansionCt);
        await d.ActAsync(LegalAutomation.Routines,id,"executar-rotina",input,[],ExpansionCt);
        var routine=await d.ReadAsync(LegalAutomation.Routines,id,ExpansionCt);
        Assert.Equal(Day(5),routine.Fields["proxima"]);
        Assert.Equal(Day(0),routine.Fields["ultima"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,LegalAutomation.Routines,id,"executar-rotina"));
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(d,LegalAutomation.Routines,id,("proxima",Day(0))));
        var run=Assert.Single((await d.ListAsync(LegalAutomation.Runs,setup.Mark,1,ExpansionCt)).Items);
        await ActExpanded(d,LegalAutomation.Runs,run.Id,"aprovar-execucao",("confirmar","true"));
        var final=await d.ReadAsync(LegalAutomation.Runs,run.Id,ExpansionCt);
        Assert.Equal("Minuta",final.Fields["tipo"]);
        Assert.False(final.Fields.ContainsKey("tarefa"));
    }

    [Fact]
    public async Task ExpansionAutomationStaffCannotApproveOrReadOtherRequests()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var staff=await SignIn(db,"tecnico");
        var product=Products.Find("advocacia")!;
        var admin=new ExpansionDirectory(db,await SignIn(db,"admin",staff.CompanyId,staff.BranchId),product,new(null,0,false));
        var worker=new ExpansionDirectory(db,staff,product,new(null,0,false));
        var setup=await AutomationSources(admin,true);
        var foreign=await SubmitLegal(admin,setup);
        var form=admin.Resolve(LegalAutomation.Runs);
        Assert.False(ExpansionDirectory.MayRead(form,"advocacia",staff.Unit with {Permissions=[Permission.Operations]}));
        Assert.False(ExpansionDirectory.MayRead(form,"advocacia",staff.Unit with {Permissions=[Permission.Clients]}));
        await Assert.ThrowsAsync<AccessDenied>(()=>LegalEntry(worker,LegalAutomation.Library,"Cadastro",("conteudo","Dados"),("fonte","Histórico")));
        Assert.False(worker.Resolve(LegalAutomation.Apps).Create);
        await Assert.ThrowsAsync<MissingRecord>(()=>worker.ReadAsync(LegalAutomation.Queue,foreign,ExpansionCt));
        await ActExpanded(worker,LegalAutomation.Apps,setup.App,"preparar-revisao",("projeto",setup.Project.ToString()),("pedido","Equipe"));
        var own=Assert.Single((await worker.ListAsync(LegalAutomation.Queue,setup.Mark,1,ExpansionCt)).Items);
        Assert.NotEqual(foreign,own.Id);
        Assert.DoesNotContain(worker.Actions(form,own),a=>a.Key=="aprovar-execucao");
        await Assert.ThrowsAsync<AccessDenied>(()=>ActExpanded(worker,LegalAutomation.Runs,own.Id,"aprovar-execucao",("confirmar","true")));
        await ActExpanded(admin,LegalAutomation.Runs,own.Id,"aprovar-execucao",("confirmar","true"));
        Assert.Equal("Aprovada",(await worker.ReadAsync(LegalAutomation.Runs,own.Id,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionAutomationBranchScopeHidesRequestsAndTheirAttachments()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var actor=await SignIn(db,"admin");
        var d=new ExpansionDirectory(db,actor,Products.Find("advocacia")!,new(null,0,false));
        var setup=await AutomationSources(d);
        var id=await SubmitLegal(d,setup);
        var input=ExpansionValues(("mensagem","Anexo de exemplo")) with {Version=1};
        await d.ActAsync(LegalAutomation.Runs,id,"comentar-execucao",input,
            [new ExpansionUpload("arquivo","exemplo.txt","Teste"u8.ToArray())],ExpansionCt);
        var file=Assert.Single((await d.ReadAsync(LegalAutomation.Queue,id,ExpansionCt)).Attachments);
        var other=actor.Units.First(unit=>unit.CompanyId==actor.CompanyId && unit.BranchId!=actor.BranchId &&
            unit.Can(Permission.Clients) && unit.Can(Permission.Operations));
        var alternate=new ExpansionDirectory(db,await SignIn(db,"admin",other.CompanyId,other.BranchId),Products.Find("advocacia")!,new(null,0,false));
        Assert.Empty((await alternate.ListAsync(LegalAutomation.Queue,setup.Mark,1,ExpansionCt)).Items);
        await Assert.ThrowsAsync<MissingRecord>(()=>alternate.ReadAsync(LegalAutomation.Runs,id,ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>alternate.DownloadAsync(LegalAutomation.Runs,id,file.Id,ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>alternate.ActAsync(LegalAutomation.Runs,id,"aprovar-execucao",
            ExpansionValues(("confirmar","true")) with { Version=2 },[],ExpansionCt));
    }

    [Fact]
    public async Task ExpansionAutomationStaleReviewProtectsChangesAndOtherDrafts()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var setup=await AutomationSources(d,true);
        var first=await SubmitLegal(d,setup,"Assunto A");
        var second=await SubmitLegal(d,setup,"Assunto B");
        Assert.NotEqual(first,second);
        await ActExpanded(d,LegalAutomation.Runs,first,"comentar-execucao",("mensagem","Pendência"));
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.ActAsync(LegalAutomation.Runs,first,"aprovar-execucao",
            ExpansionValues(("confirmar","true")) with {Version=1},[],ExpansionCt));
        await ActExpanded(d,LegalAutomation.Runs,first,"aprovar-execucao",("confirmar","true"));
        var open=Assert.Single((await d.ListAsync(LegalAutomation.Queue,setup.Mark,1,ExpansionCt)).Items);
        Assert.Equal(second,open.Id);
        await UpdatePracticeAsync(d,"projetos",setup.Project,("status","Concluído"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,LegalAutomation.Queue,second,"aprovar-execucao",("confirmar","true")));
        await Assert.ThrowsAsync<InvalidData>(()=>SubmitLegal(d,setup));
    }

    private static async Task VerifyClosure(ExpansionDirectory service,string key,Guid id,string action)
    {
        var prior=await service.ReadAsync(key,id,ExpansionCt);
        var request=ExpansionValues() with {Version=prior.Record.Version};
        await service.ActAsync(key,id,action,request,[],ExpansionCt);
        await service.ActAsync(key,id,action,request,[],ExpansionCt);
        var after=await service.ReadAsync(key,id,ExpansionCt);
        Assert.Equal("Concluído",after.Record.State);
        Assert.Equal(prior.Record.Version+1,after.Record.Version);
        Assert.Equal(prior.History.Count+1,after.History.Count);
        Assert.DoesNotContain(service.Actions(service.Resolve(key),after.Record),op=>op.Key==action);
        Assert.False(service.MayManage(service.Resolve(key),after.Record));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,key,id,action));
    }
}
