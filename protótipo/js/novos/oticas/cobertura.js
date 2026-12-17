"use strict";

(() => {
  const O = window.TonniOticas, D = window.TonniDados, U = window.TonniUI;
  const {escape:e,button,link,route,panel,title,formFields,selectOptions,dataTable,badge} = U;
  const {f,select,ref,date,number,val,req} = O.coverageFields;
  const real = D.moeda.format;
  const day = value => value?.slice(0,10).split("-").reverse().join("/") || "—";
  const slug = text => U.normalize(text).replace(/[^a-z0-9-]+/g,"-").replace(/^-|-$/g,"");
  const photos = new Set(["clientes","produtos","equipe","usuarios"]);
  const nameOf = (store,path,id) => D.find(store,path,id)?.nome || "—";
  const unitName = id => O.unidades.find(([key])=>key===id)?.[1] || id || "—";
  const editor = (grid,index,row,scenario) => {
    const renamed = grid.fields.map(field=>({...field,id:grid.id+"-"+index+"-"+field.id}));
    const values = Object.fromEntries(grid.fields.map(field=>[grid.id+"-"+index+"-"+field.id,row?.[field.id]]));
    return '<fieldset class="ot-grid-row" data-grid-row="'+e(index)+'"><legend>Linha</legend>'+
      formFields(renamed,values,scenario)+(row?.arquivo?'<p class="tn-hint">'+e(row.arquivo.name)+'</p>':"")+
      button("ot-remover-linha","Remover linha")+'</fieldset>';
  };
  const gridPanel = (grid,rows,scenario) => '<details class="ot-section ot-grid" data-grid="'+e(grid.id)+'"'+(rows?.length?" open":"")+'>'+
    '<summary>'+e(grid.title)+' <span data-grid-count>'+e(rows?.length || 0)+'</span></summary><div data-grid-rows>'+
    (rows || []).map((row,index)=>editor(grid,index,row,scenario)).join("")+
    '</div><template>'+editor(grid,"__row__",{},scenario)+'</template>'+button("ot-incluir-linha","Adicionar linha")+'</details>';

  function readRows(form,grid,previous) {
    const rows = [...form.querySelectorAll('[data-grid="'+grid.id+'"] [data-grid-row]')];
    return rows.map(block=>{
      const index = block.dataset.gridRow;
      const fields = grid.fields.map(field=>({...field,id:grid.id+"-"+index+"-"+field.id}));
      const values = U.formValues(form,fields);
      return Object.fromEntries(grid.fields.flatMap((field,i)=>{
        const value = values[fields[i].id] ?? (field.type==="file"?previous?.[index]?.[field.id]:undefined);
        return value==null || value==="" || value===false?[]:[[field.id,value]];
      }));
    }).filter(row=>Object.keys(row).length);
  }

  function readGrids(form,path,previous) {
    return Object.fromEntries((O.grids[path] || []).map(grid=>[grid.id,readRows(form,grid,previous?.[grid.id])]));
  }

  function previewLines(form,id) {
    const grid = (O.grids[form.dataset.otPage] || []).find(row=>row.id===id);
    if (!grid) return [];
    return readRows(form,grid).map(item=>{
      const catalog = formContext?.data && D.find(formContext.data,"produtos",item.produto);
      const position = formContext?.data && O.domain.byStock(formContext.data,formContext.session?.unit || "matriz",item.produto);
      const preco = item.preco ?? position?.valor ?? catalog?.valor ?? 0;
      const quantidade = item.quantidade || 1;
      return {...item,quantidade,preco,desconto:Math.min(item.desconto || 0,preco*quantidade+(item.acrescimo || 0))};
    });
  }

  let formContext;
  function formTools(path,defaults,scenario,current) {
    formContext = current;
    if(path==="produtos" && current.parts[1]==="novo" && current.query.get("sku"))
      return '<p class="tn-hint">'+e(current.query.get("sku"))+' · Referência sugerida</p>'+
        (O.grids[path] || []).map(grid=>gridPanel(grid,defaults[grid.id],scenario)).join("");
    const inline = path==="ordens-servico" ? '<div class="tn-actions">'+button("ot-receita-inline","Cadastrar receita na OS")+
      button("ot-produto-inline","Cadastrar item rápido")+'</div>' :
      path==="compras" ? '<div class="tn-actions">'+button("ot-produto-inline","Cadastrar produto rápido")+'</div>' : "";
    const instructions = path==="compras"?'<p class="tn-hint">Para um pedido com várias linhas, preencha a grade. Use os campos de produto e quantidade acima para a entrada simples.</p>':
      path==="inventarios"?'<p class="tn-hint">Marque a contagem de vários produtos para iniciar pela posição da loja. Você também pode adicionar produtos manualmente.</p>':
      path==="retornos-bancarios"?'<p class="tn-hint">CSV demonstrativo com cabeçalho identificador;valor. Use as referências da remessa.</p>':
      path==="campanhas"?'<div class="tn-actions">'+button("ot-prever-campanha","Estimar público de SMS")+'</div>':"";
    return instructions+inline+(O.grids[path] || []).map(grid=>gridPanel(grid,defaults[grid.id],scenario)).join("");
  }

  function syncCoverage(form) {
    for (const block of form.querySelectorAll(".ot-grid"))
      block.querySelector("[data-grid-count]").textContent = String(block.querySelectorAll("[data-grid-row]").length);
    if (form.dataset.otPage==="clientes") {
      const company = form.elements.tipo?.value==="Jurídica";
      for(const key of ["filiacao1","filiacao2","parentesco","nasc"]) {
        const input = form.elements.namedItem(key);
        if (input) {input.closest("label").hidden = company;input.disabled = company;}
      }
      const label = form.elements.nome?.closest("label")?.querySelector("span");
      if(label?.firstChild) label.firstChild.nodeValue = company?"Razão social ":"Nome ";
    }
  }

  const filters = {
    clientes:[f("cidade","Cidade"),date("de","Cadastro desde"),date("ate","Cadastro até"),select("buscarPor","Buscar em",["Nome","CPF / CNPJ","Telefone","E-mail","Código externo"]),select("filial","Filial do cadastro",O.unidades)],
    produtos:[ref("grupo","Grupo","grupos-produto"),ref("subgrupo","Subgrupo","subgrupos-produto"),ref("grife","Grife","grifes"),ref("fornecedor","Fornecedor","fornecedores"),date("de","Cadastro desde"),date("ate","Cadastro até")],
    estoque:[ref("grupo","Grupo","grupos-produto"),ref("subgrupo","Subgrupo","subgrupos-produto"),ref("grife","Grife","grifes"),ref("fornecedor","Fornecedor","fornecedores")],
    movimentos:[ref("produto","Produto","produtos"),date("de","De"),date("ate","Até")],
    vendas:[f("buscaNumero","Número ou código"),ref("vendedor","Vendedor","equipe"),date("de","De"),date("ate","Até"),select("meio","Pagamento",O.meios)],
    "ordens-servico":[select("tipo","Tipo",["Óculos de grau","Troca de lentes","Conserto","Ajuste"]),ref("laboratorio","Laboratório","laboratorios"),
      select("sinal","Adiantamento",["Sem sinal","Parcial","Total"]),select("eventoData","Data de",["Registro","Entrega prometida","Entrega efetiva"]),
      date("de","De"),date("ate","Até")],
    orcamentos:[ref("responsavel","Funcionário","equipe"),date("de","De"),date("ate","Até")],
    receber:[f("nossoNumero","Nosso número"),f("codigoBarras","Código de barras"),ref("situacaoCobranca","Situação de cobrança","situacoes-cobranca"),
      ref("tipoDocumento","Documento","tipos-documento"),select("eventoData","Data de",["Emissão","Vencimento","Liquidação"]),date("de","De"),date("ate","Até")],
    pagar:[ref("plano","Plano de contas","plano-contas"),ref("fornecedor","Fornecedor","fornecedores"),ref("tipoDocumento","Documento","tipos-documento"),
      select("eventoData","Data de",["Emissão","Vencimento","Liquidação"]),date("de","De"),date("ate","Até")],
    renegociacoes:[ref("cliente","Cliente","clientes"),date("de","De"),date("ate","Até")],
    fiscal:[select("tipo","Documento",["NF-e","NFC-e","NFS-e","CF-e SAT"]),select("operacao","Tipo da nota",["Venda","Devolução","Remessa em garantia","Importação","Transferência","Outros"]),
      f("buscaNumero","Número, venda ou OS"),date("de","De"),date("ate","Até")],
    cartoes:[select("tipo","Tipo",["Crédito","Débito"]),select("eventoData","Data de",["Emissão","Vencimento","Liquidação"]),date("de","De"),date("ate","Até")],
    cheques:[select("eventoData","Data de",["Emissão","Depósito","Liquidação"]),date("de","De"),date("ate","Até")],
    trocas:[select("eventoData","Data de",["Emissão","Utilização"]),date("de","De"),date("ate","Até")],
    "historico-sms":[select("tipo","Categoria",O.temas),ref("cliente","Cliente","clientes"),date("de","De"),date("ate","Até")],
    "historico-arquivos":[select("status","Operação",["Importação","Exportação"]),f("autor","Autor"),f("tipo","Tipo de arquivo"),date("de","De"),date("ate","Até")],
    "pos-venda":[ref("responsavel","Responsável","equipe"),f("marcador","Marcador"),date("de","De"),date("ate","Até")],
    campanhas:[select("tipo","Categoria",O.temas),date("de","De"),date("ate","Até")],
    compras:[ref("fornecedor","Fornecedor","fornecedores"),select("eventoData","Data de",["Emissão","Estoque","Financeiro"]),date("de","De"),date("ate","Até")],
  };
  const queryValues = params => Object.fromEntries(params.entries());
  const adapted = (path,key) => key==="cadastro" && ["produtos","clientes"].includes(path)
    ?["cadastro","data"]:key==="filial"?["cadastradoEm","loja"]:[key];
  const late = (row,today) => row.status!=="Concluído" && row.prazo<today;
  const eq = (value,search) => U.normalize(value).includes(U.normalize(search));
  function listFilters(path,query,records) {
    return (filters[path] || []).filter(field=>field.id!=="status").map(field=>U.fieldControl(field,query.get(field.id),{records})).join("");
  }
  function dateValue(path,record,query) {
    const event = query.get("eventoData");
    if (event==="Vencimento" || event==="Entrega prometida") return record.prazo;
    if (event==="Liquidação") return record.liquidadoEm || record.compensadoEm || record.creditoEm;
    if (event==="Depósito") return record.depositadoEm;
    if (event==="Utilização") return record.utilizadoEm;
    if (event==="Entrega efetiva") return record.entregaEfetiva;
    if (event==="Estoque") return record.estoqueEm;
    if (event==="Financeiro") return record.financeiroEm;
    return ["clientes","produtos"].includes(path)?record.cadastro || record.data:record.data || record.inicio?.slice(0,10);
  }
  function matchesCoverage(path,record,query,store) {
    const product = path==="estoque"?D.find(store,"produtos",record.produto):null;
    for(const field of filters[path] || []) {
      const value = query.get(field.id);
      if (!value || ["de","ate","buscarPor","eventoData","status"].includes(field.id)) continue;
      if (field.id==="sinal") {
        const signal = record.sinalPago>0 ? record.sinalPago>=record.valor?"Total":"Parcial":"Sem sinal";
        if (value!==signal) return false;
      } else if (field.id==="buscaNumero") {
        const os = D.find(store,"ordens-servico",record.os);
        const sale = D.find(store,"vendas",record.venda);
        if (![record.numero,record.codigo,record.nome,os?.codigo,sale?.nome].some(item=>eq(item,value))) return false;
      } else {
        const keys = adapted(path,field.id);
        if (!keys.some(key=>field.type==="text"?eq((product || record)[key],value):
          (product || record)[key]===value || key==="fornecedor" && (product || record).fornecedores?.some(row=>row.fornecedor===value))) return false;
      }
    }
    const range = dateValue(path,record,query);
    return (!query.has("de") || range>=query.get("de")) && (!query.has("ate") || range<=query.get("ate"));
  }
  function searchCoverage(path,record,query,store) {
    const q = query.get("q");
    if(!q) return true;
    if (path==="clientes" && query.get("buscarPor")) {
      const key = {"Nome":"nome","CPF / CNPJ":"documento",Telefone:"telefone","E-mail":"email","Código externo":"codigoExterno"}[query.get("buscarPor")];
      return eq(record[key],q);
    }
    const product = path==="estoque"?D.find(store,"produtos",record.produto):path==="produtos"?record:null;
    if(product) return [product.sku,product.barra,product.marca,product.nome,nameOf(store,"grupos-produto",product.grupo),
      nameOf(store,"fornecedores",product.fornecedor)].some(value=>eq(value,q));
    return false;
  }

  function listTools(path,current,records,ctx) {
    const writer = O.pages[path]?.writers.includes(ctx.role) && O.permissions(current.data,current.session,path,"gerenciar");
    if(path==="produtos" && writer) return panel(U.form("ot-abrir-referencia",[f("sku","SKU existente ou novo")],{},{},"Abrir por referência")+
      '<div class="tn-actions">'+button("ot-exportar-produtos","Exportar catálogo completo","button secondary",'data-modo="catalogo"')+
      button("ot-exportar-produtos","Exportar preços e estoque","button secondary",'data-modo="estoque"')+
      button("ot-exportar-produtos","Exportar fichas","button secondary",'data-modo="fichas"')+link(route("etiquetas"),"Gerar etiquetas","button secondary")+'</div>');
    if(path==="clientes") return panel('<div class="tn-actions">'+button("ot-exportar-receitas","Exportar receitas")+'</div>');
    if (path==="estoque" && canWrite(current,ctx,"inventarios"))
      return panel('<div class="tn-actions">'+button("ot-zerar-estoque","Zerar estoque selecionado")+'</div>');
    if(path==="vendas") {
      const sales = records.filter(row=>["Confirmada","Devolução parcial","Devolvida"].includes(row.status));
      const sum = key => sales.reduce((total,row)=>total+Number(row[key] || 0),0);
      return panel('<p>Tíquete médio <strong>'+real(sales.length?sum("valor")/sales.length:0)+'</strong> · Bruto '+real(sales.reduce((n,row)=>n+Number(row.bruto ?? row.valor ?? 0),0))+
        ' · Descontos '+real(sum("desconto"))+' · Acréscimos '+real(sum("acrescimo"))+' · Créditos aplicados '+real(sum("credito"))+' · Líquido '+real(sum("valor"))+'</p>');
    }
    if(path==="ordens-servico" && writer) {
      const ready = records.filter(row=>row.status==="Pronta");
      if(!ready.length) return "";
      return panel(U.form("ot-os-lote",[
        f("selecionar","Ordens prontas","multiple",{values:ready.map(row=>[row.id,row.nome]),required:true}),
        select("operacao","Operação",["Imprimir","Registrar retirada e venda"],true),select("meio","Meio de pagamento",O.meios,true),
      ],{meio:"Dinheiro"},{},"Aplicar às ordens selecionadas"));
    }
    if(path==="pos-venda" && writer)
      return panel('<div class="tn-actions">'+button("ot-importar-pos","Gerar de vendas do período")+'</div>'+
        dataTable(["Etapa","Do dia","Futuras","Atrasadas"],["Contato inicial","Adaptação","Revisão"].map(step=>{
          const items = records.filter(row=>row.etapa===step && row.status==="Pendente");
          return [e(step),items.filter(row=>row.prazo===D.hoje()).length,items.filter(row=>row.prazo>D.hoje()).length,items.filter(row=>late(row,D.hoje())).length];
        }),"Fila de pós-venda"));
    if(path==="fila-balcao") return panel(dataTable(["Na fila","Em atendimento","Ganhos","Perdidos"],
      [["Na fila","Em atendimento","Ganho","Perdido"].map(state=>records.filter(row=>row.status===state).length)],"Indicadores da fila"));
    if(path==="metas") return panel(dataTable(["Meta","Previsto","Realizado","Atingimento"],records.map(row=>{
      const actual = (current.data.vendas || []).filter(sale=>sale.loja===ctx.unit && sale.data.startsWith(row.competencia) && sale.status==="Confirmada" &&
        (row.alcance!=="Vendedor" || sale.vendedor===row.responsavel)).reduce((sum,sale)=>sum+Number(sale.valor),0);
      return [e(row.nome),real(row.valor),real(actual),e(row.valor>0?Math.round(100*actual/row.valor)+"%":"—")];
    }),"Evolução das metas"));
    if(path==="historico-arquivos") return panel('<p class="tn-hint">Histórico local da loja. Arquivos de exemplo e exportações ficam acessíveis pelo respectivo registro.</p>');
    return "";
  }

  function detailTabs(path,current) {
    if (path==="clientes") return [
      ["vendas","Vendas"],["trocas","Trocas"],["receber","Crediário"],["renegociacoes","Renegociações"],["cheques","Cheques"],
      ["historico-sms","Comunicações"],["limites","Limites por loja"],
    ].filter(([id])=>!O.pages[id] || (!O.pages[id].roles || O.pages[id].roles.includes(current.role)) &&
      O.permissions(current.data,current.session,id,"visualizar"));
    if (path==="ordens-servico") return [["componentes","Itens"],["ocorrencias","Ocorrências"]];
    return [];
  }

  function lineTable(store,rows) {
    return dataTable(["Item","Quantidade","Preço","Desconto","Acréscimo","Total"],(rows || []).map(row=>[
      e(row.nome || nameOf(store,row.produto?"produtos":"lentes",row.produto || row.lente)),e(row.quantidade),real(row.preco || 0),
      real(row.desconto || 0),real(row.acrescimo || 0),real((row.centavos ?? O.lineTotal(row))/100),
    ]),"Itens do registro");
  }

  const gridsPlain = ["telefones","contatos","referencias","representantes","fornecedores","filiais","membros","regras"];
  function detailCoverage(path,record,current,ui,active) {
    const data=current.data, writer=O.pages[path]?.writers.includes(current.role) && O.permissions(data,current.session,path,"gerenciar");
    const out = {actions:"",html:"",replace:false};
    if (record.fotoCaptura && !active) out.html += button("ot-ver-foto","Abrir imagem vinculada");
    if (photos.has(path) && writer) out.actions += link(route("capturas/novo","destino="+path+"&alvo="+encodeURIComponent(record.id)),"Capturar imagem","button secondary");
    if (path==="clientes") {
      const client = record;
      if(writer) out.actions += link(route("pdv","cliente="+encodeURIComponent(record.id)),"Iniciar venda","button secondary");
      if(O.pages.receber.writers.includes(current.role)) out.actions += button("ot-declaracao","Declaração de dívida");
      if(!active) {
        const balance = (data.cashback || []).filter(row=>row.cliente===client.id && row.loja===current.session.unit && row.status==="Disponível" &&
          row.validade>=D.hoje()).reduce((sum,row)=>sum+Number(row.saldo ?? row.valor),0);
        out.html += '<p>Saldo de créditos na loja <strong>'+real(balance)+'</strong></p>';
      }
      if (active==="limites") {
        out.replace=true;
        out.html=dataTable(["Loja","Limite","Em aberto","Disponível","Situação"],O.unidades.map(([id,text])=>{
          const value=O.credit(data,client,id);
          return [e(text),value.limite==null?"—":real(value.limite),real(value.emAberto),value.disponivel==null?"—":real(value.disponivel),e(value.suspenso?"Suspenso":"Liberado")];
        }),"Crédito por loja");
      }
      if (["vendas","trocas","receber","renegociacoes","cheques","historico-sms"].includes(active)) {
        const rows = ui.scoped(active).filter(row=>row.cliente===record.id);
        out.replace=true;
        out.html=dataTable(["Registro","Data","Valor","Saldo","Situação"],rows.map(row=>[
          link(route(active+"/detalhe/"+row.id),row.nome,"tn-cell-link"),e(day(row.data)),row.valor==null?"—":real(row.valor),
          row.saldo==null?"—":real(row.saldo),badge(row.status),
        ]),O.pages[active].name);
      }
    }
    if (path==="ordens-servico") {
      out.actions += button("ot-imprimir-vias","Vias da OS");
      if(active==="componentes") {out.replace=true;out.html=lineTable(data,record.itensOs || O.saleFromOrder(data,record));}
      if(active==="ocorrencias") {out.replace=true;out.html=dataTable(["Data","Autor","Ocorrência"],(record.ocorrencias || [])
        .map(row=>[day(row.data),e(row.autor),e(row.texto)]),"Ocorrências da ordem");}
    }
    if (path==="vendas" && record.status!=="Rascunho") {
      out.actions += button("ot-termo-garantia","Termo de garantia");
      if(writer && ["Confirmada","Devolução parcial"].includes(record.status))
        out.actions += link(route("trocas/novo","venda="+encodeURIComponent(record.id)+"&cliente="+encodeURIComponent(record.cliente)),"Iniciar troca","button secondary");
    }
    if (path==="orcamentos" && !active && record.itensOrcamento?.length) out.html += lineTable(data,record.itensOrcamento);
    if (path==="vendas" && !active && record.itensRascunho?.length) out.html += lineTable(data,record.itensRascunho);
    if (path==="sessoes-caixa" && !active) {
      const moves=ui.scoped("caixa").filter(row=>["Confirmado","Estornado"].includes(row.status) &&
        (!row.sessao || row.sessao===record.id) && row.data>=record.data && (!record.fechamentoEm || row.data<=record.fechamentoEm));
      out.html += dataTable(["Movimento","Meio","Valor","Data"],moves.map(row=>[e(row.nome),e(row.meio),real(row.valor),day(row.data)]),"Movimentos da sessão");
      if(writer && record.status==="Aberta") {
        out.actions += button("ot-transferir-caixa","Transferir entre caixas");
        out.html += '<p>Saldo em dinheiro <strong>'+real(O.cashSessionBalance(data,record)/100)+'</strong></p>';
      }
    }
    if (path==="campanhas" && !active) {
      const people=O.campaignAudience(data,record,{unit:current.session.unit});
      out.html += '<p>Previsão atual <strong>'+people.length+'</strong> clientes com consentimento de SMS.</p>';
    }
    if (path==="formas-pagamento" && record.simulacao && !active)
      out.html += '<p>Repasse demonstrativo de '+real(record.simulacao.liquido)+' em '+day(record.simulacao.data)+'.</p>';
    if (["receber","pagar"].includes(path) && !active) {
      if (record.grupoTitulo) out.html += dataTable(["Parcela","Vencimento","Valor","Saldo","Situação"],ui.scoped(path)
        .filter(row=>row.grupoTitulo===record.grupoTitulo).sort((a,b)=>(a.parcela || 1)-(b.parcela || 1)).map(row=>[
          link(route(path+"/detalhe/"+row.id),row.parcela || 1,"tn-cell-link"),day(row.prazo),real(row.valor),real(row.saldo),badge(row.status),
        ]),"Parcelas do título");
      if(record.baixas?.length) out.html += dataTable(["Data","Meio","Pago","Desconto","Acréscimo","Destino"],record.baixas.map(row=>[
        day(row.data),e(row.meio),real(row.valor),real(row.desconto),real(row.acrescimo),e(row.destino),
      ]),"Comprovantes das baixas");
    }
    if (path==="compras" && record.itensCompra?.length && !active) {
      out.html += dataTable(["Produto","Quantidade","Conversão","Custo unitário","Total","Validade"],record.itensCompra.map(row=>[
        e(nameOf(data,"produtos",row.produto)),e(row.quantidade),e(row.fator),real(row.custo),real(row.quantidade*row.fator*row.custo),day(row.validade),
      ]),"Itens do pedido");
      out.actions += link(route("etiquetas","pedido="+encodeURIComponent(record.id)),"Etiquetas do pedido","button secondary");
      if(record.titulo) out.actions += link(route("pagar/detalhe/"+record.titulo),"Consultar título","button secondary");
    }
    if (path==="renegociacoes" && !active && record.origem) {
      out.actions += link(route("receber/detalhe/"+record.origem),"Consultar título original","button secondary");
      if(record.titulo) out.actions += link(route("receber/detalhe/"+record.titulo),"Consultar novas parcelas","button secondary");
      out.html += '<p>Saldo original '+real(record.saldoOriginal)+' · Renegociado '+real(record.valor)+'</p>';
    }
    if (path==="inventarios" && record.itensContagem?.length && !active) {
      const rows=record.conferencia || record.itensContagem;
      out.html += dataTable(["Produto","Contado","Esperado","Diferença","Valor","Validade"],rows.map(row=>[
        e(nameOf(data,"produtos",row.produto)),e(row.quantidade ?? "Não contado"),e(row.esperado ?? "—"),
        e(row.quantidade==null || row.esperado==null?"—":row.quantidade-row.esperado),row.custo==null?"—":real(row.custo*(row.quantidade || 0)),day(row.validade),
      ]),"Conferência do inventário");
      out.actions += button("ot-imprimir-tabela","Imprimir contagem");
    }
    if (path==="remessas" && record.titulos?.length) {
      out.actions += button("ot-baixar-remessa","Baixar remessa de teste");
      if(!active) out.html += dataTable(["Nosso número","Vencimento","Valor"],record.titulos.map(row=>[e(row.nossoNumero),day(row.prazo),real(row.valor)]),"Títulos da remessa");
    }
    if (path==="fiscal" && record.regraAplicada && !active)
      out.html += dataTable(["Campo","Valor"],Object.entries(record.regraAplicada).map(([key,value])=>[e(key),e(value ?? "—")]),"Regra aplicada na simulação");
    if (path==="capturas" && !active)
      out.html += '<p>Referência de captura local <strong>'+e(record.codigo || record.id.slice(0,8).toUpperCase())+'</strong></p>';
    if (path==="capturas" && writer && record.status==="Rascunho")
      out.actions += button("ot-qr-captura","QR Code e importação da foto");
    if (path==="historico-sms" && !active && record.mensagem) out.html += '<p>'+e(record.telefone)+' · '+e(record.mensagem)+'</p>';
    if (path==="base-conhecimento" && !active && record.enderecoAjuda && /^https?:\/\//.test(record.enderecoAjuda))
      out.actions += link(record.enderecoAjuda,"Consultar referência","button secondary",'target="_blank" rel="noopener noreferrer"');
    if (!active) for(const grid of O.grids[path] || []) {
      if(!gridsPlain.includes(grid.id) || !record[grid.id]?.length) continue;
      out.html += '<h3>'+e(grid.title)+'</h3>'+dataTable(grid.fields.map(field=>field.label),record[grid.id].map(row=>grid.fields.map(field=>{
        const value = row[field.id];
        return e(field.source?nameOf(data,field.source,value):field.money && value!=null?real(value):typeof value==="boolean"?(value?"Sim":"Não"):value ?? "—");
      })),grid.title);
    }
    if(path==="produtos" && record.fotos?.length && !active) out.html += '<div class="tn-actions">'+record.fotos.map((photo,i)=>{
      const name=photo.nome || "Foto "+(i+1), key='data-foto="'+i+'"';
      if(!photo.arquivo?.blob?.type?.startsWith("image/")) return '';
      return button("ot-ver-foto",name,"button secondary",key)+
        (writer?button("ot-recortar-foto","Recortar "+name,"button secondary",key):"");
    }).join("")+'</div>';
    return out;
  }

  const salesStates = ["Confirmada","Devolução parcial","Devolvida"];
  const columnNames = {
    "produtos-vendidos":["Produto","Unidades","Valor"],
    "produtos-sem-giro":["Produto","Última venda","Dias sem giro","Saldo atual"],
    "receitas-vencidas":["Receita","Cliente","Validade"],
    aniversarios:["Cliente","Nascimento","Próximo aniversário"],
    "livro-receitas":["Ordem","Receita","Cliente","Data do evento"],
    "relatorio-estoque":["Produto","Físico","Reservado","Disponível","Custo unitário","Valor do estoque","Entradas no período","Saídas no período"],
    "validade-produtos":["Produto","Validade","Saldo","Situação"],
    "extrato-financeiro":["Lançamento","Conta","Categoria","Data","Entrada","Saída"],
    "relatorio-caixas":["Agrupamento","Entradas","Saídas","Saldo"],
    "relatorio-vendas":["Agrupamento","Vendas","Bruto","Descontos","Acréscimos","Líquido"],
    "relatorio-pagar":["Título","Emissão","Vencimento","Valor","Saldo","Situação"],
    "relatorio-receber":["Título","Emissão","Vencimento","Valor","Saldo","Situação"],
    "fluxo-financeiro":["Período","Entradas previstas","Saídas previstas","Entradas realizadas","Saídas realizadas","Saldo combinado"],
    resultado:["Categoria","Previsto","Realizado"],
    "relatorio-comissoes":["Colaborador","Equipe","Comissão"],
    notificacoes:["Origem","Aviso","Data"],
  };
  const reportFilters = {
    "produtos-vendidos":[ref("grupo","Grupo","grupos-produto"),ref("produto","Produto","produtos")],
    "produtos-sem-giro":[number("dias","Dias sem giro",false,0,1),ref("grupo","Grupo","grupos-produto")],
    "receitas-vencidas":[select("ocultar","Clientes com receita mais nova",[["1","Ocultar"],["0","Incluir"]])],
    "livro-receitas":[select("eventoData","Data de",["Registro","Entrega prometida","Entrega efetiva"])],
    "relatorio-estoque":[ref("grupo","Grupo","grupos-produto"),ref("fornecedor","Fornecedor","fornecedores")],
    "validade-produtos":[ref("grupo","Grupo","grupos-produto"),select("horizonte","Validade",[["vencido","Vencido"],["30","30 dias"],["60","60 dias"],["90","90 dias"]])],
    "extrato-financeiro":[ref("conta","Conta","contas"),ref("plano","Categoria","plano-contas")],
    "relatorio-caixas":[select("agrupar","Apresentação",["Por data","Por forma","Por sessão","Detalhado"])],
    "relatorio-vendas":[ref("vendedor","Vendedor","equipe"),select("meio","Meio",O.meios),select("agrupar","Agrupar",["Data","Vendedor","Meio"])],
    "relatorio-pagar":filters.pagar.filter(field=>!["de","ate"].includes(field.id)),
    "relatorio-receber":filters.receber.filter(field=>!["de","ate"].includes(field.id)),
    "fluxo-financeiro":[select("agrupar","Agrupar",["Semana","Mês","Ano"]),ref("plano","Categoria","plano-contas"),ref("conta","Conta","contas")],
    resultado:[ref("plano","Categoria","plano-contas"),select("agrupar","Apresentação",["Resumido","Detalhado"])],
    "relatorio-comissoes":[ref("equipe","Equipe","equipes-comissao"),f("competencia","Competência","month")],
  };
  const by = (rows,key) => {
    const result = new Map();
    for(const row of rows) {
      const label=key(row);
      if(!result.has(label)) result.set(label,[]);
      result.get(label).push(row);
    }
    return [...result];
  };
  const sumCents = (items,key) => items.reduce((sum,row)=>sum+O.cents(row[key]),0);
  const money = value => real(value===0?0:value/100);
  const movementAmount = row => ["Entrada","Suprimento"].includes(row.tipo)?O.cents(row.valor):-O.cents(row.valor);
  const scopeDate = (value,opts) => (!opts.de || value>=opts.de) && (!opts.ate || value<=opts.ate);
  const soldLines = (store,sales) => sales.flatMap(sale=>(sale.itens || []).map(item=>({
    ...item,venda:sale.id,data:sale.data,residual:item.quantidade-(item.devolvido || 0),
    total:(item.centavos ?? O.cents(item.preco)*item.quantidade)*(1-(item.devolvido || 0)/item.quantidade),
    grupo:D.find(store,"produtos",item.produto)?.grupo,
  })).filter(row=>row.residual>0));
  const positionSelected = (record,data,q) => {
    const product = D.find(data,"produtos",record.produto);
    return (!q.grupo || product?.grupo===q.grupo) && (!q.fornecedor || product?.fornecedor===q.fornecedor ||
      product?.fornecedores?.some(row=>row.fornecedor===q.fornecedor));
  };
  function bucket(dateValue,group) {
    if (group==="Ano") return dateValue.slice(0,4);
    if (group==="Semana") {
      const start = new Date(dateValue+"T12:00").getDay();
      return O.paymentDate(dateValue,-((start+6)%7),1,"Dias");
    }
    return dateValue.slice(0,7);
  }

  function reportRecords(path,current,records,ctx) {
    const data = current.data, q = queryValues(current.query), now = D.hoje();
    const visibleSales=records("vendas").filter(row=>salesStates.includes(row.status));
    const sales = visibleSales.filter(row=>scopeDate(row.data,q) && (!q.vendedor || row.vendedor===q.vendedor || row.itens?.some(item=>item.vendedor===q.vendedor)) &&
      (!q.meio || row.meio===q.meio));
    const receipts=records("receber"), bills=records("pagar");
    const allMoves=records("caixa").filter(row=>["Confirmado","Estornado"].includes(row.status));
    const movements=allMoves.filter(row=>scopeDate(row.data,q) && (!q.conta || row.conta===q.conta) && (!q.plano || row.plano===q.plano)
      && (path==="extrato-financeiro" && q.conta ? !["Cartão de débito","Cartão de crédito"].includes(row.meio) || row.compensacao : !row.compensacao));
    const stock=records("estoque").filter(row=>positionSelected(row,data,q));
    if(path==="produtos-vendidos") return by(soldLines(data,sales).filter(row=>(!q.grupo || row.grupo===q.grupo) &&
      (!q.produto || row.produto===q.produto)),row=>row.produto || row.lente || row.nome).map(([id,rows])=>[
      D.find(data,"produtos",id)?.nome || D.find(data,"lentes",id)?.nome || rows[0].nome,
      rows.reduce((sum,row)=>sum+row.residual,0),money(rows.reduce((sum,row)=>sum+row.total,0)),
    ]);
    if(path==="produtos-sem-giro") {
      const last = new Map();
      for(const row of soldLines(data,visibleSales)) if(row.produto && (!last.has(row.produto) || row.data>last.get(row.produto))) last.set(row.produto,row.data);
      return stock.map(row=>{
        const date = last.get(row.produto);
        const catalog = D.find(data,"produtos",row.produto);
        const elapsed = Math.floor((Date.parse(q.ate || now)-Date.parse(date || catalog?.cadastro || "2000-01-01"))/86400000);
        return [row.nome,date?day(date):"Sem vendas",elapsed,row.fisico];
      }).filter(row=>row[1]==="Sem vendas" || row[2]>=Number(q.dias || 30));
    }
    if(path==="receitas-vencidas") return records("receitas").filter(rx=>rx.validade && rx.validade<now && scopeDate(rx.validade,q) &&
      (q.ocultar!=="1" || !records("receitas").some(other=>other.cliente===rx.cliente && other.data>rx.data && other.status==="Ativa")))
      .map(rx=>[rx.nome,nameOf(data,"clientes",rx.cliente),day(rx.validade)]);
    if(path==="aniversarios") return records("clientes").filter(row=>row.nasc && row.status==="Ativo").flatMap(row=>{
      const date = now.slice(0,4)+"-"+row.nasc.slice(5);
      return scopeDate(date,{de:q.de || now,ate:q.ate || O.paymentDate(now,30,1,"Dias")})?[[row.nome,day(row.nasc),day(date)]]:[];
    });
    if(path==="livro-receitas") return records("ordens-servico").filter(row=>row.receita && scopeDate(dateValue(path,row,current.query),q))
      .map(row=>[row.nome,nameOf(data,"receitas",row.receita),nameOf(data,"clientes",row.cliente),day(dateValue(path,row,current.query))]);
    if(path==="relatorio-estoque") return stock.map(row=>{
      const moves=records("movimentos").filter(item=>item.produto===row.produto && scopeDate(item.data,q) && item.tipo!=="Reserva");
      return [row.nome,row.fisico,row.reservado,row.disponivel,real(row.custo || 0),real(row.fisico*(row.custo || 0)),
        moves.filter(item=>item.tipo==="Compra" || /Entrada (de mercadoria|do pedido)/.test(item.nome)).reduce((sum,item)=>sum+item.quantidade,0),
        -moves.filter(item=>/Baixa por venda/.test(item.nome)).reduce((sum,item)=>sum+item.quantidade,0)];
    });
    if(path==="validade-produtos") return stock.filter(row=>row.validade && scopeDate(row.validade,q) && (q.horizonte==="vencido"?row.validade<now:
      !q.horizonte || row.validade>=now && row.validade<=O.paymentDate(now,Number(q.horizonte),1,"Dias")))
      .map(row=>[row.nome,day(row.validade),row.fisico,row.validade<now?"Vencido":"A vencer"]);
    if(path==="extrato-financeiro") return movements.map(row=>[row.nome,nameOf(data,"contas",row.conta),
      nameOf(data,"plano-contas",row.plano),day(row.data),money(Math.max(0,movementAmount(row))),money(Math.max(0,-movementAmount(row)))]);
    if(path==="relatorio-caixas") return by(movements,row=>q.agrupar==="Detalhado"?day(row.data)+" · "+row.nome:
      q.agrupar==="Por sessão"?nameOf(data,"sessoes-caixa",row.sessao):q.agrupar==="Por forma"?row.meio:day(row.data)).map(([label,rows])=>{
      const positive=rows.filter(row=>movementAmount(row)>=0),negative=rows.filter(row=>movementAmount(row)<0);
      return [label,money(sumCents(positive,"valor")),money(sumCents(negative,"valor")),money(sumCents(positive,"valor")-sumCents(negative,"valor"))];
    });
    if(path==="relatorio-vendas") return by(sales,row=>q.agrupar==="Meio"?row.meio:q.agrupar==="Vendedor"?nameOf(data,"equipe",row.vendedor):day(row.data))
      .map(([label,rows])=>[label,rows.length,money(rows.reduce((sum,row)=>sum+O.cents(row.bruto ?? row.valor),0)),money(sumCents(rows,"desconto")),
        money(sumCents(rows,"acrescimo")),money(sumCents(rows,"valor"))]);
    if(path==="relatorio-receber" || path==="relatorio-pagar") {
      const key=path==="relatorio-receber"?"receber":"pagar";
      return (key==="receber"?receipts:bills).filter(row=>(!q.status || row.status===q.status) && matchesCoverage(key,row,current.query,data))
        .map(row=>[row.nome,day(row.data),day(row.prazo),real(row.valor),real(row.saldo),row.status]);
    }
    if(path==="fluxo-financeiro" || path==="resultado") {
      const plans = [...receipts.filter(O.isOpen).map(row=>({...row,lado:"Entrada"})),...bills.filter(O.isOpen).map(row=>({...row,lado:"Saída"}))]
        .filter(row=>row.prazo && scopeDate(row.prazo,q) && (!q.conta || row.conta===q.conta) && (!q.plano || row.plano===q.plano));
      const projections=plans.map(row=>({date:row.prazo,plano:row.plano,value:(row.lado==="Entrada"?1:-1)*O.cents(row.saldo),kind:"Previsto"}));
      const actual=movements.map(row=>({date:row.data,plano:row.plano,value:movementAmount(row),kind:"Realizado"}));
      const combined=projections.concat(actual).filter(row=>row.date);
      const amount=(rows,kind,negative)=>rows.filter(row=>row.kind===kind && (row.value<0)===negative).reduce((sum,row)=>sum+row.value,0);
      if(path==="resultado") return by(combined,row=>q.agrupar==="Detalhado"?
        nameOf(data,"plano-contas",row.plano):row.value>=0?"Receitas":"Despesas")
        .map(([label,rows])=>[label,money(amount(rows,"Previsto",false)+amount(rows,"Previsto",true)),money(amount(rows,"Realizado",false)+amount(rows,"Realizado",true))])
        .concat([["Resultado líquido",money(projections.reduce((sum,row)=>sum+row.value,0)),money(actual.reduce((sum,row)=>sum+row.value,0))]]);
      return by(combined,row=>bucket(row.date,q.agrupar)).sort(([a],[b])=>a.localeCompare(b)).map(([label,rows])=>[
        label,money(amount(rows,"Previsto",false)),money(-amount(rows,"Previsto",true)),money(amount(rows,"Realizado",false)),
        money(-amount(rows,"Realizado",true)),money(rows.reduce((sum,row)=>sum+row.value,0)),
      ]);
    }
    if(path==="relatorio-comissoes") {
      const team = q.equipe && D.find(data,"equipes-comissao",q.equipe);
      return records("equipe").filter(row=>!team || team.gerente===row.id || team.membros?.some(member=>member.responsavel===row.id))
        .map(row=>[row.nome,team?.nome || "Todas",money(O.comissao(data,ctx,row,q.competencia || now.slice(0,7),q.equipe))]);
    }
    if(path==="notificacoes") {
      const sources = [
        ["pos-venda","Pós-venda",records("pos-venda").filter(row=>row.status==="Pendente" && row.prazo<=now),row=>day(row.prazo)],
        ["receber","Contas a receber",receipts.filter(row=>O.isOpen(row) && row.prazo<=now),row=>day(row.prazo)],
        ["estoque","Estoque",stock.filter(row=>row.status==="Estoque baixo"),()=>day(now)],
        ["campanhas","Marketing",records("campanhas").filter(row=>row.status==="Agendada"),row=>day(row.envio)],
      ];
      return sources.filter(([key])=>(!O.pages[key].roles || O.pages[key].roles.includes(ctx.role)) &&
        O.permissions(data,current.session,key,"visualizar"))
        .flatMap(([,label,rows,dateOf])=>rows.map(row=>[label,row.nome,dateOf(row)]));
    }
    return [];
  }

  function renderCoverage(path,current,records,ctx) {
    if (path==="vitrine") {
      const products = records("produtos").filter(row=>row.vitrine && row.status==="Ativo" &&
        records("estoque").find(pos=>pos.produto===row.id)?.ativo!==false);
      return title("Vitrine da loja",unitName(ctx.unit))+(products.length?'<div class="ot-coverage-cards">'+products.map(row=>{
        const picture=row.fotos?.find(item=>item.arquivo?.blob)?.arquivo || row.fotoCaptura || row.arquivo;
        const photo = picture?.blob ? button("ot-ver-foto","Ver foto","button secondary",'data-produto-id="'+e(row.id)+'"'):"";
        return '<article class="tn-panel"><h2>'+e(row.nome)+'</h2><p>'+e(row.descricao)+'</p><strong>'+
          real(records("estoque").find(pos=>pos.produto===row.id)?.valor ?? row.valor ?? 0)+'</strong><div class="tn-actions">'+photo+'</div></article>';
      }).join("")+'</div>':panel(U.empty("Vitrine sem produtos","Marque os produtos para publicação no cadastro.")));
    }
    if (path==="etiquetas") return labelScreen(current,records);
    const q = queryValues(current.query);
    const fields = [...(reportFilters[path] || [])];
    if(!["notificacoes","relatorio-comissoes"].includes(path)) fields.push(date("de","De"),date("ate","Até"));
    if(["relatorio-pagar","relatorio-receber"].includes(path)) fields.push(select("status","Situação",["Em aberto","Parcial","Quitado","Cancelado","Renegociado"]));
    const periodLinks = ["Hoje","7 dias","30 dias","Este mês"].map((label,index)=>{
      const query = new URLSearchParams(current.query);
      query.set("de",index===3?D.hoje().slice(0,7)+"-01":O.paymentDate(D.hoje(),-[0,6,29][index],1,"Dias"));
      query.set("ate",D.hoje());
      return link(route(path,query),label,"button secondary");
    }).join("");
    const rows = reportRecords(path,current,records,ctx);
    return title(O.reportRoutes[path],unitName(ctx.unit),button("ot-exportar-relatorio","Exportar CSV")+button("ot-imprimir-tabela","Imprimir"))+
      (fields.length?panel((fields.some(field=>field.id==="de")?'<div class="tn-actions">'+periodLinks+'</div>':"")+
        U.form("relatorio",fields,q,{records},"Aplicar",link(route(path),"Limpar","button secondary"))):"")+
      panel(dataTable(columnNames[path],rows.map(row=>row.map(e)),O.reportRoutes[path]),"Resultados");
  }

  function labelScreen(current,records) {
    const query = queryValues(current.query);
    const order=records("compras").find(row=>row.id===query.pedido);
    const fromOrder = order ? order.itensCompra || [{produto:order.produto,quantidade:order.quantidade}] : null;
    const recent = query.importacao && records("importacao").find(row=>row.id===query.importacao);
    const products=records("produtos").filter(row=>(!query.grupo || row.grupo===query.grupo) &&
      (!query.produto || row.id===query.produto) && (!order || fromOrder.some(line=>line.produto===row.id)) &&
      (!recent || recent.previa?.rows?.some(line=>line.sku===row.sku)) && scopeDate(row.cadastro || row.data,query));
    return title("Etiquetas","Selecione o catálogo ou um pedido confirmado",button("ot-imprimir-etiquetas","Imprimir etiquetas"))+
      panel(U.form("relatorio",[ref("produto","Produto","produtos"),ref("grupo","Grupo","grupos-produto"),ref("pedido","Pedido","compras"),
        ref("importacao","Importação","importacao"),date("de","Cadastro desde"),date("ate","Cadastro até"),
        select("modelo","Modelo",["40 × 25 mm","50 × 30 mm","60 × 40 mm"]),number("quantidade","Etiquetas por produto",false,1,1)],query,{records},"Aplicar"))+
      panel(dataTable(["SKU","Produto","Código de barras","Quantidade"],products.map(row=>[
        e(row.sku),e(row.nome),e(row.barra || row.sku),
        e(query.quantidade || fromOrder?.filter(line=>line.produto===row.id).reduce((n,line)=>n+line.quantidade,0) || 1),
      ]),"Itens para etiquetar"),products.length+" produtos selecionados");
  }

  function dashboardCoverage(current,records,ctx) {
    const today = D.hoje(), month=today.slice(0,7);
    const previous=O.paymentDate(month+"-01",-1,1,"Meses").slice(0,7);
    const annual=O.paymentDate(month+"-01",-12,1,"Meses").slice(0,7);
    const sales=records("vendas").filter(row=>salesStates.includes(row.status));
    const buckets = [month,previous,annual].map(prefix=>sales.filter(row=>row.data.startsWith(prefix)).reduce((sum,row)=>sum+O.cents(row.valor),0));
    const max = Math.max(1,...buckets);
    const dateStart=O.paymentDate(month+"-01",-11,1,"Meses"), weekEnd=O.paymentDate(today,6,1,"Dias");
    const goal=records("metas").filter(row=>row.competencia===month && row.alcance==="Loja").reduce((sum,row)=>sum+O.cents(row.valor),0);
    const summaries = [
      ["Receitas vencidas","receitas-vencidas",records("receitas").filter(row=>row.validade && row.validade<today).length,""],
      ["Aniversários","aniversarios",records("clientes").filter(row=>row.nasc?.slice(5)===today.slice(5)).length,"de="+today+"&ate="+today],
      ["Pós-vendas pendentes","pos-venda",records("pos-venda").filter(row=>row.status==="Pendente" && row.prazo<=today).length,"status=Pendente"],
      ["Produtos vencidos","validade-produtos",records("estoque").filter(row=>row.validade && row.validade<today).length,"horizonte=vencido"],
      ["A receber em 7 dias","receber",records("receber").filter(row=>O.isOpen(row) && row.prazo>=today && row.prazo<=weekEnd).length,"eventoData=Vencimento&de="+today+"&ate="+weekEnd],
      ["A pagar em 7 dias","pagar",records("pagar").filter(row=>O.isOpen(row) && row.prazo>=today && row.prazo<=weekEnd).length,"eventoData=Vencimento&de="+today+"&ate="+weekEnd],
    ].filter(([,path])=>O.pages[path].roles?.includes(ctx.role) && O.permissions(current.data,current.session,path,"visualizar"));
    const trial=ctx.role==="Administrador" && records("assinaturas").find(row=>row.status==="Em avaliação");
    const trialDays=trial && Math.max(0,Math.round((Date.parse(trial.prazo)-Date.parse(today))/86400000));
    return '<div class="ot-dashboard-grid">'+panel('<div class="ot-period-comparison">'+["Mês atual","Mês anterior","Mesmo mês no ano anterior"].map((label,index)=>
      '<div><span>'+e(label)+'</span><meter min="0" max="'+max+'" value="'+buckets[index]+'" aria-label="'+e(label)+'"></meter><strong>'+
      money(buckets[index])+'</strong></div>').join("")+'</div>'+(goal?'<p>Meta da loja '+money(goal)+' · '+Math.round(100*buckets[0]/goal)+'% atingido</p>':"")+
      link(route("relatorio-vendas","de="+dateStart+"&ate="+today),"Consultar últimos 12 meses","button secondary"),"Vendas acumuladas")+
      panel(dataTable(["Indicador","Registros"],summaries.map(([label,path,count,query])=>[link(route(path,query),label,"tn-cell-link"),e(count)]),
        "Acompanhamento da loja")+(trial?'<p>Avaliação demonstrativa · '+trialDays+' '+(trialDays===1?"dia restante":"dias restantes")+'</p>':""),"Acompanhamento")+'</div>';
  }

  function preparePdv(current,records,products,lenses) {
    pdvContext = {data:current.data,ctx:{unit:current.session.unit},products:new Map(products.map(row=>[row.id,row])),
      lenses:new Map(lenses.map(row=>[row.id,row]))};
  }
  let pdvContext;
  const pdvFields = (_current,records) => formFields([
    ref("origemCliente","Origem","origens-cliente"),date("primeiroVencimento","Primeiro vencimento"),f("autorizacao","Autorização"),
    number("descontoPct","Desconto (%)"),val("acrescimo","Acréscimo (R$)"),number("acrescimoPct","Acréscimo (%)"),
    val("novoCashback","Cashback a gerar"),f("obs","Observação","textarea"),
  ],{},{records});
  function cartControls() {
    return [["preco","Preço negociado"],["desconto","Desconto do item"],["acrescimo","Acréscimo do item"]].map(([key,label])=>
      '<label class="tn-field"><span>'+label+'</span><input type="number" min="0" step="0.01" data-item-'+key+'></label>').join("");
  }
  function cartFields(row) {
    return Object.fromEntries(["preco","desconto","acrescimo"].flatMap(key=>{
      const value=row.querySelector("[data-item-"+key+"]")?.value;
      return value==="" || value===undefined?[]:[[key,Number(value)]];
    }));
  }
  function cartTotal(cart,client) {
    return [...cart.querySelectorAll("li[data-price]")].reduce((sum,row)=>{
      if(row.querySelector("[data-ot-brinde]").checked) return sum;
      const quantity = Number(row.querySelector("[data-ot-quantidade]").value);
      const product = pdvContext?.[row.dataset.colecao==="lente"?"lenses":"products"].get(row.dataset.id);
      const extra = cartFields(row);
      const price = product ? O.salePrice(pdvContext.data,pdvContext.ctx,client,{...extra,[row.dataset.colecao]:row.dataset.id},product):
        extra.preco ?? Number(row.dataset.price);
      return sum+Math.max(0,price*quantity+(extra.acrescimo || 0)-(extra.desconto || 0));
    },0);
  }

  const printed = (services,node,name,html) => services.showDialog(name,
    '<div class="tn-dialog-content ot-print"><h3>'+e(name)+'</h3>'+html+
    '<div class="tn-actions">'+button("ot-print-confirm","Imprimir ou salvar em PDF","button primary")+'</div></div>',node,"ot-print-dialog");
  const getRow = (current,ctx,path,id) => O.scoped(path,current.data,ctx.unit).find(row=>row.id===id);
  const dialogForm = (services,node,name,kind,fields,defaults,records,label="Salvar")=>services.showDialog(name,
    '<div class="tn-dialog-content">'+U.form(kind,fields,defaults,{records},label)+'</div>',node);
  const canWrite = (current,ctx,path) => O.pages[path]?.writers.includes(ctx.role) &&
    O.permissions(current.data,current.session,path,"gerenciar");
  function requireWrite(current,ctx,path) {
    O.domain.hold(canWrite(current,ctx,path),"O perfil não pode alterar este módulo.");
  }
  function tableContent(node) {
    const table = document.querySelector(".tn-main .tn-panel:last-child .tn-table") ||
      node.closest(".tn-panel")?.querySelector(".tn-table") || document.querySelector(".tn-main .tn-table");
    if(!table) return null;
    return {headers:[...table.querySelectorAll("thead th")].map(cell=>cell.innerText),
      rows:[...table.querySelectorAll("tbody tr")].map(row=>[...row.cells].map(cell=>cell.innerText))};
  }
  async function exportFile(name,headers,rows,type,services,ctx) {
    const csv = U.csv(headers,rows);
    const content = new Blob([csv],{type:"text/csv;charset=utf-8"});
    if (ctx.role==="Administrador") await services.mutate(store=>D.append(store,"historico-arquivos",D.newRecord({nome:name,tipo:type,
      loja:ctx.unit,autor:ctx.nome || ctx.role,arquivo:{name,blob:content}},"Exportação")));
    U.download(name,content);
  }

  function osContent(data,record,type="Via da ótica") {
    const name = nameOf(data,"clientes",record.cliente);
    const contact = type==="Via do laboratório"?nameOf(data,"laboratorios",record.laboratorio):name;
    return '<section class="ot-print-via"><h4>'+e(type)+'</h4><p>'+e(record.nome)+' · '+e(record.codigo)+' · '+e(contact)+'</p>'+
      '<p>Prazo '+day(record.prazo)+' · '+e(record.status)+'</p>'+lineTable(data,record.itensOs || O.saleFromOrder(data,record))+
      (type==="Via do laboratório"?'<p>'+e([record.material,record.tratamento,record.servico,record.fixacao].filter(Boolean).join(" · "))+'</p>':
        '<p>Total '+real(record.valor || 0)+'</p>')+'</section>';
  }

  function updateDialogReference(dialog,record) {
    const origin = document.querySelector(".tn-main [data-ot-page]");
    const key = dialog.dataset.inline;
    if(!origin) return;
    const controls = [...origin.querySelectorAll("select")].filter(select=>key==="receitas"?select.name==="receita":
      select.name==="produto" || select.name.endsWith("-produto"));
    for(const select of controls) {
      if (!Array.from(select.options).some(option=>option.value===record.id))
        select.add(new Option(record.nome,record.id));
    }
    if(controls[0]) controls[0].value=record.id;
    dialog.close();
    O.sync(origin);
  }

  async function cropPhoto(source,region) {
    const [left,top,width,height] = ["esquerda","topo","largura","altura"].map(key=>Number(region.get(key)));
    O.domain.hold(left>=0 && top>=0 && width>0 && height>0 && left+width<=100 && top+height<=100,"O recorte precisa ficar dentro da imagem.");
    const image=await createImageBitmap(source);
    try {
      const sw=Math.max(1,Math.round(image.width*width/100)), sh=Math.max(1,Math.round(image.height*height/100));
      const scale=Math.min(1,1600/Math.max(sw,sh));
      const canvas=document.createElement("canvas");
      canvas.width=Math.max(1,Math.round(sw*scale));
      canvas.height=Math.max(1,Math.round(sh*scale));
      canvas.getContext("2d").drawImage(image,Math.min(image.width-sw,Math.round(image.width*left/100)),
        Math.min(image.height-sh,Math.round(image.height*top/100)),sw,sh,0,0,canvas.width,canvas.height);
      const blob=await new Promise(resolve=>canvas.toBlob(resolve,"image/webp",0.9));
      O.domain.hold(blob && blob.size<=3_000_000,"Use um recorte de imagem de até 3 MB.");
      return blob;
    } finally {image.close();}
  }

  const coverageSubmits = new Set(["ot-abrir-referencia","ot-os-lote","ot-receita-rapida","ot-produto-rapido","ot-importar-pos",
    "ot-zerar-estoque","ot-transferir-caixa","ot-recortar-foto"]);
  async function submitCoverage(action,form,current,ctx,services) {
    if (await O.submitMobile(action,form,current,ctx,services)) return true;
    if(!coverageSubmits.has(action)) return false;
    const values = new FormData(form);
    if(action==="ot-abrir-referencia") {
      requireWrite(current,ctx,"produtos");
      const sku = String(values.get("sku") || "").trim();
      const old = sku && (current.data.produtos || []).find(row=>U.normalize(row.sku)===U.normalize(sku));
      services.go(old?route("produtos/detalhe/"+old.id):route("produtos/novo",new URLSearchParams({sku})));
    }
    if(action==="ot-os-lote") {
      requireWrite(current,ctx,"ordens-servico");
      const ids=values.getAll("selecionar"), rows=ids.map(id=>getRow(current,ctx,"ordens-servico",id));
      O.domain.hold(rows.length && rows.every(row=>row?.status==="Pronta"),"Selecione ordens prontas da loja.");
      if(values.get("operacao")==="Imprimir") printed(services,form.querySelector("button[type=submit]"),"Ordens selecionadas",rows.map(row=>osContent(current.data,row)).join(""));
      else {
        await services.mutate(store=>ids.forEach(id=>O.act(store,"ordens-servico",id,"entregar-os",{meio:values.get("meio")},ctx)));
        services.notify(ids.length+" ordens com retirada registrada.");
      }
    }
    if(action==="ot-receita-rapida" || action==="ot-produto-rapido") {
      const dialog=form.closest("dialog");
      const path=action==="ot-receita-rapida"?"receitas":"produtos";
      requireWrite(current,ctx,path);
      const data = U.formValues(form,O.pages[path].fields);
      let record;
      await services.mutate(store=>{record=O.create(store,path,data,ctx);});
      updateDialogReference(dialog,record);
    }
    if(action==="ot-importar-pos") {
      requireWrite(current,ctx,"pos-venda");
      const days={de:values.get("de"),ate:values.get("ate")};
      O.domain.hold(!days.de || !days.ate || days.de<=days.ate,"O fim do período precisa vir depois do início.");
      let count=0;
      await services.mutate(store=>{
        for(const sale of O.scoped("vendas",store,ctx.unit).filter(row=>row.status==="Confirmada" && scopeDate(row.data,days)))
          if(O.postSale(store,sale,ctx)) count++;
      });
      services.notify(count+" acompanhamentos criados.");
    }
    if(action==="ot-zerar-estoque") {
      requireWrite(current,ctx,"inventarios");
      const ids=values.getAll("selecionar");
      const data=ids.map(id=>getRow(current,ctx,"estoque",id));
      O.domain.hold(values.get("confirmacao")==="ZERAR" && values.get("motivo")?.trim(),"Informe o motivo e digite ZERAR para confirmar.");
      O.domain.hold(ids.length && data.every(row=>row && row.fisico>0 && row.reservado===0),"Selecione posições com saldo positivo e sem reservas.");
      let record;
      await services.mutate(store=>{
        for(const row of data) {
          const latest=O.domain.byStock(store,ctx.unit,row.produto);
          O.domain.hold(latest?.fisico===row.fisico && latest.reservado===0,"O saldo mudou. Abra a seleção de estoque novamente.");
        }
        record=O.create(store,"inventarios",{nome:"Zeragem de estoque",motivo:values.get("motivo"),lote:true,
          itensContagem:data.map(row=>({produto:row.produto,quantidade:0}))},ctx);
        record.zeragem=true;
        O.act(store,"inventarios",record.id,"conferir-lote",{},ctx);
        O.act(store,"inventarios",record.id,"aplicar-lote",{},ctx);
      });
      form.closest("dialog").close();
      services.go(route("inventarios/detalhe/"+record.id));
    }
    if(action==="ot-transferir-caixa") {
      requireWrite(current,ctx,"sessoes-caixa");
      requireWrite(current,ctx,"caixa");
      await services.mutate(store=>O.transferCash(store,current.parts[2],{
        sessaoOutra:values.get("sessaoOutra"),sentido:values.get("sentido"),valor:Number(values.get("valor")),historico:values.get("historico")?.trim(),
      },ctx));
      form.closest("dialog").close();
      services.notify("Transferência registrada nos dois caixas.");
    }
    if(action==="ot-recortar-foto") {
      requireWrite(current,ctx,"produtos");
      const product=getRow(current,ctx,"produtos",current.parts[2]);
      const index=Number(form.closest("dialog").dataset.photoIndex), original=product?.fotos?.[index]?.arquivo;
      O.domain.hold(original?.blob,"A imagem da galeria mudou. Abra o recorte novamente.");
      const blob=await cropPhoto(original.blob,values);
      await services.mutate(store=>{
        const record=O.domain.from(store,"produtos",product.id,ctx.unit);
        const photo=record.fotos?.[index];
        O.domain.hold((record.revisao || 0)===(product.revisao || 0) && photo?.arquivo?.name===original.name &&
          photo.arquivo.blob.size===original.blob.size,"A galeria foi alterada em outra aba. Atualize o produto.");
        photo.arquivo={...original,name:original.name.replace(/\.[^.]+$/,"")+"-recorte."+(blob.type==="image/webp"?"webp":"png"),blob};
        record.revisao=(record.revisao || 0)+1;
        O.domain.log(store,"produtos",record,"Imagem recortada",ctx);
      });
      form.closest("dialog").close();
      services.notify("Recorte salvo na galeria.");
    }
    return true;
  }

  const coverageClicks = new Set([
    "ot-incluir-linha","ot-remover-linha","ot-produto-inline","ot-receita-inline","ot-exportar-produtos","ot-exportar-receitas",
    "ot-exportar-relatorio","ot-imprimir-tabela","ot-imprimir-vias","ot-imprimir-etiquetas","ot-termo-garantia","ot-declaracao",
    "ot-baixar-remessa","ot-importar-pos","ot-ver-foto","ot-prever-campanha","ot-csv-historico","ot-qr-captura",
    "ot-zerar-estoque","ot-transferir-caixa","ot-recortar-foto",
  ]);
  async function actCoverageUI(action,node,current,ctx,services) {
    if(action==="ot-ler-arquivo" && current.parts[0]==="compras") {
      const form=node.closest("form");
      const box=form.querySelector('[data-grid="itensCompra"]');
      if (!box) return false;
      try {
        const preview=await O.examine("compras",form,current.data);
        if(preview.rows.length===1) return false;
        const matches=preview.rows.map(row=>({row,product:(current.data.produtos || []).find(item=>item.sku===row.sku || row.barra && item.barra===row.barra)}));
        O.domain.hold(matches.every(item=>item.product),"Cadastre os SKUs do XML antes de importar os itens.");
        const container = box.querySelector("[data-grid-rows]");
        O.domain.hold(matches.length<=100,"Use um XML com até 100 linhas neste protótipo.");
        const grid = O.grids.compras[0];
        const records=path=>O.scoped(path,current.data,ctx.unit);
        container.innerHTML=matches.map(({row,product},index)=>editor(grid,"xml"+index,{produto:product.id,quantidade:row.quantidade,fator:1,custo:row.custo},{records})).join("");
        form.elements.documento.value=preview.documento;
        box.open=true;
        syncCoverage(form);
        services.showDialog("Itens do XML",'<div class="tn-dialog-content"><p>'+matches.length+' linhas incluídas. Confira custo e quantidade antes de salvar.</p></div>',node);
      } catch(error) {U.formError(form,error.message);}
      return true;
    }
    if(!coverageClicks.has(action)) return false;
    const [path,,id]=current.parts;
    const record=getRow(current,ctx,path,id);
    const records=key=>O.scoped(key,current.data,ctx.unit);
    if(action==="ot-zerar-estoque") {
      requireWrite(current,ctx,"inventarios");
      const list=records("estoque").filter(row=>row.fisico>0 && row.reservado===0 && matchesCoverage("estoque",row,current.query,current.data) &&
        (!current.query.get("q") || searchCoverage("estoque",row,current.query,current.data)));
      O.domain.hold(list.length,"O recorte não tem posições com saldo positivo e sem reservas.");
      dialogForm(services,node,"Zerar estoque selecionado","ot-zerar-estoque",[
        f("selecionar","Produtos com saldo livre","multiple",{values:list.map(row=>[row.id,row.nome+" · saldo "+row.fisico]),required:true}),
        req("motivo","Motivo da zeragem"),req("confirmacao","Digite ZERAR para confirmar","text",{pattern:"ZERAR"}),
      ],{},records,"Confirmar zeragem");
    }
    if(action==="ot-transferir-caixa") {
      requireWrite(current,ctx,"sessoes-caixa");
      const list=(current.data["sessoes-caixa"] || []).filter(row=>row.id!==id && row.status==="Aberta");
      O.domain.hold(list.length,"Abra outra sessão de caixa nesta empresa antes de transferir.");
      dialogForm(services,node,"Transferência entre caixas","ot-transferir-caixa",[
        select("sentido","Operação neste caixa",["Sangria","Suprimento"],true),
        select("sessaoOutra","Outro caixa",list.map(row=>[row.id,unitName(row.loja)+" · "+row.nome]),true),
        val("valor","Valor em dinheiro",true),req("historico","Histórico"),
      ],{},records,"Transferir");
    }
    if(action==="ot-incluir-linha" || action==="ot-remover-linha") {
      const group=node.closest("[data-grid]");
      const form=node.closest("form");
      if(action==="ot-remover-linha") node.closest("[data-grid-row]").remove();
      else {
        const grid=O.grids[path].find(item=>item.id===group.dataset.grid);
        if(group.querySelectorAll("[data-grid-row]").length>=(grid.limit || 100)) {U.formError(form,"Limite de linhas atingido.");return true;}
        const index = D.newRecord({}, "Ativo").id.slice(0,12);
        group.querySelector("[data-grid-rows]").insertAdjacentHTML("beforeend",group.querySelector("template").innerHTML.replaceAll("__row__",index));
        group.querySelector("[data-grid-rows]").lastElementChild.querySelector("input,select,textarea")?.focus();
      }
      O.sync(form);
    }
    if(action==="ot-produto-inline" || action==="ot-receita-inline") {
      const kind=action==="ot-produto-inline"?"produtos":"receitas";
      requireWrite(current,ctx,kind);
      const detail=node.closest("form");
      if(kind==="receitas") O.domain.hold(detail.elements.cliente.value,"Selecione o cliente da ordem de serviço.");
      const fields=kind==="produtos"?O.pages.produtos.fields.filter(field=>["nome","sku","tipo","valor","barra"].includes(field.id)):
        O.pages.receitas.fields.filter(field=>["nome","cliente","medico","validade","data"].includes(field.id) || field.celula);
      const dialog=dialogForm(services,node,kind==="produtos"?"Novo item do catálogo":"Nova receita da ordem",
        kind==="produtos"?"ot-produto-rapido":"ot-receita-rapida",fields,{cliente:detail.elements.cliente?.value,data:D.hoje(),tipo:"Serviço"},records);
      dialog.dataset.inline=kind;
    }
    if(action==="ot-exportar-produtos") {
      const products=records("produtos").filter(row=>matchesCoverage("produtos",row,current.query,current.data) &&
        (!current.query.get("q") || searchCoverage("produtos",row,current.query,current.data)));
      if(node.dataset.modo==="estoque") await exportFile("oticas-precos-e-estoque.csv",["SKU","Produto","Loja","Preço","Custo","Físico","Reservado","Disponível"],
        records("estoque").filter(row=>products.some(item=>item.id===row.produto)).map(row=>[
          D.find(current.data,"produtos",row.produto)?.sku,row.nome,unitName(row.loja),row.valor,row.custo,row.fisico,row.reservado,row.disponivel,
        ]),"Preços e estoque",services,ctx);
      else {
        const fields=O.pages.produtos.fields.filter(field=>field.type!=="file" &&
          (node.dataset.modo!=="fichas" || ["nome","sku","barra","tipo","modelo","descricao","cor","material"].includes(field.id)));
        await exportFile("oticas-"+node.dataset.modo+".csv",fields.map(field=>field.label),products.map(row=>fields.map(field=>
          field.source?nameOf(current.data,field.source,row[field.id]):row[field.id])),node.dataset.modo,services,ctx);
      }
    }
    if(action==="ot-exportar-receitas") {
      O.domain.hold(O.pages.receitas.roles.includes(ctx.role) && O.permissions(current.data,current.session,"receitas","visualizar"),"O perfil não pode exportar receitas.");
      const fields=O.pages.receitas.fields.filter(field=>field.celula || ["nome","cliente","data","validade"].includes(field.id));
      await exportFile("oticas-receitas.csv",fields.map(field=>field.celula?field.celula+" · "+field.label:field.label),
        records("receitas").map(row=>fields.map(field=>field.source?nameOf(current.data,field.source,row[field.id]):row[field.id])),
        "Receitas",services,ctx);
    }
    if(["ot-exportar-relatorio","ot-imprimir-tabela","ot-imprimir-etiquetas","ot-csv-historico"].includes(action)) {
      const table=tableContent(node);
      O.domain.hold(table,"A tabela ainda não está disponível.");
      const name=O.pages[path]?.name || "Relatório";
      if(action==="ot-exportar-relatorio" || action==="ot-csv-historico")
        await exportFile("oticas-"+slug(name)+".csv",table.headers,table.rows,name,services,ctx);
      else if(action==="ot-imprimir-etiquetas") {
        const copies = table.rows.reduce((sum,row)=>sum+Number(row[3] || 0),0);
        O.domain.hold(positiveCopies(copies),"Selecione de 1 a 500 etiquetas.");
        const dimension = {"40 × 25 mm":"ot-label-40","50 × 30 mm":"ot-label-50","60 × 40 mm":"ot-label-60"}[current.query.get("modelo")] || "ot-label-40";
        printed(services,node,"Etiquetas de produtos",'<div class="ot-label-sheet '+dimension+'">'+table.rows.flatMap(row=>
          Array.from({length:Number(row[3] || 0)},()=>'<article><strong>'+e(row[1])+'</strong><small>'+e(row[0])+'</small>'+barcode(row[2])+'</article>')).join("")+'</div>');
      } else printed(services,node,name,dataTable(table.headers,table.rows.map(row=>row.map(e)),name));
    }
    if(action==="ot-imprimir-vias") {
      const type=D.find(current.data,"tipos-os",record.tipoOs);
      const versions=[["viaLoja","Via da ótica"],["viaCliente","Via do cliente"],["viaLaboratorio","Via do laboratório"]];
      printed(services,node,"Vias da ordem de serviço",versions.flatMap(([key,label])=>Array.from({length:Math.min(20,Number(type?.[key] ?? 1))},
        ()=>osContent(current.data,record,label))).join(""));
    }
    if(action==="ot-termo-garantia" || action==="ot-declaracao") {
      const config=O.shopSettings(current.data,ctx.unit);
      const customer = action==="ot-declaracao"?record:D.find(current.data,"clientes",record.cliente);
      const terms = action==="ot-declaracao"?config?.declaracao:config?.garantia;
      const title = action==="ot-declaracao"?"Declaração de dívida demonstrativa":"Termo de garantia demonstrativo";
      const detail = action==="ot-declaracao"?'Em aberto: '+real(O.credit(current.data,customer,ctx.unit).emAberto):
        'Venda '+record.nome+' · Validade '+day(O.paymentDate(record.data,config?.garantiaDias || 90,1,"Dias"));
      printed(services,node,title,'<p>'+e(customer?.nome)+'</p><p>'+e(detail)+'</p><p class="ot-document-copy">'+e(terms || "Documento de demonstração da loja.")+'</p>');
    }
    if(action==="ot-baixar-remessa") await exportFile("remessa-demonstrativa.csv",["identificador","valor"],record.titulos.map(row=>[row.nossoNumero,row.valor]),"Remessa bancária",services,ctx);
    if(action==="ot-importar-pos") dialogForm(services,node,"Gerar pós-venda de vendas do período","ot-importar-pos",
      [date("de","De",true),date("ate","Até",true)],{de:D.hoje().slice(0,7)+"-01",ate:D.hoje()},records,"Gerar acompanhamentos");
    if(action==="ot-ver-foto" || action==="ot-recortar-foto") {
      const product = node.dataset.produtoId?getRow(current,ctx,"produtos",node.dataset.produtoId):record;
      const photo = node.dataset.foto?product.fotos[Number(node.dataset.foto)]?.arquivo:product?.fotoCaptura || product?.fotos?.[0]?.arquivo || product?.arquivo;
      O.domain.hold(photo?.blob?.type?.startsWith("image/"),"O arquivo não está disponível como imagem.");
      if(action==="ot-recortar-foto") requireWrite(current,ctx,"produtos");
      const url = URL.createObjectURL(photo.blob);
      const image='<img class="ot-photo-preview" alt="'+e(photo.name)+'" src="'+e(url)+'">';
      const controls=action==="ot-recortar-foto"?U.form("ot-recortar-foto",[
        {...number("esquerda","Início horizontal (%)",true,0,1),max:100},{...number("topo","Início vertical (%)",true,0,1),max:100},
        {...number("largura","Largura (%)",true,1,1),max:100},{...number("altura","Altura (%)",true,1,1),max:100},
      ],{esquerda:0,topo:0,largura:100,altura:100},{},"Salvar recorte"):
        '<div class="tn-actions">'+button("ot-print-confirm","Imprimir imagem")+'</div>';
      const dialog=services.showDialog(photo.name,'<div class="tn-dialog-content ot-print">'+image+controls+'</div>',node,"ot-print-dialog");
      dialog.dataset.photoIndex=node.dataset.foto || "0";
      dialog.addEventListener("close",()=>URL.revokeObjectURL(url),{once:true});
    }
    if(action==="ot-prever-campanha") {
      const values = U.formValues(node.closest("form"),O.pages.campanhas.fields);
      const audience = O.campaignAudience(current.data,values,ctx);
      services.showDialog("Previsão de público",'<div class="tn-dialog-content"><p>'+audience.length+
        ' clientes com consentimento para SMS.</p>'+dataTable(["Cliente","Cidade"],audience.map(row=>[e(row.nome),e(row.cidade || "—")]))+'</div>',node);
    }
    if(action==="ot-qr-captura") {
      requireWrite(current,ctx,"capturas");
      O.importMobile(record,node,services);
    }
    return true;
  }

  const positiveCopies = value=>Number.isInteger(value) && value>0 && value<=500;
  function barcode(value) {
    const digits = {0:"0001101",1:"0011001",2:"0010011",3:"0111101",4:"0100011",5:"0110001",6:"0101111",7:"0111011",8:"0110111",9:"0001011"};
    const parity=["LLLLLL","LLGLGG","LLGGLG","LLGGGL","LGLLGG","LGGLLG","LGGGLL","LGLGLG","LGLGGL","LGGLGL"];
    const code=String(value || "");
    const check = [...code].slice(0,12).reduce((sum,d,index)=>sum+Number(d)*(index%2?3:1),0);
    if(!/^\d{13}$/.test(code) || (10-check%10)%10!==Number(code.at(-1))) return '<small>'+e(code)+'</small>';
    const invert = input => input.replace(/[01]/g,c=>c==="0"?"1":"0");
    const left = [...code.slice(1,7)].map((d,index)=>parity[Number(code[0])][index]==="L"?digits[d]:invert(digits[d]).split("").reverse().join("")).join("");
    const right = [...code.slice(7)].map(d=>invert(digits[d])).join("");
    const pattern = "101"+left+"01010"+right+"101";
    return '<div class="ot-barcode" aria-label="EAN '+e(code)+'">'+[...pattern].map(bit=>'<span class="ot-bit-'+bit+'"></span>').join("")+'</div><small>'+e(code)+'</small>';
  }

  O.reportRoutes && Object.keys(O.reportRoutes).forEach(path=>O.special.add(path));
  Object.assign(O,{formTools,readGrids,previewLines,syncCoverage,listFilters,matchesCoverage,searchCoverage,listTools,detailTabs,
    detailCoverage,renderCoverage,dashboardCoverage,preparePdv,pdvFields,cartFields,cartControls,cartTotal,submitCoverage,actCoverageUI});
})();
