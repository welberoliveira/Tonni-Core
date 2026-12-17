// Regras locais com revisão explícita. Execuções são criadas somente por ações das fichas de origem.
export function configureLegalAutomation({pages,menu}) {
    const field=(id,label,type="text",required=true)=>({id,label,type,required});
    const choice=(id,label,values)=>({...field(id,label,"select"),values});
    const ref=(id,label,source,required=true,states=["Ativo"])=>({...field(id,label,"reference",required),source,states});
    const num=(id,label,min,max)=>({...field(id,label,"number"),min,max,step:1});
    const read=(id,label,type="text")=>({...field(id,label,type,false),calculated:true});
    const note=(id,label,required=true)=>field(id,label,"textarea",required);
    const file=field("arquivo","Arquivo de referência","file",false);
    const project=ref("projeto","Projeto","projetos",true,["Em andamento","Em revisão"]);
    const request=note("pedido","Instrução para esta execução");
    const action=(id,name,fields=[],states=["Ativo"])=>({id,name,fields,states});
    const run=action("preparar-revisao","Preparar para revisão",[project,request]);
    const record=(name,fields,columns,actions=[],grids)=>({
        name,create:true,initial:"Ativo",actions,grids,
        fields:[field("nome","Nome"),...fields,choice("status","Situação",["Ativo","Inativo"])],
        columns:["nome",...columns,"status"]
    });
    const coords=[field("latitude","Latitude","text",false),field("longitude","Longitude","text",false)];
    pages["ordens-atendimento"].fields.push(...coords);
    pages["bases-roteiro"]=record("Bases de saída",[
        field("endereco","Endereço da base"),...coords.map(c=>({...c,required:true})),num("veiculos","Veículos",1,10),
        choice("provedor","Provedor",["Local","Google Maps"]),choice("otimizador","Otimizador",["Heurístico","Provedor"])
    ],["endereco","veiculos","provedor"]);
    pages["mapa-atendimentos"]={name:"Mapas e rotas",fields:[]};
    pages["roteiro-atendimentos"]={name:"Otimização de rotas",fields:[]};
    const visits=menu.find(([,keys])=>keys.includes("ordens-atendimento"))[1];
    visits.splice(visits.indexOf("ordens-atendimento")+1,0,"mapa-atendimentos","roteiro-atendimentos","bases-roteiro");
    const flow=ref("fluxo","Fluxo de trabalho","fluxos-escritorio");
    const grid=(id,title,fields)=>[{id,title,fields,limit:30}];
    const key=field("chave","Chave");
    const priority=choice("prioridade","Prioridade",["Normal","Alta","Urgente"]);
    const days=num("prazo","Prazo em dias corridos",0,365);
    pages["bases-escritorio"]=record("Bases de conhecimento",[
        note("conteudo","Texto de referência"),field("fonte","Fonte ou edição"),file],["fonte"]);
    pages["contextos-escritorio"]=record("Arquivos de contexto",[
        note("conteudo","Trecho autorizado para uso no modelo"),field("versaoTexto","Edição"),file],["versaoTexto"]);
    pages["conjuntos-escritorio"]=record("Conjuntos de dados",[
        note("descricao","Descrição e origem"),read("quantidade","Itens")],["quantidade"],[],
        grid("itensConjunto","Valores para os modelos",[key,note("valor","Valor")]));
    pages["tabelas-escritorio"]=record("Tabelas de tarefas",[
        note("descricao","Aplicação da tabela"),read("quantidade","Regras")],["quantidade"],[],
        grid("regrasTarefa","Regras por tipo de trabalho",[key,days,priority]));
    pages["habilidades-escritorio"]=record("Habilidades",[
        choice("tipo","Resultado",["Tarefa","Minuta"]),note("modelo","Modelo com marcadores")],["tipo"]);
    pages["agentes-escritorio"]=record("Agentes",[
        field("responsavel","Responsável"),note("orientacoes","Instruções para revisão"),
        ref("base","Base de conhecimento","bases-escritorio",false),
        ref("contexto","Arquivo de contexto","contextos-escritorio",false)],["responsavel","base"]);
    pages["fluxos-escritorio"]=record("Fluxos de trabalho",[
        ref("agente","Agente","agentes-escritorio"),ref("habilidade","Habilidade","habilidades-escritorio"),
        ref("conjunto","Conjunto de dados","conjuntos-escritorio",false),
        ref("tabela","Tabela de tarefas","tabelas-escritorio",false),
        field("regra","Chave da regra na tabela","text",false)],["agente","habilidade"],[run]);
    pages["apps-escritorio"]=record("Aplicativos",[
        flow,note("descricao","Como usar"),field("categoria","Categoria")],["categoria","fluxo"],[run]);
    pages["rotinas-escritorio"]=record("Rotinas periódicas",[
        flow,project,request,field("proxima","Próxima execução","date"),
        num("intervalo","Repetir a cada quantos dias",1,365),read("ultima","Última execução","date")],
        ["projeto","proxima","ultima"],[action("executar-rotina","Executar rotina pendente")]);
    const pending=["Em revisão"];
    const message=note("mensagem","Mensagem");
    const review={
        store:"execucoes-escritorio",columns:["nome","tipo","responsavel","data","status"],
        fields:[read("nome","Execução"),read("tipo","Resultado"),read("responsavel","Responsável"),
            read("data","Preparação","date"),read("projetoNome","Projeto"),read("agenteNome","Agente"),
            read("prazoFinal","Prazo da tarefa","date"),read("prioridade","Prioridade"),
            read("fluxoNome","Fluxo"),read("origemNome","Origem"),read("solicitante","Solicitante")],
        actions:[
            action("comentar-execucao","Adicionar mensagem",[message,file],pending),
            action("ajustar-execucao","Rever proposta",[note("revisao","Texto revisado"),note("mensagem","Motivo do ajuste")],pending),
            action("aprovar-execucao","Aprovar resultado",[field("confirmar","Revisei o conteúdo e autorizo o resultado","checkbox")],pending),
            action("recusar-execucao","Recusar resultado",[note("mensagem","Motivo da recusa")],pending)
        ]
    };
    pages["revisoes-escritorio"]={...review,name:"Revisão humana"};
    pages["execucoes-escritorio"]={...review,name:"Execuções"};
    menu.push(["Automação do escritório",["apps-escritorio","rotinas-escritorio","revisoes-escritorio","execucoes-escritorio",
        "fluxos-escritorio","agentes-escritorio","habilidades-escritorio","bases-escritorio","contextos-escritorio",
        "conjuntos-escritorio","tabelas-escritorio"]]);
}
