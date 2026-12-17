"use strict";

(() => {
  const UI = window.TonniUI;
  const examples = window.TonniDadosExemplo;
  const {escape:e,normalize,route,link,button,title,panel,empty,badge,selectOptions,dataTable,form} = UI;
  const systems = window.TonniInventario;
  const optics = window.TonniOticas;
  const currentPath = document.documentElement.dataset.produto;
  const screens = systems.flatMap(system=>system.telas.map(screen=>({screen,system})));
  const hashOf = (system,screen) => route("inventario/"+system.id+"/"+screen.id);
  const original = (system, screen) => "../../"+(screen.arquivo || system.fonte)+(screen.ancora?"#"+screen.ancora:"");
  const typeMap = {
    "select-one":"select","select-multiple":"multiple","combobox":"select","spinbutton":"number","switch":"checkbox","textbox":"text",
    "texto":"text","texto longo":"textarea","texto numérico":"number","decimal":"number","inteiro":"number","data":"date",
    "data e hora":"datetime-local","hora":"time","e-mail":"email","telefone":"tel","senha":"password","arquivo":"file",
    "seleção":"select","alternância":"checkbox","leitura":"output","busca":"search","filtro":"search",
    "controle deslizante":"range","controle de mês":"month","url":"url",
  };
  const operationalRecords = {
    "wms-pro": {"S-18":"faturamento","S-78":"faturamento"},
    "fragasoft": {
      "S-04":"processos","S-05":"agenda","S-06":"clientes","S-07":"honorarios","S-08":"processos",
      "S-09":"agenda","S-10":"clientes","S-12":"equipe","S-17":"honorarios","S-18":"honorarios","S-23":"equipe",
    },
    "painel-adv": {"S-14":"processos","S-18":"clientes"},
    "judite": {"S-03":"conversas","S-07":"conversas","S-09":"conversas","S-11":"conversas"},
    "fullcontab": {"S-09":"centros","S-14":"fiscal","S-22":"obrigacoes","S-29":"documentos","S-41":"contas"},
    "linkchargehub": {"S-03":"sessoes","S-04":"cupons","S-07":"motoristas","S-11":"estacoes","S-13":"conectores"},
    "kmeet": {"P-01":"reunioes","P-03":"reunioes","P-05":"reunioes"},
  };
  const listedRecords = {
    "dotcompany-transportadora": {
      "S-01":["Colaborador","Nome","E-mail","Função","Telefone"],
      "S-27":["Unidade de armazenagem","Nome","Código","Endereço","Cidade"],
      "S-58":["Comissão","Descrição","Colaborador",["Valor","number"],["Data","date"]],
      "S-74":["Movimentação do veículo","Veículo","Motorista",["Saída","datetime-local"],"Destino",["KM percorrido","number"]],
      "S-97":["Tabela de frete","Nome","Origem","Destino",["Valor","number"]],
      "S-104":["Rota","Nome","Origem","Destino","Motorista"],
      "S-106":["Adiantamento","Descrição","Motorista",["Valor","number"],["Data","date"]],
      "S-107":["Pagamento a transportador","Descrição","Transportadora",["Valor","number"],["Data","date"]],
      "S-108":["Regra de comissão","Descrição",["Percentual","number"],"Base de cálculo"],
      "S-109":["Tipo de comissão","Nome","Descrição"],
    },
    "drivvo": {"S-36":["Lembrete","Descrição","Veículo","Tipo de despesa",["Vencimento","date"]]},
    "fragasoft": {
      "S-11":["Fornecedor","Nome","CPF/CNPJ","Telefone","Segmento"],
      "S-19":["Conta a pagar","Descrição","Fornecedor",["Valor","number"],["Vencimento","date"]],
      "S-20":["Lançamento de caixa","Descrição",["Data","date"],"Tipo",["Valor","number"]],
    },
    "fullcontab": {
      "S-08":["Terceiro","Nome","CPF/CNPJ","Tipo","Telefone","Cidade"],
      "S-12":["Conta bancária","Banco","Agência","Conta","Tipo","Empresa"],
      "S-24":["Usuário","Nome",["E-mail","email"],"Tipo","Status"],
    },
    "orizon-gestao": {
      "S-14":["Cliente ou fornecedor","Nome","CPF/CNPJ","Telefone","Endereço"],
      "S-19":["Produto ou serviço","Descrição","Código","Categoria","NCM / Serviço",["Preço","number"]],
    },
    "linkchargehub": {
      "S-06":["Grupo de usuários","Nome","Descrição","Status"],
      "S-08":["Cartão de recarga","Nome","Código","Titular",["Saldo","number"],"Status"],
      "S-12":["Carregador","Nome","Código","Estação","Modelo",["Potência","number"],"Status"],
      "S-14":["Mensagem","Título",["Conteúdo","textarea"],"Tipo","Status"],
      "S-15":["Versão do aplicativo","Nome","Versão","Tipo","Status"],
      "S-17":["Regra de pré-pagamento","Descrição",["Valor de pré-pagamento","number"],"Status"],
      "S-27":["Usuário da plataforma","Nome","Login",["Telefone","tel"],"Status"],
      "S-28":["Papel de acesso","Nome","Descrição","Status"],
      "S-29":["Item de menu","Nome","Caminho",["Ordem","number"],"Status"],
      "S-30":["Dicionário","Nome","Código","Descrição","Status"],
    },
  };
  const catalogPath = (system,screen) => optics ? optics.routeFor(screen,system) : operationalRecords[system.id]?.[screen.id];
  const localRecord = (system,screen) => !optics && listedRecords[system.id]?.[screen.id];
  const closestFunctionalPage = {
    logistica:[
      [/devoluc/,"devolucoes"],[/docas?|agendamento.*recebimento/,"docas"],[/transfer/,"transferencias"],
      [/inventar|contagem/,"inventarios"],[/palete|pallet/,"paletes"],[/cota|calcular frete/,"cotacoes"],
      [/manuten/,"manutencoes"],[/faturament/,"faturamento"],
      [/ct-e|mdf-e|documentos de transporte/,"transporte"],
      [/recebimento|nova entrada|conferencia as cegas/,"recebimento"],[/estoque|localiza|endereca|alocar/,"estoque"],
      [/separacao|pedido/,"pedidos"],[/romaneio|embarque|entrega|expedicao|comprovant/,"entregas"],[/ocorrencia/,"ocorrencias"],
      [/veiculo|frota|motorista|abastecimento|manutencao|oficina|checklist/,"frota"],[/depositante|clientes/,"depositantes"],
      [/movimentac/,"movimentacoes"],[/relatorio|extrato/,"relatorio"],
    ],
    advocacia:[
      [/publicac|intimac|diario/,"publicacoes"],[/processo|carteira juridica/,"processos"],[/cliente|atendimento/,"clientes"],
      [/praz|audienc|agenda/,"agenda"],[/honorar|cobranca|parcel/,"honorarios"],[/documento|minuta/,"documentos"],[/historico/,"historico"],
      [/tarefa|solicitac/,"tarefas"],[/projeto/,"projetos"],[/equipe|convite/,"equipe"],[/conversa|chat/,"conversas"],
    ],
    contabilidade:[
      [/balancete/,"balancete"],[/\bdre\b|resultado do exercicio/,"dre"],[/\brazao\b/,"razao"],[/\bdiario\b/,"diario"],
      [/centro de custo/,"centros"],[/conciliac.*banc/,"conciliacao"],[/pagar|receber|titulo financeiro/,"financeiro"],
      [/nota fiscal|caixa fiscal/,"fiscal"],[/funcionari|folha/,"folha"],[/ativo\b|patrimonio/,"patrimonio"],
      [/obrigac/,"obrigacoes"],[/documento/,"documentos"],[/\bsped\b|^ec[fd]\b|efd/,"sped"],
      [/lancamento|escrituracao/,"lancamentos"],[/plano de contas|^contas$/,"contas"],[/empresa|carteira|meus clientes/,"empresas"],
    ],
    recarga:[
      [/sessao|sessoes|historico de recarga/,"sessoes"],[/mapa|my location/,"mapa-rede"],[/estacao|estacoes/,"estacoes"],[/conector|carregador/,"conectores"],
      [/motorist|grupo de usuari|^users$|^usuarios/,"motoristas"],[/carteira/,"carteira"],[/fatura/,"faturas"],
      [/cupom|cupons|voucher/,"cupons"],[/recarga\+|sala vip/,"beneficios"],[/relatorio|receita/,"relatorio"],
      [/monitor|^operation$/,"operacao"],[/pagamento|transac/,"transacoes"],[/tarifa|preco/,"tarifas"],
    ],
    editais:[[/\batas?\b/,"atas"],[/contrato/,"contratos"],[/sessa(o|es)/,"sessoes"],[/edital|aviso|licit|contratacao|consulta/,"editais"]],
    videoconferencia:[
      [/definic|preferencia|dispositiv|audio|video|fundo|select (microphone|camera)|settings menu/,"preferencias"],[/participar|ingressar|entrar|pre-entrada/,"participar"],
      [/reuni|room|sala/,"reunioes"],
    ],
  };
  const relatedPage = label => optics ? optics.routeFor({titulo:label}) :
    closestFunctionalPage[currentPath].find(([pattern])=>pattern.test(normalize(label)))?.[1];
  const stateKind = screen => screen.id.startsWith("P-") ? "Pública" : screen.id.startsWith("D-") ? "Documentada" : "Interna";
  const countText = (count,singular,plural) => count+" "+(count===1?singular:plural);

  function mapPage(query) {
    const sourceID = query.get("sistema");
    const viewType = query.get("tipo");
    const openOnly = query.get("pendencias")==="1";
    const terms = normalize(query.get("q")).trim().split(/\s+/).filter(Boolean);
    const matches = screens.filter(({system,screen})=> {
      if (sourceID && sourceID!==system.id || viewType && viewType!==stateKind(screen)) return false;
      if (openOnly && !screen.acoes.some(label=>!destination(system,screen,label))) return false;
      const haystack = normalize([system.nome,screen.id,screen.titulo,...screen.campos.map(field=>field.rotulo),...screen.colunas,...screen.acoes,...(screen.descricao || [])].join(" "));
      return terms.every(term=>haystack.includes(term));
    });
    const page = Math.max(1,Math.min(Math.ceil(matches.length/24),Number(query.get("p")) || 1));
    const pager = number => {
      const next = new URLSearchParams(query);
      next.set("p",number);
      return route("mapa",next);
    };
    const filter = '<form data-form="mapa" class="tn-filter"><div class="tn-form-grid">'+
      '<label class="tn-field"><span>Pesquisar tela, campo ou ação</span><input type="search" name="q" value="'+e(query.get("q"))+'"></label>'+
      '<label class="tn-field"><span>Sistema de origem</span><select name="sistema">'+selectOptions(systems.map(system=>[system.id,system.nome]),sourceID,"Todos")+'</select></label>'+
      '<label class="tn-field"><span>Tipo de acesso</span><select name="tipo">'+selectOptions(optics?["Pública","Interna","Documentada"]:["Pública","Interna"],viewType,"Todos")+'</select></label></div>'+
      '<div class="tn-form-footer"><label class="tn-check"><input type="checkbox" name="pendencias" value="1"'+(openOnly?' checked':"")+
      '><span>Efeito de ação pendente</span></label>'+link(route("mapa"),"Limpar","button secondary")+
      '<button class="button primary">Filtrar mapa</button></div></form>';
    const rows = matches.slice((page-1)*24,page*24).map(({system,screen})=>[
      e(system.nome),e(screen.id),link(route("inventario/"+system.id+"/"+screen.id,new URLSearchParams({mapa:String(query)})),screen.titulo,"tn-cell-link"),stateKind(screen),
      String(screen.campos.length),String(screen.acoes.length),e(screen.perfil || "Conforme análise"),
    ]);
    const gaps = systems.flatMap(system=>system.lacunas.map(item=>'<li><strong>'+e(system.nome)+'</strong> '+e(item.texto)+'</li>'));
    return title("Mapa de telas",optics?"Pesquise as sete referências por nome, campo ou tipo de evidência.":"Pesquise as telas observadas pelos nomes de origem, campos, ações ou tipo de acesso.")+panel(filter)+
      panel('<div class="tn-table-head"><strong>'+countText(matches.length,"tela ou estado","telas e estados")+'</strong>'+
      button("iv-export","Exportar matriz JSON")+'</div>'+dataTable(["Origem","ID","Tela / estado","Acesso","Campos","Ações","Perfil observado"],rows,"Inventário do produto")+
      '<footer class="tn-list-footer">Página '+page+'<div class="tn-actions">'+(page>1?link(pager(page-1),"Anterior","button secondary"):"")+
      (page*24<matches.length?link(pager(page+1),"Próxima","button secondary"):"")+'</div></footer>')+
      (gaps.length?panel('<details class="tn-expand"><summary>Pendências de evidência</summary><ul class="tn-evidence">'+gaps.join("")+'</ul></details>'):"");
  }

  function fieldsFor(screen, readonly) {
    let radioGroup = 0;
    let lastRadio = false;
    return screen.campos.map((observed,index) => {
      const text = observed.formato;
      const choices = /(?:Opções(?: visíveis)?|Valores) · ([^]+?)(?: · (?:Placeholder|Máx\.|Formato|Valor inicial|Marcado)|$)/i.exec(text)?.[1]?.split(/\s+\|\s+|,\s+|;\s+|\s+·\s+/) ||
        (optics && /seleção|combobox|select/i.test(observed.tipo) && text.includes(" / ")?text.split(" / "):undefined);
      const type = readonly || /somente leitura|apenas leitura/i.test(text) ? "output" : (typeMap[observed.tipo] || observed.tipo);
      const flags = /marcado inicialmente|selecionado inicialmente|checked/i.test(text);
      const initial = /(?:Valor inicial|Valor exibido|Selecionado) · ([^·]+)/i.exec(text)?.[1]?.trim();
      const values = choices?.map(value=>value.trim()).filter(Boolean) || [];
      if (["select","multiple"].includes(type) && !values.some(value=>!/^selecione|^escolha|^todos?$|^---/.test(normalize(value))))
        values.push("Registro de demonstração");
      if (type==="radio" && !lastRadio) radioGroup++;
      lastRadio = type==="radio";
      return {
        id:"c"+(index+1),label:observed.rotulo.replace(/\s+\*$/,""),type,
        radioGroup:lastRadio ? "grupo"+radioGroup : undefined,
        required:/^indicad[oa] como obrigatori[oa]$/.test(normalize(observed.obrigatorio)),
        disabled:/^desabilitado\b/i.test(text),
        step:type==="number" ? "any" : undefined,
        min:type==="number" ? /Mín\. (-?\d+(?:[.,]\d+)?)/i.exec(text)?.[1].replace(",",".") : undefined,
        max:type==="number" ? /Máx\. (-?\d+(?:[.,]\d+)?)/i.exec(text)?.[1].replace(",",".") : undefined,
        help:[observed.obrigatorio,text].filter(item=>item && item!=="A confirmar").join(" · ") || undefined,
        placeholder:/Placeholder · ([^·]+)/i.exec(text)?.[1]?.trim(),
        maxLength:/Máx\. de caracteres (\d+)/i.exec(text)?.[1],
        values,
        value:["checkbox","radio"].includes(type)?flags:(type==="password"?undefined:initial),
      };
    });
  }

  function localFields(system, screen, readonly) {
    return (localRecord(system,screen) || []).slice(1).map((item,index)=>{
      const [label,type] = Array.isArray(item) ? item : [item,"text"];
      return {id:"m"+(index+1),label,type:readonly?"output":type,required:index===0,step:type==="number"?"any":undefined};
    });
  }

  function managesRecords(system,screen) {
    if (localRecord(system,screen)) return true;
    if (catalogPath(system,screen) && !optics) return false;
    if (!screen.id.startsWith("S-")) return false;
    const title = normalize(screen.titulo);
    if (/pesquisa|filtros?|relatorio|login|sessao de|entrar|pre-entrada|painel|pagina inicial/.test(title)) return false;
    const editable = fieldsFor(screen,false).some(field=>!field.disabled &&
      !["output","search"].includes(field.type) && !/filtr|buscar|pesquis/i.test(normalize(field.label)));
    if (!editable) return false;
    if (/\b(nov[oa]|adicionar|criar|editar|cadastro|cadastrar|new|add|formulario)\b/.test(title)) return true;
    const actions = screen.acoes.map(normalize);
    return actions.some(label=>/^(editar|edit|cadastrar|novo|adicionar)$/.test(label)) &&
      actions.some(label=>/^(excluir|delete|remover|salvar)$|^🗑️?$/.test(label));
  }

  function sample(system,screen, supplemental = false) {
    const context = examples.exampleOf(currentPath,screen.titulo,screen.id);
    const values = {};
    for (const field of supplemental?localFields(system,screen,false):fieldsFor(screen,false)) {
      const observed = field.type==="checkbox" || field.type==="radio" || field.type==="select" && field.values.includes(field.value);
      let value = observed && field.value!==undefined ? field.value : examples.exampleValue(field.label,context,field.type,field.values);
      if (field.type==="file" && field.required)
        value = {name:"documento-exemplo.txt",blob:new Blob(["Documento fictício · "+context.referencia],{type:"text/plain"})};
      if (typeof value==="number") {
        if (field.min!=null) value = Math.max(value,Number(field.min));
        if (field.max!=null) value = Math.min(value,Number(field.max));
      }
      if (value!==undefined) values[field.id] = value;
    }
    return {context,values};
  }

  function records(system,screen,stored) {
    if (Array.isArray(stored?.records)) return stored.records;
    const fixture = sample(system,screen,Boolean(localRecord(system,screen)));
    const initial = [{id:"demonstracao",values:fixture.values}];
    if (stored?._submitted) {
      const {_submitted,...values} = stored;
      initial.push({id:"exemplo-salvo",values});
    }
    return initial;
  }

  function recordHref(system,screen,query,id,editing = false) {
    const search = new URLSearchParams(query);
    if (id) search.set("registro",id);
    else search.delete("registro");
    if (editing) search.set("modo","editar");
    else search.delete("modo");
    return route("inventario/"+system.id+"/"+screen.id,search);
  }

  function recordValue(value) {
    if (Array.isArray(value)) return value.join(", ");
    if (typeof value==="boolean") return value?"Sim":"Não";
    if (value?.name) return value.name;
    return value ?? "—";
  }

  function recordTitle(record,fields,index) {
    const important = fields.find(field=>/\bnome\b|descricao|titulo|codigo/.test(normalize(field.label)) &&
      typeof record.values[field.id]==="string" && record.values[field.id]);
    return important ? record.values[important.id] : "Registro "+(index+1);
  }

  function recordActions(system,screen,query,record,name,inRow = false) {
    const editLabel = inRow ? ' aria-label="'+e("Editar "+name)+'"' : "";
    const deleteLabel = inRow ? ' aria-label="'+e("Excluir "+name)+'"' : "";
    return link(recordHref(system,screen,query,record.id,true),"Editar","button secondary",
      (inRow?"data-iv-row-edit":"data-iv-edit")+editLabel)+
      button("iv-delete","Excluir","button secondary tn-delete",'data-registro="'+e(record.id)+'"'+deleteLabel);
  }

  function destination(system, screen, label) {
    const term = normalize(label).replace(/^[+↗▾\s]+/g,"").trim();
    const operation = catalogPath(system,screen);
    const create = /^(nov[oa]|new|add|cadast(rar|ro)|adicionar|criar|abrir novo|enviar documento|iniciar nova)\b/.test(term);
    const edit = /^(edit|editar|alterar)\b/.test(term);
    const remove = /^(delete|excluir|eliminar|remover|desativar)\b|^🗑️?$/.test(term);
    if (operation && (create || edit || remove) && (!optics || optics.pages[operation]?.create))
      return route(operation+(create?"/novo":""));
    if (localRecord(system,screen)) {
      if (create) return "new-record";
      if (edit) return "fields";
      if (remove) return "delete";
    }
    if (/^(editar|edit|adicionar|add|filtros|filtrar e ordenar|selecionar)$/.test(term) && screen.campos.length) return "fields";
    if (/^excluir$|^delete$|^🗑️?$/.test(term) && screen.campos.length) return "delete";
    if (/^atualizar\b|^refresh\b/.test(term)) return "refresh";
    if (/^(tabela|grid|cards)$/.test(term) && screen.colunas.length) return "layout";
    if (/^copiar (o )?link|^copy (the )?link/.test(term)) return "copy";
    if (/^pular para o conteudo/.test(term)) return "focus";
    if (/^(ajuda|mais informacoes|inicio do manual)$/.test(term)) return "evidence";
    if (optics && /ajuda sobre esta tela|help for this screen|guide for this screen/.test(term)) return "evidence";
    if (/^(painel|home|ir para o dashboard)$/.test(term)) return route("painel");
    if (/^(trocar|selecionar) (de )?organiza|^configuracoes da empresa/.test(term) &&
      !["editais","videoconferencia"].includes(currentPath)) return route("entrar");
    if (/^recolher (o )?(menu|barra lateral)|^ocultar sidebar/.test(term)) return "menu";
    if (currentPath==="editais") {
      const page = relatedPage(screen.titulo) || "editais";
      if (/^(pagina anterior|proxima pagina|paginas posteriores|pagina \d+)$/i.test(term)) {
        const selected = Number(/\d+/.exec(term)?.[0]) || (term==="pagina anterior"?1:2);
        return route(page,new URLSearchParams({p:String(selected)}));
      }
    }
    if (term.length<2) return null;
    if (/^voltar|^fechar|^cancelar/.test(term)) return route("mapa",new URLSearchParams({sistema:system.id}));
    if (optics && /^(close|cancel|back|descartar rascunho)$/.test(term))
      return route("mapa",new URLSearchParams({sistema:system.id}));
    const other = system.telas.find(item=>item!==screen && normalize(item.titulo)===term) ||
      system.telas.find(item=>item!==screen && normalize(item.titulo).split(" · ").at(-1)===term);
    if (other) return hashOf(system,other);
    if (/^(salvar|save|gravar|confirmar|continuar|enviar|ok)(?:\s|$)/.test(term) && screen.campos.length) return "form";
    if (/^limpar|^redefinir/.test(term) && screen.campos.length) return "reset";
    if (/^pdf$|^imprimir/.test(term)) return "print";
    if (optics && /^print\b/.test(term)) return "print";
    if (/^(excel|xlsx)$|export|arquivo de resultado|baixar|download/.test(term)) return /xlsx|excel/.test(term) ? "xlsx" : "export";
    const workflow = relatedPage(label);
    if (workflow) return route(workflow);
    if (/^(buscar|pesquisar|filtrar|aplicar)(?:\s|$)/.test(term) && screen.campos.length) return "form";
    return null;
  }

  function screenPage(parts, query, data, readonly) {
    const info = fieldsAndEvidence(parts,readonly);
    const system = info?.source;
    const screen = info?.screen;
    const mapParams = query.has("mapa") ? new URLSearchParams(query.get("mapa")) : new URLSearchParams(system?{sistema:system.id}:{});
    const map = link(route("mapa",mapParams),"Voltar ao mapa","button secondary");
    if (!screen) return title("Tela fora do inventário","",map)+panel(empty("Tela indisponível"));
    const {key,supplemental,managed,fields,observed} = info;
    const entry = data.inventario?.[key];
    const demo = sample(system,screen,supplemental);
    const rows = managed ? records(system,screen,entry) : [];
    const selection = query.get("registro");
    const selected = !selection ? rows[0] : rows.find(item=>item.id===selection);
    const values = managed ? selected?.values || {} : entry?._submitted ? entry : demo.values;
    const editing = !readonly && (!managed || selection==="novo" || !selection && !rows.length ||
      Boolean(selected) && query.get("modo")==="editar");
    const workflow = catalogPath(system,screen) || relatedPage(screen.titulo);
    const labels = [...screen.acoes,...system.recorrentes];
    const controls = labels.map((label,index)=>{
      const target = destination(system,screen,label);
      if (target?.startsWith("#/")) return link(target,label,"button secondary",'data-iv-index="'+index+'"');
      return '<button type="button" class="button secondary" data-iv-index="'+index+'" data-action="iv-'+e(target || "preview")+'"'+
        ' data-value="'+e(label)+'">'+e(label)+'</button>';
    }).join("");
    const formFields = fields.map(field=>field.type==="file" && values[field.id] ?
      {...field,required:false,help:"Anexo atual: "+values[field.id].name} : field);
    const recordState = managed ? 'data-registro="'+e(selection || selected?.id || "novo")+'"' : "";
    const cancel = managed ? link(recordHref(system,screen,query,selected?.id),"Cancelar","button secondary") : "";
    const displayed = Object.fromEntries(fields.map(field=>[field.id,field.type==="password"?"—":recordValue(values[field.id])]));
    const recordContent = editing ? form("inventario",formFields,values,{},managed?"Salvar registro":"Salvar exemplo",
      cancel+button("iv-reset","Limpar"),recordState) :
      UI.formFields(fields.map(field=>({...field,type:"output"})),displayed,{});
    const captured = observed.length ? '<div data-captured-fields>'+panel(
      supplemental ? UI.formFields(observed,sample(system,screen).values,{}) : recordContent,
      "Campos e controles da tela")+'</div>' : panel('<p class="tn-hint">A captura apresenta conteúdo ou ações para esta tela.</p>',"Estado observado");
    const supplementalForm = supplemental ? panel(
      recordContent,"Cadastro de demonstração · "+localRecord(system,screen)[0]) : "";
    const canRegister = optics ? optics.pages[workflow]?.create : workflow!=="sessoes";
    const operational = workflow && catalogPath(system,screen) ? panel(
      link(route(workflow),canRegister?"Gerenciar registros":"Abrir rotina","button secondary")+
      (!readonly && canRegister ? link(route(workflow+"/novo"),"Abrir cadastro","button primary") : ""),
      "Registros na rotina Tonni") : "";
    const selectedActions = selected && !editing && !readonly ?
      recordActions(system,screen,query,selected,recordTitle(selected,fields,rows.indexOf(selected))) : "";
    const rowActions = (item,index) => '<div class="tn-actions tn-preview-row-actions" data-registro="'+e(item.id)+'">'+
      recordActions(system,screen,query,item,recordTitle(item,fields,index),true)+'</div>';
    const list = managed ? panel(
      (readonly?"":'<div class="tn-actions">'+link(recordHref(system,screen,query,"novo"),"Novo registro","button primary")+selectedActions+'</div>')+
      (rows.length ? '<ul class="tn-evidence tn-preview-records">'+rows.map((item,index)=>'<li>'+
        link(recordHref(system,screen,query,item.id),recordTitle(item,fields,index),"tn-cell-link",
          item===selected?'aria-current="true"':"")+(readonly?"":rowActions(item,index))+'</li>').join("")+'</ul>' :
        '<p class="tn-hint">Crie um registro para praticar nesta tela.</p>'),
      "Registros desta tela") : "";
    const files = screen.capturas.map((capture,index)=>link("../../"+system.fonte.replace(/analise\.md$/,capture),
      screen.capturas.length===1?"Captura da origem":"Captura "+(index+1),"text-link",'target="_blank" rel="noopener"'));
    const noRows = /Carregamento demonstrado|Nenhum resultado|indisponível/.test(demo.context.status);
    const tableRecords = noRows && (!managed || !entry) ? [] : managed ? rows : [{values}];
    const observedActionColumn = screen.colunas.findIndex(label=>/^(acoes|action(s)?|operacao|operation)$/.test(normalize(label).trim()));
    const includeActions = managed && !readonly && screen.colunas.length>0 && tableRecords.length>0;
    const appendActions = includeActions && observedActionColumn===-1;
    const columns = appendActions ? [...screen.colunas,"Ações"] : screen.colunas;
    const examplesRows = tableRecords.map((item,index)=>{
      const row = screen.colunas.map((label,column)=>{
        if (includeActions && column===observedActionColumn) return rowActions(item,index);
        const matched = fields.find(field=>normalize(field.label)===normalize(label));
        const value = matched ? item.values[matched.id] ?? "—" : examples.exampleValue(label,demo.context,"output");
        return e(recordValue(value));
      });
      if (appendActions) row.push(rowActions(item,index));
      return row;
    });
    const dataRows = screen.colunas.length ? '<div data-colunas-observadas'+(appendActions?' data-coluna-acoes="adicionada"':"")+'>'+
      dataTable(columns,examplesRows,screen.titulo,demo.context.status)+'</div>' : "";
    const tabs = screen.secoes.map((label,index)=>'<span class="tn-section-label" data-section="'+(index+1)+'">'+e(label)+'</span>').join("");
    return title(screen.titulo,system.nome+" · "+screen.id+" · "+stateKind(screen),
      map+(workflow?link(route(workflow),"Abrir rotina Tonni","button primary"):""))+
      '<div data-screen-id="'+e(screen.id)+'">'+
      panel('<dl class="tn-detail-grid" data-example-context><div><dt>Contexto de demonstração</dt><dd>'+e(demo.context.nome)+
        '</dd></div><div><dt>Referência</dt><dd>'+e(demo.context.referencia)+
        '</dd></div><div><dt>Estado exibido</dt><dd>'+badge(demo.context.status)+'</dd></div></dl>')+
      list+operational+
      (screen.descricao ? panel('<ul class="tn-evidence">'+screen.descricao.map(value=>'<li>'+e(value)+'</li>').join("")+'</ul>',"Descrição registrada na fonte") : "")+
      (tabs?panel('<div class="tn-section-list">'+tabs+'</div>',"Seções observadas"):"")+
      captured+supplementalForm+
      (dataRows?panel(dataRows,"Colunas observadas"):"")+
      (labels.length?panel('<div class="tn-action-cloud">'+controls+'</div>',"Ações observadas"):"")+
      panel('<p class="tn-hint">Esta prévia permite conferir o levantamento. A rotina Tonni, quando disponível, demonstra regras de domínio e reflexos em outras telas.</p>'+
        '<div class="tn-actions">'+link(original(system,screen),"Abrir a análise de origem","text-link",'target="_blank" rel="noopener"')+files.join("")+
        (screen.perfil?'<span>'+e(screen.perfil)+'</span>':"")+'</div>',
        "Procedência")+'</div>';
  }

  function fieldsAndEvidence(parts, readonly) {
    const source = systems.find(item=>item.id===parts[1]);
    const screen = source?.telas.find(item=>item.id.toUpperCase()===parts[2]?.toUpperCase());
    if (!screen) return undefined;
    const observed = fieldsFor(screen,readonly).filter(field=>!(readonly && /sigilos|senha|password|token/i.test(field.label)));
    const supplemental = Boolean(localRecord(source,screen));
    return {source,screen,observed,supplemental,fields:supplemental?localFields(source,screen,readonly):observed,
      managed:managesRecords(source,screen),key:source.id+"/"+screen.id};
  }

  function exportMatrix() {
    const matrix = {
      produto:currentPath,
      fontes:systems.map(system=>({...system,telas:system.telas.map(screen=>({
        ...screen,rota:hashOf(system,screen),
        rotinaRelacionada:catalogPath(system,screen) || relatedPage(screen.titulo) || null,
        cadastroDemo:catalogPath(system,screen) && (!optics || optics.pages[catalogPath(system,screen)]?.create) ?
          "Operacional" : managesRecords(system,screen) ? "Prévia" : null,
        testeEstrutural:"Abrir a rota e conferir título, campos, ações e seções registradas.",
        cobertura:screen.evidencia || "Representação estrutural",
        campos:screen.campos.map((item,index)=>{
          const primary = {...item,controle:"tn-c"+(index+1)};
          if (!optics) return primary;
          const destino = optics.bindField(catalogPath(system,screen),item);
          return {...primary,destino,cobertura:destino?"Equivalência identificada":"Campo reproduzido na prévia"};
        }),
        destinos:screen.acoes.map((rotulo,index)=>{
          const target = destination(system,screen,rotulo);
          return {rotulo,controle:index,destino:target,cobertura:target?.startsWith("#/")?"Navegação relacionada":
            target?"Controle local":"Efeito próprio pendente"};
        }),
      }))})),
    };
    UI.download("tonni-cobertura-"+currentPath+".json",JSON.stringify(matrix,null,2),"application/json;charset=utf-8");
  }

  function counters() {
    let navigation = 0, local = 0, pending = 0;
    for (const {system,screen} of screens) for (const label of screen.acoes) {
      const target = destination(system,screen,label);
      if (!target) pending++;
      else if (target.startsWith("#/")) navigation++;
      else local++;
    }
    return {navigation,local,pending};
  }

  window.TonniInventarioUI = {screens,mapPage,screenPage,fieldsAndEvidence,hashOf,exportMatrix,counters,records,recordHref,recordTitle};
})();
