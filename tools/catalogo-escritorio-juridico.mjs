// Rotinas do escritório. Os campos opcionais preservam os registros anteriores.
export function configureOffice({pages,menu}) {
    const field=(id,label,type="text",required=false)=>({id,label,type,required});
    const text=(id,label,required=false)=>field(id,label,"text",required);
    const note=(id,label,required=false)=>field(id,label,"textarea",required);
    const date=(id,label,required=false)=>field(id,label,"date",required);
    const yes=(id,label)=>field(id,label,"checkbox");
    const select=(id,label,values,required=false)=>({...field(id,label,"select",required),values});
    const ref=(id,label,source,required=false,states)=>({...field(id,label,"reference",required),source,states});
    const read=(id,label,type="text")=>({...field(id,label,type),calculated:true});
    const action=(id,name,states,...fields)=>({id,name,states,fields});
    const record=(name,fields,columns,initial="Ativo",actions=[],mutable)=>({
        name,fields,create:true,initial,actions,mutable,columns:["nome",...columns,"status"]
    });
    const screen=name=>({name,fields:[]});
    const name=text("nome","Nome",true);
    const obs=note("obs","Observações");
    const status=select("status","Situação",["Ativo","Inativo"],true);
    const client=ref("cliente","Cliente ou empresa","clientes");
    const process=ref("processo","Processo","processos");
    const reason=note("motivo","Motivo",true);
    const urgent=yes("urgente","Urgente");
    const author=ref("advogado","Advogado responsável","advogados",true,["Ativo"]);
    const categories=["Mensagem","Resultado de rotina","Sugestão"];
    const stages=["Triagem","Análise","Proposta","Contrato","Acompanhamento","Encerramento"];
    const situations=["Potencial","Ativo","Em espera","Inativo"];
    const tel=field("telefone","Telefone","tel");
    const start=date("data","Data",true);
    const attach=field("arquivo","Anexo","file");
    pages.clientes.fields.push(select("etapa","Etapa",stages),select("situacao","Situação da carteira",situations),
        text("responsavel","Responsável"),text("captacao","Canal de entrada"),date("retorno","Próximo contato"));
    pages.clientes.columns=["nome","etapa","situacao","responsavel","telefone","retorno"];
    pages.clientes.actions=[action("mover-cliente","Atualizar etapa",null,select("etapa","Etapa",stages,true),
        select("situacao","Situação da carteira",situations,true),date("retorno","Próximo contato"),text("responsavel","Responsável"))];
    pages.projetos.fields.push(client,process,select("finalidade","Finalidade",["Acompanhamento","Contrato","Documentos","Atendimento","Outro"]),
        note("instrucoes","Instruções da equipe"),note("recursos","Recursos do projeto"),date("lembrete","Lembrar em"),attach);
    pages.projetos.columns=["nome","cliente","finalidade","responsavel","lembrete","status"];
    pages.projetos.actions=[action("lembrar-projeto","Lembrar em 14 dias"),action("dispensar-lembrete","Dispensar lembrete")];
    pages.conversas.fields.push(select("categoria","Tipo",categories),urgent,read("data","Data da mensagem","date"));
    pages.conversas.columns=["nome","projeto","categoria","urgente","data","status"];
    pages.conversas.actions[0].states=["Ativo","Publicada","Aberta"];
    pages.conversas.actions.push(action("resolver-conversa","Concluir conversa",["Ativo","Publicada","Aberta"]),
        action("retomar-conversa","Reabrir conversa",["Concluída"]));
    pages.conversas.mutable=["Ativo","Publicada","Aberta"];
    pages.equipe.fields.push(select("funcao","Função",["Advogado sócio","Advogado associado","Estagiário de Direito","Assistente jurídico",
        "Secretaria","Correspondente","Atendente","Recepção","Vendedor","Motorista","Auxiliar","Gerente","Financeiro","Limpeza","Outra"]),
        text("outraFuncao","Outra função"),text("cpf","CPF"),text("rg","RG"),tel,text("cep","CEP"),text("endereco","Endereço"),
        text("bairro","Bairro"),text("cidade","Cidade"),text("uf","UF"),
        {...field("comissao","Comissão (%)","number"),min:0,max:100,step:0.01},select("status","Situação",status.values));
    pages.equipe.columns=["nome","funcao","telefone","comissao","perfil","status"];
    pages.advogados=record("Advogados associados",[name,field("email","E-mail","email",true),text("oab","Inscrição OAB",true),
        text("uf","UF da inscrição",true),tel,text("area","Área de atuação"),status,obs],["oab","uf","email","area"]);
    const decisions=[
        action("solicitar-revisao","Enviar para aprovação",["Rascunho","Recusado"]),
        action("aprovar-pedido","Aprovar",["Em análise"]),
        action("recusar-pedido","Recusar",["Em análise"],reason),
        action("retirar-pedido","Retirar para revisão",["Em análise"],reason)
    ];
    const resolution=[read("motivo","Última justificativa"),read("decisao","Data da decisão","date")];
    pages.monitoramentos=record("Monitoramentos",[text("nome","Descrição",true),{...client,required:true},process,author,
        date("inicio","Publicações desde",true),text("termo","Termo na publicação"),obs,...resolution],
        ["cliente","processo","advogado","inicio"],"Rascunho",
        [...decisions,action("pausar-monitoramento","Pausar",["Ativo"],reason),action("retomar-monitoramento","Retomar",["Pausado"]),
            action("encerrar-monitoramento","Encerrar",["Ativo","Pausado"],reason)],["Rascunho","Recusado"]);
    pages.avisos=record("Quadro de avisos",[text("nome","Assunto",true),note("texto","Mensagem oficial",true),urgent,
        date("validade","Exibir até"),...resolution],["urgente","validade","decisao"],"Rascunho",
        [...decisions,action("encerrar-aviso","Retirar do quadro",["Publicado"],reason)],["Rascunho","Recusado"]);
    pages["variaveis-escritorio"]=record("Variáveis do escritório",[text("nome","Variável",true),text("valorTexto","Valor"),
        note("descricao","Descrição")],["valorTexto","descricao"]);
    pages["config-escritorio"]=record("Configurações do escritório",[name,text("pix","Chave Pix para recebimento"),
        text("banco","Dados para depósito"),{...field("validadeDias","Validade do orçamento (dias)","number",true),min:1,max:3650,step:1},
        yes("regua","Sinalizar cobranças vencidas"),field("whatsapp","WhatsApp de avisos","tel"),field("email","E-mail de orçamentos","email"),status],
        ["validadeDias","email","whatsapp"],"Ativo",[action("criar-padroes","Criar variáveis padrão",["Ativo"])]);
    pages["menu-escritorio"]=record("Preferências de menu",[name,select("perfil","Aplicar a",["Todos","Administração","Operação"],true),
        yes("ocultarFinanceiro","Ocultar Financeiro"),yes("ocultarPrazos","Ocultar calendário e agenda"),yes("ocultarProjetos","Ocultar projetos e conversas"),
        yes("ocultarDocumentos","Ocultar Documentos"),yes("ocultarPainel","Ocultar painéis de relacionamento"),status],["perfil"]);
    for(const [key,label] of Object.entries({
        "visao-escritorio":"Visão do escritório","caixa-entrada":"Caixa de entrada","painel-conversas":"Conversas por projeto",
        "carteira-clientes":"Carteira de clientes","resumo-semanal":"Resumo semanal","acompanhamento-processos":"Acompanhamento de processos",
        "aprovacoes":"Aprovações pendentes","dados-sensiveis":"Dados sensíveis"
    })) pages[key]=screen(label);
    menu[0][1].unshift("visao-escritorio","caixa-entrada");
    menu[0][1].splice(4,0,"carteira-clientes");
    menu.splice(1,0,["Acompanhamento",["acompanhamento-processos","monitoramentos","advogados","avisos","aprovacoes","resumo-semanal"]]);
    const collaboration=menu.find(([,keys])=>keys.includes("projetos"));
    collaboration[1]=["projetos","tarefas","painel-conversas","conversas"];
    menu.push(["Administração do escritório",["equipe","dados-sensiveis","config-escritorio","variaveis-escritorio","menu-escritorio"]]);

    const account=ref("contaEscritorio","Conta do escritório","contas-escritorio",false,["Ativo"]);
    const month=field("competencia","Competência","month",true);
    const money=(id,label)=>({...field(id,label+" (R$)","number",true),min:-999999999999,max:999999999999,step:0.01});
    pages["contas-escritorio"]=record("Contas do escritório",[name,select("tipo","Tipo",["Corrente","Poupança","Caixa","Pagamento"],true),
        text("banco","Banco"),text("agencia","Agência"),text("numero","Número da conta"),date("inicio","Data de abertura",true),
        money("inicial","Saldo inicial"),status,obs],["tipo","banco","numero","inicial"]);
    pages.caixa.fields.push(account);
    for(const key of ["honorarios","receber","pagar","cobrancas"])
        pages[key].actions.find(a=>a.id==="liquidar"||a.id==="receber-honorario").fields.push(account);
    pages["config-fechamento"]=record("Configuração do fechamento",[text("nome","Empresa",true),text("sigla","ID ou sigla",true),
        text("cnpj","CNPJ"),text("contador","Nome do contador",true),field("email","E-mail do contador","email",true),status],
        ["sigla","contador","email"]);
    pages["config-fechamento"].grids=[{id:"regrasMes",title:"Regras de classificação por descrição",limit:30,
        fields:[text("padrao","Trecho da descrição",true),text("categoria","Classificação",true)]}];
    pages["fechamento-escritorio"]=record("Fechamento mensal",[text("nome","Identificação",true),month,
        ref("configuracao","Configuração","config-fechamento",true,["Ativo"]),money("extrato","Saldo final conferido em todas as contas"),
        obs,field("arquivo","Documento do mês","file"),read("contador","Contador"),read("email","E-mail de destino"),
        ...[["inicial","Saldo anterior"],["entradas","Entradas"],["saidas","Saídas"],["saldo","Saldo calculado"],["diferenca","Diferença"]]
            .map(([id,label])=>read(id,label+" (R$)","number")),read("motivo","Motivo da reabertura")],
        ["competencia","email","saldo","diferenca"],"Rascunho",
        [action("fechar-mes","Confirmar fechamento",["Rascunho"]),action("reabrir-mes","Reabrir competência",["Fechado"],reason)],["Rascunho"]);
    pages["planilhas-escritorio"]=screen("Planilhas mensais");
    menu.find(([name])=>name==="Financeiro")[1].push("contas-escritorio","fechamento-escritorio","planilhas-escritorio","config-fechamento");
}
