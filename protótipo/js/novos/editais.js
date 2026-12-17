"use strict";

(() => {
  const {escape:e,normalize,route,link,button,title,panel,empty,badge,selectOptions,dataTable,download,csv,xlsx} = window.TonniUI;
  const date = window.TonniDados.hoje();
  const nomes = ["Equipamentos de informática","Serviços de manutenção predial","Aquisição de material de escritório","Solução de videoconferência"];
  const locais = [
    ["Municipal","SP","Campinas","Prefeitura de Campinas (demonstração)","100001","PNCP"],
    ["Estadual","PR","Curitiba","Secretaria Estadual (demonstração)","200002","Portal de Compras Públicas"],
    ["Federal","DF","Brasília","Instituto Federal (demonstração)","300003","Compras.gov.br"],
  ];
  const tipos = {editais:"Edital",atas:"Ata",contratos:"Contrato",sessoes:"Sessão pública"};
  const fixtures = Object.fromEntries(Object.entries(tipos).map(([key,tipo]) => [key,
    locais.flatMap(([esfera,uf,municipio,orgao,uasg,fonte],index) => nomes.map((nome,item) => ({
      id:key+"-"+index+"-"+item, numero:String((index+1)*100+item+1), ano:date.slice(0,4), data:date,
      nome, esfera, uf, municipio, orgao, uasg, fonte, tipo,
      status:["Recebendo propostas","Em julgamento","Encerrado","Encerrado"][item],
      modalidade:["Pregão eletrônico","Concorrência","Dispensa","Pregão eletrônico"][item],
      julgamento:item%2?"Maior desconto":"Menor preço", modo:item%2?"Aberto e fechado":"Aberto",
      emenda:item===2?"Sim":"Não", fornecedora:item>=2?"Fornecedor Modelo":"", sigilo:item===3?"Sim":"Não",
      nota:item===0?"Obrigatória":"Não informada", unidade:"Unidade "+esfera, descricao:"Amostra de "+nome.toLowerCase(),
      valor:32000+index*12000+item*15500, indisponivel:index===0 && item===3,
    }))),
  ]));
  const filterFields = [
    ["palavra","Palavra-chave"], ["esfera","Esfera",["Municipal","Estadual","Federal","Distrital","Não se aplica"]],
    ["situacao","Situação",["Recebendo propostas","Em julgamento","Encerrado"]],
    ["modalidade","Modalidade",["Pregão eletrônico","Concorrência","Dispensa"]],
    ["uf","UF",Array.from(new Set(locais.map(item=>item[1])))],
    ["municipio","Município"], ["orgao","Órgão"], ["unidade","Unidade ou UASG"],
    ["numero","Número"], ["ano","Ano"], ["fonte","Fonte",locais.map(item=>item[5])],
    ["julgamento","Julgamento",["Menor preço","Maior desconto"]],["modo","Modo de disputa",["Aberto","Aberto e fechado"]],
    ["instrumento","Instrumento",Object.values(tipos)],["descricao","Descrição ou item"],
    ["emenda","Emenda parlamentar",["Sim","Não"]],["fornecedora","Fornecedor ou arrematante"],
    ["sigilo","Item sigiloso",["Sim","Não"]],["nota","Nota Fiscal Eletrônica",["Obrigatória","Não informada"]],
    ["de","Publicação a partir de",null,"date"],["ate","Publicação até",null,"date"],
  ];
  const headers = ["Número","Objeto","Esfera","Órgão","Modalidade","Situação","Publicação","Fonte"];
  const row = item => [item.numero+"/"+item.ano,item.nome,item.esfera,item.orgao,item.modalidade,item.status,item.data,item.fonte];

  function filtered(key, query) {
    const equal = {esfera:"esfera",situacao:"status",modalidade:"modalidade",uf:"uf",fonte:"fonte",julgamento:"julgamento",modo:"modo",
      instrumento:"tipo",emenda:"emenda",sigilo:"sigilo",nota:"nota"};
    const matches = (candidate,value) => normalize(candidate).includes(normalize(value));
    const values = Object.fromEntries(query);
    const results = fixtures[key].filter(item => {
      if (Object.entries(equal).some(([name,property])=>values[name] && values[name]!==item[property])) return false;
      return (!values.palavra || matches([item.nome,item.orgao,item.numero,item.tipo].join(" "),values.palavra)) &&
        (!values.municipio || matches(item.municipio,values.municipio)) &&
        (!values.orgao || matches(item.orgao,values.orgao)) &&
        (!values.unidade || matches(item.uasg+" "+item.unidade,values.unidade)) &&
        (!values.descricao || matches(item.descricao,values.descricao)) &&
        (!values.fornecedora || matches(item.fornecedora,values.fornecedora)) &&
        (!values.numero || matches(item.numero,values.numero)) &&
        (!values.ano || item.ano===values.ano) &&
        (!values.de || item.data>=values.de) && (!values.ate || item.data<=values.ate);
    });
    if (values.ordem==="objeto") results.sort((a,b)=>a.nome.localeCompare(b.nome,"pt-BR"));
    if (values.ordem==="numero") results.sort((a,b)=>Number(a.numero)-Number(b.numero));
    if (!values.ordem) results.sort((a,b)=>b.data.localeCompare(a.data) || Number(b.numero)-Number(a.numero));
    return results;
  }

  function renderList(page, query, name) {
    const results = filtered(page,query);
    const current = Math.max(1,Math.min(Math.ceil(results.length/6),Number(query.get("p")) || 1));
    const changePage = next => { const params=new URLSearchParams(query); params.set("p",next); return route(page,params); };
    const fields = filterFields.map(([id,label,options,type]) => '<label class="tn-field"><span>'+label+'</span>'+
      (options?'<select name="'+id+'">'+selectOptions(options,query.get(id),"Todos")+'</select>':
        '<input type="'+(type || (id==="palavra"?"search":"text"))+'" name="'+id+'" value="'+e(query.get(id))+'"'+(id==="palavra"?' maxlength="128" placeholder="Ex.: equipamentos"':"")+'>')+'</label>');
    const extra = filterFields.slice(3).some(([id])=>query.has(id));
    const form = '<form class="tn-filter" data-form="editais-filtro"><div class="tn-form-grid">'+fields.slice(0,3).join("")+'</div>'+
      '<details class="tn-expand"'+(extra?' open':"")+'><summary>Filtros avançados</summary><div class="tn-form-grid">'+fields.slice(3).join("")+'</div></details>'+
      '<p class="tn-form-error" role="alert" hidden></p>'+
      '<div class="tn-form-footer"><label class="tn-field"><span>Ordenar por</span><select name="ordem">'+
      selectOptions([["","Publicação recente"],["objeto","Objeto"],["numero","Número"]],query.get("ordem"))+'</select></label>'+
      link(route(page),"Limpar","button secondary")+'<button class="button primary">Buscar</button></div></form>';
    const records = results.slice((current-1)*6,current*6).map(item=>[
      link(route(page+"/detalhe/"+item.id,query),item.numero+"/"+item.ano,"tn-cell-link"),e(item.nome),
      e(item.esfera),e(item.orgao),e(item.modalidade),badge(item.status),e(item.data),e(item.fonte),
    ]);
    const exports = results.length ? button("ed-csv","CSV")+button("ed-xlsx","Excel")+button("ed-print","Imprimir") : "";
    const pagination = '<div class="tn-actions">'+(current>1?link(changePage(current-1),"Anterior","button secondary"):"")+
      (current*6<results.length?link(changePage(current+1),"Próxima","button secondary"):"")+'</div>';
    return title(name,"Consulte publicações de exemplo por esfera, órgão ou palavra-chave.")+panel(form)+
      panel('<div class="tn-table-head"><strong>'+results.length+' '+(results.length===1?"resultado":"resultados")+'</strong><div class="tn-actions">'+exports+'</div></div>'+
      dataTable(headers,records,name)+'<footer class="tn-list-footer">Página '+current+pagination+'</footer>');
  }

  function renderDetail(page, id, query) {
    const item = fixtures[page].find(row=>row.id===id);
    const clean = new URLSearchParams(query);
    clean.delete("retentativa");
    clean.delete("aba");
    const voltar = link(route(page,clean),"Voltar à lista","button secondary");
    if (!item) return title("Registro indisponível","",voltar)+panel(empty("Registro indisponível","O identificador não consta da base de demonstração."));
    if (item.indisponivel && !query.has("retentativa")) {
      const retry = new URLSearchParams(query);
      retry.set("retentativa","1");
      return title(item.nome,"",voltar)+panel(empty("Detalhe temporariamente indisponível","Simulação de indisponibilidade na origem.",
        link(route(page+"/detalhe/"+id,retry),"Tentar novamente","button primary")));
    }
    const tab = query.get("aba") || "identificacao";
    const tabs = [["identificacao","Identificação"],["itens","Itens"],["documentos","Documentos"],["andamento","Andamento"]];
    const tabLinks = tabs.map(([key,name]) => {
      const params = new URLSearchParams(query);
      params.set("aba",key);
      return link(route(page+"/detalhe/"+id,params),name,"tn-tab"+(key===tab?" active":""),
        key===tab?'aria-current="page"':"");
    }).join("");
    const details = {
      identificacao:dataTable(["Campo","Valor"],
        [["Número",item.numero+"/"+item.ano],["Órgão",item.orgao],["UASG",item.uasg],["Fonte",item.fonte],
        ["Esfera",item.esfera],["Local",item.municipio+" · "+item.uf],["Modalidade",item.modalidade],["Julgamento",item.julgamento],
        ["Modo",item.modo],["Publicação",item.data],["Valor estimado",window.TonniDados.moeda.format(item.valor)]].map(row=>row.map(e))),
      itens:dataTable(["Item","Descrição","Quantidade","Unidade"],[["1",e(item.nome),"1","Lote"]]),
      documentos:dataTable(["Documento","Tipo","Ação"],[["Instrumento de exemplo","TXT",button("ed-open","Abrir")+button("ed-file","Baixar")]]),
      andamento:dataTable(["Data","Situação","Observação"],[[e(item.data),badge(item.status),"Movimentação de demonstração"]]),
    };
    return title(item.nome,item.tipo+" "+item.numero+"/"+item.ano+" · "+item.esfera,voltar)+
      panel('<nav class="tn-tabs" aria-label="Detalhes do processo">'+tabLinks+'</nav>'+(details[tab] || details.identificacao));
  }

  function exportData(kind, page, query) {
    const results = filtered(page,query);
    if (kind==="ed-csv") download(page+".csv",csv(headers,results.map(row)),"text/csv;charset=utf-8");
    if (kind==="ed-xlsx") download(page+".xlsx",xlsx([headers,...results.map(row)]),
      "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    if (kind==="ed-print") {
      const printable = document.createElement("section");
      printable.className = "tn-print-sheet";
      printable.innerHTML = "<h1>"+e(tipos[page])+"</h1>"+dataTable(headers,results.map(item=>row(item).map(e)));
      document.body.append(printable);
      window.print();
      printable.remove();
    }
  }

  function fileText(page,id) {
    const item = fixtures[page].find(row=>row.id===id);
    return item ? ["Instrumento de demonstração Tonni",item.tipo+" "+item.numero+"/"+item.ano,item.nome,item.orgao,item.esfera].join("\n") : "";
  }

  window.TonniEditais = {renderList,renderDetail,exportData,fileText};
})();
