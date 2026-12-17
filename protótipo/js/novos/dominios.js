"use strict";

(() => {
  const field = (id, label, type = "text", options = {}) => ({id, label, type, ...options});
  const required = (id, label, type = "text", options = {}) => field(id, label, type, {required:true, ...options});
  const choices = (id, label, values) => required(id, label, "select", {values});
  const reference = (id, label, source, options = {}) => required(id, label, "reference", {source, ...options});
  const date = (id, label) => required(id, label, "date");
  const amount = (id, label, step = 0.01) => required(id, label, "number", {min:step, step});
  const view = (name, fields, options = {}) => ({name, fields, ...options});
  const action = (id, name, roles, fields = []) => ({id, name, roles, fields});

  const logistica = {
    roles:["Administrador","Operador","Cliente"],
    menu:[
      ["Armazém",["recebimento","estoque","pedidos","movimentacoes"]],
      ["Transporte e frota",["entregas","ocorrencias","frota"]],
      ["Cadastros e relatórios",["depositantes","relatorio"]],
    ],
    guide:["recebimento","estoque","pedidos","entregas","ocorrencias","relatorio"],
    readonly:["Cliente"],
    pages:{
      recebimento:view("Recebimento",[
        reference("depositante","Cliente ou depositante","depositantes"),
        required("nome","Produto"),
        required("lote","Lote"),
        amount("quantidade","Quantidade",1),
        field("custo","Custo unitário","number",{min:0,step:0.01,money:true}),
        date("data","Data da entrada"),
        field("fabricacao","Fabricação","date"),
        field("validade","Validade","date"),
        field("depois","Definir localização depois","checkbox"),
        field("local","Localização","text",{hideIf:"depois"}),
        field("documento","Documento de entrada"),
        field("arquivo","Anexar documento","file"),
      ],{store:"lotes",create:"Nova entrada manual",columns:["nome","lote","quantidade","local","status"]}),
      estoque:view("Estoque por lote",[],{
        store:"lotes",columns:["nome","lote","saldo","local","status"],
        actions:[action("alocar","Alocar localização",["Administrador","Operador"],[required("local","Localização")])],
      }),
      pedidos:view("Pedidos e separação",[
        reference("lote","Lote em estoque","lotes",{states:["Alocado"]}),
        amount("quantidade","Quantidade",1),
        required("nome","Referência do pedido"),
        date("data","Data do pedido"),
        field("obs","Instruções de separação","textarea"),
      ],{create:"Novo pedido",columns:["nome","lote","quantidade","status"],actions:[
        action("separar","Confirmar separação",["Administrador","Operador"]),
        action("romaneio","Gerar romaneio",["Administrador","Operador"],[reference("veiculo","Veículo","frota"),required("destino","Destino")]),
      ]}),
      entregas:view("Romaneios e entregas",[],{
        columns:["nome","veiculo","destino","status"],
        actions:[action("entregar","Simular entrega",["Administrador","Operador"],[required("recebedor","Nome do recebedor"),field("arquivo","Comprovante","file")])],
      }),
      ocorrencias:view("Ocorrências de rota",[
        reference("entrega","Romaneio","entregas"),
        choices("nome","Ocorrência",["Atraso","Endereço divergente","Avaria","Cliente ausente"]),
        required("obs","Descrição","textarea"),
        date("data","Data"),
      ],{create:"Registrar ocorrência",columns:["nome","entrega","data","status"]}),
      frota:view("Frota e manutenção",[
        required("nome","Veículo"),required("placa","Placa"),amount("km","Quilometragem",1),
        field("motorista","Motorista"),choices("status","Situação",["Disponível","Em rota","Em manutenção"]),
      ],{create:"Novo veículo",columns:["nome","placa","motorista","km","status"]}),
      depositantes:view("Clientes e depositantes",[
        required("nome","Nome ou razão social"),field("documento","CPF ou CNPJ"),field("email","E-mail","email"),
        field("telefone","Telefone","tel"),field("endereco","Endereço"),
      ],{create:"Novo cliente",columns:["nome","documento","email","status"]}),
      movimentacoes:view("Movimentações",[],{columns:["nome","lote","quantidade","status"]}),
      relatorio:view("Extrato do depositante",[],{report:"logistica"}),
    },
  };

  const advocacia = {
    roles:["Administrador","Advogado","Cliente"],
    menu:[
      ["Escritório",["clientes","processos","publicacoes","agenda"]],
      ["Documentos e financeiro",["documentos","honorarios","historico"]],
    ],
    guide:["clientes","processos","publicacoes","agenda","documentos","honorarios","historico"],
    readonly:["Cliente"],
    pages:{
      clientes:view("Clientes e atendimentos",[
        required("nome","Nome completo"),field("documento","CPF ou CNPJ"),field("email","E-mail","email"),
        field("telefone","Telefone","tel"),field("endereco","Endereço"),
        field("relato","Relato sigiloso","textarea",{private:true}),
      ],{create:"Cadastrar cliente",columns:["nome","email","telefone","status"]}),
      processos:view("Processos",[
        reference("cliente","Cliente","clientes"),required("nome","Título do processo"),
        field("cnj","Número CNJ","text",{pattern:"[0-9]{7}-[0-9]{2}\\.[0-9]{4}\\.[0-9]\\.[0-9]{2}\\.[0-9]{4}",
          placeholder:"0000000-00.0000.0.00.0000",help:"Preencha quando o processo já tiver sido protocolado."}),
        choices("area","Área",["Cível","Trabalhista","Previdenciária","Tributária","Família"]),
        required("classe","Classe ou tipo"),choices("fase","Fase",["Inicial","Instrução","Recurso","Execução"]),
        required("tribunal","Tribunal"),field("vara","Vara"),field("comarca","Comarca"),field("partes","Partes","textarea"),
        required("responsavel","Responsável"),field("relato","Relato sigiloso","textarea",{private:true}),
      ],{create:"Cadastrar processo",columns:["nome","cnj","cliente","fase","status"]}),
      publicacoes:view("Publicações",[
        reference("processo","Processo","processos"),required("nome","Assunto da publicação"),
        date("data","Data de publicação"),required("texto","Conteúdo","textarea"),field("fonte","Diário ou fonte"),
      ],{create:"Vincular publicação",columns:["nome","processo","data","status"],actions:[
        action("prazo","Atribuir prazo",["Administrador","Advogado"],[date("data","Vencimento"),required("responsavel","Responsável")]),
      ]}),
      agenda:view("Agenda e prazos",[
        reference("processo","Processo","processos"),required("nome","Compromisso ou prazo"),
        date("data","Vencimento"),required("responsavel","Responsável"),
      ],{create:"Novo prazo",columns:["nome","processo","data","responsavel","status"],actions:[
        action("concluir-prazo","Concluir prazo",["Administrador","Advogado"]),
      ]}),
      documentos:view("Documentos e minutas",[
        reference("processo","Processo","processos"),required("nome","Título do documento"),
        field("arquivo","Arquivo da minuta","file",{required:true}),field("obs","Observação","textarea"),
      ],{create:"Anexar minuta",columns:["nome","processo","status"]}),
      honorarios:view("Honorários e cobrança",[
        reference("processo","Processo","processos"),required("nome","Descrição"),amount("valor","Valor"),
        amount("parcelas","Número de parcelas",1),date("data","Primeiro vencimento"),
      ],{create:"Registrar honorário",columns:["nome","processo","valor","parcelas","status"],actions:[
        action("receber-honorario","Registrar recebimento",["Administrador","Advogado"]),
      ]}),
      historico:view("Histórico do escritório",[],{columns:["nome","processo","data","status"]}),
    },
  };

  const contabilidade = {
    roles:["Administrador","Contador","Cliente"],
    menu:[
      ["Carteira e escrituração",["empresas","contas","lancamentos"]],
      ["Relatórios",["razao","balancete","dre","diario"]],
    ],
    guide:["empresas","lancamentos","razao","balancete","dre"],
    readonly:["Cliente"],
    pages:{
      empresas:view("Carteira de empresas",[
        required("nome","Razão social"),required("cnpj","CNPJ"),
        choices("regime","Regime tributário",["Simples Nacional","Lucro Presumido","Lucro Real"]),
        field("email","E-mail","email"),
      ],{create:"Cadastrar empresa",columns:["nome","cnpj","regime","status"]}),
      contas:view("Plano de contas",[
        required("nome","Nome da conta"),required("codigo","Código"),
        choices("natureza","Classificação",["Ativo","Passivo","Patrimônio","Receita","Despesa"]),
      ],{create:"Nova conta",columns:["codigo","nome","natureza","status"]}),
      lancamentos:view("Lançamentos contábeis",[
        reference("empresa","Empresa","empresas"),date("data","Data do lançamento"),
        required("competencia","Competência","month"),required("nome","Histórico"),
        field("documento","Documento"),field("centro","Centro de custo"),
        reference("debito","Conta de débito","contas"),amount("valorDebito","Valor do débito"),
        reference("credito","Conta de crédito","contas"),amount("valorCredito","Valor do crédito"),
        field("arquivo","Comprovante","file"),
      ],{create:"Novo lançamento",columns:["nome","data","competencia","debito","credito","valorDebito","status"]}),
      razao:view("Razão",[],{report:"razao"}),
      balancete:view("Balancete",[],{report:"balancete"}),
      dre:view("DRE",[],{report:"dre"}),
      diario:view("Diário",[],{report:"razao"}),
    },
  };

  const recarga = {
    roles:["Operador","Motorista"],
    menu:[
      ["Rede de recarga",["estacoes","mapa-rede","conectores","sessoes","operacao"]],
      ["Tarifas e pagamentos",["tarifas","transacoes"]],
    ],
    guide:["estacoes","conectores","sessoes","operacao","transacoes"],
    pages:{
      estacoes:view("Estações",[
        required("nome","Nome da estação"),required("endereco","Endereço"),required("cidade","Município"),
        field("modelo","Modelo do carregador"),field("instrucao","Instruções","textarea"),
      ],{create:"Nova estação",writers:["Operador"],columns:["nome","endereco","cidade","status"]}),
      "mapa-rede":view("Mapa da rede",[],{stationMap:true}),
      conectores:view("Carregadores e conectores",[
        reference("estacao","Estação","estacoes"),required("nome","Identificador do conector"),
        choices("tipo","Tipo de plug",["CCS2","Tipo 2","CHAdeMO"]),amount("potencia","Potência em kW",1),
        reference("tarifa","Tarifa","tarifas"),choices("status","Situação",["Disponível","Em manutenção"]),
      ],{create:"Novo conector",writers:["Operador"],columns:["nome","estacao","tipo","potencia","tarifa","status"],actions:[
        action("manutencao","Alterar disponibilidade",["Operador"],[choices("status","Situação",["Disponível","Em manutenção"])]),
      ]}),
      sessoes:view("Sessões de recarga",[
        reference("estacao","Estação","estacoes"),reference("conector","Conector","conectores",{depends:"estacao"}),
        required("nome","Motorista"),choices("pagamento","Forma de pagamento",["Carteira de teste","Cartão de teste","Voucher"]),
      ],{create:"Iniciar recarga simulada",writers:["Motorista","Operador"],columns:["nome","conector","duracao","energia","valor","status"],actions:[
        action("pausar","Pausar recarga",["Motorista","Operador"]),
        action("retomar","Retomar recarga",["Motorista","Operador"]),
        action("encerrar-recarga","Encerrar recarga",["Motorista","Operador"]),
      ]}),
      operacao:view("Monitoramento da rede",[],{store:"conectores",columns:["nome","estacao","potencia","status"],roles:["Operador"]}),
      tarifas:view("Tarifas",[
        required("nome","Nome da tarifa"),amount("valor","Valor por kWh"),field("obs","Condições de uso","textarea"),
      ],{create:"Nova tarifa",writers:["Operador"],columns:["nome","valor","status"]}),
      transacoes:view("Transações e pagamentos",[],{columns:["nome","sessao","energia","valor","status"]}),
    },
  };

  const editais = {
    roles:["Visitante"],
    menu:[
      ["Contratações públicas",["editais","atas","contratos","sessoes","alertas"]],
    ],
    guide:["editais","atas","contratos","alertas"],
    pages:{
      editais:view("Editais e avisos",[],{notice:true}),
      atas:view("Atas de registro de preços",[],{notice:true}),
      contratos:view("Contratos",[],{notice:true}),
      sessoes:view("Sessões públicas",[],{notice:true}),
      alertas:view("Alertas de pesquisa",[
        required("nome","Nome do alerta"),field("palavra","Palavra-chave"),
        choices("esfera","Esfera",["Todas","Municipal","Estadual","Federal"]),
        field("email","E-mail de demonstração","email"),
      ],{create:"Criar alerta",columns:["nome","palavra","esfera","status"]}),
    },
  };

  const videoconferencia = {
    roles:["Organizador","Participante","Ouvinte"],
    menu:[
      ["Ambiente de reunião",["reunioes","participar","preferencias"]],
    ],
    guide:["reunioes","participar","preferencias"],
    pages:{
      reunioes:view("Reuniões",[
        required("nome","Nome da reunião"),field("aprovacao","Aprovar participantes","checkbox"),
        field("protegida","Proteger o acesso com senha","checkbox"),
        field("senha","Senha de demonstração","password",{showIf:"protegida"}),
        field("criptografia","Criptografia de ponta a ponta simulada","checkbox"),
        field("data","Agendar para","datetime-local"),
      ],{create:"Criar reunião",writers:["Organizador"],columns:["nome","codigo","data","status"]}),
      participar:view("Participar de uma reunião",[],{roomEntry:true}),
      preferencias:view("Preferências de áudio e vídeo",[],{roomPreferences:true}),
    },
  };

  function catalog(model, menu, pages) {
    model.menu.push([menu,Object.keys(pages)]);
    Object.assign(model.pages,pages);
  }

  catalog(logistica,"Operações de apoio",{
    docas:view("Docas e agendamentos",[
      required("nome","Doca"),reference("depositante","Depositante","depositantes"),
      required("data","Data e hora","datetime-local"),required("placa","Placa"),
      choices("tipo","Tipo de operação",["Recebimento","Expedição"]),field("obs","Observações","textarea"),
    ],{create:"Novo agendamento",columns:["nome","depositante","data","placa","status"],actions:[
      action("conferir-doca","Registrar chegada",["Administrador","Operador"]),
    ]}),
    devolucoes:view("Devoluções",[
      reference("lote","Lote","lotes"),required("nome","Motivo da devolução"),amount("quantidade","Quantidade",1),
      date("data","Data da devolução"),field("documento","Documento"),field("arquivo","Comprovante","file"),
    ],{create:"Registrar devolução",columns:["nome","lote","quantidade","data","status"]}),
    transferencias:view("Transferências e localização",[
      reference("lote","Lote","lotes",{states:["Alocado"]}),required("nome","Localização de destino"),date("data","Data"),
      field("obs","Motivo da transferência","textarea"),
    ],{create:"Transferir lote",columns:["lote","nome","data","status"]}),
    inventarios:view("Inventário e contagem",[
      reference("lote","Lote","lotes",{states:["Alocado"]}),required("nome","Referência da contagem"),
      required("quantidade","Quantidade apurada","number",{min:0,step:1}),date("data","Data"),
      field("obs","Observação da contagem","textarea"),
    ],{create:"Nova contagem",columns:["nome","lote","quantidade","data","status"],actions:[
      action("fechar-inventario","Conciliar contagem",["Administrador","Operador"]),
    ]}),
    paletes:view("Paletes",[
      required("nome","Identificador do palete"),reference("lote","Lote","lotes"),required("local","Localização"),
      choices("status","Situação",["Disponível","Em uso","Bloqueado"]),
    ],{create:"Cadastrar palete",columns:["nome","lote","local","status"]}),
    cotacoes:view("Cotações de frete",[
      required("nome","Referência"),required("origem","Origem"),required("destino","Destino"),
      amount("distancia","Distância em km",1),amount("peso","Peso em kg"),amount("tarifa","Tarifa de demonstração por km"),
    ],{create:"Calcular frete",columns:["nome","origem","destino","distancia","valor","status"]}),
    manutencoes:view("Manutenções da frota",[
      reference("veiculo","Veículo","frota"),required("nome","Serviço"),date("data","Data"),
      amount("valor","Custo"),field("obs","Observação","textarea"),
    ],{create:"Abrir manutenção",columns:["nome","veiculo","data","valor","status"],actions:[
      action("fechar-manutencao","Concluir manutenção",["Administrador","Operador"]),
    ]}),
    faturamento:view("Faturamento de armazenagem",[
      reference("depositante","Depositante","depositantes"),required("nome","Serviço faturado"),
      required("competencia","Competência","month"),amount("quantidade","Quantidade",1),amount("custo","Preço unitário"),
    ],{create:"Registrar faturamento",columns:["nome","depositante","competencia","quantidade","valor","status"]}),
    transporte:view("Documentos de transporte",[
      reference("entrega","Romaneio","entregas"),choices("tipo","Tipo",["CT-e","MDF-e","NF-e"]),
      required("nome","Número da referência"),required("serie","Série"),date("data","Emissão"),
      field("documento","Chave de acesso"),field("arquivo","XML de exemplo","file"),
    ],{create:"Registrar documento",columns:["tipo","nome","entrega","data","status"],actions:[
      action("emitir-transporte","Simular autorização",["Administrador","Operador"]),
    ]}),
  });

  catalog(advocacia,"Colaboração e organização",{
    projetos:view("Projetos do escritório",[
      required("nome","Nome do projeto"),required("responsavel","Responsável"),date("data","Data de início"),
      choices("status","Situação",["Em andamento","Em revisão","Concluído"]),field("obs","Descrição","textarea"),
    ],{create:"Novo projeto",columns:["nome","responsavel","data","status"],roles:["Administrador","Advogado"]}),
    tarefas:view("Tarefas e solicitações",[
      reference("projeto","Projeto","projetos"),required("nome","Título"),required("responsavel","Responsável"),
      date("data","Prazo"),choices("prioridade","Prioridade",["Normal","Alta","Urgente"]),field("obs","Descrição","textarea"),
    ],{create:"Nova tarefa",columns:["nome","projeto","responsavel","data","status"],roles:["Administrador","Advogado"],actions:[
      action("concluir-tarefa","Concluir tarefa",["Administrador","Advogado"]),
    ]}),
    equipe:view("Equipe e convites",[
      required("nome","Nome"),required("email","E-mail","email"),
      choices("perfil","Perfil",["Administrador","Advogado","Cliente"]),field("obs","Observação","textarea"),
    ],{create:"Registrar convite local",columns:["nome","email","perfil","status"],roles:["Administrador"]}),
    conversas:view("Conversas do escritório",[
      reference("projeto","Projeto","projetos"),required("nome","Assunto"),required("texto","Mensagem inicial","textarea"),
      field("arquivo","Anexo","file"),
    ],{create:"Iniciar conversa",columns:["nome","projeto","data","status"],roles:["Administrador","Advogado"],actions:[
      action("responder-conversa","Responder",["Administrador","Advogado"],[required("texto","Mensagem","textarea")]),
    ]}),
  });

  catalog(contabilidade,"Fiscal, financeiro e pessoal",{
    centros:view("Centros de custo",[required("codigo","Código"),required("nome","Descrição")],
      {create:"Cadastrar centro de custo",columns:["codigo","nome","status"]}),
    fiscal:view("Notas e caixa fiscal",[
      reference("empresa","Empresa","empresas"),required("nome","Número da nota"),required("documento","Chave ou referência"),
      choices("tipo","Operação",["Entrada","Saída","Serviço"]),date("data","Emissão"),amount("valor","Valor"),
      field("arquivo","XML ou documento","file"),
    ],{create:"Registrar nota fiscal",columns:["nome","empresa","tipo","data","valor","status"]}),
    financeiro:view("Contas a pagar e receber",[
      reference("empresa","Empresa","empresas"),required("nome","Descrição"),choices("tipo","Tipo",["A pagar","A receber"]),
      date("data","Vencimento"),amount("valor","Valor"),field("documento","Número do documento"),
    ],{create:"Novo título",columns:["nome","empresa","tipo","data","valor","status"],actions:[
      action("liquidar-titulo","Liquidar título",["Administrador","Contador"],[date("liquidacao","Data de liquidação")]),
    ]}),
    conciliacao:view("Conciliação bancária",[
      reference("empresa","Empresa","empresas"),required("nome","Identificação do movimento"),required("banco","Banco ou conta"),
      date("data","Data do extrato"),amount("valor","Valor"),field("arquivo","Extrato de exemplo","file"),
    ],{create:"Registrar movimento bancário",columns:["nome","empresa","banco","data","valor","status"],actions:[
      action("conciliar-titulo","Conciliar movimento",["Administrador","Contador"],
        [reference("titulo","Título liquidado","financeiro",{states:["Liquidado"]})]),
    ]}),
    folha:view("Folha e funcionários",[
      reference("empresa","Empresa","empresas"),required("nome","Nome do funcionário"),required("cargo","Cargo"),
      date("admissao","Data de admissão"),amount("valor","Salário de referência"),required("competencia","Competência","month"),
    ],{create:"Cadastrar funcionário",columns:["nome","empresa","cargo","competencia","status"],roles:["Administrador","Contador"]}),
    patrimonio:view("Ativo e patrimônio",[
      reference("empresa","Empresa","empresas"),required("nome","Descrição do bem"),required("codigo","Código patrimonial"),
      date("data","Aquisição"),amount("valor","Valor de aquisição"),amount("vidaUtil","Vida útil em meses",1),
    ],{create:"Registrar ativo",columns:["codigo","nome","empresa","valor","status"]}),
    obrigacoes:view("Obrigações e calendário",[
      reference("empresa","Empresa","empresas"),required("nome","Obrigação"),required("competencia","Competência","month"),
      date("data","Vencimento"),field("arquivo","Comprovante","file"),
    ],{create:"Registrar obrigação",columns:["nome","empresa","competencia","data","status"],actions:[
      action("concluir-obrigacao","Marcar entregue",["Administrador","Contador"]),
    ]}),
    documentos:view("Documentos contábeis",[
      reference("empresa","Empresa","empresas"),required("nome","Nome do documento"),
      choices("tipo","Tipo",["Demonstrativo","Comprovante","Guia","Arquivo fiscal"]),
      field("arquivo","Documento de exemplo","file",{required:true}),
    ],{create:"Anexar documento",columns:["nome","empresa","tipo","data","status"]}),
    sped:view("Rotinas de SPED",[
      reference("empresa","Empresa","empresas"),required("nome","Identificação"),
      choices("tipo","Escrituração",["ECD","ECF","EFD ICMS/IPI","EFD Contribuições"]),
      required("competencia","Competência","month"),
    ],{create:"Preparar arquivo de exemplo",columns:["nome","empresa","tipo","competencia","status"],actions:[
      action("gerar-sped","Gerar rascunho local",["Administrador","Contador"]),
    ]}),
  });

  catalog(recarga,"Relacionamento e rede",{
    motoristas:view("Motoristas e grupos",[
      required("nome","Nome"),required("email","E-mail de exemplo","email"),field("grupo","Grupo"),
      field("telefone","Telefone","tel"),choices("status","Situação",["Ativo","Inativo"]),
    ],{create:"Novo motorista",columns:["nome","email","grupo","status"],writers:["Operador"],roles:["Operador"]}),
    carteira:view("Carteira de demonstração",[
      required("nome","Titular"),amount("valor","Valor do crédito"),choices("tipo","Origem",["Crédito de teste","Voucher","Ajuste"]),
    ],{create:"Adicionar crédito de exemplo",columns:["nome","valor","tipo","status"]}),
    faturas:view("Faturas da rede",[
      required("nome","Nome do faturamento"),required("competencia","Competência","month"),amount("valor","Total"),
      date("data","Vencimento"),
    ],{create:"Registrar fatura",columns:["nome","competencia","valor","data","status"],writers:["Operador"],actions:[
      action("liquidar-fatura","Simular pagamento",["Operador"]),
    ]}),
    cupons:view("Cupons e vouchers",[
      required("nome","Código do cupom"),amount("valor","Desconto em reais"),date("validade","Validade"),amount("limite","Limite de utilizações",1),
    ],{create:"Criar cupom",columns:["nome","valor","validade","limite","status"],writers:["Operador"]}),
    beneficios:view("Recarga+ e Sala VIP",[
      required("nome","Nome do benefício"),choices("tipo","Programa",["Recarga+","Sala VIP"]),
      required("obs","Descrição ou condição","textarea"),date("validade","Validade"),
    ],{create:"Cadastrar benefício",columns:["nome","tipo","validade","status"],writers:["Operador"]}),
    relatorio:view("Relatório de consumo e receitas",[],{roles:["Operador"],report:"recarga"}),
  });

  window.TonniDominios = {logistica, advocacia, contabilidade, recarga, editais, videoconferencia};
})();
