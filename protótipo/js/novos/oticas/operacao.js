"use strict";

(() => {
  const O = window.TonniOticas;
  const D = window.TonniDados;
  const {pages,unidades,fases} = O;
  const hold = (ok,message) => { if (!ok) throw new Error(message); };
  const cents = value => Math.round(Number(value ?? 0)*100);
  const money = centavos => centavos/100;
  const isoDay = offset => {
    const date = new Date(D.hoje()+"T12:00:00");
    date.setDate(date.getDate()+offset);
    return Array.from([date.getFullYear(),date.getMonth()+1,date.getDate()],number=>String(number).padStart(2,"0")).join("-");
  };
  const stateFor = path => ({
    agenda:"Agendada",retornos:"Pendente",conversas:"Aberta",tarefas:"Pendente",receitas:"Ativa",exames:"Rascunho",
    vendas:"Rascunho",orcamentos:"Rascunho","ordens-servico":"Rascunho",garantias:"Aberta",reparos:"Aberto",
    compras:"Rascunho",transferencias:"Rascunho",inventarios:"Rascunho",caixa:"Rascunho","sessoes-caixa":"Aberta",
    receber:"Em aberto",pagar:"Em aberto",conciliacao:"Rascunho",fiscal:"Rascunho",fechamentos:"Rascunho",
    presencas:"Aberto",importacao:"Rascunho",integracoes:"Desconectada",chamados:"Aberto",cashback:"Disponível",roteiros:"Rascunho",
  })[path] || pages[path]?.initial || "Ativo";
  const scoped = (collection,store,unit) => (store[collection] || []).filter(record=>
    !record.loja || record.loja===unit || collection==="lojas" ||
    collection==="transferencias" && record.destino===unit && record.status!=="Rascunho");
  const byStock = (store,unit,product) => (store.estoque || []).find(record=>record.loja===unit && record.produto===product);
  const from = (store,collection,id,unit) => {
    const record = scoped(collection,store,unit).find(row=>row.id===id);
    hold(record,"O registro selecionado não está disponível nesta loja.");
    return record;
  };
  const touch = record => { record.revisao = (record.revisao || 0)+1; };
  const log = (store,path,record,name,ctx,details="") => {
    touch(record);
    return D.append(store,"historico",D.newRecord({
      nome:name,colecao:path,registro:record.id,cliente:record.cliente || (path==="clientes"?record.id:undefined),
      loja:record.loja,autor:ctx.role,obs:details,data:D.hoje(),
    },record.status));
  };

  function seed(org) {
    const isAurora = org==="aurora";
    const date = D.hoje();
    const data = {};
    const item = (path,id,nome,values={}) => D.append(data,path,{
      id,nome,data:date,status:stateFor(path),revisao:0,...(pages[path]?.scope==="loja"?{loja:"matriz"}:{}),...values,
    });
    item("clientes","cliente-helena",isAurora?"Clara Nogueira":"Helena Ribeiro",
      {tipo:"Física",telefone:"(11) 0000-0001",email:"cliente@example.invalid",cidade:"São Paulo",uf:"SP",consent:true,vip:true});
    item("clientes","cliente-rafael",isAurora?"Isa Campos":"Rafael Nunes",
      {tipo:"Física",telefone:"(11) 0000-0002",cidade:"Campinas",uf:"SP"});
    item("clientes","cliente-beatriz","Beatriz Lima",{tipo:"Física",email:"beatriz@example.invalid",cidade:"São Paulo",uf:"SP"});
    item("equipe","equipe-ana","Ana Martins",{cargo:"Profissional óptico",licenca:"DEMO-OPT-01",assinatura:"Ana Martins · demonstração",comissao:4});
    item("equipe","equipe-lucas","Lucas Dias",{cargo:"Atendente / Vendedor",comissao:5});
    item("medicos","medico-demo","Marina Azevedo",{crm:"CRM-DEMO",uf:"SP"});
    item("fornecedores","fornecedor-demo","Distribuidora Óptica Ipê",{email:"compras@example.invalid",cidade:"São Paulo"});
    item("laboratorios","laboratorio-demo","Laboratório Prisma",{integracao:true,chave:"LAB-DEMO",email:"laboratorio@example.invalid"});
    item("categorias","categoria-demo","Armações de acetato",{tipo:"Categoria"});
    item("produtos","produto-aurora","Armação Aurora 54",
      {sku:"ARM-054",barra:"10420001",tipo:"Armação",marca:"Linha Aurora",modelo:"Aurora 54",cor:"Azul-marinho",aro:54,ponte:18,haste:145,
        diagonal:58,unidade:"Unidade",categoria:"categoria-demo",fornecedor:"fornecedor-demo",valor:120,custo:62,imagem:"entrada.jpg"});
    item("produtos","produto-ipê","Armação Ipê 52",
      {sku:"ARM-052",barra:"10420002",tipo:"Armação",marca:"Linha Ipê",modelo:"Ipê 52",cor:"Grafite",aro:52,ponte:17,valor:180,custo:85,fornecedor:"fornecedor-demo"});
    item("produtos","produto-kit","Kit de limpeza",
      {sku:"KIT-010",barra:"10420010",tipo:"Acessório",marca:"Tonni",valor:35,custo:12,fornecedor:"fornecedor-demo"});
    item("lentes","lente-simples","Visão simples · Antirreflexo",
      {tipo:"Visão simples",marca:"Prisma",modelo:"Asférica",material:"Resina",indice:"1.56",tratamento:"Antirreflexo",valor:60,custo:30,esfMin:-6,esfMax:6,cilMin:-3,cilMax:0});
    item("lentes","lente-multi","Multifocal · Fotossensível",
      {tipo:"Multifocal",marca:"Prisma",modelo:"Digital",material:"Resina",indice:"1.67",tratamento:"Fotossensível",valor:180,custo:87});
    item("lentes","lente-pendente","Ocupacional · Sob consulta",{tipo:"Ocupacional",indice:"1.60",tratamento:"Filtro azul"});
    for (const [loja] of unidades) {
      for (const [produto,quantity,minimum] of [["produto-aurora",loja==="matriz"?5:3,2],["produto-ipê",2,3],["produto-kit",11,4]]) {
        const entry = data.produtos.find(record=>record.id===produto);
        item("estoque","estoque-"+loja+"-"+produto,entry.nome,{loja,produto,fisico:quantity,reservado:0,disponivel:quantity,minimo:minimum,
          local:"Vitrine / "+entry.sku,valor:entry.valor,custo:entry.custo,status:quantity<minimum?"Estoque baixo":"Disponível"});
      }
      item("movimentos","movimento-"+loja,"Saldo inicial · Aurora 54",{loja,produto:"produto-aurora",quantidade:loja==="matriz"?5:3,status:"Registrado"});
      item("lojas","loja-"+loja,(isAurora?"Ótica Aurora":"Ótica Horizonte")+" · "+(loja==="matriz"?"Matriz":"Regional"),{loja,cidade:"São Paulo",validade:7});
    }
    item("receitas","receita-helena","Receita para longe",{cliente:"cliente-helena",medico:"medico-demo",validade:isoDay(90),
      od_longe_esf:-1.5,od_longe_cil:-0.5,od_longe_eixo:90,od_longe_dnp:31,oe_longe_esf:-1.25,oe_longe_dnp:32});
    item("receitas","receita-rafael","Receita multifocal",{cliente:"cliente-rafael",validade:isoDay(60),od_longe_esf:1.5,oe_longe_esf:1.25,
      od_longe_adicao:2,oe_longe_adicao:2,od_longe_dnp:32,oe_longe_dnp:31});
    item("exames","exame-demo","Exame óptico de acompanhamento",{cliente:"cliente-helena",responsavel:"equipe-ana",tipo:"Óculos",
      conclusao:"Retorno em seis meses.",retorno:isoDay(180),status:"Concluído",assinatura:"Ana Martins · demonstração"});
    item("agenda","agenda-1","Exame de Helena",{cliente:"cliente-helena",responsavel:"equipe-ana",inicio:date+"T09:30",duracao:30,tipo:"Exame",origem:"Existente"});
    item("agenda","agenda-2","Ajuste de armação",{cliente:"cliente-rafael",responsavel:"equipe-lucas",inicio:date+"T14:00",duracao:20,tipo:"Ajuste",origem:"Existente",
      local:"Avenida de Demonstração, 50"});
    item("agenda","agenda-3","Retirada de pedido",{cliente:"cliente-beatriz",responsavel:"equipe-lucas",inicio:date+"T16:15",duracao:15,tipo:"Retirada",origem:"Existente"});
    item("ordens-servico","os-demo","OS 1042 · Multifocal Prisma",{codigo:"OT-1042",cliente:"cliente-rafael",receita:"receita-rafael",
      lente:"lente-multi",tipo:"Óculos de grau",origem:"Do cliente",quantidade:1,valor:360,sinal:120,prazo:isoDay(2),previsao:isoDay(1),
      laboratorio:"laboratorio-demo",protocolo:"LAB-1042",aro:52,ponte:17,diagonal:57,sinalPago:120,status:"Em laboratório"});
    item("ordens-servico","os-pronta","OS 1043 · Visão simples",{codigo:"OT-1043",cliente:"cliente-beatriz",lente:"lente-simples",tipo:"Troca de lentes",
      origem:"Do cliente",quantidade:1,valor:120,sinal:40,sinalPago:40,prazo:isoDay(1),status:"Pronta"});
    item("ordens-servico","os-rascunho","OS 1044 · Armação Aurora",{codigo:"OT-1044",cliente:"cliente-helena",receita:"receita-helena",produto:"produto-aurora",
      lente:"lente-simples",tipo:"Óculos de grau",origem:"Da loja",quantidade:2,valor:240,sinal:0,prazo:isoDay(5),aro:54,ponte:18,diagonal:58});
    item("ordens-servico","os-retrabalho","OS 1040 · Ajuste de lente",{codigo:"OT-1040",cliente:"cliente-rafael",receita:"receita-rafael",
      lente:"lente-multi",tipo:"Conserto",origem:"Do cliente",quantidade:1,valor:160,sinal:0,prazo:isoDay(-2),status:"Refação"});
    for (const os of data["ordens-servico"]) if (os.receita) os.receitaVersao = snapshotPrescription(data,os.receita,{unit:"matriz"});
    item("vendas","venda-demo","Venda 1038 · Kit de cuidados",{cliente:"cliente-rafael",valor:70,meio:"Pix",status:"Confirmada",
      itens:[{produto:"produto-kit",nome:"Kit de limpeza",quantidade:2,preco:35}]});
    item("caixa","caixa-demo","Recebimento Venda 1038",{tipo:"Entrada",valor:70,meio:"Pix",cliente:"cliente-rafael",venda:"venda-demo",status:"Confirmado"});
    item("receber","titulo-demo","Parcela de manutenção",{cliente:"cliente-rafael",valor:120,saldo:120,meio:"Crediário",prazo:isoDay(10)});
    item("vendas","venda-regional","Venda 2010 · Kit de cuidados",{loja:"regional",cliente:"cliente-beatriz",valor:35,meio:"Pix",status:"Confirmada",
      itens:[{produto:"produto-kit",nome:"Kit de limpeza",quantidade:1,preco:35,centavos:3500}]});
    item("integracao-eventos","evento-demo","Envio ao laboratório de teste",{origem:"os-demo",obs:"Retorno recebido",status:"Sucesso"});
    item("integracao-eventos","evento-regional","Consulta de dados de teste",{loja:"regional",obs:"Retorno recebido",status:"Sucesso"});
    for (const [path,page] of Object.entries(pages)) {
      if (!page.create || data[path]) continue;
      const values = {};
      for (const field of page.fields) {
        if (field.id==="nome" || field.id==="status" || field.type==="file" || field.variant || field.celula) continue;
        if (field.type==="reference") {
          const target = data[field.source]?.[0];
          if (target) values[field.id] = target.id;
        } else if (field.type==="select") {
          values[field.id] = Array.isArray(field.values[0]) ? field.values[0][0] : field.values[0];
        } else if (["date","datetime-local","month"].includes(field.type)) {
          values[field.id] = field.type==="datetime-local" ? date+"T09:00" : field.type==="month" ? date.slice(0,7) : date;
        } else if (field.type==="number" && field.required) {
          values[field.id] = field.value ?? (field.money?85:Math.max(field.min || 0,1));
        } else if (field.required) values[field.id] = field.type==="email" ? "equipe@example.invalid" : "Exemplo da ótica";
      }
      if (path==="transferencias") values.destino = "regional";
      if (path==="config-fiscal") Object.assign(values,{documento:"CNPJ-DEMO",municipio:"3550308",codigo:"SERV-DEMO"});
      if (path==="pagar") values.saldo = values.valor;
      item(path,path+"-demo",page.name+" · Exemplo",values);
    }
    for (const [path,page] of Object.entries(pages)) {
      if (page.scope!=="loja" || !page.create || !data[path]?.length || data[path].some(record=>record.loja==="regional")) continue;
      const record = data[path][0];
      item(path,path+"-regional",page.name+" · Regional",{...record,id:path+"-regional",nome:page.name+" · Regional",loja:"regional",
        ...(path==="ordens-servico"?{codigo:"OT-R041",status:"Rascunho",sinalPago:0}:{}),...(path==="transferencias"?{destino:"matriz"}:{})});
    }
    return data;
  }

  function postedState(store,path,values,prior) {
    const page = pages[path];
    const desired = values.status ?? prior?.status ?? stateFor(path);
    return page.mutable && !page.mutable.includes(desired) ? prior?.status || stateFor(path) : desired;
  }

  function validate(store,path,values,ctx,prior) {
    if (path==="ordens-servico") {
      hold(!values.diagonal || !values.aro || values.diagonal>=values.aro,"A maior diagonal deve ser maior ou igual ao aro.");
      hold(!values.sinal || values.sinal<=Number(values.valor),"O sinal precisa caber no valor da ordem de serviço.");
      if (values.lente) {
        const lens = from(store,"lentes",values.lente,ctx.unit);
        hold(lens.valor!=null && lens.status!=="Inativo","Esta combinação de lente está inativa ou sem preço.");
        if (values.receita) {
          const rx = from(store,"receitas",values.receita,ctx.unit);
          hold(rx.cliente===values.cliente,"Essa receita pertence a outro cliente.");
          for (const eye of ["od","oe"]) for (const [id,label] of [["esf","esférico"],["cil","cilíndrico"]]) {
            const measure = rx[eye+"_longe_"+id];
            const minimum = lens[id+"Min"];
            const maximum = lens[id+"Max"];
            hold(measure==null || (minimum==null || measure>=minimum) && (maximum==null || measure<=maximum),
              "O grau "+label+" em "+eye.toUpperCase()+" está fora da faixa da lente selecionada.");
          }
        }
      }
    }
    if (path==="receitas" || path==="exames") {
      hold(!values.validade || !values.data || values.validade>=values.data,"A validade da receita deve ser posterior à sua data.");
      for (const eye of ["od","oe"]) for (const distance of ["longe","perto"]) {
        const prefix = eye+"_"+distance+"_";
        hold(!values[prefix+"cil"] || values[prefix+"eixo"]>=1 && values[prefix+"eixo"]<=180,"Informe um eixo de 1 a 180° para o cilíndrico em "+eye.toUpperCase()+" · "+distance+".");
      }
    }
    if (path==="produtos") {
      const keys = ["sku","barra"].filter(key=>values[key]);
      hold(!(store.produtos || []).some(product=>product.id!==prior?.id && product.status!=="Inativo" &&
        keys.some(key=>String(product[key]).toLowerCase()===String(values[key]).toLowerCase())),
      "Já existe um produto ativo com o mesmo SKU ou código de barras.");
    }
    if (path==="transferencias") hold(values.destino!==ctx.unit,"Selecione uma loja de destino diferente.");
    if (path==="lentes") for (const base of ["esf","cil"])
      hold(values[base+"Min"]==null || values[base+"Max"]==null || values[base+"Min"]<=values[base+"Max"],"O início da faixa precisa ser menor ou igual ao fim.");
    if (path==="agenda" && values.responsavel) {
      const start = Date.parse(values.inicio);
      const end = start+values.duracao*60000;
      const overlap = (store.agenda || []).some(item=>item.id!==prior?.id && item.responsavel===values.responsavel &&
        ["Agendada","Confirmada"].includes(item.status) && Date.parse(item.inicio)<end && Date.parse(item.inicio)+item.duracao*60000>start);
      hold(!overlap,"Já existe um horário para este profissional nesse intervalo.");
    }
    if (values.arquivo?.blob) hold(values.arquivo.blob.size<=10*1024*1024,"Escolha um arquivo fictício de até 10 MB.");
  }

  function snapshotPrescription(store,id,ctx) {
    if (!id) return undefined;
    const rx = from(store,"receitas",id,ctx.unit);
    const keys = ["nome","data","validade","medico","crm","dominante",...Object.keys(rx).filter(key=>/^o[de]_/.test(key))];
    return Object.fromEntries(keys.filter(key=>rx[key]!=null).map(key=>[key,rx[key]]));
  }

  function adjustQuote(record) {
    const factors = {"Visão simples":1,"Multifocal":2.15,"Bifocal":1.56,"Ocupacional":1.7,"Lente de contato":1.1};
    const treatment = /foto/i.test(record.tratamento) ? 1.45 : /anti|azul/i.test(record.tratamento) ? 1.22 : 1;
    const frames = Math.round(cents(record.armacao)*(1+Number(record.markup || 0)/100));
    const thickness = Number(record.grau || 0);
    const lenses = Math.round(cents(record.base)*(factors[record.tipo] || 1)*treatment*(1+thickness*0.05));
    const subtotal = record.itensOrcamento?.length?record.itensOrcamento.reduce((sum,item)=>sum+O.lineTotal(item),0):frames+lenses;
    const total = Math.max(0,subtotal+cents(record.acrescimo)-cents(record.desconto)+
      Math.round(subtotal*(Number(record.acrescimoPct || 0)-Number(record.descontoPct || 0))/100));
    const profit = total-cents(record.armacao)-cents(record.laboratorio)-cents(record.base);
    Object.assign(record,{valor:money(total),valorArmacao:money(frames),valorLentes:money(lenses),lucro:money(profit),margem:total?Math.round(profit/total*1000)/10:0});
    return record;
  }

  function create(store,path,values,ctx) {
    values = O.prepareCoverage?.(store,path,values,ctx) || values;
    validate(store,path,values,ctx);
    const record = D.newRecord(values,postedState(store,path,values));
    if (pages[path].scope==="loja") record.loja = ctx.unit;
    if (path==="ordens-servico") {
      record.codigo = "OT-"+record.id.slice(0,8).toUpperCase();
      record.receitaVersao = snapshotPrescription(store,values.receita,ctx);
      record.sinalPago = 0;
    }
    if (path==="orcamentos") adjustQuote(record);
    if (["pagar","receber"].includes(path)) record.saldo = record.valor;
    D.append(store,path,record);
    O.saveCoverage?.(store,path,record,ctx);
    log(store,path,record,"Registro incluído",ctx);
    return record;
  }

  function availability(store,path,record) {
    if (!pages[path]?.create || !record) return null;
    const activeFields = pages[path].mutable;
    const state = activeFields && !activeFields.includes(record.status) ?
      "A situação "+record.status+" preserva o histórico deste registro." : "";
    const linked = Object.entries(pages).find(([key,page])=>page.fields.some(field=>field.source===path &&
      (store[key] || []).some(row=>row[field.id]===record.id)));
    const saleItem = path==="produtos" && (store.vendas || []).some(sale=>sale.itens?.some(item=>item.produto===record.id));
    const saleCustomer = path==="clientes" && (store.vendas || []).some(sale=>sale.cliente===record.id);
    const stock = path==="produtos" && (store.estoque || []).some(item=>item.produto===record.id && item.fisico!==0);
    const reason = linked ? "Este registro está vinculado a "+linked[1].name+"." :
      saleItem || saleCustomer ? "Há uma venda que usa este registro." : stock ? "O produto ainda possui saldo em estoque." : "";
    const immutable = path==="receitas" && (store["ordens-servico"] || []).some(os=>os.receita===record.id && os.status!=="Rascunho") ?
      "A receita foi usada em uma ordem de serviço. Crie uma nova versão." : "";
    const transactions = ["receber","pagar"].includes(path) && (store.caixa || []).some(row=>row.titulo===record.id) ? "Já existe uma movimentação financeira para este título." : "";
    return {editReason:state || immutable || transactions,removeReason:state || reason || transactions};
  }

  function edit(store,path,id,fields,values,ctx,revision) {
    hold(pages[path].writers.includes(ctx.role),"Edição indisponível para este perfil.");
    const record = from(store,path,id,ctx.unit);
    const action = availability(store,path,record);
    hold(action && !action.editReason,action?.editReason || "Edição indisponível.");
    hold(revision==null || record.revisao===revision,"Este registro mudou em outra aba. Reabra o detalhe para editar.");
    const next = {...record,...Object.fromEntries((O.grids?.[path] || []).filter(grid=>values[grid.id]!==undefined)
      .map(grid=>[grid.id,values[grid.id]]))};
    for (const field of fields) {
      if (values[field.id]!==undefined) next[field.id] = values[field.id];
      else if (!["file","password","output"].includes(field.type)) delete next[field.id];
    }
    if (path==="ordens-servico") {
      next.receitaVersao = snapshotPrescription(store,next.receita,ctx);
      if (next.cliente!==record.cliente && !values.receita) delete next.receitaVersao;
    }
    next.status = postedState(store,path,next,record);
    if (path==="importacao" && values.previa) next.previa = values.previa;
    O.prepareCoverage?.(store,path,next,ctx,record);
    validate(store,path,next,ctx,record);
    if (path==="orcamentos") adjustQuote(next);
    if (["pagar","receber"].includes(path)) next.saldo = next.valor;
    Object.keys(record).filter(key=>!(key in next)).forEach(key=>delete record[key]);
    Object.assign(record,next);
    O.saveCoverage?.(store,path,record,ctx,true);
    log(store,path,record,"Registro alterado",ctx);
    return record;
  }

  function remove(store,path,id,ctx) {
    hold(pages[path].writers.includes(ctx.role),"Exclusão indisponível para este perfil.");
    const record = from(store,path,id,ctx.unit);
    const action = availability(store,path,record);
    hold(action && !action.removeReason,action?.removeReason || "Exclusão indisponível.");
    log(store,path,record,"Registro excluído",ctx);
    store[path] = store[path].filter(item=>item!==record);
  }

  function stockDelta(store,unit,id,physical,reserved,reason,values={}) {
    const product = D.get(store,"produtos",id);
    let position = byStock(store,unit,id);
    if (!position) position = D.append(store,"estoque",D.newRecord({nome:product.nome,loja:unit,produto:id,fisico:0,reservado:0,local:"Estoque",valor:product.valor,custo:product.custo,minimo:2},"Disponível"));
    const nextPhysical = position.fisico+physical;
    const nextReserved = position.reservado+reserved;
    hold(nextPhysical>=nextReserved && nextReserved>=0,"Saldo insuficiente para "+product.nome+" nesta loja.");
    const available = nextPhysical-nextReserved;
    Object.assign(position,{fisico:nextPhysical,reservado:nextReserved,disponivel:available,
      status:position.ativo===false?"Inativo":available<position.minimo?"Estoque baixo":"Disponível"});
    D.append(store,"movimentos",D.newRecord({nome:reason,produto:id,loja:unit,quantidade:physical || reserved,...values},"Registrado"));
    return position;
  }

  function cash(store,ctx,nome,amount,meio,extras={}) {
    if (!amount) return;
    return D.append(store,"caixa",D.newRecord({nome,loja:ctx.unit,valor:money(Math.abs(amount)),meio,
      tipo:amount>0?"Entrada":"Saída",...extras},"Confirmado"));
  }

  function title(store,ctx,record,amount,index,total,date) {
    return D.append(store,"receber",D.newRecord({nome:record.nome+" · Parcela "+index+"/"+total,valor:money(amount),saldo:money(amount),
      prazo:date,loja:ctx.unit,cliente:record.cliente,os:record.os,venda:record.id,meio:"Crediário"},"Em aberto"));
  }

  function act(store,path,id,action,values,ctx) {
    const record = from(store,path,id,ctx.unit);
    const spec = pages[path].actions.find(candidate=>candidate.id===action);
    hold(spec && spec.roles.includes(ctx.role) && spec.states.includes(record.status),"A situação ou o perfil bloqueia esta ação.");
    for (const field of spec.fields) if(field.type==="reference" && values[field.id]) from(store,field.source,values[field.id],ctx.unit);
    if (O.actCoverage?.(store,path,record,action,values,ctx)) {
      log(store,path,record,spec.name,ctx,values.motivo || values.obs || "");
      return record;
    }
    if (path==="ordens-servico") handleOrder(store,record,action,values,ctx);
    else if (action==="confirmar-venda") return sale(store,{...record,itens:record.itensRascunho?.length?record.itensRascunho:
      record.produto?[{produto:record.produto,quantidade:record.quantidade}]:[]},ctx,record);
    else if (path==="vendas") reverseSale(store,record,action,values,ctx);
    else if (action==="converter") {
      hold(record.cliente,"Vincule um cliente cadastrado antes de converter o orçamento.");
      const next = create(store,"ordens-servico",{nome:"OS · "+record.nome,cliente:record.cliente,produto:record.produto,quantidade:1,
        prazo:record.validade,origem:record.produto?"Da loja":"Do cliente",tipo:"Óculos de grau",tratamento:record.tratamento,valor:record.valor,
        ...(record.itensOrcamento?.length?{itensOs:record.itensOrcamento,valorAcordado:record.valor}:{})},ctx);
      record.os = next.id;
      record.status = "Convertido";
    } else if (action==="assinar") {
      const pro = D.get(store,"equipe",record.responsavel);
      hold(pro.licenca && pro.assinatura,"Cadastre a licença e a assinatura de demonstração do profissional.");
      record.assinatura = pro.assinatura;
      record.licenca = pro.licenca;
      record.status = "Concluído";
      if (record.agendar && record.retorno) create(store,"agenda",{nome:"Retorno · "+record.nome,cliente:record.cliente,responsavel:record.responsavel,
        inicio:record.retorno+"T09:00",duracao:30,tipo:"Retorno",origem:"Existente"},ctx);
    } else if (action==="confirmar" && path==="compras") {
      hold(record.produto && Number.isSafeInteger(record.quantidade) && record.quantidade>0 && record.custo>=0,
        "Informe produto, quantidade e custo antes de confirmar a entrada.");
      const quantity = record.quantidade*(record.fator || 1);
      const pos = stockDelta(store,ctx.unit,record.produto,quantity,0,"Entrada de mercadoria",{origem:id});
      const total = quantity*cents(record.custo)+cents(record.frete)+cents(record.despesas);
      pos.custo = money(Math.round(total/quantity));
      record.valor = money(total);
      if (record.conta) create(store,"pagar",{nome:"Compra · "+record.nome,fornecedor:record.fornecedor,valor:record.valor,tipo:"Única",
        prazo:record.prazo || record.data,referencia:id},ctx);
      record.status = "Confirmado";
    } else if (action==="reverter") {
      if (path==="compras") {
        const bill = (store.pagar || []).find(item=>item.referencia===id);
        hold(!bill || bill.status==="Em aberto","Estorne a baixa financeira antes de reverter a compra.");
        if (bill) {bill.status = "Cancelado"; bill.saldo = 0;}
        stockDelta(store,ctx.unit,record.produto,-record.quantidade*(record.fator || 1),0,"Estorno de compra",{origem:id});
      }
      if (path==="caixa") {
        const out = ["Sangria","Saída"].includes(record.tipo);
        cash(store,ctx,"Estorno · "+record.nome,cents(record.valor)*(out?1:-1),record.meio,{origem:id});
        record.estornado = true;
      }
      record.status = "Estornado";
    } else if (action==="despachar") {
      stockDelta(store,ctx.unit,record.produto,-record.quantidade,0,"Saída por transferência",{origem:id});
      record.status = "Em trânsito";
    } else if (action==="receber-transf") {
      hold(ctx.unit===record.destino,"Abra a loja de destino para registrar o recebimento.");
      hold(values.recebido<=record.quantidade,"A quantidade recebida excede a quantidade enviada.");
      hold(values.recebido===record.quantidade || values.motivo,"Informe o motivo da divergência.");
      if (values.recebido) stockDelta(store,ctx.unit,record.produto,values.recebido,0,"Entrada por transferência",{origem:id});
      Object.assign(record,{status:"Recebida",recebido:values.recebido,motivo:values.motivo});
    } else if (action==="ajustar") {
      hold(record.produto && Number.isSafeInteger(record.quantidade) && record.quantidade>=0,"Informe produto e quantidade antes de aplicar a contagem.");
      const previous = byStock(store,ctx.unit,record.produto)?.fisico || 0;
      stockDelta(store,ctx.unit,record.produto,record.quantidade-previous,0,"Ajuste de contagem",{origem:id,motivo:record.motivo});
      record.status = "Concluído";
    } else if (action==="emitir") {
      hold((store["config-fiscal"] || []).some(config=>config.loja===ctx.unit && config.documento && config.municipio && config.status==="Ativo"),
        "Ative a configuração fiscal da loja antes da emissão de demonstração.");
      record.status = {Sucesso:"Autorizado",Rejeitado:"Rejeitado",Indisponível:"Contingência"}[values.resultado] || values.resultado;
      O.documentoFiscal?.(store,record,ctx);
      if (record.status==="Autorizado") record.numero ||= "DEMO-"+id.slice(0,8).toUpperCase();
    } else if (action==="simular") {
      if (["retornos","receber"].includes(path))
        hold(D.find(store,"clientes",record.cliente)?.consent,"O cliente precisa autorizar o recebimento de avisos.");
      D.append(store,"integracao-eventos",D.newRecord({nome:spec.name,loja:ctx.unit,origem:id,obs:values.resultado},values.resultado));
      if (path==="integracoes") record.status = values.resultado==="Sucesso"?"Conectada":values.resultado;
    } else if (action==="cobrar-reparo") {
      hold(!record.titulo,"A cobrança deste reparo já existe.");
      hold(cents(record.valor)>0,"Informe o valor do reparo antes de gerar cobrança.");
      record.titulo = create(store,"receber",{nome:"Reparo · "+record.nome,cliente:record.cliente,os:record.os,valor:record.valor,prazo:record.data,meio:"Pix"},ctx).id;
    } else if (action==="fechar-caixa") {
      record.esperado = money(O.cashSessionBalance(store,record));
      record.conferido = values.conferido;
      record.valor = money(cents(values.conferido)-cents(record.esperado));
      record.fechamentoEm = D.hoje();
      record.status = "Fechada";
    } else if (action==="fechar-competencia") {
      hold(!(store.fechamentos || []).some(item=>item.id!==id && item.loja===ctx.unit &&
        item.competencia===record.competencia && item.tipo===record.tipo && item.status==="Fechado"),"Esta competência já está fechada.");
      const sellers = (store.equipe || []).filter(person=>!record.responsavel || person.id===record.responsavel);
      const sales = (store.vendas || []).filter(sale=>sale.loja===ctx.unit && sale.status==="Confirmada" && sale.data.startsWith(record.competencia));
      const attendance = (store.presencas || []).filter(row=>row.loja===ctx.unit && row.inicio?.startsWith(record.competencia));
      record.calculo = sellers.map(person=>{
        const commission = O.comissao?.(store,ctx,person,record.competencia) ?? sales.reduce((sum,sale)=>sum+(sale.itens || []).filter(line=>line.vendedor===person.id)
          .reduce((amount,line)=>amount+Math.round((line.centavos || 0)*Number(person.comissao || 0)/100),0),0);
        const adjustments = attendance.filter(row=>row.responsavel===person.id)
          .reduce((sum,row)=>sum+(["Dedução","Adiantamento"].includes(row.tipo)?-1:1)*cents(row.valor),0);
        const salary = record.tipo==="Folha"?cents(person.salario):0;
        return {nome:person.nome,comissao:money(commission),ajustes:money(adjustments),total:money(salary+commission+adjustments)};
      });
      record.valor = money(record.calculo.reduce((sum,row)=>sum+cents(row.total),cents(record.valor)));
      record.status = "Fechado";
    } else if (action==="planejar") {
      const stops = scoped("agenda",store,ctx.unit).filter(row=>row.inicio?.startsWith(record.data) && row.local && row.status!=="Cancelada");
      hold(stops.length,"Inclua um atendimento com endereço para a data selecionada.");
      const orderBy = record.metodo==="Por endereço"?"local":"inicio";
      record.paradas = stops.sort((a,b)=>a[orderBy].localeCompare(b[orderBy],"pt-BR")).map((stop,index)=>({
        nome:stop.nome,endereco:stop.local,horario:stop.inicio.slice(11,16),veiculo:(index%record.veiculos)+1,
      }));
      record.status = "Planejado";
    } else if (action==="estado") {
      record.status = values.status || "Cancelado";
    } else if (action==="confirmar") {
      if (path==="importacao") O.applyImport(store,record,ctx);
      if (path==="conciliacao" && record.titulo) {
        const bill = from(store,"receber",record.titulo,ctx.unit);
        hold((store.caixa || []).some(entry=>entry.titulo===bill.id && cents(entry.valor)===cents(record.valor)),
          "O título precisa de um recebimento de valor igual ao lançamento do extrato.");
        hold(!(store.conciliacao || []).some(item=>item.id!==id && item.titulo===bill.id && item.status==="Confirmado"),
          "Esse título já foi conciliado.");
        bill.conciliado = true;
      }
      record.status = "Confirmado";
    }
    log(store,path,record,spec.name,ctx,values.motivo || values.obs || values.resultado || "");
    return record;
  }

  function bulkReceive(store,ids,values,ctx) {
    hold(ids.length && ids.length===new Set(ids).size,"Selecione títulos abertos para baixar.");
    for (const id of ids) {
      const item = from(store,"receber",id,ctx.unit);
      act(store,"receber",id,"liquidar",{...values,valor:item.saldo},ctx);
    }
  }

  function handleOrder(store,record,action,values,ctx) {
    const rows = record.itensOs?.length?record.itensOs:[{produto:record.produto,quantidade:record.quantidade}];
    const controlled = rows.filter(row=>row.produto && O.controlsStock(store,row.produto));
    const move = (physical,reserved,reason) => {
      for (const row of controlled) stockDelta(store,ctx.unit,row.produto,physical*row.quantidade,reserved*row.quantidade,reason,{os:record.id});
    };
    const reserve = () => {
      if (record.reservada) return;
      move(0,1,"Reserva para OS");
      record.reservada = Boolean(controlled.length);
    };
    if (action==="reservar") {
      hold(controlled.length,"Selecione um item com controle de estoque para reservar.");
      reserve();
      record.status = "Reservada";
    } else if (action==="laboratorio") {
      hold(record.receitaVersao,"Vincule uma receita antes do envio ao laboratório.");
      hold(record.receitaVersao.od_longe_dnp || record.receitaVersao.oe_longe_dnp,"Informe DNP em pelo menos um olho antes do envio.");
      from(store,"laboratorios",values.laboratorio,ctx.unit);
      if (values.resultado==="Indisponível") { record.integracao = values.resultado; return; }
      reserve();
      Object.assign(record,{laboratorio:values.laboratorio,previsao:values.previsao,integracao:values.resultado,
        protocolo:"LAB-"+record.codigo.slice(3),status:"Em laboratório"});
    } else if (action==="sinal") {
      const amount = cents(values.valor);
      hold(amount>0 && amount+cents(record.sinalPago)<=cents(record.valor),"O sinal precisa ser positivo e caber no saldo da OS.");
      record.sinalPago = money(amount+cents(record.sinalPago));
      O.recordPayment(store,ctx,amount,values.meio,{nome:"Sinal · "+record.nome,os:record.id,cliente:record.cliente,
        data:values.data,sessao:values.gaveta,autorizacao:values.autorizacao});
    } else if (action==="receber-lab") record.status = "Em conferência";
    else if (action==="conferir-par") record.status = values.resultado==="Aprovado"?"Pronta":"Refação";
    else if (action==="entregar-os") {
      record.entregaEfetiva = D.hoje();
      if (record.venda) record.status = "Entregue";
      else sale(store,{cliente:record.cliente,os:record.id,meio:values.meio,parcelas:1,itens:[]},ctx);
    } else if (action==="cancelar-os") {
      hold(!record.venda,"Cancele primeiro a venda vinculada.");
      if (record.reservada) move(0,-1,"Liberação de reserva");
      for (const entry of (store.caixa || []).filter(item=>item.os===record.id && item.tipo==="Entrada"))
        cash(store,ctx,"Estorno de sinal · "+record.nome,-cents(entry.valor),entry.meio,{os:record.id});
      record.reservada = false;
      record.sinalPago = 0;
      record.status = "Cancelada";
      O.reverseFinancialOrigin?.(store,ctx,"os",record.id);
    }
  }

  function sale(store,values,ctx,draft) {
    hold(O.pages.pdv.roles.includes(ctx.role) || values.os && ctx.role==="Produção","Venda indisponível neste perfil.");
    const existing = values.os ? from(store,"ordens-servico",values.os,ctx.unit) : null;
    hold(!existing || existing.status==="Pronta" && !existing.venda,"A OS precisa estar pronta e sem venda vinculada.");
    const client = existing ? existing.cliente : values.cliente;
    hold(from(store,"clientes",client,ctx.unit).status!=="Anonimizado","O cadastro do cliente está anonimizado.");
    const seller = values.vendedor ? D.get(store,"equipe",values.vendedor) : null;
    const rows = existing ? O.saleFromOrder(store,existing,seller?.id) :
      values.itens.map(item=>{
        hold(Number.isInteger(item.quantidade) && item.quantidade>0,"Informe uma quantidade inteira maior que zero.");
        const selected = item.lente ? from(store,"lentes",item.lente,ctx.unit) : from(store,"produtos",item.produto,ctx.unit);
        if (item.produto) {
          hold(!selected.somenteOs,"O produto "+selected.nome+" só pode ser vendido com ordem de serviço.");
          hold(byStock(store,ctx.unit,item.produto)?.ativo!==false,"O produto está desativado nesta filial.");
        }
        const price = O.salePrice(store,ctx,client,item,selected);
        hold(price!=null && selected.status!=="Inativo","O item "+selected.nome+" está inativo ou sem preço.");
        if (item.vendedor) from(store,"equipe",item.vendedor,ctx.unit);
        return {produto:item.produto,lente:item.lente,nome:selected.nome,quantidade:item.quantidade,
          olho:item.olho,distancia:item.distancia,preco:price,centavos:item.brinde?0:O.lineTotal({...item,preco:price}),vendedor:item.vendedor || seller?.id};
      });
    hold(rows.length>0,"Adicione pelo menos um item à venda.");
    const total = rows.reduce((amount,item)=>amount+item.centavos,0);
    const discount = cents(values.desconto)+Math.round(total*Number(values.descontoPct || 0)/100);
    const addition = cents(values.acrescimo)+Math.round(total*Number(values.acrescimoPct || 0)/100);
    hold(discount>=0 && discount<=total,"O desconto não pode ultrapassar o total.");
    const paid = cents(existing?.sinalPago);
    const credit = cents(values.credito);
    hold(credit>=0 && credit<=total-discount+addition-paid,"O crédito excede o total a receber.");
    const eligibleCredits = (store.cashback || []).filter(item=>item.loja===ctx.unit && item.cliente===client &&
      item.status==="Disponível" && item.validade>=D.hoje()).sort((a,b)=>a.validade.localeCompare(b.validade));
    hold(credit<=eligibleCredits.reduce((sum,item)=>sum+cents(item.saldo ?? item.valor),0),"O cliente não possui esse saldo de cashback disponível.");
    const credits = [];
    let toConsume = credit;
    for (const item of eligibleCredits) {
      if (!toConsume) break;
      const available = cents(item.saldo ?? item.valor);
      const used = Math.min(available,toConsume);
      item.saldo = money(available-used);
      if (item.saldo===0) item.status = "Usado";
      credits.push({id:item.id,centavos:used});
      toConsume -= used;
    }
    const remaining = total-discount+addition-paid-credit;
    hold(remaining>=0,"O valor final ficou menor que o sinal recebido.");
    for (const item of rows) if (item.produto && O.controlsStock(store,item.produto))
      stockDelta(store,ctx.unit,item.produto,-item.quantidade,existing?.reservada?-item.quantidade:0,"Baixa por venda",{os:existing?.id});
    const record = D.newRecord({nome:draft?.nome || "Venda · "+(existing?.codigo || D.get(store,"clientes",client).nome),cliente:client,os:existing?.id,loja:ctx.unit,
      itens:rows,valor:money(total-discount+addition),bruto:money(total),desconto:money(discount),acrescimo:money(addition),sinal:money(paid),creditos:credits,credito:money(credit),
      receitaVersao:existing?.receitaVersao,meio:values.meio,vendedor:seller?.id,data:D.hoje(),origemCliente:values.origemCliente,
      autorizacao:values.autorizacao,obs:values.obs},"Confirmada");
    if (draft) record.id = draft.id;
    const second = cents(values.valorSegundo);
    hold(second>=0 && second<=remaining && (!second || values.segundoMeio),"Informe a segunda forma e um valor compatível com o saldo.");
    const settle = (amount,method,quantity) => {
      if (!amount) return;
      if (method!=="Crediário" && method!=="Cheque" && method!=="Convênio") {
        O.recordPayment(store,ctx,amount,method,{nome:record.nome,cliente:client,venda:record.id,os:record.os,
          autorizacao:values.autorizacao,plano:O.shopSettings(store,ctx.unit)?.planoVenda});
        return;
      }
      const installments = method==="Crediário" || method==="Cheque" ? quantity : 1;
      hold(Number.isInteger(installments) && installments>=1 && installments<=24 && amount>=installments,"Informe entre 1 e 24 parcelas com valor positivo.");
      O.ensureCredit(store,ctx,client,amount);
      const group = D.newRecord({}, "Ativo").id;
      for (let i=0;i<installments;i++) {
        const value = Math.floor(amount/installments)+(i<amount%installments?1:0);
        const payment = title(store,ctx,record,value,i+1,installments,values.primeiroVencimento
          ? O.paymentDate(values.primeiroVencimento,i,1,"Meses") : isoDay((i+1)*30));
        Object.assign(payment,{grupoTitulo:group,parcela:i+1,totalParcelas:installments,meio:method});
        if (method==="Cheque") O.recordPayment(store,ctx,value,method,{nome:record.nome,cliente:client,venda:record.id,
          titulo:payment.id,data:record.data,prazo:payment.prazo},false);
      }
    };
    settle(remaining-second,values.meio,Number(values.parcelas || 1));
    if (second) settle(second,values.segundoMeio,Number(values.parcelas || 1));
    if (existing) {
      Object.assign(existing,{venda:record.id,reservada:false,status:"Entregue",entregaEfetiva:record.data});
      log(store,"ordens-servico",existing,"Venda confirmada e retirada registrada",ctx);
    }
    const saleRecord = draft ? Object.assign(draft,record) : D.append(store,"vendas",record);
    O.finishSale(store,saleRecord,values,ctx);
    log(store,"vendas",saleRecord,"Venda confirmada",ctx);
    return saleRecord;
  }

  function reverseSale(store,record,action,values,ctx) {
    const titles = (store.receber || []).filter(item=>item.venda===record.id);
    hold(!titles.some(item=>item.status==="Quitado" || item.status==="Parcial"),"O crediário já tem recebimentos. Ajuste os títulos antes de devolver ou cancelar.");
    if (action==="devolver") {
      hold(!titles.length,"Use o cancelamento integral para esta venda parcelada em aberto.");
      hold(!record.credito,"Estorne a venda para devolver também o crédito de cashback.");
      const line = record.itens.find(item=>item.produto===values.produto && (item.devolvido || 0)<item.quantidade);
      hold(line && values.quantidade<=line.quantidade-(line.devolvido || 0),"Selecione um item da venda e uma quantidade ainda não devolvida.");
      const gross = item => item.centavos ?? cents(item.preco)*item.quantidade;
      const amount = Math.round(cents(record.valor)*gross(line)/Math.max(record.itens.reduce((sum,item)=>sum+gross(item),0),1)*
        values.quantidade/line.quantidade);
      line.devolvido = (line.devolvido || 0)+values.quantidade;
      if (O.controlsStock(store,line.produto)) stockDelta(store,ctx.unit,line.produto,values.quantidade,0,"Devolução",{venda:record.id});
      cash(store,ctx,"Devolução · "+record.nome,-amount,record.meio,{venda:record.id});
      record.status = record.itens.every(item=>item.devolvido===item.quantidade) ? "Devolvida" : "Devolução parcial";
      return;
    }
    for (const line of record.itens) {
      if (line.produto && O.controlsStock(store,line.produto))
        stockDelta(store,ctx.unit,line.produto,line.quantidade,0,"Estorno de venda",{venda:record.id});
    }
    for (const entry of (store.caixa || []).filter(item=>item.venda===record.id && item.tipo==="Entrada"))
      cash(store,ctx,"Estorno · "+record.nome,-cents(entry.valor),entry.meio,{venda:record.id});
    for (const bill of titles) {bill.status = "Cancelado";bill.saldo = 0;}
    for (const applied of record.creditos || []) {
      const item = D.get(store,"cashback",applied.id);
      item.saldo = money(cents(item.saldo)+applied.centavos);
      item.status = "Disponível";
    }
    const os = D.find(store,"ordens-servico",record.os);
    if (os) {
      delete os.venda;
      os.status = "Pronta";
      log(store,"ordens-servico",os,"Venda estornada",ctx);
    }
    record.status = "Cancelada";
    O.reverseFinancialOrigin?.(store,ctx,"venda",record.id);
  }

  Object.assign(O,{seed,scoped,availability,create,edit,remove,act,sale,adjustQuote,cash,isoDay,stateFor,cents,bulkReceive});
  O.domain = {stockDelta,log,from,byStock,snapshotPrescription,hold,money};
})();
