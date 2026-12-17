"use strict";

(() => {
  const roles = ["Administrador","Atendente / Vendedor","Profissional óptico","Produção","Estoque","Financeiro","Consulta"];
  const [admin,atendimento,clinica,producao,estoque,financeiro,consulta] = roles;
  const todos = roles.slice(0,-1);
  const venda = [admin,atendimento,financeiro];
  const optico = [admin,clinica];
  const fabrica = [admin,producao,atendimento];
  const inventario = [admin,estoque];
  const fin = [admin,financeiro];
  const administrators = [admin];
  const unidades = [["matriz","Matriz"],["regional","Unidade regional"]];
  const meios = ["Dinheiro","Pix","Cartão de crédito","Cartão de débito","Crediário","Cheque","Convênio"];
  const tiposLente = ["Visão simples","Multifocal","Bifocal","Ocupacional","Lente de contato"];
  const fases = ["Rascunho","Reservada","Em laboratório","Em conferência","Refação","Pronta","Entregue","Cancelada"];
  const f = (id,label,type="text",options={}) => ({id,label,type,...options});
  const req = (id,label,type="text",options={}) => f(id,label,type,{required:true,...options});
  const opt = (id,label,values,options={}) => req(id,label,"select",{values,...options});
  const ref = (id,label,source,options={}) => req(id,label,"reference",{source,...options});
  const num = (id,label,options={}) => f(id,label,"number",{step:"any",...options});
  const qty = (id,label) => num(id,label,{step:1,min:1,required:true});
  const val = (id,label,options={}) => num(id,label,{money:true,min:0,step:0.01,...options});
  const date = (id,label,required=true) => f(id,label,"date",{required});
  const text = (id,label) => f(id,label,"textarea");
  const check = (id,label) => f(id,label,"checkbox");
  const file = (id,label) => f(id,label,"file");
  const name = label => req("nome",label || "Nome");
  const status = (values=["Ativo","Inativo"]) => opt("status","Situação",values);
  const notes = text("obs","Observações");
  const customer = (required=true) => ref("cliente","Cliente","clientes",{required});
  const supplier = (required=true) => ref("fornecedor","Fornecedor","fornecedores",{required});
  const product = (required=true) => ref("produto","Produto","produtos",{required});
  const employee = (required=true) => ref("responsavel","Profissional","equipe",{required});
  const order = (required=true) => ref("os","Ordem de serviço","ordens-servico",{required});
  const statusDraft = ["Rascunho","Confirmado","Cancelado"];
  const draft = ["Rascunho"];
  const financeDraft = [ "Em aberto" ];
  const contact = [
    f("documento","CPF / CNPJ"),f("rg","RG"),f("ie","Inscrição estadual"),f("email","E-mail","email"),
    f("telefone","Celular","tel"),f("fixo","Telefone alternativo","tel"),f("whatsapp","WhatsApp","tel"),
    f("cep","CEP"),f("logradouro","Logradouro"),f("numero","Número"),f("complemento","Complemento"),
    f("bairro","Bairro"),f("cidade","Cidade"),f("uf","UF"),
  ];
  const measurements = [
    ["aro","Aro"],["ponte","Ponte"],["haste","Haste"],["diagonal","Maior diagonal"],["alturaVertical","Altura vertical"],
  ].map(([id,label])=>num(id,label+" (mm)",{min:0,step:0.5}));
  const optical = [
    ["esf","Esférico (D)",-30,30,0.25],["cil","Cilíndrico (D)",-15,15,0.25],["eixo","Eixo (°)",0,180,1],
    ["prisma","Prisma (Δ)",0,30,0.25],["adicao","Adição (D)",0,6,0.25],["trabalho","Adição intermediária (D)",0,6,0.25],
    ["dnp","DNP (mm)",15,80,0.5],["altura","Altura de montagem (mm)",5,60,0.5],
  ];
  const byEye = [
    ...["od","oe"].flatMap(eye=>["longe","perto"].flatMap(distance=>[
      ...optical.map(([id,label,min,max,step])=>num(eye+"_"+distance+"_"+id,label,{min,max,step,celula:eye+"-"+distance,medida:id})),
      opt(eye+"_"+distance+"_base","Base",["Nasal","Temporal","Superior","Inferior"],{required:false,celula:eye+"-"+distance,medida:"base"}),
      ...[["sAv","Acuidade sem correção"],["av","Acuidade corrigida"],["jaeger","Jaeger"]]
        .map(([id,label])=>f(eye+"_"+distance+"_"+id,label,"text",{celula:eye+"-"+distance,medida:id})),
    ])),
    num("angulo","Inclinação pantoscópica (°)"),num("vertice","Distância vértice (mm)"),
    num("curvatura","Curvatura frontal (°)"),num("leitura","Distância de leitura (cm)"),
  ];
  const conditional = (field,variant) => ({...field,variant});
  const examination = [
    ...["od","oe"].flatMap(eye=>[
      ...["Autorrefrator","Retinoscopia"].flatMap(method=>[
        ["esferico","Esférico (D)"],["cilindrico","Cilíndrico (D)"],["eixo","Eixo (°)"],
      ].map(([id,label])=>num(eye+"_"+method.toLowerCase()+"_"+id,eye.toUpperCase()+" · "+method+" · "+label))),
      ...[["va","Acuidade"],["sph","Esférico"],["cyl","Cilíndrico"],["axis","Eixo"],["bc","Curva base (BC)"],["dia","Diâmetro (DIA)"],["add","Adição"],["k","Ceratometria"]]
        .map(([id,label])=>conditional(f(eye+"_contato_"+id,eye.toUpperCase()+" · "+label),"Lentes de contato")),
      ...[["pio","Pressão intraocular"],["paqui","Paquimetria (µm)"],["tbut","Tempo de ruptura lacrimal (s)"],["schirmer","Schirmer (mm)"],["pupila_luz","Pupila na luz (mm)"],["pupila_escuro","Pupila no escuro (mm)"],["cd","Relação C/D"],["amsler","Grade de Amsler"]]
        .map(([id,label])=>conditional(f(eye+"_"+id,eye.toUpperCase()+" · "+label),"Saúde ocular")),
    ]),
    ...["Tipo de lente","Frequência de substituição","Marca e modelo","Material","Solução recomendada","Horas de uso diário","Conforto e adaptação"]
      .map((label,index)=>conditional(f("contato_"+index,label),"Lentes de contato")),
    ...["Motilidade e alinhamento","Versões e ducções","Ponto próximo de convergência","Relação AC/A","Acomodação OD","Acomodação OE","Acomodação binocular",
      "Método para foria","Foria horizontal · longe","Foria horizontal · perto","Foria vertical · longe","Foria vertical · perto","Estereopsia",
      "Worth 4 Dot","Bagolini","Disparidade de fixação","Supressão","Vergência interna · longe","Vergência externa · longe",
      "Vergência interna · perto","Vergência externa · perto","Vergência vertical · longe","Vergência vertical · perto","Amplitude de acomodação",
      "Flexibilidade (cpm)","MEM / atraso (D)","NRA (D)","PRA (D)","Interpretação e encaminhamento"]
      .map((label,index)=>conditional(f("binocular_"+index,label),"Visão binocular")),
    ...["Motilidade ocular","Campos por confrontação","Pálpebras e cílios","Conjuntiva e esclera","Córnea","Câmara anterior","Íris","Cristalino",
      "Lágrima e fluoresceína","Vítreo","Disco óptico","Mácula","Vasos","Periferia","Achados objetivos"]
      .map((label,index)=>conditional(f("saude_"+index,label),"Saúde ocular")),
  ];
  const pages = {};
  const menu = [];
  const group = title => menu.push([title,[]]);
  const define = (id,label,fields,options={}) => {
    const {columns=["nome","status"],writers=todos,mutable,actions=[],scope="empresa",hidden=false,create, ...rest} = options;
    pages[id] = {name:label,fields,columns,writers,mutable,actions,scope,create:create===false?false:(create || "Novo registro"),...rest};
    if (!hidden) menu.at(-1)[1].push(id);
  };
  const action = (id,name,states,roles,fields=[]) => ({id,name,states,roles,fields});
  const lineActions = (roles,label) => [
    action("confirmar","Confirmar "+label,draft,roles),
    action("reverter","Estornar",["Confirmado"],roles,[req("motivo","Motivo","textarea")]),
  ];

  group("Atendimento");
  define("agenda","Agenda",[name("Título"),customer(false),employee(false),req("inicio","Data e hora","datetime-local"),
    qty("duracao","Duração (min)"),opt("tipo","Tipo",["Exame","Retorno","Ajuste","Consulta","Retirada","Bloqueio"]),
    opt("origem","Origem do cliente",["Existente","Avulso","Novo"]),f("local","Local de atendimento"),status(["Agendada","Confirmada","Concluída","Cancelada","Não compareceu"]),notes],
    {scope:"loja",columns:["nome","cliente","inicio","responsavel","status"],writers:[admin,atendimento,clinica],
      mutable:["Agendada","Confirmada"],actions:[action("estado","Atualizar situação",["Agendada","Confirmada"],[admin,atendimento,clinica],[status(["Confirmada","Concluída","Cancelada","Não compareceu"])])]});
  define("retornos","Retornos e lembretes",[name("Lembrete"),customer(),date("data","Próximo retorno"),opt("canal","Canal",["Telefone","WhatsApp","E-mail"]),notes,status(["Pendente","Concluído","Cancelado"])],
    {writers:venda,columns:["nome","cliente","data","status"],actions:[action("simular","Simular aviso",["Pendente"],venda,[opt("resultado","Resultado",["Sucesso","Indisponível","Resposta tardia"])])]});
  define("conversas","Conversas e CRM",[name("Assunto"),customer(),opt("canal","Canal",["WhatsApp","E-mail","Telefone"]),f("segmento","Segmento"),
    employee(false),text("mensagem","Registro de contato"),status(["Aberta","Assumida","Encerrada"])],{writers:venda});
  define("tarefas","Notas e tarefas",[name("Tarefa"),employee(false),date("data","Data prevista",false),text("obs","Nota"),
    opt("cor","Cor",["Azul","Verde","Âmbar","Rosa"]),status(["Pendente","Concluído"])],{scope:"loja"});
  define("roteiros","Roteiros de atendimento",[name("Identificação do roteiro"),date("data","Data das visitas"),req("base","Endereço de partida"),
    qty("veiculos","Veículos disponíveis"),opt("metodo","Método demonstrativo",["Por horário","Por endereço"]),notes],
    {scope:"loja",mutable:draft,columns:["nome","data","veiculos","status"],
      actions:[action("planejar","Planejar paradas",draft,todos)]});

  group("Clientes e clínica");
  define("clientes","Clientes",[name("Nome / razão social"),opt("tipo","Pessoa",["Física","Jurídica"]),f("nomeFantasia","Nome fantasia"),...contact,
    date("nasc","Nascimento",false),f("profissao","Profissão"),f("trabalho","Local de trabalho"),f("sexo","Sexo"),f("ficha","Número da ficha anterior"),
    ref("convenio","Convênio","convenios",{required:false}),f("segmento","Segmento"),check("vip","Cliente VIP"),check("consent","Autoriza receber avisos"),
    date("retorno","Próximo exame",false),notes,status()],{writers:[admin,atendimento,clinica],columns:["nome","telefone","email","cidade","status"],create:"Novo cliente"});
  define("receitas","Receitas",[name("Identificação da receita"),customer(),date("data","Data da receita"),date("validade","Válida até",false),
    ref("medico","Médico","medicos",{required:false}),f("crm","CRM"),f("dominante","Olho dominante"),...byEye,file("arquivo","Arquivo da receita"),notes,
    status(["Rascunho","Ativa","Arquivada"])],{writers:[admin,clinica,atendimento],mutable:["Rascunho","Ativa"],
    roles:[admin,clinica,atendimento],columns:["nome","cliente","data","validade","status"],create:"Nova receita"});
  define("exames","Exames",[name("Identificação do exame"),customer(),employee(),opt("tipo","Tipo de exame",["Óculos","Lentes de contato","Visão binocular","Saúde ocular","Habilitação"]),
    date("data","Data do exame"),date("validade","Validade da prescrição",false),f("motivo","Motivo da visita"),f("dominante","Olho dominante"),
    text("preExame","Anotações preliminares"),text("notasClinicas","Histórico e notas clínicas"),...byEye,...examination,file("arquivo","Arquivo do exame"),
    text("conclusao","Conclusão"),check("encaminhar","Encaminhar ao oftalmologista"),date("retorno","Próximo exame sugerido",false),check("agendar","Criar retorno na agenda"),
    status(["Rascunho","Concluído"])],{writers:optico,roles:optico,mutable:draft,columns:["nome","cliente","tipo","data","status"],create:"Novo exame",
    actions:[action("assinar","Concluir e assinar",draft,optico),action("emenda","Registrar emenda",["Concluído"],optico,[req("motivo","Emenda clínica","textarea")])]});
  define("medicos","Médicos e prescritores",[name(),f("crm","CRM ou licença"),f("uf","UF"),f("especialidade","Especialidade"),f("email","E-mail","email"),f("telefone","Telefone","tel"),status()],{writers:optico});
  define("documentos-cliente","Documentos e encaminhamentos",[name("Título"),customer(),opt("tipo","Tipo",["Anexo","Encaminhamento","Óculos anteriores","Prescrição","Documento emitido"]),
    date("data","Data"),file("arquivo","Arquivo"),notes,status()],{writers:[admin,atendimento,clinica]});
  define("convenios","Convênios",[name(),f("codigo","Código"),f("documento","CNPJ"),f("email","E-mail","email"),
    num("taxa","Taxa (%)",{min:0,max:100}),qty("prazo","Prazo de repasse (dias)"),notes,status()],{writers:fin});

  group("Balcão e vendas");
  define("pdv","Ponto de venda",[],{create:false,roles:venda});
  define("orcamentos","Orçamentos",[name("Identificação do orçamento"),customer(),product(false),opt("tipo","Tipo de lente",tiposLente),
    f("tratamento","Tratamento"),num("grau","Grau esférico (D)",{min:0,max:12,step:0.25}),val("armacao","Custo da armação",{required:true}),
    val("base","Preço base das lentes por par",{required:true}),val("laboratorio","Custo de laboratório por par",{required:true}),
    num("markup","Markup da armação (%)",{min:0,required:true}),date("validade","Validade"),text("comparativo","Alternativas apresentadas"),notes,status(["Rascunho","Enviado","Convertido","Cancelado"])],
    {scope:"loja",writers:venda,mutable:["Rascunho","Enviado"],columns:["nome","cliente","valor","validade","status"],create:"Novo orçamento",
      actions:[action("converter","Converter em ordem de serviço",["Rascunho","Enviado"],venda)]});
  define("vendas","Vendas",[name("Identificação da venda"),customer(),order(false),product(false),qty("quantidade","Quantidade"),
    ref("vendedor","Vendedor","equipe",{required:false}),val("desconto","Desconto"),val("credito","Cashback a usar"),
    opt("meio","Forma de pagamento",meios),num("parcelas","Parcelas",{min:1,max:24,step:1,value:1}),notes],
    {create:"Nova venda em rascunho",scope:"loja",roles:venda,writers:venda,mutable:draft,columns:["nome","cliente","valor","data","status"],
    actions:[action("confirmar-venda","Confirmar venda",draft,venda),
      action("cancelar-venda","Cancelar venda",["Confirmada"],venda,[req("motivo","Motivo","textarea")]),
      action("devolver","Devolver item",["Confirmada","Devolução parcial"],venda,[product(),qty("quantidade","Quantidade a devolver"),req("motivo","Motivo","textarea")])]});
  define("cashback","Cashback e créditos",[name("Referência do crédito"),customer(),val("valor","Valor",{required:true}),date("validade","Validade"),
    opt("tipo","Tipo",["Crédito","Ajuste","Uso"]),notes,status(["Disponível","Usado","Vencido"])],
    {scope:"loja",writers:fin,mutable:["Disponível"],columns:["nome","cliente","valor","validade","status"]});

  group("Produção e pós-venda");
  define("ordens-servico","Ordens de serviço",[name("Identificação da OS"),customer(),
    ref("receita","Receita existente","receitas",{required:false,depends:"cliente"}),product(false),ref("lente","Lente ou combinação","lentes",{required:false}),
    qty("quantidade","Quantidade"),opt("tipo","Tipo de OS",["Óculos de grau","Troca de lentes","Conserto","Ajuste"]),
    opt("origem","Origem da armação",["Da loja","Do cliente"]),...measurements,
    opt("material","Material e índice",["Resina 1.50","Resina 1.56","Policarbonato 1.59","Trivex","Alto índice 1.67","Alto índice 1.74","Outro"],{required:false}),
    f("tratamento","Tratamento"),f("servico","Serviço e montagem"),val("valor","Valor total"),val("sinal","Sinal previsto"),
    date("prazo","Data prometida"),ref("laboratorio","Laboratório","laboratorios",{required:false}),f("prioridade","Prioridade"),
    f("protocolo","Protocolo do laboratório"),date("previsao","Previsão do laboratório",false),val("custo","Custo do laboratório"),file("arquivo","Foto ou anexo"),f("assinatura","Assinatura de demonstração"),notes],
    {scope:"loja",writers:fabrica,mutable:draft,columns:["nome","cliente","prazo","valor","status"],create:"Nova OS",
      actions:[action("reservar","Reservar itens",draft,fabrica),action("laboratorio","Enviar ao laboratório",["Rascunho","Reservada","Refação"],fabrica,
        [ref("laboratorio","Laboratório","laboratorios"),date("previsao","Previsão"),opt("resultado","Retorno simulado",["Sucesso","Indisponível","Resposta tardia"])]),
        action("receber-lab","Receber do laboratório",["Em laboratório"],fabrica),action("conferir-par","Conferir o par",["Em conferência"],fabrica,
          [opt("resultado","Resultado",["Aprovado","Refação"]),text("obs","Observações de qualidade")]),
        action("entregar-os","Registrar retirada",["Pronta"],fabrica,[opt("meio","Meio do saldo na retirada",meios)]),
        action("sinal","Registrar sinal",["Rascunho","Reservada","Em laboratório","Em conferência","Refação","Pronta"],venda,
          [val("valor","Valor do sinal",{required:true}),opt("meio","Meio",meios.slice(0,4)),date("data","Data do recebimento")]),
        action("cancelar-os","Cancelar OS",fases.filter(value=>!["Entregue","Cancelada"].includes(value)),fabrica,[req("motivo","Motivo","textarea")])]});
  define("producao","Quadro de produção",[],{create:false,scope:"loja",roles:fabrica});
  define("laboratorios","Laboratórios",[name("Laboratório"),...contact,f("chave","Identificação da loja de teste"),f("prazo","Prazo padrão"),check("integracao","Simular integração"),notes,status()],{writers:fabrica});
  define("garantias","Garantias e revisões",[name("Referência dos óculos"),customer(),order(false),product(false),date("entrega","Entregue em",false),
    date("validade","Garantia até"),opt("tipo","Tipo",["Fabricação","Adaptação","Tratamento","Armação","Revisão"]),
    opt("frequencia","Frequência",["Mensal","Trimestral","Semestral","Anual"]),date("data","Próxima revisão"),
    val("valor","Valor cobrado"),f("uso","Uso da garantia"),notes,status(["Aberta","Em revisão","Concluída","Cancelada"])],
    {scope:"loja",writers:fabrica,mutable:["Aberta","Em revisão"],columns:["nome","cliente","data","valor","status"],
      actions:[action("estado","Registrar revisão",["Aberta","Em revisão"],fabrica,[status(["Em revisão","Concluída","Cancelada"]),text("obs","Resultado")])]});
  define("reparos","Reparos e trocas",[name("Identificação do caso"),customer(),order(false),product(false),ref("peca","Peça","produtos",{required:false}),
    opt("tipo","Tipo",["Reparo","Garantia","Troca","Devolução"]),supplier(false),text("obs","Descrição do problema"),val("valor","Cobrança"),
    date("data","Abertura"),status(["Aberto","Em execução","Aguardando fornecedor","Aguardando cliente","Resolvido"])],
    {scope:"loja",writers:fabrica,mutable:["Aberto","Em execução","Aguardando fornecedor","Aguardando cliente"],
      actions:[action("estado","Atualizar situação",["Aberto","Em execução","Aguardando fornecedor","Aguardando cliente"],fabrica,
        [status(["Em execução","Aguardando fornecedor","Aguardando cliente","Resolvido"])]),
        action("cobrar-reparo","Gerar cobrança",["Aberto","Em execução","Resolvido"],fabrica)]});

  group("Estoque e compras");
  define("produtos","Produtos e armações",[name("Nome do produto"),req("sku","SKU"),f("barra","Código de barras"),
    opt("tipo","Categoria óptica",["Armação","Lente","Lente de contato","Acessório","Serviço"]),ref("categoria","Categoria","categorias",{required:false}),
    f("marca","Grife"),f("modelo","Modelo"),f("cor","Cor"),f("material","Material"),f("unidade","Unidade de medida"),
    supplier(false),f("ncm","NCM"),f("cest","CEST"),...measurements,val("custo","Custo de referência"),val("valor","Preço de referência"),file("arquivo","Foto"),notes,status()],
    {writers:inventario,columns:["nome","sku","tipo","marca","valor","status"],create:"Novo produto"});
  define("lentes","Lentes e combinações",[name("Nome da combinação"),opt("tipo","Tipo de lente",tiposLente),f("marca","Marca"),f("modelo","Desenho e modelo"),
    f("material","Material"),f("indice","Índice"),f("cor","Cor"),f("tratamento","Tratamento"),supplier(false),
    num("esfMin","Esférico mínimo"),num("esfMax","Esférico máximo"),num("cilMin","Cilíndrico mínimo"),num("cilMax","Cilíndrico máximo"),
    num("bc","Curva base"),num("dia","Diâmetro"),val("custo","Custo por lente"),val("valor","Preço por lente"),notes,status()],{writers:inventario,columns:["nome","tipo","indice","tratamento","valor","status"]});
  define("variantes","Variantes e etiquetas",[name("Referência da variante"),product(),f("cor","Cor"),f("tamanho","Tamanho"),f("sku","SKU"),
    f("barra","Código de barras"),num("largura","Largura da etiqueta (mm)",{min:1}),num("altura","Altura da etiqueta (mm)",{min:1}),status()],{writers:inventario});
  define("estoque","Posição de estoque",[],{create:false,scope:"loja",columns:["nome","fisico","reservado","disponivel","minimo","local","valor","status"]});
  define("compras","Compras e entradas",[name("Referência da entrada"),supplier(),req("documento","Número do documento"),date("data","Data"),product(),
    qty("quantidade","Quantidade"),num("fator","Conversão da unidade",{min:1,step:1,value:1}),val("custo","Custo unitário",{required:true}),val("frete","Frete"),val("despesas","Despesas"),
    check("conta","Gerar conta a pagar"),date("prazo","Vencimento",false),file("arquivo","XML de exemplo"),notes],
    {scope:"loja",writers:inventario,mutable:draft,actions:lineActions(inventario,"entrada"),columns:["nome","fornecedor","produto","quantidade","status"]});
  define("transferencias","Transferências",[name("Referência da transferência"),product(),opt("destino","Loja de destino",unidades),qty("quantidade","Quantidade"),date("data","Data"),notes],
    {scope:"loja",writers:inventario,mutable:draft,columns:["nome","produto","destino","quantidade","status"],
      actions:[action("despachar","Despachar",draft,inventario),
        action("receber-transf","Receber transferência",["Em trânsito"],inventario,
          [num("recebido","Quantidade recebida",{min:0,step:1,required:true}),text("motivo","Motivo da divergência")])]});
  define("inventarios","Contagens e ajustes",[name("Identificação da contagem"),product(),num("quantidade","Quantidade contada",{min:0,step:1,required:true}),
    date("data","Data"),req("motivo","Motivo"),f("local","Localização"),notes],
    {scope:"loja",writers:inventario,mutable:draft,actions:[action("ajustar","Aplicar contagem",draft,inventario)]});
  define("movimentos","Movimentações",[],{create:false,scope:"loja",columns:["nome","produto","quantidade","data","status"]});
  define("fornecedores","Fornecedores",[name(),...contact,f("segmento","Segmento"),text("obs","Condições de compra"),status()],{writers:inventario});
  define("categorias","Categorias e materiais",[name(),opt("tipo","Tipo",["Categoria","Grife","Material","Tratamento","Serviço","Faixa de grau","Desenho","Cor","Tecnologia"]),
    f("codigo","Código"),f("ncm","NCM padrão"),val("valor","Valor de referência"),notes,status()],{writers:inventario});

  group("Financeiro e fiscal");
  define("caixa","Caixa",[name("Lançamento"),opt("tipo","Tipo",["Suprimento","Sangria","Entrada","Saída"]),val("valor","Valor",{required:true}),date("data","Data"),
    opt("meio","Meio de pagamento",meios),customer(false),supplier(false),notes],
    {scope:"loja",writers:fin,roles:fin,mutable:draft,actions:lineActions(fin,"lançamento"),columns:["nome","tipo","valor","meio","data","status"]});
  define("sessoes-caixa","Sessões de caixa",[name("Sessão"),date("data","Abertura"),val("abertura","Valor inicial",{required:true}),employee(false),notes],
    {scope:"loja",writers:fin,roles:fin,mutable:["Aberta"],actions:[action("fechar-caixa","Fechar caixa",["Aberta"],fin,[val("conferido","Valor conferido",{required:true})])]});
  define("receber","Contas a receber",[name("Descrição do título"),customer(),order(false),val("valor","Valor",{required:true}),date("prazo","Vencimento"),
    opt("meio","Forma prevista",meios),f("referencia","Documento ou referência"),notes],
    {scope:"loja",writers:fin,roles:fin,mutable:financeDraft,columns:["nome","cliente","valor","saldo","prazo","status"],
      actions:[action("liquidar","Registrar recebimento",["Em aberto","Parcial"],fin,
        [val("valor","Valor pago",{required:true}),val("juros","Juros"),val("multa","Multa"),val("desconto","Desconto"),date("data","Data do recebimento"),opt("meio","Meio",meios)]),
        action("simular","Simular aviso de cobrança",["Em aberto","Parcial"],fin,[opt("resultado","Resultado",["Sucesso","Indisponível","Resposta tardia"])])]});
  define("pagar","Contas a pagar",[name("Descrição da conta"),supplier(),opt("tipo","Recorrência",["Única","Parcelada","Recorrente"]),
    val("valor","Valor",{required:true}),date("data","Emissão"),date("prazo","Vencimento"),num("parcelas","Parcelas",{min:1,step:1}),f("referencia","Documento"),
    file("arquivo","Comprovante"),notes],
    {scope:"loja",writers:fin,roles:fin,mutable:financeDraft,columns:["nome","fornecedor","valor","saldo","prazo","status"],
      actions:[action("liquidar","Registrar pagamento",["Em aberto","Parcial"],fin,[val("valor","Valor pago",{required:true}),date("data","Data do pagamento"),opt("meio","Meio",meios)])]});
  define("contas","Contas e taxas",[name("Conta ou forma de pagamento"),opt("tipo","Tipo",["Banco","Adquirente","Outra",...meios]),
    f("banco","Banco / adquirente"),f("agencia","Agência"),f("conta","Número da conta"),val("valor","Saldo inicial"),
    date("data","Data inicial"),num("taxa","Taxa (%)",{min:0,max:100}),num("repasse","Prazo de repasse (dias)",{min:0,step:1}),f("credenciadora","CNPJ da credenciadora"),
    check("padrao","Conta padrão"),notes,status()],{scope:"loja",writers:fin,roles:fin});
  define("conciliacao","Conciliação bancária",[name("Extrato ou lançamento"),ref("conta","Conta","contas"),date("data","Data"),val("valor","Valor"),
    ref("titulo","Título a receber","receber",{required:false}),file("arquivo","Extrato OFX fictício"),notes],
    {scope:"loja",writers:fin,roles:fin,mutable:draft,actions:[action("confirmar","Conciliar lançamento",draft,fin)]});
  define("fiscal","Documentos fiscais",[name("Referência do documento"),opt("tipo","Tipo",["NF-e","NFC-e","NFS-e"]),customer(false),
    ref("venda","Venda","vendas",{required:false}),order(false),f("numero","Número"),date("data","Data"),val("valor","Valor"),f("codigo","Código do serviço"),
    opt("ambiente","Ambiente",["Homologação demonstrativa"]),file("arquivo","XML de exemplo"),notes],
    {scope:"loja",writers:fin,roles:fin,mutable:["Rascunho","Rejeitado"],columns:["nome","tipo","numero","valor","status"],
      actions:[action("emitir","Simular emissão",["Rascunho","Rejeitado","Contingência"],fin,
        [opt("resultado","Retorno",["Sucesso","Rejeitado","Indisponível"])]),
        action("estado","Cancelar documento",["Autorizado"],fin,[req("motivo","Motivo","textarea")]),
        action("emenda","Carta de correção",["Autorizado"],fin,[req("motivo","Correção","textarea")])]});
  define("config-fiscal","Configuração fiscal",[name("Identificação do emitente"),req("documento","CNPJ do emitente"),f("razao","Razão social"),
    f("ie","Inscrição estadual"),f("im","Inscrição municipal"),f("regime","Regime"),req("municipio","Município (código IBGE)"),
    opt("ambiente","Ambiente",["Homologação demonstrativa"]),f("servico","Item de serviço / LC 116"),f("codigo","Código nacional do serviço"),
    num("iss","Alíquota ISS (%)",{min:0,max:100}),f("remetente","E-mail remetente","email"),f("contador","E-mail do contador","email"),
    check("emails","Simular envio ao cliente"),check("mensal","Simular envio mensal ao contador"),file("arquivo","Certificado fictício"),f("csc","Referência de CSC fictício"),status()],
    {scope:"loja",writers:fin,roles:fin});

  group("Relatórios");
  define("relatorios","Indicadores e relatórios",[],{create:false,roles:[admin,financeiro,estoque,atendimento,consulta]});
  define("fechamentos","Fechamento, comissões e folha",[name("Referência do fechamento"),req("competencia","Competência","month"),
    opt("tipo","Tipo",["Competência","Comissão","Folha"]),employee(false),val("valor","Valor de ajuste"),date("data","Data"),req("obs","Motivo do ajuste","textarea")],
    {scope:"loja",writers:fin,roles:fin,mutable:draft,actions:[action("fechar-competencia","Fechar competência",draft,fin)]});

  group("Administração");
  define("equipe","Equipe e profissionais",[name(),f("documento","Documento fictício"),f("email","E-mail","email"),f("telefone","Telefone","tel"),
    req("cargo","Cargo"),f("licenca","Licença profissional"),f("assinatura","Assinatura de teste"),date("data","Admissão",false),
    val("salario","Salário"),num("comissao","Comissão (%)",{min:0,max:100}),num("horas","Jornada (horas)",{min:0}),f("cor","Cor da agenda"),status()],
    {writers:administrators,roles:[admin,financeiro],columns:["nome","cargo","licenca","status"]});
  define("presencas","Presenças e deduções",[name("Referência"),employee(),opt("tipo","Tipo",["Presença","Hora extra","Adiantamento","Dedução"]),
    req("inicio","Início","datetime-local"),f("fim","Fim","datetime-local"),num("horas","Horas"),num("dias","Dias"),val("valor","Valor"),notes,status(["Aberto","Fechado"])],
    {scope:"loja",writers:fin,roles:fin,mutable:["Aberto"]});
  define("usuarios","Usuários e permissões",[name(),req("email","E-mail","email"),opt("perfil","Perfil",roles),opt("loja","Unidade",unidades),
    check("segundoFator","Segundo fator de teste"),f("dispositivo","Dispositivo de exemplo"),notes,status()],{writers:administrators,roles:administrators});
  define("lojas","Lojas e configurações",[name(),...contact,opt("loja","Unidade",unidades),f("pix","Identificação Pix de teste"),f("cor","Tema"),
    num("validade","Validade padrão do orçamento (dias)",{min:1,step:1}),check("aviso","Ativar lembretes"),
    file("arquivo","Logomarca"),notes,status()],{writers:administrators,roles:administrators});
  define("integracoes","Integrações e automações",[name("Identificação"),opt("tipo","Serviço",["Laboratório","WhatsApp","E-mail","OCR","Medição","Agenda","Pagamento","Fiscal","Backup","Marketing","API"]),
    f("codigo","Referência de teste"),f("modelo","Modelo ou regra"),date("data","Data prevista",false),notes,status(["Conectada","Desconectada","Indisponível","Resposta tardia"])],
    {scope:"loja",writers:administrators,roles:administrators,
      actions:[action("simular","Executar simulação",["Conectada","Desconectada","Indisponível","Resposta tardia"],administrators,
        [opt("resultado","Resultado",["Sucesso","Indisponível","Resposta tardia"])])]});
  define("integracao-eventos","Eventos de integração",[],{create:false,scope:"loja",roles:administrators,
    columns:["nome","data","obs","status"]});
  define("importacao","Importação e exportação",[name("Lote"),opt("tipo","Tipo",["Clientes","Produtos","Planilha de preços","Histórico","Backup JSON"]),
    file("arquivo","Arquivo fictício"),date("data","Data"),notes],
    {writers:administrators,roles:administrators,mutable:draft,actions:[action("confirmar","Confirmar lote",draft,administrators)]});
  define("chamados","Suporte",[name("Assunto"),req("obs","Descreva o que está acontecendo","textarea"),file("arquivo","Anexo"),status(["Aberto","Respondido","Encerrado"])],
    {scope:"loja",mutable:["Aberto","Respondido"],actions:[action("estado","Encerrar chamado",["Aberto","Respondido"],todos,[status(["Encerrado"])])]});

  window.TonniOticas = {roles,unidades,meios,fases,pages,menu,define,group,action};
  window.TonniDominios.oticas = {
    roles,pages,menu,readonly:[consulta],
    guide:["clientes","receitas","orcamentos","ordens-servico","producao","pdv","vendas","estoque","receber","relatorios"],
  };
})();
