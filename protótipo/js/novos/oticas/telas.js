"use strict";

(() => {
  const O = window.TonniOticas;
  const D = window.TonniDados;
  const U = window.TonniUI;
  const {escape:e,link,route,panel,title,button,badge,empty,dataTable,selectOptions,formFields,normalize} = U;
  const selected = (data,member,id) => D.find(data,member,id);
  const names = {clientes:"Cliente",receitas:"Receitas e exames","ordens-servico":"Pedidos","documentos-cliente":"Anexos"};
  const references = {
    receita:"receitas",lente:"lentes",os:"ordens-servico",produto:"produtos",responsavel:"equipe",medico:"medicos",fornecedor:"fornecedores",
    laboratorio:"laboratorios",categoria:"categorias",convenio:"convenios",venda:"vendas",titulo:"receber",
  };
  const referenceSources = new Map();
  for (const page of Object.values(O.pages)) for (const field of page.fields) if (field.source) {
    if (!referenceSources.has(field.id)) referenceSources.set(field.id,new Set());
    referenceSources.get(field.id).add(field.source);
  }
  const today = () => D.hoje();
  const real = value => D.moeda.format(Number(value || 0));
  const shortcuts = [
    [/^acesso|^entrada|^login|entrar|^entre |onboarding|confirma.*e-mail|criar conta|senha|ativacao/,"entrar"],
    [/^inicio|^home|dashboard|painel|visao geral|daily overview|app navigation|otica exemplo/,"painel"],
    [/mapas? e rotas|otimizacao de rotas|roteiro/,"roteiros"],
    [/contas? a receber|crediario|parcelas? em aberto|recibo de baixa|regua|cobranca|registrar recebimento|cheque|register payment|record payment|recebimento de titulo/,"receber"],
    [/contas? a pagar|despesas?|expenses?|supplier payment/,"pagar"],
    [/contas? financeiras|formas? de pagamento|meios? de pagamento|taxas?|payment method/,"contas"],
    [/conciliac|ofx/,"conciliacao"],
    [/nf-e|nfc-e|nfs-e|configuracao fiscal|emitente|fiscais|fiscal|nota[s]? (emitida|recebida)|contingencia|new document|accounting/,"fiscal"],
    [/comiss|folha|payroll|fechamento mensal/,"fechamentos"],
    [/caixa|drawer/,"caixa"],
    [/fornecedor|supplier/,"fornecedores"],
    [/recepcao|check-in|ponto de venda|checkout|balcao|quick sale|^pdv$/,"pdv"],
    [/orcamento|preco da lente|comparativo|quote/,"orcamentos"],
    [/kanban|producao|pickups|retirada/,"producao"],
    [/acompanhe seu oculos|portal do cliente/,"acompanhar"],
    [/pedido.*laboratorio|laboratorio|sysoticalab/,"laboratorios"],
    [/garantia|revisao/,"garantias"],
    [/reparo|troca|repair|service case/,"reparos"],
    [/ordem de servico|ordens de servico|agenda e os|conferir o par|^os\b|\bda os\b|\bnova os\b|\bda ordem\b/,"ordens-servico"],
    [/venda|sales (order|& orders)|receipt|recibo/,"vendas"],
    [/receita|prescri[cç]|prescription/,"receitas"],
    [/exame|eye health|refraction|fitting|binocular|optometrist|clinical|glasses|eye exam/,"exames"],
    [/medic[oa]|prescritor/,"medicos"],
    [/anexo|attachment|documento do cliente|encaminhamento/,"documentos-cliente"],
    [/duplicata|customer|paciente|cliente|ficha/,"clientes"],
    [/agenda|calendar|appoint|agendar|schedule|marcar horario|disponibilidade e bloqueios/,"agenda"],
    [/retorno|follow.up|lembrete|recall/,"retornos"],
    [/conversa|whatsapp|marketing|crm/,"conversas"],
    [/tarefa|team notes|sticky board|notes & shortages/,"tarefas"],
    [/cashback/,"cashback"],[/convenios?/,"convenios"],
    [/categ|grife|tipos de unidade|material|tratamento|faixa de grau|lens measure/,"categorias"],
    [/variante|etiqueta|label printing|barcodes/,"variantes"],
    [/transfer/,"transferencias"],[/contagem|counts|inventario/,"inventarios"],
    [/moviment|stock history|history of stock/,"movimentos"],
    [/compras?|entrada de mercadoria|purchase|receiv.*stock/,"compras"],
    [/estoque|inventory|stock/,"estoque"],[/lente|lens/,"lentes"],[/produto|armacao|product/,"produtos"],
    [/presenca|ponto|attendance|deduc/,"presencas"],
    [/permiss|usuario|password|devices|security|dispositivo/,"usuarios"],
    [/equipe|funcionario|colaborador|staff|employee/,"equipe"],
    [/relatorio|report|estatistic|statistic|insights|\bdre\b|ranking|metas|yearly totals/,"relatorios"],
    [/loja|filial|branches|contexto|perfil da otica|dados da otica|meus dados|multio[tó]icas/,"lojas"],
    [/integrac|backup|contato comercial|configurac|settings|plano|assinatura|assistente|notificac|atendente automatico|atendente de ia/,"integracoes"],
    [/importa|exporta|import from excel/,"importacao"],[/suporte|support|contact us|chamado|central de ajuda/,"chamados"],
  ];
  const lincePaths = {"S-25":"producao","S-26":"producao","S-31":"compras","S-34":"clientes","S-36":"fechamentos",
    "S-41":"config-fiscal","S-64":"ordens-servico","S-66":"ordens-servico","S-68":"ordens-servico","S-71":"ordens-servico",
    "D-14":"ordens-servico","D-17":"ordens-servico","D-20":"ordens-servico","D-45":"config-fiscal","D-47":"fiscal","D-48":"fiscal"};
  function routeFor(screen,system) {
    if (screen.rota) return screen.rota;
    const label = normalize(screen.titulo || "");
    if (system?.id==="linceia" && lincePaths[screen.id]) return lincePaths[screen.id];
    if (system?.id==="brnamgy" && /^areas?\b|^birthdays?$/.test(label)) return "clientes";
    if (system?.id==="brnamgy" && /^control panel/.test(label)) return "usuarios";
    if (label.includes("configuracao fiscal") || label.includes("config. fiscal")) return "config-fiscal";
    const exact = shortcuts.find(([pattern])=>pattern.test(label));
    return exact?.[1] || (screen.id?.startsWith("P-")?"entrar":undefined);
  }
  const fieldAliases = {
    "customer":"cliente","customer name":"nome","patient":"cliente","name":"nome","status":"status",
    "date":"data","phone":"telefone","mobile":"telefone","email":"email","e-mail":"email","notes":"obs",
    "observacao":"obs","observacoes":"obs","supplier":"fornecedor","barcode":"barra","lens type":"tipo",
    "brand":"marca","model":"modelo","color":"cor","material":"material","index":"indice","coating":"tratamento",
    "quantity":"quantidade","amount":"valor","total":"valor","balance due":"saldo","due date":"prazo",
    "payment method":"meio","optometrist":"responsavel","bridge":"ponte","temple length":"haste",
  };
  const normalizeField = label => normalize(label).replace(/\s*\*\s*$/,"").trim();
  function bindField(path,observed) {
    const page = O.pages[path];
    if (!page) return null;
    const given = normalizeField(observed.rotulo);
    const canonical = page.fields.find(field=>normalizeField(field.label)===given) ||
      page.fields.find(field=>field.id===fieldAliases[given]);
    return canonical ? {pagina:path,controle:"tn-"+canonical.id,rotulo:canonical.label,condicao:canonical.variant || canonical.depends || null} : null;
  }
  function format(key,value,record,data) {
    if (key==="loja" || key==="destino") return O.unidades.find(([id])=>id===value)?.[1];
    if (typeof value==="number" && /^(saldo|sinal|sinalPago|lucro|abertura|conferido|esperado|desconto|credito|frete|liquido|acrescimo|bruto)$/.test(key)) return real(value);
    if (typeof value==="string") for (const source of referenceSources.get(key) || []) {
      const entry = D.find(data,source,value);
      if (entry) return entry.nome;
    }
    if (!value || !references[key]) return undefined;
    return selected(data,references[key],value)?.nome;
  }
  function matches(record,query,useListDate=false) {
    const day = record.inicio?.slice(0,10) || record.data;
    return (!query.has("cliente") || record.cliente===query.get("cliente")) &&
      (!query.has("profissional") || record.responsavel===query.get("profissional")) &&
      (!query.has("hoje") || day===today()) &&
      (useListDate || (!query.has("de") || day>=query.get("de")) && (!query.has("ate") || day<=query.get("ate")));
  }

  function access(fields,values,brandPath) {
    return '<div class="ot-entry"><section class="ot-entry-form">'+link("../index.html","Catálogo de sistemas","text-link")+
      '<img class="ot-wordmark" src="'+brandPath+'logomarca.png" alt="Tonni Óticas" width="440" height="200">'+
      '<h1>Área de trabalho</h1><p>Escolha a loja e o perfil para entrar.</p>'+
      U.form("contexto",fields.map(field=>field.id==="unit"?{...field,label:"Loja"}:field),values,{},"Entrar")+
      '<div class="ot-entry-links">'+link(route("acompanhar"),"Acompanhar um pedido","text-link")+
      '<span>Ambiente com dados de demonstração</span></div></section>'+
      '<figure class="ot-entry-photo"><img src="'+brandPath+'entrada-casal.jpg" alt="Casal sorrindo, ambos usando óculos de grau" width="1122" height="1402"></figure></div>';
  }

  function dashboard(current,records,ctx) {
    const shop = O.unidades.find(([id])=>id===ctx.unit)?.[1] || "Matriz";
    const orders = records("ordens-servico");
    const agenda = records("agenda").filter(row=>row.inicio?.startsWith(today())).sort((a,b)=>a.inicio.localeCompare(b.inicio));
    const sold = records("vendas").filter(row=>row.data===today() && isSold(row));
    const sales = sold.reduce((total,row)=>total+DNumber(row.valor),0);
    const production = orders.filter(row=>["Reservada","Em laboratório","Em conferência","Refação"].includes(row.status));
    const ready = orders.filter(row=>row.status==="Pronta");
    const low = records("estoque").filter(row=>row.status==="Estoque baixo");
    const metrics = [
      ["Vendas do dia",real(sales),"vendas?hoje=1","Receita bruta"],["OS em produção",production.length,"producao","Pedidos em andamento"],
      ["Pedidos prontos",ready.length,"ordens-servico?status=Pronta","Aguardam retirada"],["Estoque baixo",low.length,"estoque?status=Estoque+baixo","Abaixo do mínimo"],
    ];
    const primary = O.pages["ordens-servico"].writers.includes(ctx.role)?link(route("ordens-servico/novo"),"Nova OS","button primary"):"";
    const fila = [...production,...ready].sort((a,b)=>(a.prazo || "").localeCompare(b.prazo || "")).slice(0,5);
    return title("Visão geral",shop+" · "+today().split("-").reverse().join("/"),primary)+
      '<section class="ot-kpis" aria-label="Indicadores da ótica">'+metrics.map(([label,value,href,description],index)=>
        '<a href="#/'+href+'" class="ot-kpi ot-kpi-'+index+'"><span>'+e(label)+'</span><strong>'+e(value)+'</strong><small>'+e(description)+'</small></a>').join("")+'</section>'+
      '<div class="ot-dashboard-grid">'+panel('<div class="ot-head-inline"><h2>Fila de produção</h2>'+link(route("producao"),"Abrir produção","text-link")+'</div>'+
        dataTable(["Ordem de serviço","Cliente","Prazo","Situação"],fila.map(row=>[
          link(route("ordens-servico/detalhe/"+row.id),row.nome,"tn-cell-link"),
          e(selected(current.data,"clientes",row.cliente)?.nome),e(shortDate(row.prazo)),stage(row.status),
        ]),"Fila de produção"),"","ot-fila")+
      panel('<div class="ot-head-inline"><h2>Agenda de hoje</h2>'+link(route("agenda"),"Ver agenda","text-link")+'</div>'+
        (agenda.length?'<ul class="ot-agenda">'+agenda.map(row=>'<li><time datetime="'+e(row.inicio)+'">'+e(row.inicio.slice(11,16))+'</time><div>'+
          link(route("agenda/detalhe/"+row.id),row.nome,"tn-cell-link")+'<small>'+e(row.tipo)+" · "+e(selected(current.data,"equipe",row.responsavel)?.nome || "Sem profissional")+'</small></div></li>').join("")+'</ul>':
          '<p class="tn-hint">Nenhum atendimento para hoje.</p>'),"","ot-agenda-panel")+'</div>'+
      '<div class="ot-home-nav">'+link(route("pdv"),"Abrir balcão","button secondary")+link(route("guia"),"Fluxo guiado","button secondary")+
        link(route("mapa"),"Mapa de telas","button secondary")+'</div>'+O.dashboardCoverage(current,records,ctx);
  }
  const DNumber = value => Number(value || 0);
  const isSold = row => ["Confirmada","Devolução parcial","Devolvida"].includes(row.status);
  const shortDate = value => value?.split("-").reverse().join("/") || "—";
  const stage = value => '<span class="ot-stage '+(value==="Pronta" || value==="Entregue" || value==="Quitado"?"ot-green":
    value==="Refação" || value==="Cancelada"?"ot-rose":value==="Em laboratório" || value==="Em conferência"?"ot-blue":"ot-neutral")+'">'+e(value)+'</span>';
  const wrapSection = (label,html) => '<fieldset class="ot-section"><legend>'+e(label)+'</legend>'+html+'</fieldset>';
  const controls = (fields,values,scenario) => fields.length?formFields(fields,values,scenario):"";
  const zones = {
    "ordens-servico":[
      ["Cliente e receita",["nome","cliente","receita","tipo"]],
      ["Armação e lentes",["origem","produto","lente","quantidade","aro","ponte","haste","diagonal","alturaVertical","material","tratamento","servico"]],
      ["Laboratório",["laboratorio","prioridade","protocolo","previsao","custo"]],
      ["Valores e prazo",["valor","sinal","prazo","arquivo","assinatura","obs"]],
    ],
    "orcamentos":[
      ["Cliente e configuração",["nome","cliente","produto","tipo","tratamento","grau"]],
      ["Custos e validade",["armacao","base","laboratorio","markup","validade","comparativo","obs","status"]],
    ],
    "clientes":[
      ["Identificação",["nome","tipo","nomeFantasia","documento","rg","ie","nasc","sexo","ficha","profissao","trabalho"]],
      ["Contatos",["email","telefone","fixo","whatsapp","vip","consent"]],
      ["Endereço",["cep","logradouro","numero","complemento","bairro","cidade","uf"]],
      ["Relacionamento",["convenio","segmento","retorno","obs","status"]],
    ],
  };
  function opticalGrid(fields,values) {
    const byMeasure = fields.filter(field=>field.celula);
    const measures = byMeasure.filter(field=>field.celula==="od-longe");
    return '<div class="ot-rx-wrap" role="region" aria-label="Grade óptica por olho e distância" tabindex="0"><table class="ot-rx"><thead><tr>'+
      '<th scope="col" rowspan="2">Olho</th><th scope="colgroup" colspan="'+measures.length+'">Longe</th><th scope="colgroup" colspan="'+measures.length+'">Perto</th></tr><tr>'+
      [...measures,...measures].map(field=>'<th scope="col">'+e(field.label)+'</th>').join("")+'</tr></thead><tbody>'+
      ["od","oe"].map(eye=>'<tr><th scope="row">'+eye.toUpperCase()+'</th>'+
        byMeasure.filter(field=>field.celula.startsWith(eye)).map(field=>'<td>'+
          U.fieldControl({...field,label:eye.toUpperCase()+" · "+(field.celula.endsWith("longe")?"Longe":"Perto")+" · "+field.label},values[field.id])+
          '</td>').join("")+'</tr>').join("")+'</tbody></table></div>'+
      '<div class="tn-actions ot-rx-tools">'+button("ot-copiar-od","Copiar OD para OE")+
      button("ot-calcular-perto","Calcular perto pela adição")+'</div>';
  }
  function recordForm(path,page,fields,values,scenario,current,back) {
    const editing = current.parts[1]==="editar";
    const defaults = {...values};
    if (!editing) {
      defaults.status = O.stateFor(path);
      for (const key of ["cliente","os","sku","venda","destino"])
        if (current.query.has(key)) defaults[key] = current.query.get(key);
      if (path==="capturas" && current.query.has("alvo")) {
        const key = {clientes:"cliente",produtos:"produto",equipe:"responsavel",usuarios:"usuario"}[defaults.destino];
        if (key) defaults[key] = current.query.get("alvo");
      }
      for (const field of fields) {
        if (defaults[field.id]!==undefined) continue;
        if (field.type==="select" && field.required && field.values.length)
          defaults[field.id] = Array.isArray(field.values[0])?field.values[0][0]:field.values[0];
        if (field.id==="quantidade") defaults[field.id] = 1;
      }
    }
    let body;
    if (path==="receitas" || path==="exames") {
      const end = ["conclusao","encaminhar","retorno","agendar","arquivo","obs","status"];
      const measures = ["angulo","vertice","curvatura","leitura"];
      const groups = fields.filter(field=>!field.celula && !field.variant && !field.id.includes("autorrefrator") && !field.id.includes("retinoscopia") &&
        !end.includes(field.id) && !measures.includes(field.id));
      body = wrapSection("Identificação e histórico",controls(groups,defaults,scenario))+
        '<div class="tn-actions">'+button("ot-ocr","Ler receita de exemplo")+button("ot-medicao","Simular medição óptica")+'</div>'+
        (path==="exames"?wrapSection("Refração objetiva",controls(fields.filter(field=>field.id.includes("autorrefrator") || field.id.includes("retinoscopia")),defaults,scenario)):"")+
        wrapSection("Prescrição por olho",opticalGrid(fields,defaults))+
        wrapSection("Medidas de montagem",controls(fields.filter(field=>measures.includes(field.id)),defaults,scenario))+
        [...new Set(fields.map(field=>field.variant).filter(Boolean))].map(variant=>'<div data-ot-variant="'+e(variant)+'">'+
          wrapSection(variant,controls(fields.filter(field=>field.variant===variant),defaults,scenario))+'</div>').join("")+
        wrapSection(path==="exames"?"Conclusão e retorno":"Documentação",controls(fields.filter(field=>end.includes(field.id)),defaults,scenario));
    } else if (zones[path]) {
      body = zones[path].map(([label,ids])=>wrapSection(label,controls(fields.filter(field=>ids.includes(field.id)),defaults,scenario))).join("");
      const ungrouped = fields.filter(field=>!zones[path].some(([,ids])=>ids.includes(field.id)));
      if (ungrouped.length) body += wrapSection("Dados complementares",controls(ungrouped,defaults,scenario));
      if (path==="ordens-servico") body += '<p class="ot-form-note">Aro + ponte <strong data-ot-soma>—</strong> · Cadastre uma receita na ficha para reutilizá-la nesta OS.</p>';
    } else {
      body = wrapSection("Dados do registro",controls(fields,defaults,scenario));
    }
    if (path==="orcamentos") body += '<aside class="ot-quote-total" data-ot-quote aria-live="polite"></aside>'+
      '<div class="ot-head-inline"><h2>Comparar opções</h2></div><div class="ot-quote-options" data-ot-quote-options></div>';
    if (["compras","conciliacao","importacao"].includes(path))
      body += '<div class="tn-actions">'+button("ot-ler-arquivo","Ver prévia do arquivo")+
        (path!=="importacao"?button("ot-arquivo-exemplo","Baixar arquivo de exemplo","button secondary",
          'data-exemplo="'+(path==="compras"?"compras.xml":"extrato.ofx")+'"'):"")+'</div>';
    body += O.formTools(path,defaults,scenario,current);
    return title(editing?"Editar "+values.nome:page.create,page.name,back)+
      '<form class="tn-form ot-record-form" data-form="'+(editing?"editar":"novo")+'" data-ot-page="'+e(path)+'" data-revisao="'+(values.revisao || 0)+'">'+
      body+'<p class="tn-form-error" role="alert" hidden></p><footer class="tn-form-footer ot-form-actions">'+back+
      '<button class="button primary" type="submit">'+(editing?"Salvar alterações":path==="exames"?"Salvar rascunho":"Salvar")+'</button></footer></form>';
  }

  function sync(form) {
    O.syncCoverage(form);
    const input = id => form.elements.namedItem(id);
    for (const block of form.querySelectorAll("[data-ot-variant]")) {
      const hidden = input("tipo")?.value!==block.dataset.otVariant;
      block.hidden = hidden;
      for (const control of block.querySelectorAll("input,textarea,select")) control.disabled = hidden;
    }
    const sum = form.querySelector("[data-ot-soma]");
    if (sum) sum.textContent = (Number(input("aro")?.value)+Number(input("ponte")?.value))+" mm";
    const quote = form.querySelector("[data-ot-quote]");
    if (quote) {
      const values = Object.fromEntries(["armacao","base","laboratorio","markup","grau","tipo","tratamento","desconto","descontoPct","acrescimo","acrescimoPct"]
        .map(key=>[key,input(key)?.value || 0]));
      values.itensOrcamento = O.previewLines(form,"itensOrcamento");
      const item = O.adjustQuote(values);
      quote.innerHTML = '<div><span>Armação</span><strong>'+real(item.valorArmacao)+'</strong></div><div><span>Lentes</span><strong>'+
        real(item.valorLentes)+'</strong></div><div><span>Total do orçamento</span><strong>'+real(item.valor)+'</strong></div>'+
        '<div><span>Margem interna</span><strong>'+e(item.margem)+'%</strong></div>';
      const options = form.querySelector("[data-ot-quote-options]");
      if (options && form.dataset.comparativo!==JSON.stringify(values)) {
        form.dataset.comparativo = JSON.stringify(values);
        options.innerHTML = [["Visão simples","Sem tratamento"],["Bifocal","Antirreflexo"],["Multifocal","Fotossensível"]].map(([tipo,tratamento])=>{
          const option = O.adjustQuote({...values,tipo,tratamento});
          const active = values.tipo===tipo && values.tratamento===tratamento;
          return '<article><h3>'+e(tipo)+'</h3><p>'+e(tratamento)+'</p><strong>'+real(option.valor)+'</strong>'+
            button("ot-escolher-orcamento",active?"Opção selecionada":"Usar esta opção","button secondary",
              'data-tipo="'+e(tipo)+'" data-tratamento="'+e(tratamento)+'"'+(active?" disabled":""))+'</article>';
        }).join("");
      }
    }
    if (form.dataset.form==="ot-venda") {
      const product = input("produto");
      const typed = input("codigoBusca")?.value?.trim();
      const exact = typed && [...product.options].find(option=>[option.dataset.sku,option.dataset.barra].includes(typed));
      if (exact) product.value = exact.value;
      const cart = form.querySelector("[data-ot-cart]");
      if (!cart) return;
      const total = O.cartTotal(cart,input("cliente")?.value);
      const os = input("os")?.selectedOptions[0];
      if (os?.value) input("cliente").value = os.dataset.cliente;
      const final = os?.value ? Number(os.dataset.valor || 0) : total;
      const signal = Number(os?.dataset.sinal || 0);
      form.querySelector("[data-ot-subtotal]").textContent = real(final);
      form.querySelector("[data-ot-sinal]").textContent = real(signal);
      const payable = real(Math.max(0,final-signal-Number(input("desconto")?.value || 0)-Number(input("credito")?.value || 0)+
        Number(input("acrescimo")?.value || 0)+final*(Number(input("acrescimoPct")?.value || 0)-Number(input("descontoPct")?.value || 0))/100));
      for (const output of form.querySelectorAll("[data-ot-total]")) output.textContent = payable;
    }
  }

  function recordDetail(path,page,record,current,ui) {
    const {back,locks,actions,details,content,tab,entries,scoped,format:formatted} = ui;
    const active = current.query.get("aba") || "";
    const sections = [["","Dados"],["historico","Histórico"]];
    if (path==="clientes") sections.splice(1,0,["receitas","Receitas e exames"],["ordens-servico","Pedidos"],["agenda","Agenda"],["documentos-cliente","Anexos"]);
    if (path==="ordens-servico") sections.splice(1,0,["andamento","Andamento"],["receita","Receita da OS"]);
    if (path==="vendas") sections.splice(1,0,["itens","Itens da venda"],["receber","Financeiro"]);
    sections.push(...O.detailTabs(path,current));
    const navigation = '<nav class="tn-tabs ot-tabs" aria-label="Seções do registro">'+sections.map(([id,label])=>
      link(tab(id),label,"tn-tab"+(active===id?" active":""),active===id?'aria-current="page"':"")).join("")+'</nav>';
    let inner = active==="historico" ? dataTable(["Evento","Data","Situação","Detalhe"],entries.map(row=>[
      e(row.nome),e(shortDate(row.data)),stage(row.status),e(row.obs || "—"),
    ]),"Histórico do registro") : '<dl class="tn-detail-grid">'+details+'</dl>';
    let extra = "";
    if (path==="clientes" && ["receitas","ordens-servico","agenda","documentos-cliente"].includes(active)) {
      const views = active==="receitas"?["receitas",...(O.pages.exames.roles.includes(current.role)?["exames"]:[])]:[active];
      inner = views.map(collection=>{
        const list = scoped(collection).filter(item=>item.cliente===record.id);
        const canAdd = O.pages[collection]?.writers.includes(current.role);
        return '<div class="ot-head-inline"><h3>'+e(names[collection] || O.pages[collection].name)+'</h3>'+
          (canAdd?link(route(collection+"/novo",new URLSearchParams({cliente:record.id})),O.pages[collection].create,"button secondary"):"")+'</div>'+
          dataTable(["Registro","Data","Situação"],list.map(item=>[link(route(collection+"/detalhe/"+item.id),item.nome,"tn-cell-link"),
            e(shortDate(item.data)),stage(item.status)]),"Registros da ficha");
      }).join("");
    }
    if (path==="ordens-servico") {
      const publicQuery = new URLSearchParams({codigo:record.codigo,empresa:current.session?.org || "horizonte"});
      extra += link(route("acompanhar",publicQuery),"Acompanhamento","button secondary",'target="_blank" rel="noopener"');
      if (record.status==="Pronta" && !record.venda && O.pages.pdv.roles.includes(current.role))
        extra += link(route("pdv",new URLSearchParams({os:record.id})),"Criar venda","button primary");
      if (active==="andamento") inner = orderSteps(record)+
        '<dl class="tn-detail-grid"><div><dt>Prazo prometido</dt><dd>'+e(shortDate(record.prazo))+'</dd></div>'+
        '<div><dt>Previsão do laboratório</dt><dd>'+e(shortDate(record.previsao))+'</dd></div><div><dt>Protocolo</dt><dd>'+e(record.protocolo || "—")+'</dd></div>'+
        '<div><dt>Integração</dt><dd>'+e(record.integracao || "Aguardando envio")+'</dd></div></dl>';
      if (active==="receita") inner = record.receitaVersao ? '<dl class="tn-detail-grid">'+Object.entries(record.receitaVersao).map(([key,value])=>
        '<div><dt>'+e(key.toUpperCase().replaceAll("_"," · "))+'</dt><dd>'+e(value)+'</dd></div>').join("")+'</dl>' :
        empty("Receita ainda não vinculada","Selecione o cliente e a receita na edição da OS.");
    }
    if (path==="vendas" && active==="itens") inner = dataTable(["Item","Olho e distância","Vendedor","Quantidade","Preço unitário","Total"],(record.itens || []).map(item=>[
      e(item.nome),e([item.olho,item.distancia].filter(Boolean).join(" · ") || "—"),
      e(selected(current.data,"equipe",item.vendedor)?.nome || "—"),e(item.quantidade),
      real(item.preco ?? item.centavos/100/item.quantidade),real(item.centavos!=null?item.centavos/100:item.quantidade*item.preco),
    ]),"Itens da venda");
    if (path==="vendas" && active==="receber") inner = current.role==="Financeiro" || current.role==="Administrador" ?
      dataTable(["Título","Vencimento","Saldo","Situação"],scoped("receber").filter(item=>item.venda===record.id).map(item=>[
        link(route("receber/detalhe/"+item.id),item.nome,"tn-cell-link"),e(shortDate(item.prazo)),real(item.saldo),stage(item.status),
      ]),"Parcelas da venda") : '<p class="tn-hint">Consulte os títulos no perfil Financeiro.</p>';
    if (["orcamentos","vendas","receber","ordens-servico","fiscal"].includes(path))
      extra += button("ot-imprimir",path==="orcamentos"?"Ver orçamento do cliente":"Imprimir comprovante");
    if (path==="receber" || path==="pagar") inner = active==="historico" ? inner :
      '<div class="ot-amount-summary"><span>Valor do título <strong>'+real(record.valor)+'</strong></span><span>Saldo <strong>'+real(record.saldo)+'</strong></span></div>'+inner;
    if (path==="fechamentos" && record.calculo && !active) inner += dataTable(["Profissional","Comissão","Ajustes","Total"],record.calculo.map(row=>[
      e(row.nome),real(row.comissao),real(row.ajustes),real(row.total),
    ]),"Fechamento por profissional");
    if (path==="roteiros" && record.paradas && !active) inner += dataTable(["Atendimento","Endereço","Horário","Veículo"],
      record.paradas.map(row=>[e(row.nome),e(row.endereco),e(row.horario),e(row.veiculo)]),"Paradas do roteiro");
    if (path==="produtos" && record.imagem==="entrada.jpg" && !active)
      inner = '<div class="ot-product-photo"><img src="../assets/marcas/oticas/entrada.jpg" alt="'+e(record.nome)+'" loading="lazy"></div>'+inner;
    if (path==="fiscal" && record.numero)
      extra += button("ot-fiscal-xml","Baixar XML de demonstração");
    const expanded = O.detailCoverage(path,record,current,ui,active);
    extra += expanded.actions;
    if (expanded.replace) inner = expanded.html;
    else inner += expanded.html;
    return '<header class="tn-heading ot-detail-title"><div><p class="ot-context-label">'+e(page.name)+'</p><h1>'+e(record.nome)+'</h1>'+
      stage(record.status)+'</div><div class="tn-actions">'+back+locks.actions+'</div></header>'+
      locks.hint+((extra || actions)?'<div class="tn-actions ot-record-actions">'+extra+actions+'</div>':"")+
      panel(navigation+inner,"","ot-detail-panel");
  }

  function orderSteps(record) {
    const sequence = ["Rascunho","Reservada","Em laboratório","Em conferência","Pronta","Entregue"];
    const active = sequence.indexOf(record.status==="Refação"?"Em laboratório":record.status);
    return '<ol class="ot-steps" aria-label="Etapas da ordem">'+sequence.map((step,index)=>
      '<li class="'+(index<=active?"is-done":"")+'"'+(index===active?' aria-current="step"':"")+'>'+e(step)+'</li>').join("")+'</ol>';
  }

  function beforeList(path,current,records) {
    const params = new URLSearchParams(current.query);
    if (path==="receber" && O.pages.receber.writers.includes(current.role)) {
      const titles = records("receber").filter(item=>item.saldo>0 && ["Em aberto","Parcial"].includes(item.status));
      return '<details class="tn-panel ot-bulk"><summary>Dar baixa em lote</summary>'+
        '<form class="tn-form" data-form="ot-baixa-lote"><div class="tn-form-grid">'+
        '<label class="tn-field"><span>Títulos em aberto</span><select multiple name="titulos" required>'+
        selectOptions(titles.map(item=>[item.id,item.nome+" · "+real(item.saldo)]),"")+'</select></label>'+
        '<label class="tn-field"><span>Data</span><input type="date" name="data" value="'+today()+'" required></label>'+
        '<label class="tn-field"><span>Forma</span><select name="meio">'+selectOptions(O.meios,"Pix")+'</select></label></div>'+
        '<p class="tn-form-error" role="alert" hidden></p><div class="tn-form-footer"><button class="button primary" type="submit">Quitar títulos selecionados</button></div></form></details>';
    }
    if (path==="importacao") return panel('<div class="tn-actions">'+
      [["clientes.csv","Modelo de clientes"],["produtos.csv","Modelo de produtos"],["precos.csv","Modelo de preços"],["contas-a-pagar.csv","Modelo de contas a pagar"]].map(([file,label])=>
        button("ot-arquivo-exemplo",label,"button secondary",'data-exemplo="'+file+'"')).join("")+
      button("ot-backup","Exportar backup JSON")+'</div>',"Arquivos locais");
    if (path==="estoque") {
      const rows = records(path);
      const sums = key => rows.reduce((sum,row)=>sum+Number(row[key] || 0),0);
      return '<div class="ot-amount-summary"><span>Físico <strong>'+sums("fisico")+'</strong></span><span>Reservado <strong>'+
        sums("reservado")+'</strong></span><span>Disponível <strong>'+sums("disponivel")+'</strong></span></div>';
    }
    if (path!=="agenda") return "";
    const anchor = current.query.get("semana") || today();
    const mode = current.query.get("visao") || "semana";
    const professional = current.query.get("profissional") || "";
    const controls = '<form data-form="ot-agenda" class="ot-agenda-filters"><label class="tn-field"><span>Visualização</span>'+
      '<select name="visao">'+selectOptions([["dia","Dia"],["semana","Semana"],["mes","Mês"],["lista","Lista"]],mode)+'</select></label>'+
      '<label class="tn-field"><span>Profissional</span><select name="profissional">'+
      selectOptions(records("equipe").map(person=>[person.id,person.nome]),professional,"Todos")+'</select></label>'+
      '<label class="tn-field"><span>Data de referência</span><input type="date" name="semana" value="'+e(anchor)+'"></label>'+
      '<button type="submit" class="button primary">Aplicar</button></form>';
    if (mode==="lista") return panel(controls);
    const selectedDate = new Date(anchor+"T12:00:00");
    if (!Number.isFinite(selectedDate.getTime())) return "";
    const monday = new Date(selectedDate);
    if (mode==="mes") monday.setDate(1);
    else if (mode==="semana") monday.setDate(monday.getDate()-(monday.getDay()+6)%7);
    const dateAt = offset => {
      const day = new Date(monday);
      day.setDate(monday.getDate()+offset);
      return [day.getFullYear(),day.getMonth()+1,day.getDate()].map(value=>String(value).padStart(2,"0")).join("-");
    };
    const dayHref = (offset,label) => {const next = new URLSearchParams(params);next.set("semana",dateAt(offset));return link(route("agenda",next),label,"button secondary");};
    const rows = records("agenda").filter(item=>!professional || item.responsavel===professional);
    const length = mode==="dia"?1:mode==="mes"?new Date(monday.getFullYear(),monday.getMonth()+1,0).getDate():7;
    return panel(controls+'<div class="ot-head-inline"><h2>'+({dia:"Dia de ",semana:"Semana de ",mes:"Mês de "}[mode] || "Agenda de ")+
      e(shortDate(dateAt(0)))+'</h2><div class="tn-actions">'+dayHref(-length,"Período anterior")+
      dayHref(length,"Período seguinte")+'</div></div><div class="ot-week ot-view-'+e(mode)+'">'+Array.from({length},(_,index)=>{
        const date = dateAt(index);
        const appointments = rows.filter(row=>row.inicio?.startsWith(date)).sort((a,b)=>a.inicio.localeCompare(b.inicio));
        return '<section><h3>'+["Dom","Seg","Ter","Qua","Qui","Sex","Sáb"][new Date(date+"T12:00:00").getDay()]+" · "+date.slice(-2)+'</h3>'+
          appointments.map(row=>'<div class="ot-appointment"><time>'+e(row.inicio.slice(11,16))+'</time>'+
            link(route("agenda/detalhe/"+row.id),row.nome,"tn-cell-link")+'</div>').join("")+'</section>';
      }).join("")+'</div>',"","ot-calendar");
  }

  function production(current,records,ctx) {
    const options = link(route("ordens-servico"),"Ver em lista","button secondary")+
      (O.pages["ordens-servico"].writers.includes(ctx.role)?link(route("ordens-servico/novo"),"Nova OS","button primary"):"");
    const statuses = ["Reservada","Em laboratório","Em conferência","Refação","Pronta"];
    return title("Quadro de produção","Pedidos da loja ativa",options)+
      '<div class="ot-board" aria-label="Pedidos por etapa">'+statuses.map(status=>{
        const rows = records("ordens-servico").filter(row=>row.status===status);
        return '<section><h2>'+e(status)+' <span>'+rows.length+'</span></h2>'+
          (rows.length?rows.map(row=>'<article class="ot-job">'+link(route("ordens-servico/detalhe/"+row.id),row.nome,"tn-cell-link")+
            '<small>'+e(selected(current.data,"clientes",row.cliente)?.nome || "Cliente")+'</small><p>'+e("Prazo "+shortDate(row.prazo))+'</p>'+
            link(route("ordens-servico/detalhe/"+row.id,new URLSearchParams({aba:"andamento"})),
              O.pages["ordens-servico"].writers.includes(ctx.role)?"Mover etapa":"Ver andamento","text-link")+'</article>').join(""):'<p class="tn-hint">Sem pedidos nesta etapa.</p>')+'</section>';
      }).join("")+'</div>';
  }

  function pdv(current,records) {
    const queryOS = current.query.get("os") || "";
    const orders = records("ordens-servico").filter(item=>item.status==="Pronta" && !item.venda);
    const order = orders.find(item=>item.id===queryOS);
    const products = records("produtos").filter(item=>item.status!=="Inativo" && !item.somenteOs &&
      records("estoque").find(position=>position.produto===item.id)?.ativo!==false).map(item=>({
      ...item,valor:records("estoque").find(position=>position.produto===item.id)?.valor ?? item.valor,
    }));
    const lenses = records("lentes").filter(item=>item.status!=="Inativo");
    const opts = list => list.map(item=>'<option value="'+e(item.id)+'" data-preco="'+e(item.valor ?? "")+'" data-nome="'+e(item.nome)+
      '" data-sku="'+e(item.sku || "")+'" data-barra="'+e(item.barra || "")+'">'+e(item.nome)+(item.valor!=null?" · "+real(item.valor):" · Sem preço")+'</option>').join("");
    O.preparePdv(current,records,products,lenses);
    return title("Ponto de venda","Balcão da loja ativa",link(route("vendas"),"Consultar vendas","button secondary"))+
      '<form class="tn-form ot-sale" data-form="ot-venda"><div class="ot-sale-main">'+
      panel('<div class="tn-form-grid"><label class="tn-field"><span>Cliente</span><select name="cliente" required>'+
        selectOptions(records("clientes").filter(item=>item.status!=="Anonimizado").map(item=>[item.id,item.nome]),order?.cliente || current.query.get("cliente"),"Selecione")+'</select></label>'+
        '<label class="tn-field"><span>Vendedor</span><select name="vendedor">'+
        selectOptions(records("equipe").map(item=>[item.id,item.nome]),"","Selecione")+'</select></label>'+
        '<label class="tn-field"><span>Ordem de serviço pronta</span><select name="os"><option value="">Venda direta</option>'+
        orders.map(item=>'<option value="'+e(item.id)+'"'+(item===order?" selected":"")+' data-cliente="'+e(item.cliente)+'" data-valor="'+e(item.valor)+'" data-sinal="'+
          e(item.sinalPago || 0)+'">'+e(item.nome)+'</option>').join("")+'</select></label></div>',"Atendimento")+
      panel('<div class="ot-pdv-select"><label class="tn-field"><span>SKU ou código de barras</span><input type="search" name="codigoBusca" placeholder="Ex. ARM-054"></label>'+
        '<label class="tn-field"><span>Produto</span><select name="produto"><option value="">Selecione</option>'+opts(products)+'</select></label>'+
        button("ot-adicionar-produto","Adicionar produto","button secondary")+
        '<label class="tn-field"><span>Combinação de lente</span><select name="lente"><option value="">Selecione</option>'+opts(lenses)+'</select></label>'+
        button("ot-adicionar-lente","Adicionar lente","button secondary")+'</div>'+
        '<ul class="ot-cart" data-ot-cart></ul><p class="tn-hint" data-ot-cart-note>'+
        (order?"A venda usará a receita, os itens e o valor da ordem selecionada.":"Selecione um produto ou uma lente para montar o carrinho.")+'</p>',"Itens da venda")+
        '<p class="tn-form-error" role="alert" hidden></p></div>'+
      panel('<div class="ot-sale-breakdown"><div><span>Subtotal</span><strong data-ot-subtotal>'+real(order?.valor)+'</strong></div><div><span>Sinal recebido</span><strong data-ot-sinal>'+
        real(order?.sinalPago)+'</strong></div></div>'+
        '<label class="tn-field"><span>Desconto (R$)</span><input type="number" name="desconto" min="0" step="0.01" value="0"></label>'+
        '<label class="tn-field"><span>Cashback a usar (R$)</span><input type="number" name="credito" min="0" step="0.01" value="0"></label>'+
        '<label class="tn-field"><span>Meio de pagamento</span><select name="meio">'+selectOptions(O.meios,"Pix")+'</select></label>'+
        '<label class="tn-field"><span>Parcelas</span><input type="number" name="parcelas" value="1" min="1" max="24" step="1"></label>'+
        O.pdvFields(current,records)+
        '<details class="ot-split"><summary>Combinar formas de pagamento</summary><label class="tn-field"><span>Segunda forma</span><select name="segundoMeio">'+
        selectOptions(O.meios,"","Selecione")+'</select></label><label class="tn-field"><span>Valor na segunda forma (R$)</span><input name="valorSegundo" type="number" min="0" step="0.01"></label></details>'+
        '<div class="ot-grand-total"><span>Total a receber</span><strong data-ot-total>'+real((order?.valor || 0)-(order?.sinalPago || 0))+'</strong></div>'+
        '<button class="button primary" type="submit">Finalizar venda</button>',"Resumo do balcão","ot-sale-aside")+
        '<footer class="ot-sale-strip"><strong data-ot-total>'+real(0)+'</strong>'+
        button("ot-revisar-venda","Revisar venda","button primary")+'</footer></form>';
  }

  function reports(current,records) {
    const {query} = current;
    const period = list => list.filter(item=>matches(item,query));
    const sales = period(records("vendas")).filter(isSold);
    const movements = period(records("caixa")).filter(row=>["Confirmado","Estornado"].includes(row.status));
    const titles = period(records("receber"));
    const units = period(records("movimentos"));
    const incoming = movements.filter(row=>["Entrada","Suprimento"].includes(row.tipo));
    const outgoing = movements.filter(row=>["Sangria","Saída"].includes(row.tipo));
    const book = [incoming,outgoing].map(rows=>rows.reduce((sum,row)=>sum+O.cents(row.valor),0));
    const axis = Math.max(...book,1);
    const [income,outcome] = book;
    const rows = [
      ["Vendas registradas",sales.length,real(sales.reduce((sum,row)=>sum+Number(row.valor || 0),0))],
      ["Entradas realizadas",incoming.length,real(income/100)],
      ["Saídas realizadas",outgoing.length,real(outcome/100)],
      ["Saldo realizado",movements.length,real((income-outcome)/100)],
      ["Recebíveis em aberto",titles.filter(row=>row.saldo>0).length,real(titles.reduce((sum,row)=>sum+Number(row.saldo || 0),0))],
      ["Movimentos de estoque",units.length,"—"],
    ];
    const performed = period(records("exames")).filter(row=>row.status==="Concluído");
    const billed = new Set(sales.map(row=>row.cliente));
    const converted = performed.filter(row=>billed.has(row.cliente));
    const salesTotal = sales.reduce((sum,row)=>sum+O.cents(row.valor),0);
    const cost = sales.reduce((sum,row)=>sum+(row.itens || []).reduce((items,item)=>{
      const resource = selected(current.data,item.lente?"lentes":"produtos",item.lente || item.produto);
      return items+O.cents(resource?.custo)*(item.quantidade-(item.devolvido || 0));
    },0),0);
    rows.push(["Exames concluídos com venda",converted.length,performed.length?Math.round(converted.length/performed.length*100)+"%":"—"],
      ["Resultado estimado (vendas − custo − saídas)",sales.length,real((salesTotal-cost-outcome)/100)]);
    return title("Indicadores e relatórios","Totais da loja ativa",button("relatorio-csv","Exportar CSV"))+
      panel('<form class="tn-filter" data-form="relatorio"><div class="tn-form-grid">'+["de","ate"].map((key,index)=>
        '<label class="tn-field"><span>'+(index?"Até":"De")+'</span><input type="date" name="'+key+'" value="'+e(query.get(key))+'"></label>').join("")+
        '</div><div class="tn-form-footer">'+link(route("relatorios"),"Limpar","button secondary")+
        '<button type="submit" class="button primary">Aplicar</button></div><p class="tn-form-error" role="alert" hidden></p></form>')+
      panel('<div class="ot-comparison">'+book.map((value,index)=>'<div><span>'+(index?"Saídas":"Entradas")+'</span><meter min="0" max="'+axis+
        '" value="'+value+'" aria-label="'+(index?"Saídas realizadas":"Entradas realizadas")+'"></meter><strong>'+real(value/100)+'</strong></div>').join("")+'</div>',"Fluxo realizado")+
      panel(dataTable(["Indicador","Ocorrências","Valor"],rows.map(row=>row.map(e)),"Indicadores do período"),"Resumo do período");
  }

  function portal(current,ctx) {
    const code = current.query.get("codigo")?.trim().toUpperCase() || "";
    const order = (current.data["ordens-servico"] || []).find(item=>item.codigo===code);
    const balance = order?.venda?0:Math.max(0,(order?.valor || 0)-(order?.sinalPago || 0));
    return '<img class="ot-wordmark" src="../assets/marcas/oticas/logomarca.png" alt="Tonni Óticas" width="440" height="200">'+
      title("Acompanhe seu óculos","Consulte a etapa do seu pedido pelo código.")+
      panel('<form class="tn-form" data-form="ot-portal"><label class="tn-field"><span>Código do pedido</span><input required name="codigo" placeholder="Ex. OT-1042" value="'+
        e(code)+'"></label><div class="tn-form-footer"><button class="button primary" type="submit">Consultar</button></div></form>')+
      (order?panel(stage(order.status)+orderSteps(order)+'<dl class="tn-detail-grid"><div><dt>Código</dt><dd>'+e(order.codigo)+'</dd></div>'+
        '<div><dt>Prazo prometido</dt><dd>'+e(shortDate(order.prazo))+'</dd></div><div><dt>Saldo na retirada</dt><dd>'+real(balance)+'</dd></div></dl>',"Situação do pedido"):
        code?panel(empty("Pedido não encontrado","Confira o código e a loja do link.")):"")+
      link(route("entrar"),"Voltar ao acesso","text-link");
  }

  function renderSpecial(path,current,records,ctx) {
    if (path==="pdv") return pdv(current,records);
    if (path==="producao") return production(current,records,ctx);
    if (O.reportRoutes[path]) return O.renderCoverage(path,current,records,ctx);
    return reports(current,records);
  }

  async function submit(action,form,current,ctx,services) {
    if (await O.submitCoverage(action,form,current,ctx,services)) return;
    if (action==="ot-portal") {
      const code = form.elements.codigo.value.trim();
      services.go(route("acompanhar",new URLSearchParams({empresa:ctx.org,codigo:code})));
      return;
    }
    if (action==="ot-baixa-lote" && current.parts[0]==="receber" && O.pages.receber.writers.includes(ctx.role)) {
      const fields = new FormData(form);
      await services.mutate(store=>O.bulkReceive(store,fields.getAll("titulos"),{data:fields.get("data"),meio:fields.get("meio")},ctx));
      services.notify("Títulos quitados. Confira os recebimentos no caixa.");
      return;
    }
    if (action==="ot-agenda" && current.parts[0]==="agenda") {
      const filters = new URLSearchParams(current.query);
      for (const [name,value] of new FormData(form)) {
        if (value) filters.set(name,value);
        else filters.delete(name);
      }
      services.go(route("agenda",filters));
      return;
    }
    if (action!=="ot-venda" || current.parts[0]!=="pdv" || !O.pages.pdv.roles.includes(ctx.role)) throw new Error("Venda indisponível neste perfil.");
    const values = Object.fromEntries([...new FormData(form)].filter(([,value])=>value!==""));
    values.itens = [...form.querySelectorAll("[data-ot-cart] li")].map(row=>({
      [row.dataset.colecao]:row.dataset.id,quantidade:Number(row.querySelector("[data-ot-quantidade]").value),
      brinde:row.querySelector("[data-ot-brinde]").checked,vendedor:row.querySelector("[data-ot-vendedor]").value,
      olho:row.querySelector("[data-ot-olho]")?.value,distancia:row.querySelector("[data-ot-distancia]")?.value,
      ...O.cartFields(row),
    }));
    let record;
    await services.mutate(store=>{record = O.sale(store,values,ctx);});
    services.go(route("vendas/detalhe/"+record.id,new URLSearchParams({aba:"itens"})));
    services.notify("Venda confirmada. Confira os itens e os lançamentos vinculados.");
  }

  function addCart(form,kind) {
    if (form.elements.os.value) throw new Error("Remova o vínculo com a OS para montar uma venda direta.");
    const option = form.elements[kind].selectedOptions[0];
    if (!option?.value) throw new Error("Selecione "+(kind==="lente"?"uma combinação de lente.":"um produto."));
    if (option.dataset.preco==="") throw new Error("Esta combinação ainda está sem preço.");
    const cart = form.querySelector("[data-ot-cart]");
    const current = [...cart.children].find(row=>row.dataset.id===option.value);
    if (current) {
      const quantity = current.querySelector("[data-ot-quantidade]");
      quantity.value = Number(quantity.value)+1;
    } else {
      const row = document.createElement("li");
      row.dataset.id = option.value;
      row.dataset.price = option.dataset.preco;
      row.dataset.colecao = kind;
      const sellers = Array.from(form.elements.vendedor.options).filter(item=>item.value).map(item=>[item.value,item.textContent]);
      row.innerHTML = '<div><strong>'+e(option.dataset.nome)+'</strong><small>'+real(option.dataset.preco)+'</small></div>'+
        '<label class="tn-field"><span>Quantidade</span><input data-ot-quantidade type="number" min="1" step="1" required value="1"></label>'+
        (kind==="lente"?'<label class="tn-field"><span>Olho</span><select data-ot-olho>'+selectOptions(["Par","OD","OE"],"Par")+'</select></label>'+
          '<label class="tn-field"><span>Distância</span><select data-ot-distancia>'+selectOptions(["Longe","Perto"],"Longe")+'</select></label>':"")+
        '<label class="tn-field"><span>Vendedor do item</span><select data-ot-vendedor>'+
        selectOptions(sellers,form.elements.vendedor.value,"Usar vendedor da venda")+'</select></label>'+
        '<label class="tn-check"><input data-ot-brinde type="checkbox"><span>Brinde</span></label>'+O.cartControls()+button("ot-remover-item","Remover");
      cart.append(row);
    }
    form.querySelector("[data-ot-cart-note]").hidden = true;
    sync(form);
  }

  async function actUI(action,node,current,ctx,services) {
    if (await O.actCoverageUI(action,node,current,ctx,services)) return;
    const form = node.closest(".tn-form");
    if (action==="ot-ocr" || action==="ot-medicao") {
      const rx = action==="ot-ocr";
      const values = rx ? [["od_longe_esf",-1.5],["od_longe_cil",-0.5],["od_longe_eixo",90],["oe_longe_esf",-1.25]] :
        [["od_longe_dnp",31],["oe_longe_dnp",32],["od_longe_altura",19.5],["oe_longe_altura",20]];
      const display = rx ?
        ["OD · Esférico −1,50 D","OD · Cilíndrico −0,50 D","OD · Eixo 90°","OE · Esférico −1,25 D"] :
        ["OD · DNP 31 mm","OE · DNP 32 mm","OD · Altura 19,5 mm","OE · Altura 20 mm"];
      const dialog = services.showDialog(rx?"Leitura de receita de exemplo":"Medição óptica de exemplo",
        '<div class="tn-dialog-content"><p>Resultado simulado. Revise os valores antes de aplicar.</p><ul class="tn-evidence">'+
        display.map(item=>'<li>'+e(item)+'</li>').join("")+'</ul><p class="tn-hint">Confiança do cenário de teste · alta</p>'+
        '<div class="tn-form-footer">'+button("dialog-close","Cancelar")+
        '<button type="button" class="button primary" data-ot-apply>Aplicar ao rascunho</button></div></div>',node);
      dialog.querySelector("[data-ot-apply]").addEventListener("click",()=>{
        for (const [key,value] of values) form.elements.namedItem(key).value = value;
        dialog.close();
        form.elements.namedItem(values[0][0]).focus();
      },{once:true});
      return;
    }
    if (action==="ot-arquivo-exemplo") {O.downloadExample(node.dataset.exemplo);return;}
    if (action==="ot-backup" && current.role==="Administrador") {
      U.download("tonni-oticas-"+ctx.org+".json",JSON.stringify({produto:"oticas",empresa:ctx.org,dados:current.data},(key,value)=>
        value instanceof Blob?undefined:value,2),"application/json;charset=utf-8");
      return;
    }
    if (action==="ot-ler-arquivo") {
      try {
        const preview = await O.examine(current.parts[0],form,current.data);
        const entries = preview.rows.slice(0,30);
        const headers = [...new Set(entries.flatMap(item=>Object.keys(item)))];
        services.showDialog("Prévia do arquivo",'<div class="tn-dialog-content"><p>'+preview.rows.length+
          (preview.rows.length===1?" registro carregado.":" registros carregados.")+'</p>'+
          dataTable(headers,entries.map(item=>headers.map(key=>e(item[key] ?? "—"))),"Dados do arquivo")+
          '<div class="tn-form-footer">'+button("dialog-close","Voltar ao formulário")+'</div></div>',node);
      } catch (error) {U.formError(form,error.message);}
      return;
    }
    if (action==="ot-fiscal-xml") {
      const doc = O.scoped("fiscal",current.data,ctx.unit).find(item=>item.id===current.parts[2]);
      if (doc?.numero) U.download("tonni-"+doc.numero+".xml",'<?xml version="1.0" encoding="UTF-8"?>\n'+
        '<DocumentoDemonstrativo><Numero>'+e(doc.numero)+'</Numero><Tipo>'+e(doc.tipo)+'</Tipo><Valor>'+e(doc.valor)+
        '</Valor><Situacao>'+e(doc.status)+'</Situacao></DocumentoDemonstrativo>',"application/xml;charset=utf-8");
      return;
    }
    if (action==="ot-adicionar-produto" || action==="ot-adicionar-lente") {
      try {addCart(form,action.endsWith("lente")?"lente":"produto");U.formError(form,"");}
      catch (error) {U.formError(form,error.message);}
      return;
    }
    if (action==="ot-remover-item") {
      node.closest("li").remove();
      form.querySelector("[data-ot-cart-note]").hidden = Boolean(form.querySelector("[data-ot-cart] li"));
      sync(form);
      return;
    }
    if (action==="ot-revisar-venda") {
      const control = form.elements.namedItem("meio");
      control.scrollIntoView({block:"center"});
      control.focus({preventScroll:true});
      return;
    }
    if (action==="ot-escolher-orcamento") {
      form.elements.namedItem("tipo").value = node.dataset.tipo;
      form.elements.namedItem("tratamento").value = node.dataset.tratamento;
      sync(form);
      form.elements.namedItem("tipo").focus();
      return;
    }
    if (action==="ot-copiar-od" || action==="ot-calcular-perto") {
      for (const field of form.elements) {
        if (action==="ot-copiar-od" && field.name.startsWith("od_")) {
          const pair = form.elements.namedItem("oe_"+field.name.slice(3));
          if (pair) pair.value = field.value;
        }
        if (action==="ot-calcular-perto" && field.name.endsWith("_longe_adicao") && field.value!=="") {
          const eye = field.name.slice(0,2);
          const near = form.elements.namedItem(eye+"_perto_esf");
          const far = form.elements.namedItem(eye+"_longe_esf");
          if (near && far?.value) near.value = Number(far.value)+Number(field.value);
          for (const measure of ["cil","eixo"]) {
            const dest = form.elements.namedItem(eye+"_perto_"+measure);
            if (dest) dest.value = form.elements.namedItem(eye+"_longe_"+measure)?.value || "";
          }
        }
      }
      return;
    }
    if (action==="ot-imprimir") {
      const [path,,id] = current.parts;
      const record = O.scoped(path,current.data,ctx.unit).find(item=>item.id===id);
      if (!record) return;
      const customer = selected(current.data,"clientes",record.cliente);
      const parts = path==="orcamentos" ? [["Tipo de lente",record.tipo],["Tratamento",record.tratamento || "—"],["Armação",real(record.valorArmacao)],
        ["Lentes",real(record.valorLentes)],["Total",real(record.valor)],["Validade",shortDate(record.validade)]] :
        [["Situação",record.status],["Valor",real(record.valor)],["Data",shortDate(record.data)],["Referência",record.codigo || record.numero || record.nome]];
      const dlg = services.showDialog(path==="orcamentos"?"Orçamento do cliente":"Comprovante de demonstração",
        '<div class="tn-dialog-content ot-print"><h3>'+e(record.nome)+'</h3><p>'+e(customer?.nome || "")+'</p><dl>'+
        parts.map(([key,value])=>'<div><dt>'+e(key)+'</dt><dd>'+e(value)+'</dd></div>').join("")+'</dl>'+
        button("ot-print-confirm","Imprimir ou salvar em PDF","button primary")+'</div>',node,"ot-print-dialog");
      dlg.querySelector(".ot-print").dataset.printTitle = record.nome;
      return;
    }
    if (action==="ot-print-confirm") window.print();
  }

  Object.assign(O,{routeFor,bindField,format,matches,access,dashboard,recordForm,recordDetail,sync,beforeList,portal,renderSpecial,
    submit,actUI,special:new Set(["pdv","producao","relatorios"])});
})();
