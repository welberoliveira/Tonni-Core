"use strict";

(() => {
  const D = window.TonniDados;
  const rules = {
    logistica:{
      recebimento:{states:["Aguardando alocação","Alocado"]}, pedidos:{states:["A separar"]},
      ocorrencias:{}, frota:{states:["Disponível"]}, depositantes:{}, docas:{states:["Agendada"]},
      inventarios:{states:["Pendente"]}, paletes:{}, cotacoes:{},
      manutencoes:{states:["Em manutenção"],fields:["nome","data","valor","obs"]},
      faturamento:{}, transporte:{states:["Rascunho"]},
    },
    advocacia:{
      clientes:{}, processos:{states:["Em andamento"]}, publicacoes:{states:["Vinculada"]}, agenda:{states:["Pendente"]},
      documentos:{}, honorarios:{states:["Em aberto"]}, projetos:{}, tarefas:{states:["Pendente"]},
      equipe:{states:["Convite de teste"]}, conversas:{states:["Aberta"],fields:["nome","projeto","arquivo"]},
    },
    contabilidade:{
      empresas:{}, contas:{}, centros:{}, lancamentos:{}, fiscal:{},
      financeiro:{states:["Em aberto"]}, conciliacao:{states:["Pendente"]}, folha:{}, patrimonio:{},
      obrigacoes:{states:["Pendente"]}, documentos:{}, sped:{states:["Rascunho"]},
    },
    recarga:{
      estacoes:{}, conectores:{states:["Disponível","Em manutenção"]}, tarifas:{}, motoristas:{},
      faturas:{states:["Em aberto"]}, cupons:{}, beneficios:{},
    },
    editais:{alertas:{}},
    videoconferencia:{
      reunioes:{states:["Aberta"],idle:true},
    },
  };
  const internalReferences = {
    logistica:[
      ["entregas","pedido","pedidos"],["entregas","veiculo","frota"],["entregas","depositante","depositantes"],
      ["pedidos","depositante","depositantes"],["ocorrencias","depositante","depositantes"],
      ["devolucoes","depositante","depositantes"],["transferencias","depositante","depositantes"],
      ["inventarios","depositante","depositantes"],["paletes","depositante","depositantes"],
      ["transporte","depositante","depositantes"],["movimentacoes","depositante","depositantes"],
    ],
    advocacia:[["agenda","publicacao","publicacoes"]],
    contabilidade:[["conciliacao","titulo","financeiro"]],
    recarga:[["transacoes","sessao","sessoes"]],
  };
  const hold = (condition,message) => { if (!condition) throw new Error(message); };
  const cents = value => Math.round(Number(value || 0)*100);
  const rulesFor = (product,path) => rules[product]?.[path];
  const collectionFor = (page,path) => page.store || path;
  const isReceipt = (product,path) => product==="logistica" && path==="recebimento";

  function availability(data,product,path,page,record) {
    if (product==="oticas") return window.TonniOticas.availability(data,path,record);
    const rule = rulesFor(product,path);
    if (!rule || !record) return null;
    let restriction = "";
    if (rule.states && !rule.states.includes(record.status))
      restriction = "A situação "+record.status+" bloqueia alterações. Para editar ou excluir, o registro precisa estar em "+rule.states.join(" ou ")+".";
    else if (rule.idle && [record.admitidos,record.espera,record.mensagens,record.quadro,record.salas,record.reacoes].some(rows=>rows?.length))
      restriction = "A reunião já tem atividade na sala.";
    else if (isReceipt(product,path)) restriction = receiptBlockReason(data,product,record);
    return {
      editReason:restriction,
      removeReason:restriction || linkedRecordReason(data,product,collectionFor(page,path),record.id),
    };
  }

  function fields(product,path,page,record) {
    const rule = rulesFor(product,path) || {};
    return page.fields.filter(field=>(!rule.fields || rule.fields.includes(field.id)) &&
      !(isReceipt(product,path) && record.status==="Alocado" && field.id==="depois") &&
      !(product==="advocacia" && path==="agenda" && record.publicacao && field.id==="processo"))
      .map(field=>field.type==="file" && record[field.id] ? {...field,required:false,help:"Selecione um arquivo para substituir o anexo atual."} :
        field.type==="password" && record[field.id] ? {...field,help:"Preencha para trocar a senha atual.",value:""} : field);
  }

  function applyEdit(data,product,path,page,id,spec,values) {
    const collection = collectionFor(page,path);
    const record = D.get(data,collection,id);
    const actions = availability(data,product,path,page,record);
    hold(actions && !actions.editReason,actions?.editReason || "Edição indisponível para este registro.");
    const changed = {...record};
    for (const field of spec) {
      if (values[field.id] !== undefined) changed[field.id] = values[field.id];
      else if (field.type!=="file" && field.type!=="password") delete changed[field.id];
    }
    if (product==="logistica") {
      if (path==="recebimento") {
        if (record.status==="Alocado") changed.depois = false;
        hold(!changed.validade || !changed.fabricacao || changed.fabricacao<=changed.validade,
          "A validade deve ser posterior ou igual à fabricação.");
        hold(changed.depois || changed.local,"Informe a localização ou marque Definir localização depois.");
        hold(!(data.lotes || []).some(lote=>lote.id!==id && lote.lote===changed.lote && lote.depositante===changed.depositante),
          "Já existe uma entrada com este lote e depositante.");
        changed.saldo = changed.quantidade;
        changed.local = changed.depois ? "" : changed.local;
        changed.status = changed.depois ? "Aguardando alocação" : "Alocado";
        for (const movement of data.movimentacoes || []) if (movement.lote===id)
          Object.assign(movement,{depositante:changed.depositante,quantidade:changed.quantidade});
      }
      if (path==="pedidos" || path==="paletes") {
        const lote = D.get(data,"lotes",changed.lote);
        if (path==="pedidos") hold(lote.status==="Alocado" && lote.saldo>=changed.quantidade,
          "O lote deve estar alocado e ter saldo para o pedido.");
        changed.depositante = lote.depositante;
      }
      if (path==="ocorrencias" || path==="transporte")
        changed.depositante = D.get(data,"entregas",changed.entrega).depositante;
      if (path==="cotacoes") changed.valor = Math.round(changed.distancia*cents(changed.tarifa)+changed.peso*12)/100;
      if (path==="faturamento") changed.valor = changed.quantidade*cents(changed.custo)/100;
    }
    if (product==="advocacia" && path==="processos") {
      hold(!changed.cnj || !(data.processos || []).some(item=>item.id!==id && item.cnj===changed.cnj),"O número CNJ já foi cadastrado.");
    }
    if (product==="contabilidade" && path==="lancamentos") {
      hold(cents(changed.valorDebito)===cents(changed.valorCredito),"O débito e o crédito precisam ter o mesmo valor.");
      hold(changed.debito!==changed.credito,"Escolha contas distintas para débito e crédito.");
    }
    if (product==="videoconferencia" && path==="reunioes") {
      if (!changed.protegida) delete changed.senha;
      else hold(changed.senha,"Informe a senha de demonstração para a reunião protegida.");
    }
    data[collection] = data[collection].map(item=>item.id===id?changed:item);
    if (product==="logistica" && path==="ocorrencias") updateOccurrence(data,record.entrega,changed.entrega);
    return changed;
  }

  function incoming(product,target) {
    const domain = window.TonniDominios[product];
    const configured = Object.entries(domain.pages).flatMap(([path,page])=>
      page.fields.filter(field=>field.source===target)
        .map(field=>[collectionFor(page,path),field.id,target]));
    return [...configured,...(internalReferences[product] || []).filter(([, ,name])=>name===target)];
  }

  function linkedRecordReason(data,product,collection,id) {
    const linked = incoming(product,collection).find(([store,field])=>
      (data[store] || []).some(item=>item.id!==id && item[field]===id));
    if (!linked) return "";
    const title = Object.entries(window.TonniDominios[product].pages)
      .find(([path,page])=>collectionFor(page,path)===linked[0])?.[1].name || linked[0];
    return "Este registro está vinculado a "+title+". Resolva o vínculo para continuar.";
  }

  function receiptBlockReason(data,product,record) {
    const used = record.saldo!==record.quantidade || (data.movimentacoes || []).some(item=>
      item.lote===record.id && item.nome!=="Entrada" && item.nome!=="Alocação");
    return used ? "O lote já possui movimentações posteriores à entrada e à alocação." :
      linkedRecordReason(data,product,"lotes",record.id);
  }

  function updateOccurrence(data,...deliveries) {
    for (const id of new Set(deliveries)) {
      const delivery = D.find(data,"entregas",id);
      if (!delivery) continue;
      const last = (data.ocorrencias || []).findLast(record=>record.entrega===id);
      if (last) delivery.ocorrencia = last.nome;
      else delete delivery.ocorrencia;
    }
  }

  function remove(data,product,path,page,id) {
    const collection = collectionFor(page,path);
    const record = D.get(data,collection,id);
    const actions = availability(data,product,path,page,record);
    hold(actions && !actions.removeReason,actions?.removeReason || "Exclusão indisponível para este registro.");
    if (isReceipt(product,path)) {
      data.movimentacoes = (data.movimentacoes || []).filter(item=>item.lote!==id);
    }
    if (product==="logistica" && path==="manutencoes") {
      const vehicle = D.get(data,"frota",record.veiculo);
      if (vehicle.status==="Em manutenção" &&
        !(data.manutencoes || []).some(item=>item.id!==id && item.veiculo===vehicle.id && item.status==="Em manutenção"))
        vehicle.status = "Disponível";
    }
    if (product==="advocacia" && path==="processos")
      data.historico = (data.historico || []).filter(item=>item.processo!==id);
    if (product==="advocacia" && path==="agenda" && record.publicacao) {
      const publication = D.find(data,"publicacoes",record.publicacao);
      if (publication?.status==="Com prazo") publication.status = "Vinculada";
    }
    data[collection] = data[collection].filter(item=>item.id!==id);
    if (product==="logistica" && path==="ocorrencias") updateOccurrence(data,record.entrega);
  }

  window.TonniCrud = {hasCrud:(product,path)=>Boolean(product==="oticas" ? window.TonniOticas.pages[path]?.create : rulesFor(product,path)),availability,fields,applyEdit,remove};
})();
