"use strict";

(() => {
  const textFile = (name,text,type = "text/plain") => ({name,blob:new Blob([text],{type})});
  const personNames = ["Marina Costa","Rafael Nunes","Luiza Alves"];
  const baseExamples = {
    logistica:{nome:"Embalagens do pedido PED-0140",empresa:"Mercado Horizonte",codigo:"LOG-0140", valor:456,status:"Em operação"},
    advocacia:{nome:"Revisão do contrato de prestação",empresa:"Escritório Horizonte",codigo:"ADV-0162",valor:480,status:"Em andamento"},
    contabilidade:{nome:"Receita de serviços do mês",empresa:"Papelaria Horizonte",codigo:"CON-0418",valor:650,status:"Registrado"},
    recarga:{nome:"Estação Parque das Águas",empresa:"Rede Horizonte",codigo:"REC-0062",valor:19.58,status:"Disponível"},
    editais:{nome:"Equipamentos de informática",empresa:"Prefeitura de Campinas (demonstração)",codigo:"ED-0101",valor:32000,status:"Recebendo propostas"},
    videoconferencia:{nome:"Planejamento da semana",empresa:"Equipe Tonni",codigo:"TONNI-PLAN",valor:30,status:"Agendada"},
    oticas:{nome:"Armação Aurora 54",empresa:"Ótica Horizonte",codigo:"OT-1042",valor:240,status:"Em produção"},
  };
  const specific = [
    [/custo|preco|valor|total|receita|faturamento|salario|^debito$|^credito$/,"valor"],
    [/cnj|numero.*processo/,"cnj"],[/cnpj|documento.*empresa/,"cnpj"],[/termo|objeto|descricao|assunto|titulo|produto|contrato/,"nome"],
    [/email|e-mail/,"email"],[/telefone|celular|whatsapp|contato/,"telefone"],
    [/instituicao|orgao|empresa|razao social|organizacao|comprador|depositante|escritorio/,"empresa"],
    [/responsavel|usuario|motorista|participante|advogado|proprietario|solicitante|^cliente$|^pessoa$|^nome completo$/,"pessoa"],
    [/prazo|vencimento|^data|emissao|periodo|competencia/,"data"],[/placa/,"placa"],
    [/lote/,"lote"],[/conector|plug/,"conector"],[/estacao|carregador/,"estacao"],
    [/^banco$/,"banco"],[/^agencia$/,"agencia"],[/^conta$/,"conta"],
    [/cobran|pagamento/,"pagamento"],[/localiza|armazem|endereco|logradouro/,"local"],
    [/^uf$|estado|municipio|cidade/,"cidade"],[/situacao|status|fase/,"status"],
    [/numero|codigo|id |^id$|protocolo|chave|identificador/,"codigo"],
    [/quantidade|saldo|consumo|duracao|distancia|potencia|peso/,"quantidade"],
    [/email|medida|anexo|documento/,"arquivo"],[/obs|mensagem|notas|comentario/,"texto"],
  ];

  function exampleOf(product, title, code) {
    const base = baseExamples[product];
    const heading = window.TonniUI.normalize(title);
    const day = window.TonniDados.hoje();
    const distinct = code.toUpperCase();
    const situation = /carregamento|aguardando carreg|carregar pagina/.test(heading) ? "Carregamento demonstrado" :
      /sem resultados?|sem registros?|lista vazia|nenhum resultado/.test(heading) ? "Nenhum resultado neste cenário" :
      /indisponivel|erro de acesso|acesso (negado|restrito)|permissao negada/.test(heading) ? "Acesso ou consulta indisponível" :
      /novo |nova |cadastro|criar |adicionar/.test(heading) ? "Preparação do registro" : base.status;
    const name = /fatura/.test(heading) ? "Fatura do período · "+base.empresa :
      /relatori|balancete|razao|extrato/.test(heading) ? "Resumo do mês · "+base.empresa :
      /pagamento|transac/.test(heading) ? "Pagamento demonstrativo · "+base.codigo :
      /mensagem|conversa|chat/.test(heading) ? "Resumo de atividades da equipe" :
      /entrar|login|acesso/.test(heading) ? "Acesso de demonstração" : base.nome;
    return {
      ...base,nome:name,status:situation,referencia:base.codigo+" · "+distinct,data:day,
      cnj:"0000158-00."+day.slice(0,4)+".8.00.0000",cnpj:"DEMO-0148",
      email:"demonstracao@example.invalid",telefone:"(00) 00000-0000",pessoa:personNames[0],
      local:"Unidade de demonstração · Matriz",cidade:"Campinas",placa:"DEMO-008",lote:"CT-2401",conector:"P01 · Sul",
      banco:"Banco Modelo",agencia:"0024",conta:"00031-8",
      estacao:"Estação Parque das Águas",pagamento:"Carteira de teste",quantidade:12,arquivo:"Documento de exemplo",
      texto:"Conferir os dados e acompanhar a próxima etapa.",
    };
  }

  function exampleValue(label, example, type, values) {
    const text = window.TonniUI.normalize(label);
    if (type==="password" || type==="file") return undefined;
    if (type==="checkbox" || type==="radio") return false;
    if (type==="select" || type==="multiple") {
      const choices = (values || []).filter(value=>!/^selecione|^escolha|^todos?$|^---/.test(window.TonniUI.normalize(value)));
      return type==="multiple" ? choices.slice(0,2) : choices[0];
    }
    if (type==="date") return example.data;
    if (type==="month") return example.data.slice(0,7);
    if (type==="datetime-local") return example.data+"T14:30";
    if (type==="email") return example.email;
    if (type==="tel") return example.telefone;
    if (text==="uf") return "SP";
    if (/competencia/.test(text)) return example.data.slice(0,7);
    if (/valor|preco|total|faturamento|salario/.test(text) && type!=="number") return window.TonniDados.moeda.format(example.valor);
    const match = specific.find(([pattern])=>pattern.test(text));
    if (type==="number" || type==="range") return match?.[1]==="valor" ? example.valor : example.quantidade;
    return match ? example[match[1]] : text==="nome" ? example.nome : example.codigo;
  }

  function extraFixtures(product, day, org, unit) {
    const month = day.slice(0,7);
    const afternoon = day+"T14:30";
    const tomorrow = new Date(day+"T12:00:00");
    tomorrow.setDate(tomorrow.getDate()+1);
    const due = new Intl.DateTimeFormat("sv-SE").format(tomorrow);
    const branch = unit==="regional" ? "Unidade regional" : "Matriz";
    const customer = org==="aurora" ? "Aurora" : "Horizonte";
    const entry = (id,nome,status,fields = {}) => ({id:"ex-"+id,nome,status,data:day,...fields});

    if (product==="logistica") {
      const sampleOrder = {lote:"lote-1",quantidade:6,depositante:"depositante-1"};
      const delivered = {pedido:"ex-pedido-entregue",depositante:"depositante-1",destino:"Rua do Bosque, 230"};
      return {
        pedidos:[
          entry("pedido-entregue","PED-0140","Entregue",sampleOrder),
          entry("pedido-aberto","PED-0141","A separar",{...sampleOrder,quantidade:3,obs:"Separar volumes na mesma posição."}),
        ],
        entregas:[entry("entrega","Romaneio · PED-0140","Entregue",{...delivered,veiculo:"frota-1",recebedor:personNames[0],
          arquivo:textFile("comprovante-ped-0140.txt","Comprovante de entrega fictício do pedido PED-0140. Recebido por Marina Costa.")})],
        ocorrencias:[entry("ocorrencia","Atraso","Registrada",{entrega:"ex-entrega",depositante:"depositante-1",obs:"Vinte minutos de espera na portaria."})],
        movimentacoes:[
          entry("mov-entrada","Entrada","Registrada",{lote:"lote-1",depositante:"depositante-1",quantidade:46}),
          entry("mov-saida","Saída para separação","Registrada",{lote:"lote-1",depositante:"depositante-1",quantidade:-6}),
          entry("mov-alocacao","Alocação","Registrada",{lote:"lote-2",depositante:"depositante-2",quantidade:70}),
        ],
        docas:[entry("doca","Doca 02 · "+branch,"Agendada",{depositante:"depositante-1",data:afternoon,placa:"DEMO-008",tipo:"Recebimento",obs:"Descarregar volumes térmicos."})],
        devolucoes:[entry("devolucao","Embalagens retornáveis","Recebida",{lote:"lote-2",quantidade:8,depositante:"depositante-2",documento:"DEV-0029"})],
        transferencias:[entry("transferencia","B-03-02","Transferida",{lote:"lote-2",depositante:"depositante-2",origem:"B-01-01",obs:"Aproximação da área de expedição."})],
        inventarios:[entry("contagem","Contagem cíclica de térmicos","Pendente",{lote:"lote-1",depositante:"depositante-1",quantidade:40,obs:"Conferir etiquetas de lote."})],
        paletes:[entry("palete","PAL-018","Em uso",{lote:"lote-1",local:"A-01-03",depositante:"depositante-1"})],
        cotacoes:[entry("cotacao","COT-0042 · Rota regional","Calculada",{origem:"Centro de distribuição",destino:"Loja Jardim",distancia:118,peso:140,tarifa:2.4,valor:300})],
        manutencoes:[entry("manutencao","Revisão preventiva de 60 mil km","Em manutenção",{veiculo:"frota-2",valor:720,obs:"Revisão de freios e rodízio de pneus."})],
        faturamento:[entry("faturamento","Armazenagem por posição","Faturado",{depositante:"depositante-1",competencia:month,quantidade:12,custo:38,valor:456})],
        transporte:[entry("transporte","CTE-0158","Autorizado em simulação",{entrega:"ex-entrega",depositante:"depositante-1",tipo:"CT-e",serie:"01",protocolo:"TONNI-EXEM-0158"})],
      };
    }

    if (product==="advocacia") return {
      agenda:[
        entry("prazo","Manifestação sobre o contrato","Pendente",{processo:"processo-1",responsavel:"Ana Dias",data:due}),
        entry("audiencia","Conferência com o cliente","Concluído",{processo:"processo-1",responsavel:"Ana Dias"}),
      ],
      documentos:[entry("minuta","Minuta de análise contratual","Anexado",{processo:"processo-1",
        arquivo:textFile("minuta-analise.txt","Minuta fictícia. Conferir objeto, prazo e condições da prestação de serviço.")})],
      honorarios:[
        entry("honorarios-1","Análise de contrato","Em aberto",{processo:"processo-1",valor:480,parcelas:2,data:due}),
        entry("honorarios-2","Consulta inicial","Recebido",{processo:"processo-1",valor:250,parcelas:1}),
      ],
      historico:[
        entry("processo-aberto","Processo aberto","Registrado",{processo:"processo-1"}),
        entry("publicacao-vinculada","Publicação vinculada","Registrado",{processo:"processo-1"}),
        entry("minuta-anexada","Minuta anexada","Registrado",{processo:"processo-1"}),
      ],
      projetos:[entry("projeto","Revisão da carteira "+customer,"Em andamento",{responsavel:"Ana Dias",obs:"Revisar os documentos recebidos e os prazos da semana."})],
      tarefas:[entry("tarefa","Revisar cláusulas de prestação","Pendente",{projeto:"ex-projeto",responsavel:"Ana Dias",data:due,prioridade:"Alta",obs:"Conferir a próxima renovação."})],
      equipe:[entry("convite",personNames[2],"Convite de teste",{email:"luiza.alves@example.invalid",perfil:"Advogado",obs:"Acesso ao projeto de carteira."})],
      conversas:[entry("conversa","Revisão da minuta contratual","Aberta",{projeto:"ex-projeto",texto:"Versão inicial pronta para revisão.",
        mensagens:[{nome:"Ana Dias",texto:"Versão inicial pronta para revisão.",data:day},{nome:personNames[2],texto:"Vou conferir as cláusulas de prazo.",data:day}]})],
    };

    if (product==="contabilidade") {
      const empresa = "empresa-1";
      return {
        centros:[entry("centro","Operação e atendimento","Ativo",{codigo:"CC-10"}),entry("centro-2","Administrativo","Ativo",{codigo:"CC-20"})],
        fiscal:[entry("nota","NF-0418","Registrada",{empresa,documento:"CHAVE-DEMO-0418",tipo:"Serviço",valor:650,
          arquivo:textFile("nf-demonstracao.xml",'<?xml version="1.0" encoding="UTF-8"?><NotaExemplo><Numero>0418</Numero><Total>650.00</Total></NotaExemplo>',"text/xml")})],
        financeiro:[
          entry("titulo","Mensalidade de serviços","Liquidado",{empresa,tipo:"A receber",data:due,valor:650,documento:"NF-0418",liquidacao:day}),
          entry("titulo-2","Material de escritório","Em aberto",{empresa,tipo:"A pagar",data:due,valor:189.9,documento:"PED-DEMO-027"}),
        ],
        conciliacao:[entry("extrato","Crédito de prestação de serviço","Pendente",{empresa,banco:"Banco Exemplo · Conta 02",valor:650})],
        folha:[entry("pessoa",personNames[1],"Ativo",{empresa,cargo:"Assistente administrativo",admissao:"2025-08-12",valor:3250,competencia:month})],
        patrimonio:[entry("ativo","Notebook administrativo","Ativo",{empresa,codigo:"IMOB-003",valor:4100,vidaUtil:48})],
        obrigacoes:[entry("obrigacao","Conferir apuração fiscal","Pendente",{empresa,competencia:month,data:due})],
        documentos:[entry("doc","Demonstrativo do mês","Anexado",{empresa,tipo:"Demonstrativo",
          arquivo:textFile("demonstrativo-mensal.txt","Competência "+month+". Receita de serviços fictícia de R$ 650,00.")})],
        sped:[entry("sped","Escrituração do período","Rascunho",{empresa,tipo:"ECD",competencia:month})],
      };
    }

    if (product==="recarga") return {
      sessoes:[entry("recarga","Marina Costa","Encerrada",{estacao:"estacao-2",conector:"plug-3",pagamento:"Carteira de teste",
        duracao:34,energia:12.47,valor:19.58,tarifa:1.57,potencia:22})],
      transacoes:[entry("pagamento","Carteira de teste","Simulada",{sessao:"ex-recarga",energia:12.47,valor:19.58})],
      motoristas:[entry("motorista",personNames[0],"Ativo",{email:"marina.costa@example.invalid",grupo:"Frota corporativa",telefone:"(00) 00000-0000"})],
      carteira:[entry("saldo",personNames[0],"Crédito de teste",{valor:80,tipo:"Crédito de teste"})],
      faturas:[entry("fatura","Consumo da filial · "+branch,"Em aberto",{competencia:month,valor:192.4,data:due})],
      cupons:[entry("cupom","BEMVINDO10","Ativo",{valor:10,validade:due,limite:25})],
      beneficios:[
        entry("beneficio","Crédito de boas-vindas","Ativo",{tipo:"Recarga+",obs:"Crédito de demonstração para a primeira sessão.",validade:due}),
        entry("vip","Atendimento prioritário","Ativo",{tipo:"Sala VIP",obs:"Benefício disponível no ambiente de demonstração.",validade:due}),
      ],
    };

    if (product==="editais") return {
      alertas:[
        entry("alerta","Equipamentos em Campinas","Ativo",{palavra:"equipamentos",esfera:"Municipal",email:"compras@example.invalid"}),
        entry("alerta-2","Serviços de manutenção federais","Ativo",{palavra:"manutenção",esfera:"Federal"}),
      ],
    };

    if (product==="videoconferencia") return {
      reunioes:[
        entry("reuniao-planejamento","Planejamento da semana","Aberta",{codigo:"TONNI-PLAN",data:afternoon,aprovacao:true,admitidos:[personNames[0]],
          espera:[personNames[1]],mensagens:[{nome:personNames[0],texto:"A pauta da reunião está pronta."},{nome:personNames[2],texto:"Vou apresentar o resumo de operações."}],
          quadro:[{nome:personNames[2],texto:"Revisar entregas, pendências e responsáveis."}],
          salas:[{nome:"Sala 1",duracao:10,status:"Aberta",escolher:true,retorno:true,mensagem:"Vamos revisar as pendências."}],
          reacoes:[{nome:personNames[0],texto:"Aplausos"}]}),
        entry("reuniao-encerrada","Revisão mensal de projetos","Encerrada",{codigo:"TONNI-REV",data:day+"T09:30",admitidos:[],mensagens:[],salas:[],reacoes:[]}),
      ],
    };

    return {};
  }

  window.TonniDadosExemplo = {extraFixtures,exampleOf,exampleValue};
})();
