"use strict";

(() => {
  const O = window.TonniOticas, D = window.TonniDados, U = window.TonniUI;
  const {stockDelta,log,from,byStock,hold,money} = O.domain;
  const {cents,pages,scoped,grids} = O;
  const ativos = (store,key,unit) => (store[key] || []).filter(row=>row.status!=="Inativo" && (!row.loja || row.loja===unit || row.abrangencia==="Rede"));
  const positiveInt = value => Number.isSafeInteger(value) && value>0;
  const isOpen = row => ["Em aberto","Parcial"].includes(row.status) && cents(row.saldo)>0;
  const sortDue = (a,b) => String(a.prazo).localeCompare(String(b.prazo)) || (a.parcela || 0)-(b.parcela || 0);
  const shopSettings = (store,unit) => (store.lojas || []).find(row=>row.loja===unit && row.status!=="Inativo");
  const controlsStock = (store,id) => {
    const product = D.get(store,"produtos",id);
    return !product.semEstoque && product.tipo!=="Serviço";
  };
  const lineTotal = item => {
    const value = cents(item.preco)*item.quantidade+cents(item.acrescimo)-cents(item.desconto);
    hold(Number.isSafeInteger(value) && value>=0,"O total do item precisa ser maior ou igual a zero.");
    return value;
  };

  function paymentDate(start,index,period=1,frequency="Meses") {
    const date = new Date(start+"T12:00");
    hold(Number.isFinite(date.getTime()),"Informe uma data de vencimento válida.");
    const step = index*period;
    if (frequency==="Dias" || frequency==="Semanas") date.setDate(date.getDate()+step*(frequency==="Semanas"?7:1));
    else {
      const day = date.getDate();
      date.setDate(1);
      date.setMonth(date.getMonth()+step*(frequency==="Anos"?12:1));
      date.setDate(Math.min(day,new Date(date.getFullYear(),date.getMonth()+1,0).getDate()));
    }
    return [date.getFullYear(),date.getMonth()+1,date.getDate()].map(value=>String(value).padStart(2,"0")).join("-");
  }

  function credit(store,client,unit) {
    const limit = client.limites?.find(row=>row.loja===unit);
    const used = (store.receber || []).filter(row=>row.loja===unit && row.cliente===client.id && isOpen(row))
      .reduce((sum,row)=>sum+cents(row.saldo),0);
    return {limite:limit?.valor,suspenso:limit?.status==="Suspenso",emAberto:money(used),
      disponivel:limit?.valor==null?null:money(Math.max(0,cents(limit.valor)-used))};
  }

  function ensureCredit(store,ctx,clientId,amount) {
    const value = credit(store,from(store,"clientes",clientId,ctx.unit),ctx.unit);
    hold(!value.suspenso && (value.disponivel==null || amount<=cents(value.disponivel)),"O cliente está sem limite de crédito disponível nesta loja.");
  }

  function validateReferences(store,path,values,ctx) {
    for(const {id,fields,limit} of grids[path] || []) {
      const rows = values[id] || [];
      hold(Array.isArray(rows) && rows.length<=(limit || 100),"Quantidade de linhas acima do limite deste formulário.");
      for(const row of rows) for(const field of fields) if(field.type==="reference" && row[field.id])
        from(store,field.source,row[field.id],ctx.unit);
    }
    for(const field of pages[path].fields.filter(field=>field.type==="reference"))
      if (values[field.id]) from(store,field.source,values[field.id],ctx.unit);
  }

  function prepareCoverage(store,path,values,ctx,prior) {
    validateReferences(store,path,values,ctx);
    if (path==="clientes") {
      if (shopSettings(store,ctx.unit)?.cpfCliente) hold(values.documento,"Informe o CPF ou CNPJ definido como obrigatório nesta loja.");
      if (values.limitePadrao!=null && values.limitePadrao!==prior?.limitePadrao)
        values.limites = O.unidades.map(([loja])=>({loja,valor:values.limitePadrao,status:"Liberado"}));
      if (values.limites?.length) uniqueLines(values.limites,"loja","Informe uma linha de crédito por loja.");
      for (const type of ["Telefone","E-mail","WhatsApp"]) hold((values.contatos || []).filter(row=>row.tipo===type && row.principal).length<=1,
        "Defina até um contato principal por tipo.");
    }
    if (path==="clientes" || path==="produtos") {values.cadastro ||= D.hoje();values.cadastradoEm ||= ctx.unit;}
    if (path==="vendas" && values.itensRascunho?.length) values.itensRascunho = pricedLines(store,values.itensRascunho,ctx);
    if (path==="produtos") {
      values.sku ||= "OT-"+D.newRecord({}, "Ativo").id.slice(0,8).toUpperCase();
      if (values.filiais?.length) uniqueLines(values.filiais,"loja","Informe uma linha por filial.");
      if (values.subgrupo) hold(!values.grupo || D.get(store,"subgrupos-produto",values.subgrupo).grupo===values.grupo,"Selecione um subgrupo do grupo escolhido.");
    }
    if (path==="orcamentos") {
      hold(values.cliente || values.avulso,"Informe um cliente cadastrado ou avulso.");
      if (shopSettings(store,ctx.unit)?.telefoneOrcamento) hold(values.telefone ||
        D.find(store,"clientes",values.cliente)?.telefone,"Informe um telefone de contato para esta loja.");
      if (values.itensOrcamento?.length) values.itensOrcamento = pricedLines(store,values.itensOrcamento,ctx);
    }
    if (path==="ordens-servico") {
      const tipo = D.find(store,"tipos-os",values.tipoOs);
      if (tipo?.exigeReceita) hold(values.receita,"O tipo de ordem exige uma receita.");
      if (tipo?.exigeLaboratorio) hold(values.laboratorio,"O tipo de ordem exige laboratório.");
      if (values.itensOs?.length) {
        values.itensOs = pricedLines(store,values.itensOs,ctx);
        values.valor = values.valorAcordado ?? money(values.itensOs.reduce((sum,item)=>sum+lineTotal(item),0));
      }
      const rx = D.find(store,"receitas",values.receita);
      const lentes = [...new Set([values.lente,...(values.itensOs || []).map(row=>row.lente)].filter(Boolean))];
      if (rx) for(const id of lentes) checkLens(D.get(store,"lentes",id),rx);
    }
    if (path==="lentes") for (const key of ["adicao","prisma"])
      hold(values[key+"Min"]==null || values[key+"Max"]==null || values[key+"Min"]<=values[key+"Max"],"A faixa de lente está invertida.");
    if (path==="compras" && values.itensCompra?.length) values.itensCompra = purchaseRows(store,values,ctx);
    if (path==="inventarios" && values.itensContagem?.length) {
      uniqueLines(values.itensContagem,"produto","Informe um produto por linha de contagem.");
      hold(values.itensContagem.every(row=>row.quantidade==null || Number.isSafeInteger(row.quantidade) && row.quantidade>=0),"Informe contagens inteiras.");
    }
    if (path==="promocoes") {
      hold(values.inicio<=values.prazo,"O fim da promoção precisa ser posterior ao início.");
      hold(values.tipo!=="Percentual" || values.valor<=100,"Informe um percentual até 100.");
    }
    if (["promocoes","assinaturas"].includes(path))
      hold(!values.inicio || !values.prazo || values.inicio<=values.prazo,"O fim precisa ser posterior ao início.");
    if(path==="formas-pagamento") hold(values.taxa==null || values.taxa<=100,"A taxa de pagamento deve ser de até 100%.");
    if (path==="plano-contas" && prior && values.pai) {
      const seen = new Set([prior.id]);
      for(let id=values.pai;id;) {
        hold(!seen.has(id),"A conta superior criaria um ciclo.");
        seen.add(id);
        id = D.get(store,"plano-contas",id).pai;
      }
    }
    if (["receber","pagar"].includes(path)) {
      hold(!values.parcelas || positiveInt(values.parcelas) && values.parcelas<=120,"Informe de 1 a 120 parcelas.");
      if (values.parcelar || !["Única",undefined].includes(values.tipo) && values.parcelas>1)
        hold(cents(values.valor)>=(values.parcelas || 1),"O valor precisa comportar todas as parcelas.");
      if (prior?.grupoTitulo) {
        hold(values.parcelas===prior.parcelas && values.parcelar===prior.parcelar,"Altere as parcelas pelo fluxo de renegociação.");
      }
    }
    if (path==="campanhas") {
      hold(values.idadeMax==null || values.idadeMin==null || values.idadeMin<=values.idadeMax,"A faixa de idade está invertida.");
      hold(values.rendaMax==null || values.rendaMin==null || values.rendaMin<=values.rendaMax,"A faixa de renda está invertida.");
      hold(!values.ate || !values.de || values.de<=values.ate,"O recorte de datas está invertido.");
    }
    return values;
  }

  function uniqueLines(rows,key,message) {
    hold(rows.every(row=>row[key]) && new Set(rows.map(row=>row[key])).size===rows.length,message);
  }

  function checkLens(lens,rx) {
    hold(lens.status!=="Inativo" && lens.valor!=null,"A combinação da lente está inativa ou sem preço.");
    for (const eye of ["od","oe"]) {
      const prefix = eye+"_longe_";
      for (const variable of ["esf","cil","adicao","prisma"]) {
        const actual = rx[prefix+variable];
        hold(actual==null || (lens[variable+"Min"]==null || actual>=lens[variable+"Min"]) &&
          (lens[variable+"Max"]==null || actual<=lens[variable+"Max"]),"Medida fora da faixa da lente em "+eye.toUpperCase()+".");
      }
      const sphere = rx[prefix+"esf"], cylinder = rx[prefix+"cil"];
      hold(lens.somaMax==null || sphere==null || cylinder==null || Math.abs(sphere+cylinder)<=lens.somaMax,
        "A soma de esférico e cilíndrico excede a faixa da lente.");
    }
  }

  function pricedLines(store,rows,ctx) {
    return rows.map(line=>{
      const catalog = line.produto ? from(store,"produtos",line.produto,ctx.unit) : line.lente ? from(store,"lentes",line.lente,ctx.unit) : null;
      hold(catalog || line.nome,"Escolha um produto ou identifique o serviço.");
      hold(!catalog || catalog.status!=="Inativo","O item está inativo.");
      const position = line.produto && byStock(store,ctx.unit,line.produto);
      hold(!position || position.ativo!==false,"O produto está desativado nesta filial.");
      const quantity = line.quantidade ?? 1;
      hold(positiveInt(quantity),"Informe uma quantidade inteira positiva.");
      const output = {...line,nome:line.nome || catalog.nome,quantidade:quantity,preco:line.preco ?? position?.valor ?? catalog?.valor ?? 0};
      lineTotal(output);
      return output;
    });
  }

  function purchaseRows(store,record,ctx) {
    const rows = (record.itensCompra || []).map(line=>{
      from(store,"produtos",line.produto,ctx.unit);
      const factor = line.fator ?? 1;
      hold(positiveInt(line.quantidade) && positiveInt(factor) && line.custo>=0,"Preencha produto, quantidade, conversão e custo em cada linha.");
      return {...line,fator:factor};
    });
    const declaredQuantity = rows.reduce((sum,row)=>sum+row.quantidade,0);
    const total = rows.reduce((sum,row)=>sum+row.quantidade*row.fator*cents(row.custo),0);
    hold((record.itensDeclarados==null || record.itensDeclarados===rows.length) &&
      (record.quantidadeDeclarada==null || record.quantidadeDeclarada===declaredQuantity) &&
      (record.totalDeclarado==null || cents(record.totalDeclarado)===total),"Confira os totais do documento contra os itens declarados.");
    return rows;
  }

  function saveCoverage(store,path,record,ctx,editing=false) {
    if (path==="produtos") for(const row of record.filiais || []) {
      const old = byStock(store,row.loja,record.id);
      const delta = row.fisico==null?0:row.fisico-(old?.fisico || 0);
      const site = !old || delta ? stockDelta(store,row.loja,record.id,delta,0,"Configuração de saldo por filial",{origem:record.id,tipo:"Ajuste"}) : old;
      const mapping = {local:row.local,validade:row.validade,minimo:row.minimo,valor:row.valor,custo:row.custo,
        ativo:row.status?row.status==="Ativo":undefined};
      Object.assign(site,Object.fromEntries(Object.entries(mapping).filter(([,value])=>value!==undefined)));
      site.status = site.ativo===false?"Inativo":site.disponivel<site.minimo?"Estoque baixo":"Disponível";
    }
    if (path==="campanhas") record.publico = campaignAudience(store,record,ctx).length;
    if (path==="inventarios" && record.lote && !record.itensContagem?.length) {
      record.itensContagem = scoped("estoque",store,ctx.unit).filter(row=>row.fisico>0 &&
        (!record.grupo || D.find(store,"produtos",row.produto)?.grupo===record.grupo) &&
        (!record.validade || row.validade && row.validade<=record.validade)).map(row=>({produto:row.produto,validade:row.validade}));
    }
    if (!editing && path==="importacao" && record.arquivo)
      D.append(store,"historico-arquivos",D.newRecord({nome:record.arquivo.name,tipo:record.tipo,loja:ctx.unit,autor:ctx.role,origem:record.id,arquivo:record.arquivo},"Importação"));
    if (!editing && ["pagar","receber"].includes(path)) {
      if (record.parcelas>1 && (record.parcelar || ["Parcelada","Recorrente"].includes(record.tipo)))
        splitTitle(store,path,record,ctx);
      if (record.jaQuitado) {
        const installments = record.grupoTitulo ? store[path].filter(row=>row.grupoTitulo===record.grupoTitulo) : [record];
        for(const item of installments) {
          const amount = cents(item.saldo);
          if (amount) liquidate(store,path,item,{valor:item.saldo,meio:item.meio || "Dinheiro",data:item.data,conta:item.conta},ctx);
        }
      }
    }
  }

  function splitTitle(store,path,record,ctx) {
    const group = record.id;
    const amount = cents(record.valor), count = record.parcelas;
    hold(positiveInt(count) && count<=120 && amount>=count,"Quantidade ou valor inválido para parcelar.");
    const base = {...record,grupoTitulo:group,totalParcelas:count,totalGrupo:record.valor,nomeGrupo:record.nome};
    for (let index=0;index<count;index++) {
      const value = money(Math.floor(amount/count)+(index<amount%count?1:0));
      const row = {...base,nome:base.nomeGrupo+" · Parcela "+(index+1)+"/"+count,parcela:index+1,valor:value,saldo:value,
        prazo:paymentDate(base.prazo,index,base.intervalo || 1,base.frequencia),status:"Em aberto"};
      if (!index) Object.assign(record,row);
      else {
        delete row.id;
        const part = D.append(store,path,D.newRecord(row,"Em aberto"));
        log(store,path,part,"Parcela criada",ctx);
      }
    }
  }

  function recordPayment(store,ctx,amount,method,{nome,autorizacao,origemCheque,...data},cashNow=true) {
    if (!amount) return;
    const policy = ativos(store,"formas-pagamento",ctx.unit).find(row=>row.meio===method && row.simularRecebimento);
    if (policy?.autorizacao) hold(autorizacao,"A forma de pagamento exige código de autorização.");
    const details = {loja:ctx.unit,data:data.data || D.hoje(),...data};
    if (cashNow) O.cash(store,ctx,nome,amount,method,{...details,conta:data.conta || policy?.conta,autorizacao});
    if(amount>0 && ["Cartão de crédito","Cartão de débito"].includes(method)) {
      const fee = Math.round(amount*(policy?.taxa || 0)/100);
      D.append(store,"cartoes",D.newRecord({...details,nome,valor:money(amount),liquido:money(amount-fee),conta:policy?.conta,
        codigo:autorizacao,tipo:method==="Cartão de crédito"?"Crédito":"Débito",forma:policy?.id,
        prazo:paymentDate(details.data,policy?.repasse || 0,1,"Dias")},"Previsto"));
    }
    if(amount>0 && method==="Cheque" && !origemCheque)
      D.append(store,"cheques",D.newRecord({...details,nome,valor:money(amount),conta:data.conta || policy?.conta,numero:autorizacao},"Em carteira"));
  }

  const cashDirection = row => ["Sangria","Saída"].includes(row.tipo)?-1:1;
  function cashSessionBalance(store,session) {
    return (store.caixa || []).filter(row=>row.loja===session.loja && row.data>=session.data &&
      (!row.sessao || row.sessao===session.id) && ["Confirmado","Estornado"].includes(row.status) && row.meio==="Dinheiro")
      .reduce((sum,row)=>sum+cents(row.valor)*cashDirection(row),cents(session.abertura));
  }

  function transferCash(store,sessionId,values,ctx) {
    hold(["Sangria","Suprimento"].includes(values.sentido) && values.historico,"Informe a operação e seu histórico.");
    const active = from(store,"sessoes-caixa",sessionId,ctx.unit);
    const other = D.get(store,"sessoes-caixa",values.sessaoOutra);
    const source = values.sentido==="Suprimento"?other:active;
    const target = source===active?other:active;
    const now = D.hoje(), amount = cents(values.valor);
    hold(source.id!==target.id && source.status==="Aberta" && target.status==="Aberta" && source.data<=now && target.data<=now,
      "Selecione duas sessões de caixa abertas.");
    hold(positiveInt(amount) && amount<=cashSessionBalance(store,source),"Informe um valor positivo dentro do saldo em dinheiro do caixa de origem.");
    const name = "Transferência de caixa · "+values.historico;
    const entry = (session,value)=>O.cash(store,{...ctx,unit:session.loja},name,value,"Dinheiro",{
      data:now,sessao:session.id,historico:values.historico,
    });
    const debit = entry(source,-amount), credit = entry(target,amount);
    debit.transferenciaCaixa=credit.id;
    credit.transferenciaCaixa=debit.id;
    for(const [row,session] of [[debit,source],[credit,target]]) {
      log(store,"caixa",row,"Transferência registrada",{...ctx,unit:session.loja},values.historico);
      log(store,"sessoes-caixa",session,"Transferência registrada",{...ctx,unit:session.loja},values.historico);
    }
  }

  function liquidate(store,path,record,values,ctx) {
    const amount = cents(values.valor), discount = cents(values.desconto);
    const surcharge = cents(values.juros)+cents(values.multa)+cents(values.acrescimo);
    const reduction = amount+discount-surcharge, balance = cents(record.saldo ?? record.valor);
    hold(amount>0 && reduction>0 && reduction<=balance,"Informe um valor que reduza o saldo sem ultrapassar o título.");
    const remain = balance-reduction;
    record.saldo = money(remain);
    const decision = values.destino;
    if (remain && decision && decision!=="Manter na parcela atual") {
      hold(path==="receber","A redistribuição está disponível no contas a receber.");
      const next = record.grupoTitulo ? scoped(path,store,ctx.unit).filter(row=>row.id!==record.id &&
        row.grupoTitulo===record.grupoTitulo && (row.parcela || 0)>(record.parcela || 0) && isOpen(row)).sort(sortDue) : [];
      if (decision==="Gerar nova parcela") {
        hold(values.novoVencimento,"Informe o vencimento para a nova parcela.");
        record.grupoTitulo ||= record.id;
        const siblings = store[path].filter(item=>item.grupoTitulo===record.grupoTitulo);
        const number = Math.max(1,...siblings.map(row=>row.parcela || 1))+1;
        const rest = D.append(store,path,D.newRecord({nome:"Saldo · "+(record.nomeGrupo || record.nome),cliente:record.cliente,loja:record.loja,
          valor:money(remain),saldo:money(remain),prazo:values.novoVencimento,meio:record.meio,grupoTitulo:record.grupoTitulo,
          parcela:number,plano:record.plano,venda:record.venda,os:record.os,tipoDocumento:record.tipoDocumento},"Em aberto"));
        log(store,path,rest,"Saldo transportado da parcela anterior",ctx);
      } else {
        hold(next.length,"Não há próximas parcelas abertas. Escolha gerar uma nova parcela.");
        const targets = decision==="Somar à próxima parcela"?next.slice(0,1):next;
        targets.forEach((row,index)=>{
          const add = Math.floor(remain/targets.length)+(index<remain%targets.length?1:0);
          row.valor = money(cents(row.valor)+add);
          row.saldo = money(cents(row.saldo)+add);
          log(store,path,row,"Recebeu saldo remanescente",ctx,money(add).toFixed(2));
        });
      }
      record.saldo = 0;
    }
    record.status = record.saldo?"Parcial":"Quitado";
    record.liquidadoEm = values.data || D.hoje();
    (record.baixas ||= []).push({data:record.liquidadoEm,valor:money(amount),desconto:money(discount),acrescimo:money(surcharge),
      destino:decision || "Manter na parcela atual",meio:values.meio});
    recordPayment(store,ctx,path==="receber"?amount:-amount,values.meio,{
      nome:(path==="receber"?"Recebimento · ":"Pagamento · ")+record.nome,cliente:record.cliente,fornecedor:record.fornecedor,
      titulo:record.id,data:record.liquidadoEm,plano:record.plano,conta:values.conta || record.conta,autorizacao:values.autorizacao,origemCheque:values.origemCheque,
    });
  }

  function saleFromOrder(store,order,seller) {
    if (!order.itensOs?.length) return [{produto:order.produto,nome:order.nome,quantidade:order.quantidade,centavos:cents(order.valor),vendedor:seller}];
    const gross = order.itensOs.reduce((sum,item)=>sum+lineTotal(item),0), target = cents(order.valor);
    let left = target;
    return order.itensOs.map((item,index)=>{
      const value = index===order.itensOs.length-1?left:Math.min(left,gross?Math.floor(target*lineTotal(item)/gross):0);
      left -= value;
      return {...item,centavos:value,vendedor:seller};
    });
  }

  function salePrice(store,ctx,client,item,product) {
    const catalog = item.produto ? byStock(store,ctx.unit,item.produto)?.valor ?? product.valor : product.valor;
    if (item.preco!=null) return item.preco;
    if (catalog==null) return catalog;
    const pricing = ativos(store,"promocoes",ctx.unit).filter(row=>row.inicio<=D.hoje() && row.prazo>=D.hoje() &&
      (!row.cliente || row.cliente===client) && (!row.produto || row.produto===item.produto) && (!row.grupo || row.grupo===product.grupo));
    return money(Math.min(cents(catalog),...pricing.map(row=>Math.max(0,row.tipo==="Preço final"?cents(row.valor):
      row.tipo==="Valor fixo"?cents(catalog)-cents(row.valor):Math.round(cents(catalog)*(1-row.valor/100))))));
  }

  function postSale(store,record,ctx,rule) {
    if ((store["pos-venda"] || []).some(row=>row.venda===record.id && row.regra===rule?.id)) return;
    const row = O.create(store,"pos-venda",{nome:"Acompanhamento · "+record.nome,cliente:record.cliente,venda:record.id,os:record.os,
      responsavel:rule?.responsavel || record.vendedor,prazo:paymentDate(record.data,rule?.dias || 0,1,"Dias"),
      etapa:rule?.etapa || "Contato inicial",marcador:rule?.marcador,regra:rule?.id},ctx);
    return row;
  }

  function finishSale(store,record,values,ctx) {
    if(cents(values.novoCashback)>0) O.create(store,"cashback",{nome:"Cashback · "+record.nome,cliente:record.cliente,tipo:"Crédito",
      valor:values.novoCashback,saldo:values.novoCashback,validade:paymentDate(record.data,30,1,"Dias"),venda:record.id},ctx);
    for(const rule of ativos(store,"regras-pos",ctx.unit).filter(row=>row.status==="Ativo" && (row.evento==="Venda" || row.evento==="Entrega" && record.os)))
      postSale(store,record,ctx,rule);
    for(const used of record.creditos || []) {
      const token = D.find(store,"cashback",used.id);
      if (token?.troca) syncExchangeCredit(store,token);
    }
  }

  function reverseFinancialOrigin(store,ctx,key,id) {
    for (const name of ["cartoes","cheques"]) for (const row of scoped(name,store,ctx.unit).filter(item=>item[key]===id)) {
      hold(!["Creditado","Compensado","Antecipado","Depositado"].includes(row.status),"Resolva a liquidação em tesouraria antes de cancelar.");
      row.status = "Cancelado";
      log(store,name,row,"Origem cancelada",ctx);
    }
    if(key==="venda") for (const token of scoped("cashback",store,ctx.unit).filter(item=>item.venda===id)) {
      hold(cents(token.saldo ?? token.valor)===cents(token.valor),"O cashback gerado por esta venda já foi utilizado.");
      token.status = "Cancelado";
    }
    if(key==="venda") for (const row of scoped("pos-venda",store,ctx.unit).filter(item=>item.venda===id && item.status==="Pendente"))
      row.status = "Cancelado";
    if(key==="venda") for (const token of scoped("cashback",store,ctx.unit).filter(item=>item.troca)) syncExchangeCredit(store,token);
  }

  function syncExchangeCredit(store,token) {
    const exchange = D.find(store,"trocas",token.troca);
    if (exchange && exchange.status!=="Inutilizado") {
      exchange.saldo = token.saldo ?? token.valor;
      exchange.status = exchange.saldo?"Disponível":"Utilizado";
    }
  }

  function campaignAudience(store,record,ctx) {
    const now = D.hoje(), include = unit=>record.abrangencia==="Rede" || unit===ctx.unit;
    const matchDate = date=>date && (record.de || record.ate ?
      (!record.de || date>=record.de) && (!record.ate || date<=record.ate) : date<=now);
    return (store.clientes || []).filter(client=>{
      if (client.status!=="Ativo" || record.abrangencia!=="Rede" && client.cadastradoEm && client.cadastradoEm!==ctx.unit) return false;
      if (!smsAddress(client)) return false;
      for(const field of ["cidade","bairro","segmento","sexo"]) if(record[field] && U.normalize(client[field])!==U.normalize(record[field])) return false;
      if (!client.nasc && (record.idadeMin!=null || record.idadeMax!=null || record.criterio==="Aniversariantes")) return false;
      const age = client.nasc?Number(now.slice(0,4))-Number(client.nasc.slice(0,4))-(now.slice(5)<client.nasc.slice(5)?1:0):null;
      if (record.idadeMin!=null && age<record.idadeMin || record.idadeMax!=null && age>record.idadeMax) return false;
      if ((record.rendaMin!=null || record.rendaMax!=null) && client.renda==null) return false;
      if (record.rendaMin!=null && client.renda<record.rendaMin || record.rendaMax!=null && client.renda>record.rendaMax) return false;
      if (record.criterio==="Aniversariantes") {
        const birthday = now.slice(0,4)+"-"+client.nasc.slice(5);
        return record.de || record.ate ? matchDate(birthday) : client.nasc.slice(5)===now.slice(5);
      }
      if (record.criterio==="Pós-venda em aberto") return (store["pos-venda"] || []).some(row=>row.cliente===client.id && include(row.loja) && row.status==="Pendente");
      if (record.criterio==="Título em atraso") return (store.receber || []).some(row=>row.cliente===client.id && include(row.loja) && isOpen(row) && row.prazo<now && matchDate(row.prazo));
      if (record.criterio==="Receita vencida") return (store.receitas || []).some(row=>row.cliente===client.id && row.validade<now && matchDate(row.validade));
      return true;
    });
  }

  function smsAddress(client) {
    const type = (client.contatos || []).filter(row=>row.tipo==="Telefone" && row.sms && row.valor)
      .sort((a,b)=>Number(Boolean(b.principal))-Number(Boolean(a.principal)));
    return type[0]?.valor || (!client.contatos?.length && client.consent && client.telefone) || "";
  }

  function sendDemo(store,record,ctx,clients,message) {
    for(const client of clients) D.append(store,"historico-sms",D.newRecord({nome:record.nome,tipo:record.tipo,loja:ctx.unit,cliente:client.id,
      referencia:record.id,telefone:smsAddress(client).replace(/.(?=.{4})/g,"•"),mensagem:message},"Simulado"));
    record.publico = clients.length;
  }

  function purchaseState(record) {
    return record.lancouEstoque?record.lancouFinanceiro || !record.conta?"Concluída":"Estoque lançado":record.lancouFinanceiro?"Financeiro lançado":"Rascunho";
  }

  function purchaseAction(store,record,action,ctx) {
    const rows = purchaseRows(store,record,ctx);
    hold(rows.length,"Inclua os itens do pedido antes de lançar.");
    const value = rows.reduce((sum,row)=>sum+row.quantidade*row.fator*cents(row.custo),0)+cents(record.frete)+cents(record.despesas);
    record.valor = money(value);
    if (action==="lancar-estoque") {
      hold(!record.lancouEstoque,"O estoque já foi lançado para este pedido.");
      const added = rows.reduce((sum,row)=>sum+row.quantidade*row.fator,0);
      const costs = cents(record.frete)+cents(record.despesas);
      let assigned = 0;
      record.movimentosCompra = rows.map((row,index)=>{
        const previous = byStock(store,ctx.unit,row.produto);
        const before = {custo:previous?.custo,valor:previous?.valor,validade:previous?.validade,fisico:previous?.fisico || 0};
        const quantity = row.quantidade*row.fator;
        const offset = index===rows.length-1?costs-assigned:Math.floor(costs*quantity/added);
        assigned += offset;
        const amount = quantity*cents(row.custo)+offset;
        const pos = stockDelta(store,ctx.unit,row.produto,quantity,0,"Entrada do pedido",{origem:record.id,tipo:"Compra",data:record.data});
        const base = record.custeio==="Custo médio ponderado"?Math.max(0,before.fisico):0;
        pos.custo = money(Math.round((base*cents(before.custo)+amount)/(base+quantity)));
        if (record.politicaPreco==="Manter margem" && cents(before.custo)>0)
          pos.valor = money(Math.round(cents(pos.custo)*cents(before.valor)/cents(before.custo)));
        if(row.validade) pos.validade = row.validade;
        return {produto:row.produto,quantidade:quantity,before,after:{custo:pos.custo,valor:pos.valor,validade:pos.validade}};
      });
      record.lancouEstoque = true;
      record.estoqueEm = D.hoje();
    }
    if (action==="lancar-financeiro") {
      hold(record.conta && !record.lancouFinanceiro,"Habilite a conta a pagar e confirme o pedido.");
      const bill = O.create(store,"pagar",{nome:"Compra · "+record.nome,fornecedor:record.fornecedor,valor:record.valor,referencia:record.id,
        plano:record.plano,tipoDocumento:record.tipoDocumento,competencia:record.competencia,tipo:record.parcelas>1?"Parcelada":"Única",
        parcelas:record.parcelas,prazo:record.prazo || record.data},ctx);
      record.titulo = bill.id;
      record.lancouFinanceiro = true;
      record.financeiroEm = D.hoje();
    }
    if (action==="reverter-estoque") {
      for(const row of [...record.movimentosCompra].reverse()) {
        const current = byStock(store,ctx.unit,row.produto);
        hold(current.custo===row.after.custo && current.valor===row.after.valor && current.validade===row.after.validade,
          "A posição recebeu uma nova alteração de custo, preço ou validade depois do pedido.");
        const pos = stockDelta(store,ctx.unit,row.produto,-row.quantidade,0,"Estorno de entrada do pedido",{origem:record.id,tipo:"Estorno"});
        for (const key of ["custo","valor","validade"]) pos[key] = row.before[key];
      }
      record.lancouEstoque = false;
      delete record.movimentosCompra;
      delete record.estoqueEm;
    }
    if (action==="reverter-financeiro") {
      const bills = scoped("pagar",store,ctx.unit).filter(row=>row.referencia===record.id && row.status!=="Cancelado");
      hold(bills.every(row=>row.status==="Em aberto" && !row.baixas?.length),"Há pagamentos no pedido. Reverta a baixa financeira primeiro.");
      for(const row of bills) {row.status="Cancelado";row.saldo=0;log(store,"pagar",row,"Lançamento da compra revertido",ctx);}
      record.lancouFinanceiro = false;
      delete record.financeiroEm;
      delete record.titulo;
    }
    record.status = purchaseState(record);
  }

  const handlers = {
    "chamar":(store,record,values,ctx)=>{
      const employee = from(store,"equipe",record.responsavel,ctx.unit);
      hold(employee.pin && employee.pin===values.pin,"PIN demonstrativo inválido para este vendedor.");
      hold(!scoped("fila-balcao",store,ctx.unit).some(row=>row.status==="Em atendimento" && row.responsavel===record.responsavel),
        "O vendedor já está em atendimento.");
      record.iniciado = new Date().toISOString();
      record.status = "Em atendimento";
    },
    "encerrar-atendimento":(_store,record,values)=>{
      hold(values.resultado==="Ganho" || values.motivo,"Informe o motivo da perda.");
      record.status = values.resultado;
      record.motivo = values.motivo;
      record.encerrado = new Date().toISOString();
    },
    "avancar-pos":(_store,record,values)=>{
      const steps = ["Contato inicial","Adaptação","Revisão","Concluído"];
      hold(steps.indexOf(values.etapa)>steps.indexOf(record.etapa),"Escolha uma etapa posterior.");
      Object.assign(record,{etapa:values.etapa,prazo:values.prazo || record.prazo,status:values.etapa==="Concluído"?"Concluído":"Pendente"});
    },
    "ocorrencia-os":(_store,record,values,ctx)=>{
      (record.ocorrencias ||= []).push({texto:values.obs,data:D.hoje(),autor:ctx.role});
    },
    "etapa-os":(store,record,values,ctx)=>{
      const step = from(store,"etapas-os",values.etapa,ctx.unit);
      hold(step.status==="Ativo" && (!step.tipoOs || step.tipoOs===record.tipoOs),"A etapa não pertence ao tipo selecionado.");
      hold(step.fase===record.status,"Avance primeiro pela ação operacional da OS correspondente a esta fase.");
      record.etapaConfigurada = step.id;
    },
    "anonimizar":(store,record)=>{
      hold(!(store.receber || []).some(item=>item.cliente===record.id && isOpen(item)),"Há títulos em aberto para este cliente.");
      for(const field of pages.clientes.fields) if(field.id!=="status") delete record[field.id];
      for(const grid of grids.clientes) delete record[grid.id];
      delete record.fotoCaptura;
      for(const capture of (store.capturas || []).filter(row=>row.destino==="clientes" && row.cliente===record.id)) {
        delete capture.arquivo;
        delete capture.cliente;
        Object.assign(capture,{nome:"Imagem removida na anonimização",obs:"",status:"Cancelada"});
      }
      Object.assign(record,{nome:"Cliente anonimizado · "+record.id.slice(-6),status:"Anonimizado",consent:false,anonimizadoEm:D.hoje()});
    },
    "duplicar-venda":(store,record,_values,ctx)=>{
      const rows = (record.itens || []).map(row=>({...row,devolvido:0}));
      const draft = O.create(store,"vendas",{nome:"Cópia · "+record.nome,cliente:record.cliente,origemCliente:record.origemCliente,
        vendedor:record.vendedor,meio:record.meio,quantidade:rows[0]?.quantidade || 1,obs:record.obs},ctx);
      draft.itensRascunho = rows;
    },
    "confirmar-troca":(store,record,_values,ctx)=>{
      const sale = from(store,"vendas",record.venda,ctx.unit);
      hold(["Confirmada","Devolução parcial"].includes(sale.status) && positiveInt(record.quantidade),"Selecione venda ativa, produto e quantidade.");
      hold(!(store.receber || []).some(row=>row.venda===sale.id && isOpen(row)),"Quite ou renegocie as parcelas da venda antes da troca.");
      const item = sale.itens.find(line=>line.produto===record.produto && line.quantidade>(line.devolvido || 0));
      hold(item && record.quantidade<=item.quantidade-(item.devolvido || 0),"A quantidade excede o saldo do item da venda.");
      const before = item.devolvido || 0;
      item.devolvido = before+record.quantidade;
      const lineGross = item.centavos ?? cents(item.preco)*item.quantidade;
      const gross = sale.itens.reduce((sum,row)=>sum+(row.centavos ?? cents(row.preco)*row.quantidade),0);
      const net = gross?Math.floor(cents(sale.valor)*lineGross/gross):0;
      const credit = Math.round(net*item.devolvido/item.quantidade)-Math.round(net*before/item.quantidade);
      hold(credit>0,"O item precisa ter valor líquido para gerar crédito.");
      record.cliente = sale.cliente;
      record.valor = record.saldo = money(credit);
      record.status = "Disponível";
      if (controlsStock(store,record.produto)) stockDelta(store,ctx.unit,record.produto,record.quantidade,0,"Retorno por troca",{origem:record.id,venda:sale.id,tipo:"Troca"});
      record.credito = O.create(store,"cashback",{nome:"Crédito de troca · "+record.nome,cliente:sale.cliente,valor:record.valor,saldo:record.valor,
        validade:record.prazo || paymentDate(D.hoje(),90,1,"Dias"),tipo:"Crédito",troca:record.id},ctx).id;
      sale.status = sale.itens.every(line=>line.devolvido===line.quantidade)?"Devolvida":"Devolução parcial";
      log(store,"vendas",sale,"Troca registrada",ctx);
    },
    "inutilizar-credito":(store,record,_values,ctx)=>{
      const token = from(store,"cashback",record.credito,ctx.unit);
      hold(cents(token.saldo ?? token.valor)===cents(token.valor),"O crédito já foi utilizado parcialmente.");
      record.status = token.status = "Inutilizado";
      record.saldo = token.saldo = 0;
    },
    "agendar-campanha":(_store,record)=>{
      hold(record.envio && Date.parse(record.envio)>Date.now(),"Informe data e hora futuras.");
      record.status = "Agendada";
    },
    "simular-campanha":(store,record,_values,ctx)=>{
      hold(record.status!=="Agendada" || Date.parse(record.envio)<=Date.now(),"O horário de envio ainda não chegou.");
      let message = record.mensagem;
      if (!message && record.modelo) message = ativos(store,"modelos-sms",ctx.unit).find(row=>row.id===record.modelo)?.mensagem;
      hold(message?.trim() && message.length<=120,"Informe uma mensagem de até 120 caracteres.");
      const audience = campaignAudience(store,record,ctx);
      hold(audience.length,"Nenhum cliente consentiu com SMS para estes filtros.");
      record.status = "Enviando";
      sendDemo(store,record,ctx,audience,message);
      Object.assign(record,{status:"Enviada",enviadaEm:new Date().toISOString()});
    },
    "cancelar-campanha":(_store,record)=>{record.status = "Cancelada";},
    "duplicar-campanha":(store,record,_values,ctx)=>{
      const {id,status,enviadaEm,...values} = record;
      O.create(store,"campanhas",{...values,nome:"Cópia · "+record.nome},ctx);
    },
    "processar-evento-sms":(store,record,_values,ctx)=>{
      const model = ativos(store,"modelos-sms",ctx.unit).find(row=>row.id===record.modelo);
      hold(model?.mensagem,"Vincule um modelo de SMS ativo.");
      const cycle = record.frequencia==="Semanal"?paymentDate(D.hoje(),-new Date().getDay(),1,"Dias"):D.hoje();
      if(record.hora) hold(new Date().toTimeString().slice(0,5)>=record.hora,"O horário de processamento ainda não chegou.");
      const criteria = {"Aniversário":"Aniversariantes","Cobrança":"Título em atraso","Receita vencida":"Receita vencida"};
      let audience = campaignAudience(store,{...record,criterio:criteria[record.tipo]},ctx);
      if (record.tipo==="Venda" || record.tipo==="Ordem de serviço") {
        const records = scoped(record.tipo==="Venda"?"vendas":"ordens-servico",store,ctx.unit);
        audience = audience.filter(client=>records.some(row=>row.cliente===client.id && row.data>=cycle && row.status!=="Cancelada"));
      }
      audience = audience.filter(client=>!scoped("historico-sms",store,ctx.unit).some(row=>row.referencia===record.id && row.cliente===client.id && row.data>=cycle));
      sendDemo(store,record,ctx,audience,model.mensagem);
    },
    "simular-forma":(_store,record,values)=>{
      hold(record.taxa==null || record.taxa<=100,"Informe uma taxa até 100%.");
      record.simulacao = {bruto:values.valor,liquido:money(cents(values.valor)-Math.round(cents(values.valor)*(record.taxa || 0)/100)),
        data:paymentDate(D.hoje(),record.repasse || 0,1,"Dias")};
    },
    "receber-cartao":(store,record,values,ctx)=>{
      hold(record.status!=="Antecipado","O crédito já foi registrado pela antecipação.");
      O.cash(store,ctx,"Crédito de cartão · "+record.nome,cents(record.liquido ?? record.valor),"Cartão de "+record.tipo.toLowerCase(),
        {conta:record.conta,cartao:record.id,data:values.data,compensacao:true});
      Object.assign(record,{status:"Creditado",creditoEm:values.data});
    },
    "confirmar-antecipacao":(store,record,_values,ctx)=>{
      const card = from(store,"cartoes",record.cartao,ctx.unit);
      hold(card.status==="Previsto" && cents(record.taxa)<cents(card.liquido ?? card.valor),"Selecione um recebimento previsto com valor superior à taxa.");
      record.valor = money(cents(card.liquido ?? card.valor)-cents(record.taxa));
      Object.assign(card,{status:"Antecipado",creditoEm:record.data,antecipacao:record.id});
      record.status = "Confirmada";
      O.cash(store,ctx,"Antecipação · "+card.nome,cents(record.valor),"Cartão de "+card.tipo.toLowerCase(),
        {conta:card.conta,cartao:card.id,antecipacao:record.id,data:record.data,compensacao:true});
      log(store,"cartoes",card,"Recebimento antecipado",ctx);
    },
    "estado-cheque":(store,record,values,ctx)=>{
      const allowed = {"Em carteira":["Depositado","Devolvido","Cancelado"],Depositado:["Compensado","Devolvido"],Devolvido:["Depositado","Cancelado"]};
      hold(allowed[record.status]?.includes(values.resultado),"O cheque não pode ir para esta situação.");
      if (values.resultado==="Depositado") record.depositadoEm = values.data;
      if (values.resultado==="Compensado") {
        const title = D.find(store,"receber",record.titulo);
        if (title && isOpen(title)) liquidate(store,"receber",title,{valor:title.saldo,meio:"Cheque",data:values.data,conta:record.conta,origemCheque:record.id},ctx);
        else if(!title) O.cash(store,ctx,"Cheque compensado · "+record.nome,cents(record.valor),"Cheque",{conta:record.conta,cheque:record.id,data:values.data});
        record.compensadoEm = values.data;
      }
      Object.assign(record,{status:values.resultado,movimentoEm:values.data});
    },
    "gerar-remessa":(store,record,_values,ctx)=>{
      const agreement = from(store,"cobrancas-bancarias",record.cobranca,ctx.unit);
      hold(agreement.status==="Ativo","Use um convênio ativo.");
      const titles = scoped("receber",store,ctx.unit).filter(row=>row.cobranca===record.cobranca && !row.remessa && isOpen(row));
      hold(titles.length,"Vincule títulos abertos a este convênio.");
      record.titulos = titles.map(row=>({id:row.id,nossoNumero:row.nossoNumero || row.id,valor:row.saldo,prazo:row.prazo}));
      record.valor = money(titles.reduce((sum,row)=>sum+cents(row.saldo),0));
      for(const row of titles) {row.remessa = record.id;log(store,"receber",row,"Incluído em remessa demonstrativa",ctx);}
      record.status = "Gerada";
    },
    "processar-retorno":(store,record,_values,ctx)=>{
      const agreement = from(store,"cobrancas-bancarias",record.cobranca,ctx.unit);
      const remittance = from(store,"remessas",record.remessa,ctx.unit);
      hold(remittance.cobranca===agreement.id && remittance.status==="Gerada" && record.linhasRetorno?.length,"Selecione uma remessa compatível e um CSV de retorno.");
      const duplicate = new Set();
      for(const line of record.linhasRetorno) {
        const sent = remittance.titulos.find(row=>row.nossoNumero===line.identificador || row.id===line.identificador);
        hold(sent && !duplicate.has(sent.id),"O retorno tem título duplicado ou ausente da remessa.");
        duplicate.add(sent.id);
        const title = from(store,"receber",sent.id,ctx.unit);
        hold(isOpen(title) && cents(line.valor)<=cents(title.saldo),"O valor do retorno é incompatível com o título.");
        liquidate(store,"receber",title,{valor:line.valor,meio:"Pix",data:record.data,conta:agreement.conta},ctx);
        log(store,"receber",title,"Baixa por retorno bancário de teste",ctx);
      }
      record.valor = money(record.linhasRetorno.reduce((sum,row)=>sum+cents(row.valor),0));
      record.status = "Processado";
    },
    "cancelar-titulo":(_store,record)=>{
      hold(!record.baixas?.length,"O título já possui baixas.");
      record.status = "Cancelado";
      record.saldo = 0;
    },
    "renegociar-titulo":(store,record,values,ctx)=>{
      const previous = cents(record.saldo);
      const total = previous+cents(values.acrescimo);
      hold(total>=values.parcelas && values.parcelas<=120,"Informe parcelas com valores positivos.");
      const reneg = D.append(store,"renegociacoes",D.newRecord({nome:"Renegociação · "+record.nome,cliente:record.cliente,origem:record.id,
        loja:ctx.unit,valor:money(total),saldoOriginal:record.saldo,situacaoOriginal:record.status,obs:values.motivo},"Ativa"));
      record.status = "Renegociado";
      record.saldo = 0;
      record.renegociacao = reneg.id;
      reneg.titulo = O.create(store,"receber",{nome:reneg.nome,cliente:record.cliente,valor:reneg.valor,plano:record.plano,
        tipoDocumento:record.tipoDocumento,prazo:values.prazo,parcelas:values.parcelas,parcelar:true,renegociacao:reneg.id,venda:record.venda,
        os:record.os,meio:record.meio},ctx).id;
    },
    "cancelar-renegociacao":(store,record,values,ctx)=>{
      const original = from(store,"receber",record.origem,ctx.unit);
      const replacements = scoped("receber",store,ctx.unit).filter(row=>row.renegociacao===record.id && row.id!==original.id);
      hold(original.status==="Renegociado" && replacements.length && replacements.every(row=>
        row.status==="Em aberto" && !row.baixas?.length && !row.remessa),"As parcelas da renegociação já possuem baixa, remessa ou outra operação.");
      for(const row of replacements) {
        Object.assign(row,{status:"Cancelado",saldo:0});
        log(store,"receber",row,"Cancelamento da renegociação",ctx,values.motivo);
      }
      Object.assign(original,{status:record.situacaoOriginal,saldo:record.saldoOriginal});
      delete original.renegociacao;
      log(store,"receber",original,"Saldo restaurado após cancelamento",ctx,values.motivo);
      record.status="Cancelada";
    },
    "ajustar-abertura":(_store,record,values)=>{record.abertura = values.abertura;},
    "estornar-transferencia-caixa":(store,record,values,ctx)=>{
      const other = D.get(store,"caixa",record.transferenciaCaixa);
      const entries = [record,other];
      hold(other.status==="Confirmado" && other.transferenciaCaixa===record.id && entries.every(item=>
        D.find(store,"sessoes-caixa",item.sessao)?.status==="Aberta"),"As duas sessões precisam estar abertas para estornar a transferência.");
      for(const row of entries) {
        const session = D.get(store,"sessoes-caixa",row.sessao);
        hold(row.tipo!=="Entrada" || cashSessionBalance(store,session)>=cents(row.valor),"O caixa de destino já utilizou este valor.");
        row.status="Cancelado";
        if(row!==record) log(store,"caixa",row,"Estornar transferência",{...ctx,unit:row.loja},values.motivo);
        log(store,"sessoes-caixa",session,"Transferência estornada",{...ctx,unit:row.loja},values.motivo);
      }
    },
    "conferir-lote":(store,record,_values,ctx)=>{
      hold(record.itensContagem?.length,"Adicione produtos à contagem.");
      record.conferencia = record.itensContagem.map(row=>{
        const position = byStock(store,ctx.unit,row.produto);
        return {...row,esperado:position?.fisico || 0,custo:position?.custo || 0};
      });
      record.status = "Conferido";
    },
    "aplicar-lote":(store,record,_values,ctx)=>{
      hold(record.conferencia?.every(row=>row.quantidade!=null),"Preencha todos os produtos antes de aplicar.");
      for(const row of record.conferencia) {
        hold((byStock(store,ctx.unit,row.produto)?.fisico || 0)===row.esperado,"O estoque mudou depois da conferência. Reabra a contagem.");
        const position = stockDelta(store,ctx.unit,row.produto,row.quantidade-row.esperado,0,
          record.zeragem?"Zeragem de estoque":"Ajuste de inventário em lote",{origem:record.id,tipo:"Ajuste"});
        if(row.validade) position.validade = row.validade;
      }
      record.status = "Concluído";
    },
    "reabrir-lote":(_store,record)=>{record.status="Rascunho";delete record.conferencia;},
    "inutilizar-fiscal":(_store,record,values)=>{
      hold(["NF-e","NFC-e"].includes(record.tipo) && positiveInt(values.de) && values.ate>=values.de,"Informe série e intervalo válidos para NF-e ou NFC-e.");
      Object.assign(record,{serie:values.serie,intervalo:[values.de,values.ate],obs:values.motivo,status:"Inutilização simulada"});
    },
    "faturar-zeiss":(store,record,_values,ctx)=>{
      hold(record.codigo && record.fornecedor && cents(record.valor)>0,"Informe pedido, fornecedor e valor do boleto demonstrativo.");
      if(record.gerarConta) record.titulo = O.create(store,"pagar",{nome:"Boleto Zeiss · "+record.codigo,fornecedor:record.fornecedor,
        referencia:record.id,valor:record.valor,tipo:"Única",prazo:record.prazo || D.hoje(),plano:record.plano},ctx).id;
      record.status = "Aguardando pagamento";
    },
    "conferir-zeiss":(store,record)=>{
      hold(record.titulo && D.find(store,"pagar",record.titulo)?.status==="Quitado","Quite o título vinculado para confirmar o pagamento.");
      record.status = "Pago";
    },
    "vincular-captura":(store,record,_values,ctx)=>{
      const target = {clientes:"cliente",produtos:"produto",equipe:"responsavel",usuarios:"usuario"}[record.destino];
      hold(target && record.arquivo?.blob?.type?.startsWith("image/"),"Escolha o cadastro e uma imagem de teste.");
      const linked = from(store,record.destino,record[target],ctx.unit);
      linked.fotoCaptura = record.arquivo;
      record.codigo ||= record.id.slice(0,8).toUpperCase();
      record.status = "Vinculada";
      log(store,record.destino,linked,"Imagem vinculada pela captura local",ctx);
    },
    "gerar-pos":(store,record,_values,ctx)=>{
      hold(postSale(store,record,ctx),"O acompanhamento manual desta venda já existe.");
    },
    "encerrar-avaliacao":(_store,record)=>{record.status="Encerrada";},
    "registrar-indicacao":(_store,record)=>{
      hold(record.empresaIndicada && record.contatoIndicacao,"Informe uma ótica e um contato fictícios.");
      record.status="Registrada";
    },
    "xml-contador":(store,record,_values,ctx)=>{
      hold(record.arquivo,"Anexe o XML ao pedido antes de registrar a entrega.");
      D.append(store,"integracao-eventos",D.newRecord({nome:"Entrega demonstrativa de XML",loja:ctx.unit,origem:record.id,
        obs:"Arquivo "+record.arquivo.name},"Simulado"));
    },
  };

  function allows(action,record) {
    const id = action.id;
    if (id==="estornar-transferencia-caixa") return Boolean(record.transferenciaCaixa);
    if (id==="reverter" && record.transferenciaCaixa) return false;
    if (id==="cancelar-renegociacao") return Boolean(record.origem && record.titulo && record.saldoOriginal>0);
    if (id==="confirmar" && record.itensCompra?.length) return false;
    if (["lancar-estoque","lancar-financeiro","reverter-estoque","reverter-financeiro"].includes(id))
      return Boolean(record.itensCompra?.length) && (id!=="lancar-financeiro" || record.conta) && (id!=="reverter-financeiro" || record.lancouFinanceiro);
    if (id==="ajustar" && (record.lote || record.itensContagem?.length)) return false;
    if (id==="conferir-lote") return Boolean(record.itensContagem?.length);
    if (id==="receber-cartao") return record.status==="Previsto";
    return true;
  }

  function actCoverage(store,path,record,action,values,ctx) {
    hold(allows({id:action},record),"A ação não se aplica aos dados deste registro.");
    if (action==="liquidar") liquidate(store,path,record,values,ctx);
    else if (path==="compras" && ["lancar-estoque","lancar-financeiro","reverter-estoque","reverter-financeiro"].includes(action))
      purchaseAction(store,record,action,ctx);
    else if(handlers[action]) handlers[action](store,record,values,ctx);
    else return false;
    return true;
  }

  function documentoFiscal(store,record,ctx) {
    const rule = record.regraFiscal ? from(store,"regras-fiscais",record.regraFiscal,ctx.unit) : ativos(store,"regras-fiscais",ctx.unit)
      .find(row=>row.operacao===record.operacao && (!row.produto && !row.grupo));
    const config = scoped("config-fiscal",store,ctx.unit).find(row=>row.status==="Ativo" && row.documentoTipo===record.tipo);
    record.serie ||= config?.serie;
    record.regraAplicada = rule ? {cfopEntrada:rule.cfopEntrada,cfopSaida:rule.cfopSaida,icms:rule.icms,st:rule.st,difal:rule.difal,
      ncm:rule.ncm,cest:rule.cest} : null;
    record.protocolo ||= "TESTE-"+record.id.slice(0,8).toUpperCase();
  }

  function comissao(store,ctx,person,period,teamId) {
    const team = teamId && D.find(store,"equipes-comissao",teamId);
    if(team && team.gerente!==person.id && !team.membros?.some(member=>member.responsavel===person.id)) return 0;
    const groups = ativos(store,"equipes-comissao",ctx.unit).filter(row=>row.gerente===person.id || row.membros?.some(m=>m.responsavel===person.id));
    const rules = ativos(store,"regras-comissao",ctx.unit).filter(rule=>rule.status==="Ativo" && (!rule.equipe || groups.some(row=>row.id===rule.equipe)));
    return scoped("vendas",store,ctx.unit).filter(sale=>["Confirmada","Devolução parcial"].includes(sale.status))
      .reduce((total,sale)=>total+(sale.itens || []).filter(line=>line.vendedor===person.id).reduce((sum,line)=>{
        const product = D.find(store,"produtos",line.produto);
        const rule = rules.filter(row=>(!row.inicio || row.inicio<=sale.data) && (!row.responsavel || row.responsavel===person.id) &&
          (!row.meio || row.meio===sale.meio) && (!row.grupo || row.grupo===product?.grupo))
          .sort((a,b)=>["responsavel","equipe","grupo","meio"].reduce((n,k)=>n+Number(Boolean(b[k]))-Number(Boolean(a[k])),0))[0];
        let eligibility;
        if(rule?.base==="Recebimento") {
          const paid = scoped("receber",store,ctx.unit).filter(row=>row.venda===sale.id).flatMap(row=>row.baixas || [])
            .filter(row=>row.data?.startsWith(period)).reduce((sum,row)=>sum+cents(row.valor),0);
          const direct = scoped("caixa",store,ctx.unit).filter(row=>row.venda===sale.id && row.tipo==="Entrada" && !row.compensacao && row.data?.startsWith(period))
            .reduce((sum,row)=>sum+cents(row.valor),0);
          eligibility = Math.min(1,(paid+direct)/Math.max(1,cents(sale.valor)));
        } else eligibility = sale.data?.startsWith(period)?1:0;
        const gross = line.centavos ?? cents(line.preco)*line.quantidade;
        return sum+Math.round(gross*(1-(line.devolvido || 0)/line.quantidade)*eligibility*Number(rule?.taxa ?? person.comissao ?? 0)/100);
      },0),0);
  }

  function permissions(store,session,path,intent) {
    const user = (store.usuarios || []).find(row=>row.status==="Ativo" && row.perfil===session?.role &&
      U.normalize(row.email)===U.normalize(session?.nome) && row.loja===session?.unit);
    if(!user?.grupoPermissao) return true;
    const group = D.find(store,"grupos-permissoes",user.grupoPermissao);
    if(group?.status!=="Ativo") return true;
    const model = D.find(store,"modelos-permissoes",group.modelo);
    const access = group.regras?.find(row=>row.rota===path)?.nivel ||
      (model?.status==="Ativo" && model.regras?.find(row=>row.rota===path)?.nivel);
    return access!=="Bloquear" && (intent==="visualizar" || access!=="Consultar");
  }

  async function parseReturn(file) {
    hold(file.size<=1024*1024,"Use um CSV demonstrativo de até 1 MB.");
    const data = await file.text();
    const lines = data.replace(/^\uFEFF/,"").trim().split(/\r?\n/);
    hold(lines.shift()?.trim()==="identificador;valor","Use o cabeçalho identificador;valor.");
    return lines.filter(line=>line.trim()).map(line=>{
      const [id,amount,...rest] = line.split(";");
      const value = Number(amount?.trim().replace(",","."));
      hold(id?.trim() && !rest.length && Number.isFinite(value) && value>0,"O retorno tem uma linha inválida.");
      return {identificador:id.trim(),valor:value};
    });
  }

  O.pages.inventarios.actions.push(O.action("reabrir-lote","Reabrir contagem",["Conferido"],O.pages.inventarios.writers));
  O.pages.vendas.actions.push(O.action("gerar-pos","Gerar pós-venda",["Confirmada","Devolução parcial"],O.pages.vendas.writers));
  Object.assign(O,{prepareCoverage,saveCoverage,actCoverage,allows,shopSettings,controlsStock,lineTotal,paymentDate,credit,ensureCredit,recordPayment,cashSessionBalance,transferCash,
    salePrice,saleFromOrder,finishSale,reverseFinancialOrigin,campaignAudience,documentoFiscal,comissao,permissions,parseReturn,postSale,isOpen,liquidate});
})();
