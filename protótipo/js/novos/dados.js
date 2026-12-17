"use strict";

(() => {
  const hoje = () => new Intl.DateTimeFormat("sv-SE").format(new Date());
  const moeda = new Intl.NumberFormat("pt-BR",{style:"currency",currency:"BRL"});
  const date = hoje();
  const competencia = date.slice(0,7);
  const version = 2;
  const versionFor = product => product==="oticas"?3:version;
  const cents = value => Math.round(Number(value || 0)*100);
  let connection;

  function openDatabase() {
    if (connection) return connection;
    connection = new Promise((resolve,reject) => {
      const request = indexedDB.open("tonni-prototipos",1);
      request.onupgradeneeded = () => request.result.createObjectStore("contextos");
      request.onsuccess = () => {
        request.result.onversionchange = () => {
          request.result.close();
          connection = undefined;
        };
        resolve(request.result);
      };
      request.onerror = () => { connection = undefined; reject(request.error); };
      request.onblocked = () => { connection = undefined; reject(new Error("Armazenamento em uso por outra versão do ambiente.")); };
    });
    return connection;
  }

  function seed(product, org) {
    if (product === "oticas") return window.TonniOticas.seed(org);
    if (product === "logistica") return {
      depositantes:[
        {id:"depositante-1",nome:"Mercado Horizonte",documento:"DEMO-001",email:"recebimento@example.invalid",status:"Ativo"},
        {id:"depositante-2",nome:"Casa Ipê",documento:"DEMO-002",email:"operacao@example.invalid",status:"Ativo"},
      ],
      lotes:[
        {id:"lote-1",nome:"Caixa térmica 24 L",lote:"CT-2401",depositante:"depositante-1",quantidade:40,saldo:40,custo:23.5,data:date,local:"A-01-03",status:"Alocado"},
        {id:"lote-2",nome:"Embalagem retornável",lote:"ER-1806",depositante:"depositante-2",quantidade:70,saldo:70,custo:8,data:date,local:"B-03-02",status:"Alocado"},
      ],
      frota:[
        {id:"frota-1",nome:"Furgão 08",placa:"DEMO-008",motorista:"Clara Mendes",km:26870,status:"Disponível"},
        {id:"frota-2",nome:"VUC 12",placa:"DEMO-012",motorista:"Bruno Costa",km:58321,status:"Em manutenção"},
      ],
    };
    if (product === "advocacia") return {
      clientes:[
        {id:"cliente-1",nome:"Helena Ramos",email:"helena@example.invalid",telefone:"(00) 0000-0000",relato:"Nota reservada de demonstração.",status:"Ativo"},
        {id:"cliente-2",nome:"Cooperativa Aurora",email:"aurora@example.invalid",status:"Em atendimento"},
      ],
      processos:[
        {id:"processo-1",nome:"Consulta de contrato",cliente:"cliente-1",cnj:"0000001-00.2026.8.00.0000",area:"Cível",classe:"Procedimento comum",fase:"Inicial",tribunal:"Tribunal de demonstração",responsavel:"Ana Dias",relato:"Parecer sigiloso de exemplo.",status:"Em andamento"},
        {id:"processo-2",nome:"Revisão de prestação de serviço",cliente:"cliente-2",cnj:"0000002-00.2026.8.00.0000",area:"Cível",fase:"Recurso",status:"Em andamento"},
      ],
      publicacoes:[{id:"publicacao-1",nome:"Intimação para ciência",processo:"processo-1",data:date,texto:"Ciência demonstrativa da juntada.",status:"Vinculada"}],
    };
    if (product === "contabilidade") return {
      empresas:[
        {id:"empresa-1",nome:org==="aurora"?"Cooperativa Aurora":"Papelaria Horizonte",cnpj:"DEMO-010",regime:"Simples Nacional",status:"Ativo"},
        {id:"empresa-2",nome:"Oficina do Ipê",cnpj:"DEMO-011",regime:"Lucro Presumido",status:"Ativo"},
      ],
      contas:[
        {id:"caixa",codigo:"1.1.01",nome:"Caixa",natureza:"Ativo",status:"Ativo"},
        {id:"banco",codigo:"1.1.02",nome:"Banco",natureza:"Ativo",status:"Ativo"},
        {id:"fornecedores",codigo:"2.1.01",nome:"Fornecedores",natureza:"Passivo",status:"Ativo"},
        {id:"receita",codigo:"3.1.01",nome:"Receita de serviços",natureza:"Receita",status:"Ativo"},
        {id:"despesa",codigo:"4.1.01",nome:"Despesas operacionais",natureza:"Despesa",status:"Ativo"},
      ],
      lancamentos:[
        {id:"lancamento-1",nome:"Receita de serviços",empresa:"empresa-1",data:date,competencia,debito:"caixa",credito:"receita",valorDebito:650,valorCredito:650,status:"Escriturado"},
      ],
    };
    if (product === "recarga") return {
      estacoes:[
        {id:"estacao-1",nome:"Estação Parque das Águas",endereco:"Av. do Parque, 240",cidade:"São Paulo",modelo:"60 kW",status:"Ativa"},
        {id:"estacao-2",nome:"Estação Centro Cívico",endereco:"Praça Cívica, 25",cidade:"Curitiba",modelo:"22 kW",status:"Ativa"},
      ],
      tarifas:[{id:"tarifa-1",nome:"Padrão diurna",valor:1.89,status:"Ativa"},{id:"tarifa-2",nome:"Recarga urbana",valor:1.57,status:"Ativa"}],
      conectores:[
        {id:"plug-1",nome:"P01 · Sul",estacao:"estacao-1",tipo:"CCS2",potencia:60,tarifa:"tarifa-1",status:"Disponível"},
        {id:"plug-2",nome:"P02 · Norte",estacao:"estacao-1",tipo:"Tipo 2",potencia:22,tarifa:"tarifa-2",status:"Em manutenção"},
        {id:"plug-3",nome:"P03 · Praça",estacao:"estacao-2",tipo:"Tipo 2",potencia:22,tarifa:"tarifa-2",status:"Disponível"},
      ],
    };
    if (product === "videoconferencia") return {reunioes:[
      {id:"sala-exemplo",nome:"Reunião de operações",codigo:"TONNI-OPS",status:"Aberta",mensagens:[],salas:[],admitidos:[],reacoes:[]},
    ]};
    return {};
  }

  function hydrate(stored, product, org, context) {
    if (stored && stored.version >= versionFor(product)) return stored.data;
    const current = stored?.data || seed(product,org);
    const additions = window.TonniDadosExemplo.extraFixtures(product,date,org,context.split("/")[2]);
    for (const [collection,examples] of Object.entries(additions)) {
      const rows = current[collection] ||= [];
      const existing = new Set(rows.map(record=>record.id));
      rows.push(...examples.filter(record=>!existing.has(record.id)));
    }
    if (stored && product==="oticas") {
      const examples = window.TonniOticas.seed(org);
      for(const name of window.TonniOticas.coverageCollections) if(!current[name]) current[name] = examples[name];
    }
    return current;
  }

  async function read(product, org, context) {
    const db = await openDatabase();
    return new Promise((resolve,reject) => {
      const request = db.transaction("contextos").objectStore("contextos").get(context);
      request.onsuccess = () => {
        try { resolve(hydrate(request.result,product,org,context)); }
        catch (error) { reject(error); }
      };
      request.onerror = () => reject(request.error);
    });
  }

  async function change(product, org, context, modify) {
    const db = await openDatabase();
    return new Promise((resolve,reject) => {
      const tx = db.transaction("contextos","readwrite");
      const records = tx.objectStore("contextos");
      let result;
      let problem;
      const request = records.get(context);
      request.onsuccess = () => {
        try {
          const previous = hydrate(request.result,product,org,context);
          result = modify(previous);
          records.put({version:versionFor(product),data:result},context);
        } catch (error) {
          problem = error;
          tx.abort();
        }
      };
      tx.oncomplete = () => resolve(result);
      tx.onabort = () => reject(problem || tx.error || new Error("A alteração foi interrompida."));
      tx.onerror = () => reject(tx.error);
    });
  }

  async function resetProduct(product) {
    const db = await openDatabase();
    return new Promise((resolve,reject) => {
      const tx = db.transaction("contextos","readwrite");
      const prefix = product+"/";
      tx.objectStore("contextos").delete(IDBKeyRange.bound(prefix,prefix+"\uffff"));
      tx.oncomplete = resolve;
      tx.onerror = () => reject(tx.error);
    });
  }

  const find = (data, collection, id) => (data[collection] || []).find(record => record.id===id);
  const append = (data, collection, record) => {
    (data[collection] ||= []).push(record);
    return record;
  };
  const get = (data, collection, id) => {
    const record = find(data,collection,id);
    if (!record) throw new Error("Escolha um registro disponível no ambiente atual.");
    return record;
  };
  const check = (ok, message) => { if (!ok) throw new Error(message); };
  const newRecord = (values, status) => ({id:crypto.randomUUID(),...values,status,data:values.data || hoje()});
  const movement = (data, lote, nome, quantidade) => append(data,"movimentacoes",newRecord({
    nome,lote:lote.id,depositante:lote.depositante,quantidade,
  },"Registrada"));
  const history = (data, processo, nome) => append(data,"historico",newRecord({nome,processo},"Registrado"));

  function create(data, product, page, values) {
    const record = newRecord(values,values.status || "Ativo");
    let collection = page;
    if (product==="logistica") {
      if (page==="recebimento") {
        collection = "lotes";
        check(values.depois || values.local,"Informe a localização ou marque Definir localização depois.");
        check(!values.validade || !values.fabricacao || values.fabricacao<=values.validade,"A validade deve ser posterior ou igual à fabricação.");
        check(!(data.lotes || []).some(lote => lote.lote===values.lote && lote.depositante===values.depositante),
          "Já existe uma entrada com este lote e depositante.");
        record.status = values.depois ? "Aguardando alocação" : "Alocado";
        record.saldo = values.quantidade;
        record.local = values.depois ? "" : values.local;
        movement(data,record,"Entrada",values.quantidade);
      }
      if (page==="pedidos") {
        const lote = get(data,"lotes",values.lote);
        check(lote.status==="Alocado" && lote.saldo>=values.quantidade,"O lote deve estar alocado e ter saldo para o pedido.");
        record.depositante = lote.depositante;
        record.status = "A separar";
      }
      if (page==="ocorrencias") {
        const entrega = get(data,"entregas",values.entrega);
        record.depositante = entrega.depositante;
        record.status = "Registrada";
        entrega.ocorrencia = values.nome;
      }
      if (page==="docas") record.status = "Agendada";
      if (["devolucoes","transferencias","inventarios","paletes"].includes(page)) {
        const lote = get(data,"lotes",values.lote);
        record.depositante = lote.depositante;
        if (page==="devolucoes") {
          lote.saldo += values.quantidade;
          record.status = "Recebida";
          movement(data,lote,"Devolução",values.quantidade);
        }
        if (page==="transferencias") {
          record.origem = lote.local;
          check(lote.local !== record.nome,"Informe uma localização diferente da localização atual.");
          lote.local = record.nome;
          record.status = "Transferida";
          movement(data,lote,"Transferência para "+record.nome,0);
        }
        if (page==="inventarios") record.status = "Pendente";
      }
      if (page==="cotacoes") {
        record.valor = Math.round(values.distancia*cents(values.tarifa)+values.peso*12)/100;
        record.status = "Calculada";
      }
      if (page==="manutencoes") {
        const veiculo = get(data,"frota",values.veiculo);
        check(veiculo.status==="Disponível","O veículo precisa estar disponível para abrir uma manutenção.");
        veiculo.status = "Em manutenção";
        record.status = "Em manutenção";
      }
      if (page==="faturamento") {
        record.valor = values.quantidade*cents(values.custo)/100;
        record.status = "Faturado";
      }
      if (page==="transporte") {
        record.depositante = get(data,"entregas",values.entrega).depositante;
        record.status = "Rascunho";
      }
    }
    if (product==="advocacia") {
      const states = {processos:"Em andamento",publicacoes:"Vinculada",agenda:"Pendente",documentos:"Anexado",
        honorarios:"Em aberto",tarefas:"Pendente",equipe:"Convite de teste",conversas:"Aberta"};
      record.status = states[page] || record.status;
      if (page==="conversas") record.mensagens = [{nome:"Mensagem inicial",texto:values.texto,data:hoje()}];
      if (page==="processos") {
        check(!values.cnj || !(data.processos || []).some(item => item.cnj===values.cnj),"O número CNJ já foi cadastrado neste escritório.");
        history(data,record.id,"Processo aberto");
      } else if (record.processo) history(data,record.processo,record.nome);
    }
    if (product==="contabilidade" && page==="lancamentos") {
      check(cents(values.valorDebito)===cents(values.valorCredito),"O débito e o crédito precisam ter o mesmo valor.");
      check(values.debito!==values.credito,"Escolha contas distintas para débito e crédito.");
      record.status = "Escriturado";
    }
    if (product==="contabilidade") {
      const states = {fiscal:"Registrada",financeiro:"Em aberto",conciliacao:"Pendente",obrigacoes:"Pendente",documentos:"Anexado",sped:"Rascunho"};
      record.status = states[page] || record.status;
    }
    if (product==="recarga" && page==="sessoes") {
      const plug = get(data,"conectores",values.conector);
      check(plug.estacao===values.estacao,"O conector precisa pertencer à estação escolhida.");
      check(plug.status==="Disponível","O conector está indisponível. Escolha um conector disponível.");
      const tarifa = get(data,"tarifas",plug.tarifa);
      Object.assign(record,{inicio:Date.now(),tarifa:tarifa.valor,potencia:plug.potencia,duracao:0,energia:0,valor:0,status:"Em recarga"});
      plug.status = "Ocupado";
    }
    if (product==="recarga") {
      if (page==="faturas") record.status = "Em aberto";
      if (page==="carteira") record.status = "Crédito de teste";
    }
    if (product==="videoconferencia" && page==="reunioes") {
      check(!values.protegida || values.senha,"Informe a senha de demonstração para a reunião protegida.");
      Object.assign(record,{
        codigo:"TONNI-"+record.id.slice(0,6).toUpperCase(),
        status:"Aberta",mensagens:[],salas:[],admitidos:[],reacoes:[],
      });
    }
    append(data,collection,record);
    return record;
  }

  function act(data, product, page, collection, id, action, values) {
    const record = get(data,collection,id);
    if (product==="logistica") {
      if (action==="alocar") {
        check(record.status==="Aguardando alocação","O lote já possui localização.");
        Object.assign(record,{local:values.local,depois:false,status:"Alocado"});
        movement(data,record,"Alocação",record.saldo);
      }
      if (action==="separar") {
        const lote = get(data,"lotes",record.lote);
        check(record.status==="A separar","O pedido já saiu da etapa de separação.");
        check(lote.saldo>=record.quantidade,"O saldo do lote mudou. Confira o estoque.");
        lote.saldo -= record.quantidade;
        movement(data,lote,"Saída para separação",-record.quantidade);
        record.status = "Separado";
      }
      if (action==="romaneio") {
        check(record.status==="Separado","Separe o pedido antes de gerar o romaneio.");
        const veiculo = get(data,"frota",values.veiculo);
        check(veiculo.status==="Disponível","O veículo precisa estar disponível.");
        veiculo.status = "Em rota";
        record.status = "Em rota";
        append(data,"entregas",newRecord({...values,nome:"Romaneio · "+record.nome,pedido:id,depositante:record.depositante},"Em rota"));
      }
      if (action==="entregar") {
        check(record.status==="Em rota","Este romaneio já foi concluído.");
        Object.assign(record,values,{status:"Entregue"});
        get(data,"pedidos",record.pedido).status = "Entregue";
        get(data,"frota",record.veiculo).status = "Disponível";
      }
      if (action==="conferir-doca") {
        check(record.status==="Agendada","A chegada já foi confirmada.");
        record.status = "Recebida na doca";
      }
      if (action==="fechar-inventario") {
        check(record.status==="Pendente","A contagem já foi conciliada.");
        const lote = get(data,"lotes",record.lote);
        movement(data,lote,"Ajuste de inventário",record.quantidade-lote.saldo);
        lote.saldo = record.quantidade;
        record.status = "Conciliada";
      }
      if (action==="fechar-manutencao") {
        check(record.status==="Em manutenção","A manutenção já foi concluída.");
        get(data,"frota",record.veiculo).status = "Disponível";
        record.status = "Concluída";
      }
      if (action==="emitir-transporte") {
        check(record.status==="Rascunho","O documento já foi autorizado na simulação.");
        record.status = "Autorizado em simulação";
        record.protocolo = "TONNI-"+record.id.slice(0,8).toUpperCase();
      }
    }
    if (product==="advocacia") {
      if (action==="prazo") {
        check(record.status==="Vinculada","Já existe um prazo vinculado a esta publicação.");
        append(data,"agenda",newRecord({...values,nome:record.nome,processo:record.processo,publicacao:id},"Pendente"));
        record.status = "Com prazo";
      }
      if (action==="concluir-prazo") record.status = "Concluído";
      if (action==="receber-honorario") record.status = "Recebido";
      if (action==="concluir-tarefa") record.status = "Concluída";
      if (action==="responder-conversa") record.mensagens.push({nome:"Resposta",texto:values.texto,data:hoje()});
      if (record.processo) history(data,record.processo,record.nome+" · "+record.status);
    }
    if (product==="contabilidade") {
      if (action==="liquidar-titulo") {
        check(record.status==="Em aberto","Este título já foi liquidado.");
        Object.assign(record,values,{status:"Liquidado"});
      }
      if (action==="conciliar-titulo") {
        const titulo = get(data,"financeiro",values.titulo);
        check(titulo.empresa===record.empresa && cents(titulo.valor)===cents(record.valor) && titulo.status==="Liquidado",
          "O título precisa estar liquidado e ter a mesma empresa e valor do movimento.");
        titulo.status = "Conciliado";
        Object.assign(record,values,{status:"Conciliado"});
      }
      if (action==="concluir-obrigacao") record.status = "Entregue";
      if (action==="gerar-sped") {
        const text = ["Rascunho demonstrativo Tonni",record.tipo,record.competencia,record.nome].join("\n");
        record.arquivo = {name:"sped-demonstracao.txt",blob:new Blob([text],{type:"text/plain"})};
        record.status = "Gerado localmente";
      }
    }
    if (product==="recarga") {
      if (action==="manutencao") {
        check(record.status!=="Ocupado","Encerre a sessão antes de alterar o conector.");
        record.status = values.status;
      }
      if (action==="pausar") {
        check(record.status==="Em recarga","A sessão já está em pausa.");
        record.status = "Pausada";
        record.tempoAtivo = (record.tempoAtivo || 0)+Date.now()-record.inicio;
      }
      if (action==="retomar") {
        check(record.status==="Pausada","Apenas sessões pausadas podem ser retomadas.");
        record.status = "Em recarga";
        record.inicio = Date.now();
      }
      if (action==="encerrar-recarga") {
        check(record.status!=="Encerrada","Esta sessão já foi encerrada.");
        const tempo = (record.tempoAtivo || 0)+(record.status==="Em recarga" ? Date.now()-record.inicio : 0);
        record.duracao = Math.max(1,Math.ceil(tempo/60000));
        record.energia = Number((record.potencia*record.duracao/60).toFixed(2));
        record.valor = Math.round(record.energia*cents(record.tarifa))/100;
        record.status = "Encerrada";
        get(data,"conectores",record.conector).status = "Disponível";
        append(data,"transacoes",newRecord({nome:record.pagamento,sessao:id,energia:record.energia,valor:record.valor},"Simulada"));
      }
      if (action==="liquidar-fatura") {
        check(record.status==="Em aberto","O pagamento de exemplo já foi registrado.");
        record.status = "Paga em simulação";
      }
    }
    return record;
  }

  function ledger(data, empresa, month) {
    const entries = (data.lancamentos || []).filter(record => (!empresa || record.empresa===empresa) && (!month || record.competencia===month));
    const accounts = new Map((data.contas || []).map(({id,...rest}) => [id,{...rest,debito:0,credito:0}]));
    for (const entry of entries) {
      accounts.get(entry.debito).debito += cents(entry.valorDebito);
      accounts.get(entry.credito).credito += cents(entry.valorCredito);
    }
    return {entries,accounts:[...accounts.values()]};
  }

  window.TonniDados = {read,change,resetProduct,find,append,get,newRecord,create,act,ledger,hoje,moeda};
})();
