"use strict";

(() => {
  const O = window.TonniOticas;
  const {pages,define,group,action,roles,unidades,meios,fases} = O;
  const baseline = new Set(Object.keys(pages));
  const [admin,balcao,clinica,producao,estoque,financeiro,consulta] = roles;
  const vendas = [admin,balcao,financeiro], fin = [admin,financeiro], ops = [admin,estoque];
  const tecnico = [admin,producao,balcao], gestor = [admin,financeiro,balcao], leitura = [...gestor,estoque,consulta];
  const f = (id,label,type="text",extra={}) => ({id,label,type,...extra});
  const req = (id,label,type="text",extra={}) => f(id,label,type,{required:true,...extra});
  const select = (id,label,values,required=false) => f(id,label,"select",{values,required});
  const ref = (id,label,source,required=false) => f(id,label,"reference",{source,required});
  const number = (id,label,required=false,min=0,step="any") => f(id,label,"number",{required,min,step});
  const val = (id,label,required=false) => f(id,label,"number",{money:true,required,min:0,step:0.01});
  const date = (id,label,required=false) => f(id,label,"date",{required});
  const check = (id,label) => f(id,label,"checkbox");
  const file = (id,label) => f(id,label,"file");
  const area = (id,label) => f(id,label,"textarea");
  const note = area("obs","Observações");
  const name = label => req("nome",label||"Nome");
  const situacao = (values=["Ativo","Inativo"]) => select("status","Situação",values);
  const defaultDraft = ["Rascunho"];
  const aberto = ["Em aberto","Parcial"];
  const list = (id,label,fields,options={}) => define(id,label,[name(),...fields],options);
  const add = (id,fields) => pages[id].fields.push(...fields);
  const actions = (id,...items) => pages[id].actions.push(...items);
  const transaction = (writers,initial="Rascunho",columns=["nome","data","valor","status"]) =>
    ({scope:"loja",writers,roles:writers,initial,mutable:[initial],columns});
  const query = (id,label,access=leitura) => define(id,label,[],{create:false,roles:access,scope:"loja"});
  const columns = (id,...keys) => {pages[id].columns.push(...keys);};

  group("Operação comercial");
  list("fila-balcao","Fila do balcão",[
    ref("responsavel","Vendedor","equipe"),ref("cliente","Cliente","clientes"),area("obs","Motivo da visita"),
  ],{...transaction(gestor,"Na fila",["nome","responsavel","cliente","data","status"]),actions:[
    action("chamar","Iniciar atendimento",["Na fila"],gestor,[req("pin","PIN do vendedor","password")]),
    action("encerrar-atendimento","Encerrar atendimento",["Em atendimento"],gestor,[
      select("resultado","Resultado",["Ganho","Perdido"],true),f("motivo","Motivo da perda"),
    ]),
  ]});
  list("metas","Metas comerciais",[
    req("competencia","Competência","month"),select("alcance","Aplicar a",["Loja","Vendedor"],true),ref("responsavel","Vendedor","equipe"),
    val("valor","Meta de vendas",true),number("atendimentos","Meta de atendimentos",false,0,1),note,
  ],{scope:"loja",writers:fin,roles:gestor,columns:["nome","competencia","valor","status"]});
  list("pos-venda","Pós-venda",[
    ref("venda","Venda","vendas"),ref("os","Ordem de serviço","ordens-servico"),ref("cliente","Cliente","clientes"),
    ref("responsavel","Responsável","equipe"),date("prazo","Prazo",true),f("marcador","Marcador"),
    select("etapa","Etapa",["Contato inicial","Adaptação","Revisão"],true),note,
  ],{...transaction(gestor,"Pendente",["nome","cliente","responsavel","prazo","etapa","status"]),actions:[
    action("avancar-pos","Avançar etapa",["Pendente"],gestor,[
      select("etapa","Próxima etapa",["Adaptação","Revisão","Concluído"],true),date("prazo","Novo prazo"),note,
    ]),
  ]});
  list("regras-pos","Regras de pós-venda",[
    select("evento","Criar a partir de",["Venda","Entrega"],true),number("dias","Prazo em dias",true,0,1),
    select("etapa","Etapa inicial",["Contato inicial","Adaptação","Revisão"],true),ref("responsavel","Responsável","equipe"),f("marcador","Marcador"),situacao(),note,
  ],{scope:"loja",writers:fin,roles:gestor});
  list("promocoes","Promoções",[
    date("inicio","Início",true),date("prazo","Fim",true),select("abrangencia","Abrangência",["Loja","Rede"],true),
    ref("cliente","Cliente específico","clientes"),ref("produto","Produto específico","produtos"),ref("grupo","Grupo de produto","grupos-produto"),
    select("tipo","Regra de preço",["Percentual","Valor fixo","Preço final"],true),val("valor","Percentual ou valor",true),area("obs","Descrição"),situacao(),
  ],{scope:"loja",writers:fin,roles:gestor,columns:["nome","inicio","prazo","tipo","valor","status"]});
  list("trocas","Trocas e créditos",[
    ref("venda","Venda de origem","vendas"),ref("produto","Produto devolvido","produtos"),number("quantidade","Quantidade",false,1,1),
    ref("cliente","Cliente","clientes"),date("data","Data",true),date("prazo","Vencimento do crédito"),area("obs","Motivo"),
  ],{...transaction(gestor),actions:[
    action("confirmar-troca","Confirmar troca e gerar crédito",defaultDraft,gestor),
    action("inutilizar-credito","Inutilizar crédito",["Disponível"],gestor,[req("motivo","Motivo","textarea")]),
  ]});

  group("Marketing");
  const temas = ["Campanha","Aniversário","Cobrança","Ordem de serviço","Venda","Receita vencida","Avulso"];
  list("modelos-sms","Modelos de SMS",[
    select("tipo","Categoria",temas,true),req("mensagem","Mensagem","textarea",{maxLength:120}),
    select("abrangencia","Disponibilidade",["Loja","Rede"],true),situacao(),
  ],{scope:"loja",writers:gestor,roles:gestor,columns:["nome","tipo","abrangencia","status"]});
  list("campanhas","Campanhas",[
    select("abrangencia","Público",["Loja","Rede"],true),select("tipo","Categoria",temas,true),
    f("cidade","Cidade"),f("bairro","Bairro"),f("segmento","Segmento"),f("sexo","Sexo"),
    number("idadeMin","Idade mínima",false,0,1),number("idadeMax","Idade máxima",false,0,1),
    val("rendaMin","Renda mínima"),val("rendaMax","Renda máxima"),select("criterio","Condição",["Todos","Aniversariantes","Pós-venda em aberto","Título em atraso","Receita vencida"]),
    date("de","Início do recorte"),date("ate","Fim do recorte"),
    ref("modelo","Modelo de SMS","modelos-sms"),f("mensagem","Mensagem alternativa","textarea",{maxLength:120}),
    f("envio","Agendar para","datetime-local"),note,
  ],{...transaction(gestor,"Rascunho",["nome","tipo","envio","publico","status"]),mutable:["Rascunho","Agendada"],actions:[
    action("agendar-campanha","Agendar campanha",defaultDraft,gestor),
    action("simular-campanha","Processar envio demonstrativo",["Rascunho","Agendada"],gestor),
    action("cancelar-campanha","Cancelar campanha",["Rascunho","Agendada"],gestor),
    action("duplicar-campanha","Duplicar campanha",["Rascunho","Agendada","Enviada","Cancelada"],gestor),
  ]});
  list("eventos-sms","Eventos de SMS",[
    select("tipo","Evento",temas,true),ref("modelo","Modelo","modelos-sms"),select("frequencia","Frequência",["Diária","Semanal","A cada ocorrência"],true),
    f("hora","Hora de envio","time"),situacao(),note,
  ],{scope:"loja",writers:gestor,roles:gestor,actions:[action("processar-evento-sms","Executar fila demonstrativa",["Ativo"],gestor)]});
  define("historico-sms","Histórico de SMS",[],{create:false,scope:"loja",roles:gestor,columns:["nome","cliente","tipo","data","status"]});

  group("Tesouraria e cobrança");
  list("plano-contas","Plano de contas",[
    req("codigo","Código"),select("natureza","Natureza",["Receita","Despesa","Ativo","Passivo","Transferência"],true),ref("pai","Conta superior","plano-contas"),situacao(),note,
  ],{writers:fin,roles:fin,columns:["nome","codigo","natureza","status"]});
  list("formas-pagamento","Formas de pagamento",[
    select("meio","Meio",meios,true),ref("conta","Conta de liquidação","contas"),number("taxa","Taxa (%)"),number("repasse","Dias de repasse",false,0,1),
    number("parcelas","Máximo de parcelas",false,1,1),f("codigoFiscal","Código de pagamento NFC-e"),check("autorizacao","Solicitar código de autorização"),
    check("simularRecebimento","Disponível no recebimento"),situacao(),
  ],{scope:"loja",writers:fin,roles:fin,actions:[
    action("simular-forma","Simular repasse",["Ativo"],fin,[val("valor","Valor bruto",true)]),
  ]});
  list("cartoes","Recebimentos de cartão",[
    ref("venda","Venda","vendas"),ref("os","Ordem de serviço","ordens-servico"),ref("titulo","Título de origem","receber"),
    ref("forma","Forma de pagamento","formas-pagamento"),select("tipo","Tipo",["Crédito","Débito"],true),
    val("valor","Valor bruto",true),val("liquido","Valor líquido"),f("codigo","Autorização"),date("data","Data da operação",true),date("prazo","Data de crédito",true),
  ],{...transaction(fin,"Previsto"),mutable:["Previsto"],actions:[
    action("receber-cartao","Registrar crédito na conta",["Previsto","Antecipado"],fin,[date("data","Data do crédito",true)]),
  ]});
  list("antecipacoes","Antecipações",[
    ref("cartao","Recebimento previsto","cartoes"),date("data","Data da antecipação",true),val("taxa","Custo da antecipação",true),note,
  ],{...transaction(fin),actions:[action("confirmar-antecipacao","Registrar antecipação",defaultDraft,fin)]});
  list("cheques","Cheques",[
    ref("cliente","Cliente","clientes"),ref("venda","Venda","vendas"),ref("titulo","Título vinculado","receber"),ref("conta","Conta de depósito","contas"),
    f("numero","Número do cheque"),f("banco","Banco"),f("agencia","Agência"),f("emitente","Emitente"),date("data","Emissão",true),
    date("prazo","Data prevista de depósito"),val("valor","Valor",true),
  ],{...transaction(fin,"Em carteira"),actions:[
    action("estado-cheque","Movimentar cheque",["Em carteira","Depositado","Devolvido"],fin,[
      select("resultado","Situação",["Depositado","Compensado","Devolvido","Cancelado"],true),date("data","Data do movimento",true),note,
    ]),
  ]});
  list("cobrancas-bancarias","Convênios de cobrança",[
    ref("conta","Conta bancária","contas"),f("carteira","Carteira"),f("codigo","Convênio demonstrativo"),f("layout","Layout de teste"),situacao(),note,
  ],{scope:"loja",writers:fin,roles:fin});
  list("remessas","Remessas bancárias",[
    ref("cobranca","Convênio de cobrança","cobrancas-bancarias"),date("data","Data da remessa",true),note,
  ],{...transaction(fin),actions:[action("gerar-remessa","Gerar remessa de teste",defaultDraft,fin)]});
  list("retornos-bancarios","Retornos bancários",[
    ref("cobranca","Convênio de cobrança","cobrancas-bancarias"),ref("remessa","Remessa relacionada","remessas"),date("data","Data do arquivo",true),file("arquivo","Arquivo CSV demonstrativo"),note,
  ],{...transaction(fin),actions:[action("processar-retorno","Processar retorno de teste",defaultDraft,fin)]});
  define("renegociacoes","Renegociações",[],{create:false,scope:"loja",roles:fin,columns:["nome","cliente","data","valor","status"],
    actions:[action("cancelar-renegociacao","Cancelar renegociação",["Ativa"],fin,[req("motivo","Motivo")])]});
  list("situacoes-cobranca","Situações de cobrança",[f("cor","Cor"),note,situacao()],{scope:"loja",writers:fin,roles:fin});

  group("Catálogos auxiliares");
  for (const [id,label] of [["grupos-produto","Grupos de produtos"],["grifes","Grifes"],["unidades-produto","Unidades de medida"],
    ["cores","Cores"],["tamanhos","Tamanhos"],["formatos","Formatos"],["materiais","Materiais de lente"],["tratamentos","Tratamentos"]]) {
    list(id,label,[f("codigo","Código ou sigla"),note,situacao()],{writers:ops});
  }
  list("subgrupos-produto","Subgrupos de produtos",[ref("grupo","Grupo","grupos-produto"),f("codigo","Código"),note,situacao()],{writers:ops});
  list("origens-cliente","Origens do cliente",[f("codigo","Código"),note,situacao()],{writers:vendas});
  list("tipos-documento","Tipos de documento financeiro",[f("codigo","Código"),note,situacao()],{writers:fin,roles:fin});
  list("responsaveis-tecnicos","Responsáveis técnicos",[
    ref("responsavel","Profissional","equipe"),f("registro","Registro profissional"),f("email","E-mail","email"),situacao(),note,
  ],{scope:"loja",writers:[admin],columns:["nome","registro","status"]});
  list("tipos-os","Tipos de ordem de serviço",[
    f("codigo","Código"),check("exigeReceita","Exigir receita"),check("exigeLaboratorio","Exigir laboratório"),
    number("viaLoja","Vias da ótica",false,0,1),number("viaCliente","Vias do cliente",false,0,1),number("viaLaboratorio","Vias do laboratório",false,0,1),situacao(),
  ],{scope:"loja",writers:[admin],roles:tecnico});
  list("etapas-os","Etapas de ordem de serviço",[
    ref("tipoOs","Tipo de ordem","tipos-os"),number("ordem","Sequência",true,1,1),select("fase","Relacionar à fase",fases,true),note,situacao(),
  ],{scope:"loja",writers:[admin],roles:tecnico,columns:["nome","tipoOs","ordem","fase","status"]});
  list("equipes-comissao","Equipes e gerentes",[
    ref("gerente","Gerente","equipe"),note,situacao(),
  ],{scope:"loja",writers:fin,roles:fin});
  list("regras-comissao","Parâmetros de comissão",[
    ref("responsavel","Funcionário","equipe"),ref("equipe","Equipe","equipes-comissao"),ref("grupo","Grupo de produto","grupos-produto"),
    select("meio","Forma de pagamento",meios),select("base","Data-base",["Venda","Recebimento"],true),
    number("taxa","Percentual",true),date("inicio","Início da vigência"),situacao(),
  ],{scope:"loja",writers:fin,roles:fin,columns:["nome","base","taxa","status"]});

  group("Configurações e serviços");
  list("regras-fiscais","Regras fiscais de mercadorias",[
    ref("produto","Produto","produtos"),ref("grupo","Grupo","grupos-produto"),select("operacao","Operação",["Venda","Devolução","Remessa em garantia","Transferência","Importação","Outros"],true),
    select("destino","Destino",["Mesmo estado","Outro estado","Exterior"],true),f("uf","UF de destino"),f("ncm","NCM"),f("cest","CEST"),
    f("cfopEntrada","CFOP de entrada"),f("cfopSaida","CFOP de saída"),number("icms","ICMS (%)"),number("st","ICMS-ST (%)"),number("difal","DIFAL (%)"),situacao(),
  ],{scope:"loja",writers:fin,roles:fin});
  list("zeiss","Pedidos de laboratório Zeiss",[
    ref("fornecedor","Fornecedor","fornecedores"),ref("os","Ordem de serviço","ordens-servico"),ref("cliente","Paciente","clientes"),
    f("codigo","Pedido externo fictício"),ref("plano","Plano do boleto","plano-contas"),date("prazo","Vencimento"),val("valor","Valor do boleto"),
    check("gerarConta","Gerar conta a pagar ao faturar"),note,
  ],{...transaction(fin,"Aguardando fechamento"),actions:[
    action("faturar-zeiss","Faturar pedido de teste",["Aguardando fechamento"],fin),
    action("conferir-zeiss","Conferir pagamento",["Aguardando pagamento"],fin),
  ]});
  list("modelos-permissoes","Modelos de permissões",[note,situacao()],{writers:[admin],roles:[admin]});
  list("grupos-permissoes","Grupos de permissões",[ref("modelo","Modelo inicial","modelos-permissoes"),note,situacao()],{writers:[admin],roles:[admin]});
  list("base-conhecimento","Central de ajuda",[
    select("tipo","Categoria",["Primeiros passos","Perguntas frequentes","Requisitos","Guias","Novidades","Suporte"],true),
    req("obs","Orientações","textarea"),f("enderecoAjuda","Endereço de referência","url"),situacao(),
  ],{writers:[admin],columns:["nome","tipo","status"]});
  list("assinaturas","Avaliação e assinaturas",[
    select("tipo","Plano demonstrativo",["Básico","Profissional","Rede"],true),date("inicio","Início da avaliação",true),
    date("prazo","Fim da avaliação",true),f("email","Contato de teste","email"),note,
  ],{...transaction([admin],"Em avaliação",["nome","tipo","inicio","prazo","status"]),actions:[
    action("encerrar-avaliacao","Encerrar avaliação local",["Em avaliação"],[admin],[req("motivo","Motivo")]),
  ]});
  list("indicacoes","Indicação de óticas",[
    f("empresaIndicada","Ótica indicada"),f("contatoIndicacao","Nome de contato fictício"),f("email","E-mail fictício","email"),note,
  ],{...transaction([admin],"Rascunho",["nome","empresaIndicada","data","status"]),actions:[
    action("registrar-indicacao","Registrar indicação local",defaultDraft,[admin]),
  ]});
  define("historico-arquivos","Histórico de arquivos",[],{create:false,scope:"loja",roles:[admin],columns:["nome","tipo","autor","data","status"]});
  list("capturas","Captura de imagem",[
    select("destino","Tipo de cadastro",["clientes","produtos","equipe","usuarios"],true),ref("cliente","Cliente","clientes"),
    ref("produto","Produto","produtos"),ref("responsavel","Funcionário","equipe"),ref("usuario","Usuário","usuarios"),file("arquivo","Imagem de teste"),note,
  ],{...transaction([admin,balcao,estoque]),actions:[action("vincular-captura","Vincular imagem",defaultDraft,[admin,balcao,estoque])]});

  group("Consultas operacionais");
  const reportRoutes = {
    "produtos-vendidos":"Produtos vendidos","produtos-sem-giro":"Produtos sem giro","receitas-vencidas":"Receitas vencidas",
    aniversarios:"Aniversários","livro-receitas":"Livro de receitas","relatorio-estoque":"Relatório de estoque","validade-produtos":"Validade dos produtos",
    "extrato-financeiro":"Extrato financeiro","relatorio-caixas":"Relatório de caixas","relatorio-vendas":"Relatório de vendas",
    "relatorio-pagar":"Relatório de contas a pagar","relatorio-receber":"Relatório de contas a receber","fluxo-financeiro":"Fluxo previsto e realizado",
    resultado:"Resultado por período","relatorio-comissoes":"Comissões por equipe","notificacoes":"Notificações","vitrine":"Vitrine da loja",etiquetas:"Etiquetas",
  };
  for(const [id,label] of Object.entries(reportRoutes)) query(id,label,id==="vitrine"?roles:
    ["relatorio-pagar","relatorio-receber","fluxo-financeiro","resultado","relatorio-comissoes","extrato-financeiro","relatorio-caixas"].includes(id)?fin:
    ["livro-receitas","receitas-vencidas"].includes(id)?[admin,clinica,balcao]:leitura);

  add("clientes",[
    f("apelido","Apelido"),f("im","Inscrição municipal"),f("suframa","Suframa"),f("filiacao1","Filiação 1"),f("filiacao2","Filiação 2"),
    f("responsavelLegal","Responsável legal"),f("parentesco","Parentesco"),ref("origemCliente","Origem","origens-cliente"),f("codigoExterno","Código externo"),
    number("ajustePadrao","Acréscimo ou desconto padrão (%)",false,-100),val("renda","Renda familiar"),f("escolaridade","Escolaridade"),
    ref("vendedor","Vendedor preferencial","equipe"),date("cadastro","Data de cadastro"),val("limitePadrao","Limite a replicar nas lojas"),
  ]);
  actions("clientes",action("anonimizar","Anonimizar cliente",["Ativo","Inativo"],[admin],[req("motivo","Motivo","textarea")]));
  add("produtos",[
    ref("grupo","Grupo","grupos-produto"),ref("subgrupo","Subgrupo","subgrupos-produto"),ref("grife","Grife cadastrada","grifes"),
    ref("unidadeProduto","Unidade cadastrada","unidades-produto"),ref("corProduto","Cor cadastrada","cores"),ref("tamanho","Tamanho","tamanhos"),
    ref("formato","Formato","formatos"),select("genero","Gênero",["Feminino","Masculino","Unissex"]),check("somenteOs","Venda somente com OS"),
    check("semEstoque","Dispensar controle de estoque"),check("vitrine","Publicar na vitrine da loja"),area("descricao","Descrição na vitrine"),date("validade","Validade de referência"),
  ]);
  pages.produtos.fields.find(field=>field.id==="sku").required = false;
  add("lentes",[
    number("adicaoMin","Adição mínima",false,-30),number("adicaoMax","Adição máxima"),number("prismaMin","Prisma mínimo"),
    number("prismaMax","Prisma máximo"),number("somaMax","Soma máxima em módulo (esférico + cilíndrico)"),
    select("polaridade","Diâmetro por polaridade",["Positivo","Negativo","Ambos"]),ref("materialLente","Material cadastrado","materiais"),ref("tratamentoLente","Tratamento cadastrado","tratamentos"),
  ]);
  add("fornecedores",[f("razao","Razão social"),f("referencia","Referência comercial")]);
  add("medicos",[f("cep","CEP"),f("logradouro","Logradouro"),f("numero","Número"),f("cidade","Cidade"),f("bairro","Bairro")]);
  add("equipe",[f("cidade","Cidade"),f("logradouro","Endereço"),f("pin","PIN demonstrativo da fila","password",{pattern:"[0-9]{4,8}"})]);
  add("usuarios",[ref("grupoPermissao","Grupo de permissões","grupos-permissoes"),f("limite","Limite de acesso")]);
  add("lojas",[
    f("razao","Razão social"),f("fantasia","Nome fantasia"),f("cnae","CNAE"),f("regime","Regime"),check("matriz","Matriz"),
    area("declaracao","Modelo de declaração de dívida"),area("garantia","Modelo do termo de garantia"),number("garantiaDias","Validade da garantia (dias)",false,1,1),
    f("impressora","Modelo de impressão"),f("etiqueta","Modelo de etiqueta"),check("telefoneOrcamento","Exigir telefone no orçamento"),
    check("cpfCliente","Exigir CPF / CNPJ no cadastro"),check("destacarReceita","Exibir leitura de receita na OS"),
    ref("planoVenda","Categoria padrão de vendas","plano-contas"),f("politicaSenha","Política de senha demonstrativa"),
    select("dataCheque","Data de crédito do cheque",["Emissão","Depósito","Compensação"]),f("periodoReceber","Formato do extrato a receber"),
  ]);
  add("orcamentos",[
    ref("responsavel","Funcionário","equipe"),date("data","Data de registro"),f("avulso","Nome do cliente avulso"),f("ddi","DDI"),
    f("telefone","Telefone de contato","tel"),val("desconto","Desconto (R$)"),number("descontoPct","Desconto (%)"),
    val("acrescimo","Acréscimo (R$)"),number("acrescimoPct","Acréscimo (%)"),
  ]);
  pages.orcamentos.fields.find(field=>field.id==="cliente").required = false;
  for(const id of ["armacao","base","laboratorio","markup"]) pages.orcamentos.fields.find(field=>field.id===id).required = false;
  add("ordens-servico",[
    ref("responsavel","Funcionário","equipe"),ref("tipoOs","Tipo configurado","tipos-os"),ref("origemCliente","Origem comercial","origens-cliente"),
    date("data","Data de registro"),f("horaRegistro","Hora de registro","time"),f("horaEntrega","Hora prometida","time"),
    select("montagem","Montagem",["Loja","Laboratório"]),select("acabamento","Acabamento",["Pronta","Surfaçada"]),
    f("coloracao","Coloração"),f("cro","CRO"),f("cvp","CVP"),number("corredor","Corredor"),select("desenho","Desenho",Array.from({length:8},(_,i)=>String(i+1))),
    select("fixacao","Fixação",["Friso/Fio de nylon","Furo/Parafuso","Metal","Zilo/Acetato"]),
    ...Array.from({length:5},(_,i)=>f("gravacao"+(i+1),"Gravação indelével "+(i+1),"text",{maxLength:1})),
    number("vertice","Distância vértice (mm)"),number("inclina","Inclinação pantoscópica",false,-90),f("framefit","Framefit"),
    number("distHastes","Distância entre hastes"),number("distFrontal","Distância frontal"),number("anguloPanoramico","Ângulo panorâmico",false,-90),
    number("distPupilar","Distância pupilar"),number("leitura","Distância de leitura"),select("area","Área privilegiada",["Balanced","Near","Intermediate"]),
    f("distVisao","Distância de visão"),date("nascimento","Nascimento"),
  ]);
  pages["ordens-servico"].actions.find(item=>item.id==="sinal").fields.push(number("parcelas","Parcelas",false,1,1),
    f("autorizacao","Código de autorização"),ref("gaveta","Caixa / gaveta","sessoes-caixa"));
  actions("ordens-servico",action("ocorrencia-os","Registrar ocorrência",fases,tecnico,[req("obs","Ocorrência","textarea")]),
    action("etapa-os","Registrar etapa configurada",fases,tecnico,[ref("etapa","Etapa","etapas-os",true),note]));
  actions("vendas",action("duplicar-venda","Duplicar em rascunho",["Confirmada","Devolução parcial","Devolvida","Cancelada"],vendas));
  add("vendas",[ref("origemCliente","Origem comercial","origens-cliente"),date("primeiroVencimento","Primeiro vencimento"),f("autorizacao","Autorização"),
    number("descontoPct","Desconto (%)"),number("acrescimoPct","Acréscimo (%)"),val("acrescimo","Acréscimo (R$)"),val("novoCashback","Cashback a gerar")]);

  add("compras",[
    number("itensDeclarados","Número de linhas do documento",false,1,1),number("quantidadeDeclarada","Quantidade declarada",false,1,1),
    val("totalDeclarado","Total declarado"),select("custeio","Custeio",["Último custo","Custo médio ponderado"]),
    select("politicaPreco","Política de preço",["Manter preço","Manter margem"]),ref("plano","Plano de contas","plano-contas"),
    ref("tipoDocumento","Tipo do documento","tipos-documento"),req("competencia","Competência","month",{required:false}),
    number("parcelas","Parcelas a pagar",false,1,1),number("difal","DIFAL informativo (%)"),
  ]);
  for (const id of ["produto","quantidade","custo"]) pages.compras.fields.find(field=>field.id===id).required = false;
  actions("compras",action("lancar-estoque","Lançar estoque do pedido",["Rascunho","Financeiro lançado"],ops),
    action("lancar-financeiro","Lançar contas a pagar",["Rascunho","Estoque lançado"],ops),
    action("reverter-estoque","Reverter lançamento de estoque",["Estoque lançado","Concluída"],ops),
    action("reverter-financeiro","Reverter lançamento financeiro",["Financeiro lançado","Concluída"],ops),
    action("xml-contador","Simular entrega de XML ao contador",["Confirmado","Estoque lançado","Financeiro lançado","Concluída"],ops));
  add("inventarios",[check("lote","Contagem de vários produtos"),date("validade","Validade de referência"),ref("grupo","Grupo para conferência","grupos-produto")]);
  for (const id of ["produto","quantidade"]) pages.inventarios.fields.find(field=>field.id===id).required = false;
  actions("inventarios",action("conferir-lote","Conferir inventário",defaultDraft,ops),
    action("aplicar-lote","Atualizar estoque conferido",["Conferido"],ops));
  add("caixa",[
    ref("conta","Conta de origem ou destino","contas"),ref("plano","Plano de contas","plano-contas"),ref("sessao","Sessão de caixa","sessoes-caixa"),
    f("competencia","Competência","month"),file("comprovante","Comprovante"),f("historico","Histórico do lançamento"),
  ]);
  actions("sessoes-caixa",action("ajustar-abertura","Ajustar saldo inicial",["Aberta"],fin,[val("abertura","Saldo inicial",true),req("motivo","Motivo")]));
  actions("caixa",action("estornar-transferencia-caixa","Estornar transferência",["Confirmado"],fin,[req("motivo","Motivo")]));

  const titulo = [
    ref("plano","Plano de contas","plano-contas"),ref("tipoDocumento","Tipo de documento","tipos-documento"),f("competencia","Mês de competência","month"),
    number("intervalo","Intervalo entre parcelas",false,1,1),select("frequencia","Repetir em",["Meses","Dias","Semanas","Anos"]),
    check("parcelar","Gerar parcelas separadas"),check("jaQuitado","Registrar como pago"),ref("conta","Conta","contas"),
  ];
  add("pagar",titulo);
  add("receber",[...titulo,number("parcelas","Quantidade de parcelas",false,1,1),ref("cobranca","Convênio bancário","cobrancas-bancarias"),
    ref("situacaoCobranca","Situação de cobrança","situacoes-cobranca"),f("nossoNumero","Nosso número"),f("codigoBarras","Código de barras")]);
  for(const path of ["pagar","receber"]) {
    actions(path,action("cancelar-titulo","Cancelar título",["Em aberto"],fin,[req("motivo","Motivo","textarea")]));
    pages[path].actions.find(item=>item.id==="liquidar").fields.push(ref("conta","Conta","contas"),f("autorizacao","Código de autorização"));
  }
  pages.receber.actions.find(item=>item.id==="liquidar").fields.push(val("acrescimo","Acréscimo"),select("destino","Destino do saldo restante",[
    "Manter na parcela atual","Somar à próxima parcela","Distribuir nas parcelas abertas","Gerar nova parcela",
  ]),date("novoVencimento","Novo vencimento"));
  actions("receber",action("renegociar-titulo","Renegociar saldo",aberto,fin,[
    number("parcelas","Quantidade de parcelas",true,1,1),date("prazo","Primeiro vencimento",true),val("acrescimo","Acréscimo"),req("motivo","Motivo","textarea"),
  ]));

  add("fiscal",[
    select("operacao","Tipo da nota",["Venda","Devolução","Remessa em garantia","Importação","Transferência","Outros"]),f("serie","Série"),
    ref("regraFiscal","Regra de mercadoria","regras-fiscais"),f("chave","Chave de referência"),f("protocolo","Protocolo de teste"),
  ]);
  pages.fiscal.fields.find(field=>field.id==="tipo").values.push("CF-e SAT");
  pages.fiscal.actions.find(item=>item.id==="emitir").fields[0].values.push("Em processamento","Falha de comunicação","Denegado");
  pages.fiscal.actions.find(item=>item.id==="emitir").states.push("Em processamento","Falha de comunicação");
  actions("fiscal",action("inutilizar-fiscal","Simular inutilização",defaultDraft,fin,[
    req("serie","Série"),number("de","Número inicial",true,1,1),number("ate","Número final",true,1,1),req("motivo","Justificativa","textarea"),
  ]));
  add("config-fiscal",[
    select("documentoTipo","Documento",["NF-e","NFC-e","NFS-e","CF-e SAT"]),f("serie","Série de teste"),f("danfe","Modelo DANFE"),
    f("operacaoPadrao","CFOP padrão"),f("contadorRegistro","Registro do contador"),f("uf","UF do emitente"),
  ]);
  pages.importacao.fields.find(field=>field.id==="tipo").values.push("Contas a pagar");
  columns("movimentos","origem","tipo");

  O.grids = {
    clientes:[
      {id:"contatos",title:"Telefones e e-mails",fields:[select("tipo","Tipo",["Telefone","E-mail","WhatsApp"]),f("identificacao","Identificação"),f("ddi","DDI"),f("valor","Número ou endereço"),check("principal","Principal"),check("sms","Autoriza SMS"),check("whatsapp","Autoriza WhatsApp"),check("email","Autoriza e-mail"),check("voz","Autoriza ligação")]},
      {id:"referencias",title:"Referências de contato",fields:[f("nome","Nome"),f("vinculo","Vínculo"),f("telefone","Telefone","tel")]},
      {id:"limites",title:"Crédito por loja",fields:[select("loja","Loja",unidades),val("valor","Limite"),select("status","Situação",["Liberado","Suspenso"])]},
    ],
    fornecedores:[
      {id:"contatos",title:"Contatos do fornecedor",fields:[f("nome","Contato"),f("funcao","Função"),f("telefone","Telefone","tel"),f("email","E-mail","email")]},
      {id:"representantes",title:"Representantes",fields:[f("nome","Representante"),f("telefone","Telefone","tel"),f("email","E-mail","email")]},
    ],
    produtos:[
      {id:"fornecedores",title:"Fornecedores adicionais",fields:[ref("fornecedor","Fornecedor","fornecedores")]},
      {id:"filiais",title:"Preço e posição por filial",fields:[select("loja","Loja",unidades),select("status","Situação",["Ativo","Inativo"]),date("validade","Validade"),
        f("local","Localização"),val("custo","Custo"),val("valor","Preço"),number("fisico","Saldo físico",false,0,1),number("minimo","Mínimo",false,0,1)]},
      {id:"fotos",title:"Galeria do produto",limit:5,fields:[f("nome","Legenda da foto"),file("arquivo","Foto")]},
    ],
    orcamentos:[{id:"itensOrcamento",title:"Itens do orçamento",fields:[ref("produto","Produto ou serviço","produtos"),f("nome","Descrição"),number("quantidade","Quantidade",false,1,1),val("preco","Preço unitário"),val("desconto","Desconto"),val("acrescimo","Acréscimo")]}],
    "ordens-servico":[{id:"itensOs",title:"Produtos e serviços da ordem",fields:[ref("produto","Produto","produtos"),ref("lente","Lente","lentes"),f("nome","Descrição"),number("quantidade","Quantidade",false,1,1),val("preco","Preço unitário"),val("desconto","Desconto"),val("acrescimo","Acréscimo")]}],
    vendas:[{id:"itensRascunho",title:"Itens do rascunho",fields:[ref("produto","Produto","produtos"),ref("lente","Lente","lentes"),number("quantidade","Quantidade",false,1,1),val("preco","Preço unitário"),val("desconto","Desconto"),val("acrescimo","Acréscimo")]}],
    compras:[{id:"itensCompra",title:"Itens da compra",fields:[ref("produto","Produto","produtos"),number("quantidade","Quantidade",false,1,1),number("fator","Unidades por embalagem",false,1,1),val("custo","Custo por unidade de estoque"),date("validade","Validade")]}],
    inventarios:[{id:"itensContagem",title:"Produtos do inventário",fields:[ref("produto","Produto","produtos"),number("quantidade","Quantidade contada",false,0,1),date("validade","Validade")]}],
    "equipes-comissao":[{id:"membros",title:"Funcionários da equipe",fields:[ref("responsavel","Funcionário","equipe")]}],
    "modelos-permissoes":[{id:"regras",title:"Permissões por área",fields:[f("rota","Módulo","select"),select("nivel","Acesso",["Consultar","Gerenciar","Bloquear"])]}],
    "grupos-permissoes":[{id:"regras",title:"Permissões adicionais",fields:[f("rota","Módulo","select"),select("nivel","Acesso",["Consultar","Gerenciar","Bloquear"])]}],
  };
  const routes = Object.entries(pages).map(([id,page])=>[id,page.name]);
  for(const id of ["modelos-permissoes","grupos-permissoes"]) O.grids[id][0].fields[0].values = routes;
  const coverageCollections = Object.keys(pages).filter(id=>!baseline.has(id) && pages[id].create);
  Object.assign(O,{reportRoutes,coverageCollections,coverageFields:{f,select,ref,number,val,date,check,req,file,area},temas});
})();
