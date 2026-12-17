"use strict";

(() => {
  const root = document.querySelector("#tonni-novo");
  const product = window.TonniNovosProdutos.find(item=>item.id===document.documentElement.dataset.produto);
  const domain = window.TonniDominios[product.id];
  const U = window.TonniUI;
  const D = window.TonniDados;
  const C = window.TonniCrud;
  const I = window.TonniInventarioUI;
  const E = window.TonniEditais;
  const V = window.TonniReunioes;
  const O = window.TonniOticas;
  const {escape:e,normalize,route,link,button,title,panel,empty,badge,form,formValues,dataTable,selectOptions} = U;
  const key = "tonni.novos."+product.id;
  const brandPath = "../assets/marcas/"+product.id+"/";
  const mark = (classes = "") => '<img class="'+classes+'" src="'+brandPath+'simbolo.png" alt="" width="96" height="96">';
  root.style.setProperty("--produto-cor",product.cor);
  root.style.setProperty("--produto-escura",product.escura);
  root.style.setProperty("--produto-clara",product.clara);
  const publicMode = Boolean(E || V);
  const units = O?.unidades || [["matriz","Matriz"],["regional","Unidade regional"]];
  const companies = O ? [["horizonte","Ótica Horizonte"],["aurora","Ótica Aurora"]] :
    [["horizonte","Grupo Horizonte"],["aurora","Cooperativa Aurora"]];
  const scrollPositions = new Map();
  const labelByKey = {
    id:"Identificador",nome:"Registro",status:"Situação",saldo:"Saldo",lote:"Lote",quantidade:"Quantidade",local:"Localização",
    deposito:"Depósito",veiculo:"Veículo",destino:"Destino",entrega:"Entrega",placa:"Placa",km:"Quilometragem",
    documento:"Documento",cliente:"Cliente",depositante:"Depositante",processo:"Processo",cnpj:"CNPJ",cnj:"Número CNJ",
    fase:"Fase",data:"Data",codigo:"Código",natureza:"Classificação",valor:"Valor",valorDebito:"Valor do débito",
    valorCredito:"Valor do crédito",debito:"Conta de débito",credito:"Conta de crédito",competencia:"Competência",
    prazo:"Prazo",parcelas:"Parcelas",estacao:"Estação",conector:"Conector",potencia:"Potência",tarifa:"Tarifa",
    duracao:"Duração",energia:"Energia",sessao:"Sessão",instituicao:"Instituição",obs:"Observação",email:"E-mail",
    responsavel:"Responsável",instrucao:"Instruções",fabricacao:"Fabricação",aprovacao:"Aprovação",criptografia:"Criptografia simulada",
  };
  const relations = {
    veiculo:"frota",entrega:"entregas",cliente:"clientes",depositante:"depositantes",processo:"processos",debito:"contas",
    credito:"contas",empresa:"empresas",estacao:"estacoes",conector:"conectores",tarifa:"tarifas",sessao:"sessoes",
    projeto:"projetos",titulo:"financeiro",
  };
  const extraCollections = {lotes:"lotes",documentos:"documentos"};
  let session;
  try { session = JSON.parse(sessionStorage.getItem(key)); } catch { session = null; }
  if (!domain.roles.includes(session?.role)) session = null;
  let data = {};
  let current;
  let renderedHash;
  let loadingError = "";
  let loadedContext = "";
  let notice = "";
  let noticePath = "";
  let noticeKind = "status";
  let drawer = false;
  let collapsed = false;
  let loadNumber = 0;
  let submitting = false;
  const sessionRole = () => session?.role || (V && location.hash.startsWith("#/participar") ? "Participante" : domain.roles[0]);
  const isReadonly = () => domain.readonly?.includes(sessionRole());
  const isPortal = () => O && /^#\/(acompanhar|foto-movel)(?:\?|$)/.test(location.hash);
  const org = () => {
    const target = isPortal() && new URLSearchParams(location.hash.split("?")[1]).get("empresa");
    return companies.some(([id])=>id===target) ? target : session?.org || "horizonte";
  };
  const unit = () => session?.unit || "matriz";
  const context = () => product.id+"/"+org()+"/"+(O?"empresa":unit());
  const opticalContext = () => ({role:sessionRole(),unit:unit(),org:org(),nome:session?.nome});
  const list = (collection, store = data) => store[collection] || [];
  const pageOf = path => domain.pages[path];
  const permissionFor = (page,intent) => !O || O.permissions(data,session,Object.keys(domain.pages).find(key=>domain.pages[key]===page),intent);
  const canView = page => (!page.roles || page.roles.includes(sessionRole())) && permissionFor(page,"visualizar");
  const canCreate = page => page.create && !isReadonly() && (!page.writers || page.writers.includes(sessionRole())) && permissionFor(page,"gerenciar");
  const canManage = (page,path) => page && canView(page) && canCreate(page) && C.hasCrud(product.id,path);
  const actionAllowed = (action, record) => !isReadonly() && action.roles.includes(sessionRole()) &&
    (!O || O.allows(action,record) && O.permissions(data,session,current.parts[0],"gerenciar")) &&
    ({
      alocar:["Aguardando alocação"],separar:["A separar"],romaneio:["Separado"],entregar:["Em rota"],
      prazo:["Vinculada"],"concluir-prazo":["Pendente"],"receber-honorario":["Em aberto"],
      pausar:["Em recarga"],retomar:["Pausada"],"encerrar-recarga":["Em recarga","Pausada"],manutencao:["Disponível","Em manutenção"],
      "conferir-doca":["Agendada"],"fechar-inventario":["Pendente"],"fechar-manutencao":["Em manutenção"],"concluir-tarefa":["Pendente"],
      "liquidar-titulo":["Em aberto"],"conciliar-titulo":["Pendente"],"concluir-obrigacao":["Pendente"],"gerar-sped":["Rascunho"],
      "liquidar-fatura":["Em aberto"],"emitir-transporte":["Rascunho"],"responder-conversa":["Aberta"],
    }[action.id] || [record.status]).includes(record.status) && (!action.states || action.states.includes(record.status));
  const scoped = (collection, store = data) => {
    if (O) return O.scoped(collection,store,unit());
    const rows = list(collection,store);
    if (!isReadonly()) return rows;
    if (product.id==="logistica") {
      if (collection==="depositantes") return rows.filter(item=>item.id==="depositante-1");
      return rows.filter(item=>!item.depositante || item.depositante==="depositante-1");
    }
    if (product.id==="advocacia") {
      if (collection==="clientes") return rows.filter(item=>item.id==="cliente-1");
      if (collection==="processos") return rows.filter(item=>item.cliente==="cliente-1");
      return rows.filter(item=>!item.processo || D.find(store,"processos",item.processo)?.cliente==="cliente-1");
    }
    if (product.id==="contabilidade") {
      if (collection==="empresas") return rows.filter(item=>item.id==="empresa-1");
      return rows.filter(item=>!item.empresa || item.empresa==="empresa-1");
    }
    return rows;
  };

  function saveSession(fields) {
    session = fields ? {...session,...fields} : null;
    try {
      if (session) sessionStorage.setItem(key,JSON.stringify(session));
      else sessionStorage.removeItem(key);
    } catch {}
  }

  function parseLocation() {
    const [path,query] = (location.hash.startsWith("#/") ? location.hash.slice(2) : product.entrada).split("?");
    const parts = path.split("/").filter(Boolean);
    const allowed = publicMode || session || isPortal() || parts[0]==="entrar";
    return {
      parts:allowed ? parts : ["entrar"],query:new URLSearchParams(query),origin:allowed ? "" : location.hash,
      data,session,role:sessionRole(),path:route(path,query),
    };
  }

  function go(hash) {
    if (location.hash===hash) render();
    else location.hash = hash;
  }

  async function refresh() {
    const revision = ++loadNumber;
    const requestedContext = context();
    try {
      const fresh = await D.read(product.id,org(),requestedContext);
      if (revision!==loadNumber) return;
      data = fresh;
      loadedContext = requestedContext;
      loadingError = "";
    } catch {
      if (revision!==loadNumber) return;
      loadingError = "O navegador não abriu o armazenamento local. Tente novamente ou sirva a pasta por HTTP local.";
    }
    render();
  }

  async function mutate(apply) {
    const before = context();
    const changed = await D.change(product.id,org(),before,store => {
      apply(store);
      return store;
    });
    if (before===context()) data = changed;
  }

  function notify(text, kind = "status") {
    notice = text || "";
    noticePath = location.hash;
    noticeKind = kind;
    render();
  }

  function showDialog(name, content, origin = document.activeElement, classes = "") {
    const dialog = root.querySelector("dialog");
    if (dialog.open) dialog.close();
    dialog.className = "tn-dialog "+classes;
    dialog.innerHTML = '<header><h2 id="tn-dialog-title">'+e(name)+'</h2>'+button("dialog-close","Fechar")+'</header>'+content;
    dialog.showModal();
    dialog.addEventListener("close",()=>{ if (origin?.isConnected) origin.focus(); },{once:true});
    return dialog;
  }

  function format(key, value, record = {}) {
    const custom = O?.format(key,value,record,data);
    if (custom !== undefined) return custom;
    if (value == null || value==="") return "—";
    const relationship = key==="lote" && record.lote===value && product.id==="logistica" ? extraCollections.lotes : relations[key];
    if (relationship && typeof value==="string") {
      const target = D.find(data,relationship,value);
      if (target) {
        if (relationship==="tarifas") return target.nome+" · "+D.moeda.format(target.valor)+"/kWh";
        if (relationship==="lotes") return target.lote+" · "+target.nome;
        return target.nome;
      }
    }
    if (typeof value === "object" && value.name) return value.name;
    if (typeof value === "boolean") return value ? "Sim" : "Não";
    if (typeof value === "number" && /valor|custo|tarifa/i.test(key)) return D.moeda.format(value);
    if (key==="potencia") return value+" kW";
    if (key==="duracao") return value+" min";
    if (key==="energia") return value.toLocaleString("pt-BR")+" kWh";
    if (key==="km") return value.toLocaleString("pt-BR")+" km";
    if (typeof value==="string" && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(value)) {
      const [date,time] = value.split("T");
      return format("data",date)+" · "+time;
    }
    if (typeof value==="string" && /^\d{4}-\d{2}-\d{2}$/.test(value))
      return value.split("-").reverse().join("/");
    return String(value);
  }

  function label(key, page = {}) {
    return page.fields?.find(field=>field.id===key)?.label || labelByKey[key] ||
      key.charAt(0).toUpperCase()+key.slice(1);
  }

  function filtered(pageId, query) {
    const page = pageOf(pageId);
    const q = normalize(query.get("q"));
    const status = query.get("status");
    const station = query.get("estacao");
    const rows = scoped(page.store || pageId).filter(record => (!status || record.status===status) &&
      (!station || record.estacao===station) && (!O || O.matchesCoverage(pageId,record,query,data)) &&
      (!O || O.matches(record,query,true)) &&
      (!q || (O && O.searchCoverage(pageId,record,query,data)) ||
        (!(O && pageId==="clientes" && query.get("buscarPor")) && page.columns.some(key=>normalize(format(key,record[key],record)).includes(q)))));
    if (query.get("ordem")==="nome") rows.sort((a,b)=>a.nome.localeCompare(b.nome,"pt-BR"));
    if (query.get("ordem")==="status") rows.sort((a,b)=>a.status.localeCompare(b.status,"pt-BR"));
    if (!query.has("ordem")) rows.reverse();
    return rows;
  }

  function listPage(pageId,page,query) {
    const rows = filtered(pageId,query);
    const currentPage = Math.max(1,Math.min(Math.ceil(rows.length/10),Number(query.get("p")) || 1));
    const statuses = [...new Set(scoped(page.store || pageId).map(item=>item.status))];
    const controls = '<form class="tn-filter" data-form="lista"><div class="tn-form-grid">'+
      '<label class="tn-field"><span>Buscar registros</span><input name="q" type="search" value="'+e(query.get("q"))+'"></label>'+
      '<label class="tn-field"><span>Situação</span><select name="status">'+selectOptions(statuses,query.get("status"),"Todas")+'</select></label>'+
      '<label class="tn-field"><span>Ordenar por</span><select name="ordem">'+
      selectOptions([["","Inclusão recente"],["nome","Nome"],["status","Situação"]],query.get("ordem"))+'</select></label>'+
      (O?.listFilters(pageId,query,scoped) || "")+'</div>'+
      (query.get("estacao")?'<input type="hidden" name="estacao" value="'+e(query.get("estacao"))+'">':"")+
      '<div class="tn-form-footer">'+link(route(pageId),"Limpar","button secondary")+'<button class="button primary">Filtrar</button></div></form>';
    const columns = page.columns.map(key=>label(key,page));
    const manage = canManage(page,pageId);
    if (manage) columns.push("Ações");
    const editQuery = new URLSearchParams(query);
    editQuery.set("origem","lista");
    const rowsOnPage = rows.slice((currentPage-1)*10,currentPage*10).map(item=>{
      const cells = page.columns.map((key,index) => index===0 ? link(route(pageId+"/detalhe/"+item.id,query),format(key,item[key],item),"tn-cell-link") :
        key==="status" ? badge(item[key]) : e(format(key,item[key],item)));
      if (manage) {
        const management = C.availability(data,product.id,pageId,page,item);
        const controls = managementControls(management,route(pageId+"/editar/"+item.id,editQuery),item,true);
        cells.push('<div class="tn-row-management" data-registro="'+e(item.id)+'"><div class="tn-actions">'+controls.actions+'</div>'+controls.hint+'</div>');
      }
      return cells;
    });
    const pager = next => {const params=new URLSearchParams(query); params.set("p",next); return route(pageId,params);};
    const add = canCreate(page) ? link(route(pageId+"/novo",query),page.create,"button primary") : "";
    const hint = pageId==="sessoes" && product.id==="recarga" ? "A disponibilidade do conector acompanha a sessão. Energia e cobrança são simuladas." : "";
    return title(page.name,hint,add)+(O?.beforeList(pageId,current,scoped) || "")+
      (O?.listTools(pageId,current,rows,opticalContext()) || "")+panel(controls)+
      panel('<div class="tn-table-head"><strong>'+rows.length+' '+(rows.length===1?"registro":"registros")+'</strong>'+
        (rows.length?button("csv","Exportar CSV"):"")+'</div>'+
        dataTable(columns,rowsOnPage,page.name)+
        '<footer class="tn-list-footer">Página '+currentPage+'<div class="tn-actions">'+
        (currentPage>1?link(pager(currentPage-1),"Anterior","button secondary"):"")+
        (currentPage*10<rows.length?link(pager(currentPage+1),"Próxima","button secondary"):"")+'</div></footer>',"",O?"ot-list":"");
  }

  function formDefaults(fields) {
    const defaults = {};
    for (const field of fields) {
      if (field.type==="date" && (!O || field.required)) defaults[field.id] = D.hoje();
      if (field.type==="month") defaults[field.id] = D.hoje().slice(0,7);
    }
    if (product.id==="recarga" && session?.nome) defaults.nome = session.nome;
    return defaults;
  }

  const formContext = {records:scoped,format};
  function listQueryOf(query) {
    const result = new URLSearchParams(query);
    result.delete("aba");
    result.delete("origem");
    return result;
  }

  function recordPage(pageId,page,parts,query) {
    const listQuery = listQueryOf(query);
    const back = link(route(pageId,listQuery),"Voltar à lista","button secondary");
    if (parts[1]==="novo") {
      if (!canCreate(page)) return restricted(back);
      const defaults = formDefaults(page.fields);
      if (O) return O.recordForm(pageId,page,page.fields,defaults,formContext,current,back);
      if (product.id==="recarga" && pageId==="sessoes") defaults.estacao = query.get("estacao") || "";
      return title(page.create,page.name,back)+panel(form("novo",page.fields,defaults,formContext,"Salvar",back),"Dados do registro");
    }
    const record = scoped(page.store || pageId).find(item=>item.id===parts[2]);
    if (!record) return title("Registro indisponível",page.name,back)+panel(empty("Registro indisponível","Confira o ambiente e o número do registro."));
    const management = canManage(page,pageId) ? C.availability(data,product.id,pageId,page,record) : null;
    if (parts[1]==="editar") {
      if (!management) return restricted(back);
      if (management.editReason) return title(record.nome,page.name,back)+panel(empty("Edição indisponível",management.editReason));
      const cancel = link(query.get("origem")==="lista"?route(pageId,listQuery):route(pageId+"/detalhe/"+record.id,query),"Cancelar","button secondary");
      const fields = C.fields(product.id,pageId,page,record);
      const values = {...record,senha:""};
      if (O) return O.recordForm(pageId,page,fields,values,formContext,current,cancel);
      const keepPassword = record.senha?'data-senha-existente="1"':"";
      return title("Editar "+record.nome,page.name,cancel)+panel(form("editar",fields,values,formContext,"Salvar alterações",cancel,keepPassword),"Dados do registro");
    }
    const activeActions = (page.actions || []).filter(action=>actionAllowed(action,record));
    const actions = activeActions.map(action=>button("dom-"+action.id,action.name)).join("");
    const roomLinks = product.id==="videoconferencia" && pageId==="reunioes" ?
      (sessionRole()==="Organizador"?link(route("sala/"+record.id),"Abrir sala","button primary"):"")+
      link(route("participar",new URLSearchParams({codigo:record.codigo})),"Abrir pré-entrada","button secondary") : "";
    const stationLinks = product.id==="recarga" && pageId==="estacoes" ?
      link(route("conectores",new URLSearchParams({estacao:record.id})),"Consultar conectores","button secondary")+
      link(route("sessoes/novo",new URLSearchParams({estacao:record.id})),"Iniciar recarga","button primary") : "";
    const items = new Set([...page.columns,...page.fields.map(item=>item.id),
      ...Object.keys(record).filter(key=>relations[key] || ["ocorrencia","recebedor","local","saldo","duracao","energia","valor","arquivo","liquidacao","protocolo"].includes(key))]);
    for (const key of ["senha","depois",...(O?["pin"]:[])]) items.delete(key);
    if (isReadonly()) items.delete("relato");
    const details = Array.from(items).map(key=> {
      const value = record[key];
      const data = value?.blob ? '<div class="tn-actions">'+button("anexo-open","Abrir")+button("anexo-download","Baixar "+value.name)+'</div>' :
        key==="status"?badge(value):e(format(key,value,record));
      return '<div><dt>'+e(label(key,page))+'</dt><dd>'+data+'</dd></div>';
    }).join("");
    const activeTab = query.get("aba");
    const tab = id => {const next=new URLSearchParams(query); if (id) next.set("aba",id); else next.delete("aba"); return route(pageId+"/detalhe/"+record.id,next);};
    const navigation = '<nav class="tn-tabs" aria-label="Seções do registro">'+link(tab(""),"Dados do registro","tn-tab"+(!activeTab?" active":""))+
      link(tab("historico"),"Histórico","tn-tab"+(activeTab==="historico"?" active":""))+'</nav>';
    const entries = relatedRecords(pageId,record);
    const content = activeTab==="historico" ? dataTable(["Evento","Data","Situação"],entries.map(item=>[e(item.nome),e(format("data",item.data)),badge(item.status)])) :
      '<dl class="tn-detail-grid">'+details+'</dl>';
    const locks = management ? managementControls(management,route(pageId+"/editar/"+record.id,listQuery),record) : {actions:"",hint:""};
    if (O) return O.recordDetail(pageId,page,record,current,{back,locks,actions,details,content,tab,entries,scoped,format});
    const conversation = pageId==="conversas" && record.mensagens?.length ? panel(record.mensagens.map(item=>
      '<p class="tn-person-row"><strong>'+e(item.nome)+'</strong> '+e(item.texto)+'</p>').join(""),"Conversa") : "";
    return title(record.nome,page.name,back+roomLinks+stationLinks+locks.actions+actions)+
      locks.hint+panel(navigation+content)+conversation;
  }

  function managementControls({editReason,removeReason},editHref,record,inList = false) {
    const shared = editReason && editReason===removeReason;
    const suffix = inList ? "-"+e(record.id) : "";
    const editHint = (shared ? "tn-crud-lock" : "tn-edit-lock")+suffix;
    const removeHint = (shared ? "tn-crud-lock" : "tn-remove-lock")+suffix;
    const labelFor = action => inList ? ' aria-label="'+e(action+" "+record.nome)+'"' : "";
    const disabled = (label,hint,classes = "") => '<button type="button" class="button secondary '+classes+
      '" aria-describedby="'+hint+'"'+labelFor(label)+' disabled>'+label+'</button>';
    const hint = (id,label,reason) => reason ? '<p class="tn-hint" id="'+id+'"><strong>'+label+'</strong> '+e(reason)+'</p>' : "";
    return {
      actions:(editReason ? disabled("Editar",editHint) : link(editHref,"Editar","button secondary",labelFor("Editar")))+
        (removeReason ? disabled("Excluir",removeHint,"tn-delete") :
          button("registro-excluir","Excluir","button secondary tn-delete",'data-registro="'+e(record.id)+'"'+labelFor("Excluir"))),
      hint:shared ? hint(editHint,"Edição e exclusão indisponíveis.",editReason) :
        hint(editHint,"Edição indisponível.",editReason)+hint(removeHint,"Exclusão indisponível.",removeReason),
    };
  }

  function relatedRecords(pageId,record) {
    let entries = [];
    if (O) entries = scoped("historico").filter(item=>item.colecao===pageId && item.registro===record.id ||
      pageId==="clientes" && item.cliente===record.id).reverse();
    if (product.id==="logistica") {
      const lot = ["estoque","recebimento"].includes(pageId) ? record.id : record.lote;
      if (lot) entries = scoped("movimentacoes").filter(entry=>entry.lote===lot);
      else if (pageId==="depositantes") entries = scoped("movimentacoes").filter(entry=>entry.depositante===record.id);
    }
    if (product.id==="advocacia") {
      const processes = pageId==="clientes" ? scoped("processos").filter(item=>item.cliente===record.id).map(item=>item.id) :
        [pageId==="processos"?record.id:record.processo].filter(Boolean);
      entries = scoped("historico").filter(entry=>processes.includes(entry.processo));
    }
    return entries.length ? entries : [{nome:"Situação do registro · "+record.nome,data:record.data,status:record.status}];
  }

  function report(pageId,page,query) {
    if (page.report==="logistica") {
      const depositante = query.get("depositante");
      const de = query.get("de"), ate = query.get("ate");
      const selector = reportSelector("depositante","Depositante",scoped("depositantes").map(item=>[item.id,item.nome]),depositante)+
        '<label class="tn-field"><span>Movimentação desde</span><input name="de" type="date" value="'+e(de)+'"></label>'+
        '<label class="tn-field"><span>Movimentação até</span><input name="ate" type="date" value="'+e(ate)+'"></label>';
      const lots = scoped("lotes").filter(item=>!depositante || item.depositante===depositante);
      const movements = scoped("movimentacoes").filter(item=>(!depositante || item.depositante===depositante) &&
        (!de || item.data>=de) && (!ate || item.data<=ate));
      return title(page.name,"Consulte saldos e movimentações do período demonstrativo.")+reportFilters(pageId,selector)+
        panel(dataTable(["Produto","Lote","Saldo","Localização","Situação"],lots.map(item=>[e(item.nome),e(item.lote),e(item.saldo),e(item.local),badge(item.status)])),"Posição do estoque")+
        panel(dataTable(["Movimentação","Lote","Quantidade","Data"],movements.map(item=>[e(item.nome),e(format("lote",item.lote,item)),e(item.quantidade),e(format("data",item.data))])),"Extrato");
    }
    if (page.report==="recarga") {
      const month = query.get("mes") ?? D.hoje().slice(0,7);
      const station = query.get("estacao");
      const sessions = scoped("sessoes").filter(record=>record.status==="Encerrada" &&
        (!month || record.data.startsWith(month)) && (!station || record.estacao===station));
      const energy = sessions.reduce((sum,item)=>sum+item.energia,0);
      const income = sessions.reduce((sum,item)=>sum+Math.round(item.valor*100),0)/100;
      const selector = reportSelector("estacao","Estação",scoped("estacoes").map(item=>[item.id,item.nome]),station)+
        '<label class="tn-field"><span>Competência</span><input name="mes" type="month" value="'+e(month)+'"></label>';
      return title(page.name,"Acompanhe o consumo e o valor de sessões concluídas no período.")+reportFilters(pageId,selector)+
        panel('<div class="tn-table-head"><strong>'+sessions.length+' sessões · '+e(format("energia",energy))+' · '+e(D.moeda.format(income))+'</strong>'+
        (sessions.length?button("relatorio-csv","Exportar CSV"):"")+'</div>'+
        dataTable(["Estação","Conector","Energia","Valor","Pagamento"],sessions.map(record=>[e(format("estacao",record.estacao)),e(format("conector",record.conector)),
          e(format("energia",record.energia)),e(D.moeda.format(record.valor)),e(record.pagamento)])));
    }
    let empresa = query.get("empresa") || "";
    if (isReadonly()) empresa = "empresa-1";
    else if (empresa && !scoped("empresas").some(item=>item.id===empresa)) empresa = "";
    const month = query.get("mes") ?? D.hoje().slice(0,7);
    const selector = reportSelector("empresa","Empresa",scoped("empresas").map(item=>[item.id,item.nome]),empresa)+
      '<label class="tn-field"><span>Competência</span><input name="mes" type="month" value="'+e(month)+'"></label>';
    const {entries,accounts} = D.ledger(data,empresa,month);
    const money = cents=>D.moeda.format(cents/100);
    let content;
    if (page.report==="razao") content = dataTable(["Histórico","Data","Débito","Crédito","Valor"],
      entries.map(item=>[e(item.nome),e(format("data",item.data)),e(format("debito",item.debito)),e(format("credito",item.credito)),e(D.moeda.format(item.valorDebito))]));
    if (page.report==="balancete") content = dataTable(["Código","Conta","Débito","Crédito","Saldo"],
      accounts.map(account=>[e(account.codigo),e(account.nome),e(money(account.debito)),e(money(account.credito)),e(money(account.debito-account.credito))]));
    if (page.report==="dre") {
      const receita = accounts.filter(item=>item.natureza==="Receita").reduce((sum,item)=>sum+item.credito-item.debito,0);
      const despesa = accounts.filter(item=>item.natureza==="Despesa").reduce((sum,item)=>sum+item.debito-item.credito,0);
      content = dataTable(["Grupo","Valor"],[["Receitas",e(money(receita))],["Despesas",e(money(despesa))],["Resultado do período",e(money(receita-despesa))]]);
    }
    return title(page.name,"Relatório atualizado pelos lançamentos do ambiente.")+reportFilters(pageId,selector)+
      panel('<div class="tn-table-head"><strong>'+entries.length+' '+(entries.length===1?"lançamento":"lançamentos")+'</strong>'+
        button("relatorio-csv","Exportar CSV")+'</div>'+content);
  }

  function reportSelector(name,label,options,value) {
    return '<label class="tn-field"><span>'+label+'</span><select name="'+name+'">'+selectOptions(options,value,"Todos")+'</select></label>';
  }

  function reportFilters(path,selector) {
    return panel('<form class="tn-filter" data-form="relatorio"><div class="tn-form-grid">'+selector+'</div><div class="tn-form-footer">'+
      link(route(path),"Limpar","button secondary")+'<button class="button primary">Aplicar</button></div><p class="tn-form-error" role="alert" hidden></p></form>');
  }

  function stationMap() {
    const stations = scoped("estacoes");
    const plugs = scoped("conectores");
    const cards = stations.map((station,index)=>{
      const total = plugs.filter(item=>item.estacao===station.id);
      const available = total.filter(item=>item.status==="Disponível").length;
      return '<article><span class="tn-station-mark" aria-hidden="true">'+(index+1)+'</span><div>'+
        link(route("estacoes/detalhe/"+station.id),station.nome,"tn-cell-link")+
        '<p>'+e(station.cidade)+' · '+e(station.endereco)+'</p>'+badge(available+" de "+total.length+" conectores disponíveis")+'</div></article>';
    });
    return title("Mapa da rede","Selecione uma estação para consultar conectores e iniciar uma recarga de teste.")+
      panel(cards.length?'<div class="tn-stations">'+cards.join("")+'</div>':empty("Nenhuma estação cadastrada"),"Rede de demonstração");
  }

  const visiblePages = () => domain.menu.flatMap(([title,ids])=>ids.map(id=>[id,pageOf(id),title])).filter(([,page])=>canView(page));
  function dashboard() {
    const first = visiblePages().filter(([,page])=>page.columns || page.notice).slice(0,4);
    const entries = first.map(([id,page])=>link(route(id),page.name,"tn-metric-link")+
      '<strong>'+ (page.notice ? "Consulta" : scoped(page.store || id).length)+'</strong>');
    const tiles = first.map(([id,page])=>link(route(id),page.name+" →","tn-quick"));
    return '<section class="tn-hero"><div><p>Ambiente demonstrativo</p><h1>'+e(product.nome)+'</h1><p>'+e(product.descricao)+'</p>'+
      link(route("guia"),"Abrir fluxo guiado","button primary")+'</div>'+mark("tn-hero-mark")+'</section>'+
      '<section class="tn-metrics" aria-label="Indicadores">'+entries.map(content=>'<article>'+content+'</article>').join("")+'</section>'+
      panel('<div class="tn-quick-grid">'+tiles.join("")+'</div>',"Acesso rápido")+
      panel('<p class="tn-hint">Consulte campos, ações e variações das três referências deste segmento.</p>'+
      link(route("mapa"),"Mapa de telas","button secondary"),"Inventário do segmento");
  }

  function guide() {
    return title("Fluxo guiado",product.nome)+panel('<ol class="tn-guide">'+domain.guide.filter(path=>canView(pageOf(path))).map(path=>'<li>'+
      link(route(path,"guia=1"),pageOf(path).name,"tn-cell-link")+'</li>').join("")+'</ol>');
  }

  function access() {
    const fields = [
      {id:"nome",label:"Nome de demonstração",type:"text",value:"Equipe de teste",required:true},
      {id:"role",label:"Perfil",type:"select",values:domain.roles,required:true},
      {id:"org",label:"Empresa",type:"select",values:companies,required:true},
      {id:"unit",label:"Unidade",type:"select",values:units,required:true},
    ];
    current.contextFields = fields;
    if (O) return O.access(fields,{...session,role:sessionRole(),org:org(),unit:unit()},brandPath);
    return '<div class="tn-entry"><section class="tn-entry-brand">'+mark("tn-entry-symbol")+
      '<p>Ambiente demonstrativo</p><h1>'+e(product.nome)+'</h1><p>'+e(product.descricao)+'</p></section>'+
      panel('<header class="tn-entry-head">'+link("../index.html","← Catálogo de sistemas","text-link")+
      '<img class="tn-entry-lockup" src="'+brandPath+'logomarca.png" alt="Tonni '+e(product.nome)+'">'+
      '<h2>Acesse o ambiente</h2><p>Escolha um perfil e um contexto de demonstração.</p></header>'+
      form("contexto",fields,{...session,role:sessionRole(),org:org(),unit:unit()},{},"Abrir ambiente"),"","tn-entry-form")+'</div>';
  }

  function restricted(back = "") {
    return title("Acesso restrito","",back)+panel(empty("Acesso restrito","Esta operação está disponível em outro perfil de demonstração.",link(route("entrar"),"Trocar perfil","button secondary")));
  }

  function shell(content) {
    const [path] = current.parts;
    const menu = domain.menu.map(([group,ids])=>{
      const pages = ids.filter(id=>canView(pageOf(id)));
      if (O && pages.length) {
        const expanded = pages.includes(path) || path==="painel" && ["Atendimento","Clientes e clínica"].includes(group);
        return '<details class="tn-nav-group ot-nav-group"'+(expanded?" open":"")+'><summary>'+e(group)+'</summary>'+
          pages.map(id=>nav(id,pageOf(id).name,path)).join("")+'</details>';
      }
      return pages.length?'<div class="tn-nav-group"><p>'+e(group)+'</p>'+pages.map(id=>nav(id,pageOf(id).name,path)).join("")+'</div>':"";
    }).join("");
    const roleSelector = !E ? '<label class="tn-role"><span class="sr-only">Perfil de demonstração</span><select data-role>'+
      selectOptions(domain.roles,sessionRole())+'</select></label>' : '<span class="tn-public-label">Consulta pública</span>';
    const contextText = publicMode ? product.nome : companies.find(item=>item[0]===org())[1]+" / "+units.find(item=>item[0]===unit())[1];
    return '<div class="tn-shell'+(collapsed?" is-collapsed":"")+'"><aside class="tn-sidebar'+(drawer?' is-open':"")+'" id="tn-menu">'+
      '<a class="tn-brand" href="../index.html">'+mark("tn-sidebar-symbol")+'<span>tonni<span class="tn-brand-dot">.</span><small>'+
      e(product.nome)+'</small></span></a><nav class="tn-navigation" aria-label="Menu do produto">'+nav("painel","Visão geral",path)+menu+
      '<div class="tn-nav-group"><p>Referências</p>'+nav("mapa","Mapa de telas",path)+nav("guia","Fluxo guiado",path)+'</div></nav>'+
      '<footer class="tn-side-footer"><i></i> Dados de demonstração</footer></aside><div class="tn-work">'+
      '<header class="tn-top"><button class="button secondary tn-mobile-menu" type="button" data-action="menu" aria-controls="tn-menu" aria-expanded="'+drawer+'">Menu</button>'+
      '<span class="tn-context">'+e(contextText)+'</span><div class="tn-top-tools">'+
      '<button class="button secondary tn-search" type="button" data-action="busca"><span aria-hidden="true" class="icon icon-search"></span> Buscar <kbd>Ctrl+K</kbd></button>'+
      (O && canView(pageOf("notificacoes"))?link(route("notificacoes"),"Avisos","button secondary ot-notice-link",'aria-label="Notificações da loja"') : "")+
      roleSelector+'<details class="tn-settings"><summary>Opções</summary><div>'+
      (!publicMode?link(route("entrar"),"Trocar ambiente","text-link"):"")+
      (O && canView(pageOf("base-conhecimento"))?link(route("base-conhecimento"),"Central de ajuda","text-link"):"")+
      (!O || sessionRole()==="Administrador"?button("restaurar","Restaurar dados", "button secondary"):"")+
      (!publicMode?button("sair","Sair","button secondary"):"")+'</div></details></div></header>'+
      '<main id="conteudo" tabindex="-1" class="tn-main">'+
      (notice && noticePath===location.hash ? '<p class="'+(noticeKind==="alert"?"tn-form-error":"tn-notice")+'" role="'+noticeKind+'">'+e(notice)+'</p>' : "")+
      guideBar()+content+'</main></div></div>';
  }

  function nav(id,text,path) {
    const active = id===path || id==="mapa" && path==="inventario";
    return link(route(id),text,"tn-nav-link"+(active?" active":""),active?'aria-current="page"':"");
  }

  function guideBar() {
    const ids = domain.guide.filter(id=>canView(pageOf(id)));
    const step = ids.indexOf(current.parts[0]);
    if (!current.query.has("guia") || step<0) return "";
    const move = (index,label) => ids[index] ? link(route(ids[index],"guia=1"),label,"button secondary") : "";
    return '<nav class="tn-guide-bar" aria-label="Etapas da demonstração"><strong>Etapa '+(step+1)+' de '+ids.length+
      '</strong><div class="tn-actions">'+move(step-1,"Anterior")+move(step+1,"Próxima etapa")+
      link(route(current.parts.join("/")),"Sair do fluxo","button secondary")+'</div></nav>';
  }

  function render() {
    current = parseLocation();
    const [path,part,id] = current.parts;
    const query = current.query;
    const page = pageOf(path);
    let content;
    if (loadingError) content = title("Armazenamento indisponível")+panel(empty("Tente abrir novamente",loadingError,button("atualizar","Tentar novamente")));
    else if (isPortal()) content = path==="foto-movel"?O.mobileCapture(current):O.portal(current,opticalContext());
    else if (path==="painel") content = O ? O.dashboard(current,scoped,opticalContext()) : dashboard();
    else if (path==="mapa") content = I.mapPage(query);
    else if (path==="inventario") content = I.screenPage(current.parts,query,data,isReadonly());
    else if (path==="guia") content = guide();
    else if (path==="sala" && V) content = V.renderRoom(current);
    else if (page && !canView(page)) content = restricted();
    else if (O && !part && O.special.has(path)) content = O.renderSpecial(path,current,scoped,opticalContext());
    else if (page?.notice) content = part==="detalhe" ? E.renderDetail(path,id,query) : E.renderList(path,query,page.name);
    else if (page?.stationMap) content = stationMap();
    else if (page?.roomEntry) content = V.entry(current);
    else if (page?.roomPreferences) content = V.preferencePage(current);
    else if (page?.report) content = report(path,page,query);
    else if (page && (part==="novo" || part==="detalhe" || part==="editar")) content = recordPage(path,page,current.parts,query);
    else if (page) content = listPage(path,page,query);
    else if (path!=="entrar") content = title("Página indisponível")+panel(empty("Confira o endereço","",link(route("painel"),"Voltar à visão geral","button primary")));
    root.innerHTML = (path==="entrar" && !loadingError ? '<main id="conteudo" tabindex="-1">'+access()+'</main>':
      isPortal() ? '<main id="conteudo" class="tn-main ot-portal" tabindex="-1">'+content+'</main>' : shell(content))+
      '<dialog class="tn-dialog" aria-labelledby="tn-dialog-title"></dialog>';
    for (const form of root.querySelectorAll(".tn-form")) syncForm(form);
    renderedHash = location.hash;
  }

  function syncForm(form) {
    for (const item of form.querySelectorAll("[data-hide-if],[data-show-if]")) {
      const input = item.querySelector("input,select,textarea");
      const controller = form.elements.namedItem(item.dataset.hideIf || item.dataset.showIf);
      if (!input || !controller) continue;
      const hidden = item.dataset.hideIf ? controller.checked : !controller.checked;
      item.hidden = hidden;
      input.disabled = hidden;
      input.required = !hidden && (input.dataset.required==="1" || input.name==="senha" && !form.dataset.senhaExistente);
    }
    for (const select of form.querySelectorAll("select[data-depends]")) {
      const dependency = select.dataset.depends;
      const parent = form.elements.namedItem(dependency)?.value;
      const active = select.value;
      const records = parent?scoped(select.dataset.reference).filter(item=>item[dependency]===parent):[];
      select.innerHTML = selectOptions(records.map(item=>[item.id,[item.nome,item.status,...(O?[]:[format("tarifa",item.tarifa)])].join(" · ")]),active,"Selecione");
    }
    if (O) O.sync(form);
  }

  function search() {
    const origin = document.activeElement;
    const dialog = showDialog("Buscar no produto",'<div class="tn-dialog-content"><label class="tn-field"><span>Buscar tela, campo ou ação</span>'+
      '<input type="search" data-search placeholder="Digite para buscar"></label><div class="tn-search-results"></div></div>',origin);
    const input = dialog.querySelector("[data-search]");
    const results = dialog.querySelector(".tn-search-results");
    const update = () => {
      const q = normalize(input.value).trim();
      const pages = visiblePages().filter(([,page])=>normalize(page.name).includes(q)).slice(0,8).map(([id,page])=>link(route(id),page.name,"tn-search-result"));
      const sources = q.length>=2?I.screens.filter(({screen}) =>
        normalize([screen.titulo,...screen.campos.map(field=>field.rotulo),...screen.acoes].join(" ")).includes(q)).slice(0,8):[];
      results.innerHTML = [...pages,...sources.map(({system,screen})=>link(I.hashOf(system,screen),screen.titulo+" · "+system.nome,"tn-search-result"))]
        .join("") || '<p class="tn-hint">Nenhuma tela encontrada.</p>';
    };
    input.addEventListener("input",update);
    update();
    input.focus();
  }

  const services = {go,notify,render,mutate,refresh,session:saveSession,showDialog};

  async function onSubmit(element) {
    if (current.path!==parseLocation().path) return;
    const action = element.dataset.form;
    const [path,part,recordId] = current.parts;
    const page = pageOf(path);
    const query = current.query;
    const submittedHash = location.hash;
    if (action==="contexto") {
      const origin = current.origin;
      const values = formValues(element,current.contextFields);
      if (!domain.roles.includes(values.role) || !companies.some(item=>item[0]===values.org) || !units.some(item=>item[0]===values.unit))
        throw new Error("Selecione um perfil, uma empresa e uma unidade válidos.");
      saveSession(values);
      await refresh();
      if (loadingError) return;
      go(origin && origin!==route("entrar") ? origin : route("painel"));
      return;
    }
    if (["lista","relatorio","mapa","editais-filtro"].includes(action)) {
      const values = new URLSearchParams();
      for (const [name,value] of new FormData(element)) if (value.trim() || name==="mes") values.set(name,value.trim());
      if (query.has("guia")) values.set("guia","1");
      if (values.has("de") && values.has("ate") && values.get("de")>values.get("ate"))
        throw new Error("O fim do período precisa ser posterior ou igual ao início.");
      go(route(path,values));
      return;
    }
    if (action.startsWith("vc-") && V) {await V.submit(action,element,current,services);return;}
    if (action.startsWith("ot-") && O) {await O.submit(action,element,current,opticalContext(),services);return;}
    if (action==="inventario" || action==="inventario-excluir") {
      if (isReadonly()) throw new Error("O perfil atual pode apenas visualizar a prévia.");
      const info = I.fieldsAndEvidence(current.parts,false);
      if (!info) throw new Error("A tela do levantamento não está disponível.");
      const deleting = action==="inventario-excluir";
      const selection = query.get("registro");
      const values = deleting ? {} : formValues(element,info.fields.filter(field=>field.type!=="password"));
      let storedID;
      let keepEditing = false;
      await mutate(store=>{
        const inventory = store.inventario ||= {};
        if (!info.managed) {
          if (deleting) delete inventory[info.key];
          else inventory[info.key] = {...values,_submitted:true};
          return;
        }
        const records = I.records(info.source,info.screen,inventory[info.key]);
        const targetId = deleting ? element.dataset.registro : selection || records[0]?.id;
        const previous = records.find(item=>item.id===targetId);
        if (deleting && !previous || !deleting && selection && selection!=="novo" && !previous)
          throw new Error("O registro desta tela já não está disponível.");
        if (deleting) {
          inventory[info.key] = {records:records.filter(item=>item!==previous)};
          if (selection && targetId!==selection) {
            storedID = selection;
            keepEditing = query.get("modo")==="editar";
          }
        }
        else {
          storedID = previous?.id || crypto.randomUUID();
          const originalFiles = Object.fromEntries(info.fields.filter(field=>field.type==="file" && !values[field.id] && previous?.values[field.id])
            .map(field=>[field.id,previous.values[field.id]]));
          const next = {id:storedID,values:{...originalFiles,...values}};
          inventory[info.key] = {records:previous?records.map(item=>item===previous?next:item):[...records,next]};
        }
      });
      if (location.hash!==submittedHash) return;
      if (info.managed) go(I.recordHref(info.source,info.screen,query,storedID,keepEditing));
      notify(deleting?"Registro da prévia removido.":info.managed?"Registro da prévia salvo.":"Exemplo salvo neste ambiente.");
      return;
    }
    if (action==="novo" || action==="editar") {
      if (!page || !canView(page) || !canCreate(page)) throw new Error("Operação indisponível para este perfil.");
      const previous = action==="editar" ? scoped(page.store || path).find(item=>item.id===recordId) : null;
      if (action==="editar") {
        const management = C.availability(data,product.id,path,page,previous);
        if (!management || management.editReason) throw new Error(management?.editReason || "Edição indisponível para este registro.");
      }
      const fields = previous ? C.fields(product.id,path,page,previous) : page.fields;
      const values = formValues(element,fields);
      if (O) {
        Object.assign(values,O.readGrids(element,path,previous));
        if (path==="importacao" && values.arquivo) values.previa = await O.readImport(values);
        if (path==="retornos-bancarios" && values.arquivo) values.linhasRetorno = await O.parseReturn(values.arquivo.blob);
      }
      let record;
      const ctx = O && opticalContext();
      await mutate(store=>{
        for (const field of fields) {
          if (field.type==="reference" && values[field.id] && !(O ? O.scoped(field.source,store,ctx.unit) : scoped(field.source,store)).some(record=>
            record.id===values[field.id] && (!field.states || field.states.includes(record.status)) &&
            (!field.depends || record[field.depends]===values[field.depends])))
            throw new Error("Atualize o campo "+field.label+" e selecione um registro do ambiente atual.");
        }
        if (O) record = action==="novo" ? O.create(store,path,values,ctx) :
          O.edit(store,path,recordId,fields,values,ctx,Number(element.dataset.revisao));
        else if (action==="novo") record = D.create(store,product.id,path,values);
        else record = C.applyEdit(store,product.id,path,page,recordId,fields,values);
      });
      if (location.hash!==submittedHash) return;
      if (action==="editar" && query.get("origem")==="lista") go(route(path,listQueryOf(query)));
      else go(route(path+"/detalhe/"+record.id,query));
      notify("Registro salvo.");
      return;
    }
    if (action==="excluir") {
      const targetId = element.dataset.registro;
      if (!canManage(page,path) || !scoped(page.store || path).some(item=>item.id===targetId))
        throw new Error("Exclusão indisponível para este perfil.");
      const ctx = O && opticalContext();
      await mutate(store=>O ? O.remove(store,path,targetId,ctx) : C.remove(store,product.id,path,page,targetId));
      if (location.hash===submittedHash) {
        go(route(path,listQueryOf(query)));
        notify("Registro excluído.");
      }
      return;
    }
    if (action==="dominio") {
      const collection = page.store || path;
      const item = scoped(collection).find(record=>record.id===recordId);
      const spec = page.actions.find(candidate=>candidate.id===element.dataset.alvo);
      if (!item || !spec || !actionAllowed(spec,item)) throw new Error("A ação já não está disponível neste registro.");
      const values = formValues(element,spec.fields);
      const ctx = O && opticalContext();
      await mutate(store=>O ? O.act(store,path,recordId,spec.id,values,ctx) : D.act(store,product.id,path,collection,recordId,spec.id,values));
      if (location.hash===submittedHash) notify(spec.name+" · Concluído.");
    }
  }

  function exportTable(name, table) {
    const headers = Array.from(table.querySelectorAll("th"),cell=>cell.innerText);
    const rows = Array.from(table.querySelectorAll("tbody tr"),row=>Array.from(row.cells,cell=>cell.innerText));
    U.download(name+".csv",U.csv(headers,rows),"text/csv;charset=utf-8");
  }

  async function onAction(name,node) {
    const [path,,id] = current.parts;
    const page = pageOf(path);
    const dialog = root.querySelector("dialog");
    if (name==="dialog-close") {dialog.close();return;}
    if (name==="menu") {
      toggleMenu(node);
      return;
    }
    if (name==="busca") {search();return;}
    if (name==="atualizar") {await refresh();return;}
    if (name==="sair") {saveSession(null); go(route("entrar"));return;}
    if (name==="restaurar") {
      if (O && sessionRole()!=="Administrador") return;
      showDialog("Restaurar dados de exemplo",'<div class="tn-dialog-content"><p>Os registros adicionados neste produto serão removidos do navegador.</p>'+
        '<div class="tn-form-footer">'+button("dialog-close","Cancelar")+button("confirmar-restauro","Restaurar","button danger")+'</div></div>',node);
      return;
    }
    if (name==="confirmar-restauro") {
      if (O && sessionRole()!=="Administrador") return;
      await D.resetProduct(product.id);
      await refresh();
      go(route("painel"));
      notify("Dados de exemplo restaurados.");
      return;
    }
    if (name==="registro-excluir") {
      if (current.path!==parseLocation().path || !canManage(page,path)) return;
      const record = scoped(page.store || path).find(item=>item.id===node.dataset.registro);
      const management = C.availability(data,product.id,path,page,record);
      if (!management || management.removeReason) return;
      showDialog("Excluir registro",'<div class="tn-dialog-content"><p>Remover <strong>'+e(record.nome)+
        '</strong> dos registros deste ambiente?</p>'+
        form("excluir",[],{},{},"Excluir",button("dialog-close","Cancelar"),'data-registro="'+e(record.id)+'"')+'</div>',node,"tn-delete-dialog");
      return;
    }
    if (name==="relatorio-csv") {
      const table = root.querySelector(".tn-main .tn-table");
      if (table) exportTable(path,table);
      else notify("Nenhum registro para exportar.");
      return;
    }
    if (name==="csv") {
      const rows = filtered(path,current.query).map(item=>page.columns.map(key=>format(key,item[key],item)));
      U.download(path+".csv",U.csv(page.columns.map(key=>label(key,page)),rows),"text/csv;charset=utf-8");
      return;
    }
    if (name.startsWith("dom-")) {
      const action = page?.actions?.find(item=>item.id===name.slice(4));
      const record = scoped(page.store || path).find(item=>item.id===id);
      if (!action || !record || !actionAllowed(action,record)) return;
      showDialog(action.name,'<div class="tn-dialog-content">'+(!action.fields.length?'<p>Confirme para atualizar este registro.</p>':"")+
        form("dominio",action.fields,formDefaults(action.fields),formContext,"Confirmar",button("dialog-close","Cancelar"),
          'data-alvo="'+e(action.id)+'"')+'</div>',node);
      return;
    }
    if (name.startsWith("anexo-")) {
      const attachment = scoped(page.store || path).find(item=>item.id===id)?.arquivo;
      if (!attachment?.blob) return;
      if (name==="anexo-download") U.download(attachment.name,attachment.blob);
      else if (attachment.blob.type.startsWith("text/")) showDialog(attachment.name,'<pre class="tn-attachment">'+e(await attachment.blob.text())+'</pre>',node);
      else if (/^image\/(png|jpeg|gif|webp|avif)$/.test(attachment.blob.type)) {
        const url = URL.createObjectURL(attachment.blob);
        const box = showDialog(attachment.name,'<img class="tn-attachment-image" src="'+e(url)+'" alt="'+e(attachment.name)+'">',node);
        box.addEventListener("close",()=>URL.revokeObjectURL(url),{once:true});
      } else U.download(attachment.name,attachment.blob);
      return;
    }
    if (name.startsWith("ed-") && E) {
      if (name==="ed-open") showDialog("Instrumento de exemplo",'<pre class="tn-attachment">'+e(E.fileText(path,id))+'</pre>',node);
      else if (name==="ed-file") U.download("instrumento-"+id+".txt",E.fileText(path,id));
      else E.exportData(name,path,current.query);
      return;
    }
    if (name.startsWith("vc-") && V) {await V.act(name,node,current,services);return;}
    if (name.startsWith("ot-") && O) {await O.actUI(name,node,current,opticalContext(),services);return;}
    if (name==="iv-export" && path==="mapa") {I.exportMatrix();return;}
    if (name.startsWith("iv-")) {
      const inventory = I.fieldsAndEvidence(current.parts,isReadonly());
      const element = root.querySelector('form[data-form="inventario"]');
      if (name==="iv-focus") root.querySelector("main")?.focus();
      else if (name==="iv-menu") toggleMenu();
      else if (name==="iv-refresh") {await refresh();notify("Prévia atualizada.");}
      else if (name==="iv-new-record" && inventory?.managed && !isReadonly())
        go(I.recordHref(inventory.source,inventory.screen,current.query,"novo"));
      else if (name==="iv-fields") {
        if (element) element.querySelector("input, select, textarea")?.focus();
        else if (/^(edit|editar)\b/.test(normalize(node.dataset.value))) root.querySelector("[data-iv-edit]")?.click();
      }
      else if (name==="iv-layout") {
        const table = root.querySelector("[data-screen-id] .tn-table");
        const columns = Array.from(table.querySelectorAll("thead th"),cell=>cell.textContent);
        for (const row of table.tBodies[0].rows) for (const cell of row.cells) cell.dataset.column = columns[cell.cellIndex];
        table.classList.toggle("tn-as-cards",normalize(node.dataset.value)!=="tabela");
      } else if (name==="iv-evidence") {
        const source = root.querySelector('[data-screen-id] a[target="_blank"]');
        showDialog("Consulte a origem",'<div class="tn-dialog-content">'+link(source?.href || "#","Abrir análise de referência","button primary",'target="_blank" rel="noopener"')+'</div>',node);
      } else if (name==="iv-copy") {
        const box = showDialog("Link da tela",'<div class="tn-dialog-content"><label class="tn-field"><span>Copie este endereço</span>'+
          '<input type="text" spellcheck="false" readonly value="'+e(location.href)+'"></label></div>',node);
        box.querySelector("input").select();
      } else if (name==="iv-delete") {
        if (!inventory || isReadonly() || current.path!==parseLocation().path) return;
        const stored = data.inventario?.[inventory.key];
        let targetId = "";
        let message = "O registro será removido deste ambiente.";
        if (inventory.managed) {
          const records = I.records(inventory.source,inventory.screen,stored);
          const requested = node.dataset.registro || current.query.get("registro") || records[0]?.id;
          const index = records.findIndex(record=>record.id===requested);
          if (index===-1) return;
          targetId = records[index].id;
          message = "Remover <strong>"+e(I.recordTitle(records[index],inventory.fields,index))+"</strong> deste ambiente?";
        } else if (!stored) {
          notify("Ainda não há exemplo salvo para esta tela.");
          return;
        }
        showDialog("Remover registro da prévia",'<div class="tn-dialog-content"><p>'+message+'</p>'+
          form("inventario-excluir",[],{},{},"Remover",button("dialog-close","Cancelar"),'data-registro="'+e(targetId)+'"')+'</div>',node,"tn-delete-dialog");
      } else if (name==="iv-reset" && element) {
        for (const input of element.elements) {
          if (input.matches('button')) continue;
          if (["checkbox","radio"].includes(input.type)) input.checked = false;
          else input.value = "";
        }
      } else if (name==="iv-form") {
        if (element) element.requestSubmit();
        else if (inventory?.managed && !isReadonly()) notify("Abra a edição ou crie um registro para salvar.");
      }
      else if (name==="iv-export" || name==="iv-xlsx") {
        const rows = inventory.screen.campos.map(field=>[field.rotulo,field.tipo,field.obrigatorio,field.formato]);
        const headers = ["Campo","Tipo","Obrigatoriedade","Formato"];
        if (name==="iv-xlsx") U.download(inventory.screen.id+".xlsx",U.xlsx([headers,...rows]),
          "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        else U.download(inventory.screen.id+".csv",U.csv(headers,rows),"text/csv;charset=utf-8");
      } else if (name==="iv-print") window.print();
      else showDialog(node.dataset.value || "Ação observada",'<div class="tn-dialog-content"><p>Este controle está no levantamento. Seu efeito específico permanece no inventário para implementação.</p></div>',node);
    }
  }

  function toggleMenu(node = root.querySelector(".tn-mobile-menu")) {
    if (matchMedia(O?"(max-width: 1023px)":"(max-width: 800px)").matches) {
      drawer = !drawer;
      root.querySelector(".tn-sidebar")?.classList.toggle("is-open",drawer);
      node?.setAttribute("aria-expanded",String(drawer));
    } else {
      collapsed = !collapsed;
      root.querySelector(".tn-shell")?.classList.toggle("is-collapsed",collapsed);
    }
  }

  root.addEventListener("submit",async event=>{
    const element = event.target.closest("form[data-form]");
    if (!element) return;
    event.preventDefault();
    if (submitting) return;
    submitting = true;
    const submit = element.querySelector('button[type="submit"],button:not([type])');
    if (submit) submit.disabled = true;
    try {await onSubmit(element);} catch (error) {U.formError(element,error.message);}
    finally {
      submitting = false;
      if (submit) submit.disabled = false;
    }
  });
  root.addEventListener("click",async event=>{
    const node = event.target.closest("[data-action]");
    if (!node || node.disabled) return;
    node.disabled = true;
    try {await onAction(node.dataset.action,node);} catch (error) {notify(error.message,"alert");}
    finally {node.disabled = false;}
  });
  root.addEventListener("change",event=>{
    if (event.target.matches("[data-role]")) {
      const role = event.target.value;
      if (domain.roles.includes(role)) {
        const names = session?.nomes || {};
        const name = V ? names[role] || (role==="Organizador"?"Organizador Tonni":"") : session?.nome;
        notice = "";
        saveSession({role,nome:name,sala:null,midia:null});
        if (current.parts[0]==="sala" && V && role!=="Organizador") {
          const room = D.find(data,"reunioes",current.parts[1]);
          go(route("participar",new URLSearchParams(room?{codigo:room.codigo}:{})));
        } else render();
      }
    }
    const form = event.target.closest(".tn-form");
    if (form) syncForm(form);
  });
  if (O) {
    root.addEventListener("input",event=>{
      const form = event.target.closest(".tn-form");
      if (form) O.sync(form);
    });
  }
  document.addEventListener("keydown",event=>{
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase()==="k" && current?.parts[0]!=="entrar" && !isPortal()) {
      event.preventDefault();
      search();
    }
  });
  document.querySelector(".skip-link").addEventListener("click",event=>{
    event.preventDefault();
    root.querySelector("main")?.focus();
  });
  window.addEventListener("hashchange",event=>{
    if (new URL(event.newURL).hash!==location.hash) return;
    scrollPositions.set(new URL(event.oldURL).hash, window.scrollY);
    if (noticePath!==location.hash) notice = "";
    const needsRender = drawer || renderedHash!==location.hash;
    drawer = false;
    if (O && loadedContext!==context()) {
      refresh();
      return;
    }
    if (needsRender) render();
    window.scrollTo({top:scrollPositions.get(location.hash) || 0,behavior:"instant"});
    root.querySelector("main")?.focus({preventScroll:true});
  });
  root.innerHTML = '<main id="conteudo" class="tn-main" role="status"><p>Abrindo o ambiente…</p></main>';
  refresh();
})();
