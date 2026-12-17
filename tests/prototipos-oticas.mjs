import assert from "node:assert/strict";

export async function auditOticas(browser) {
  const {action,assertDelete,assertEdit,call,click,clickText,domainAction,expression,hash,nav,role,save,screenshot,submit,text,until} = browser;
  const form = kind => "!!document.querySelector('[data-form="+kind+"]')";
  const read = scope => expression("TonniDados.read('oticas','horizonte','oticas/horizonte/empresa').then(data=>"+scope+")");
  const currentId = async () => (await expression("location.hash")).split("?")[0].split("/").at(-1);
  const balance = () => read("data.estoque.find(row=>row.loja==='matriz' && row.produto==='produto-aurora')");
  await nav("oticas/index.html#/entrar",form("contexto"));
  await until("document.querySelector('.ot-entry-photo img')?.naturalWidth>0","Fotografia local de Óticas");
  await screenshot("oticas-entrada");
  await submit('[data-form="contexto"]',{nome:"Equipe de teste"});
  await until("!!document.querySelector('.ot-kpis')","Painel de Óticas");
  await screenshot("oticas-painel");
  await hash("clientes/novo",form("novo"));
  await save({nome:"Cliente QA Ótica"});
  const disposable = await currentId();
  await assertEdit({nome:"Cliente QA Revisado",cidade:"Campinas"},"Cliente QA Revisado");
  await call("Page.reload");
  await until("document.querySelector('.tn-heading h1')?.textContent==='Cliente QA Revisado'","Persistência do cliente");
  await assertDelete();
  assert.equal(await read("data.clientes.some(row=>row.id==="+JSON.stringify(disposable)+")"),false);
  await hash("clientes/detalhe/cliente-helena", "!!document.querySelector('.ot-tabs')");
  assert.ok(await expression("[...document.querySelectorAll('button:disabled')].some(button=>button.textContent==='Excluir')"));
  await role("Consulta");
  assert.equal(await expression("!!document.querySelector('a[href*=\"/editar/\"]')"),false);
  await role("Administrador");

  await hash("receitas/novo",form("novo"));
  await action("ot-medicao");
  await until("!!document.querySelector('[data-ot-apply]')","Prévia de medidas ópticas");
  await click("[data-ot-apply]");
  assert.equal(await expression("document.querySelector('#tn-od_longe_dnp').value"),"31");
  await hash("orcamentos/novo",form("novo"));
  await click('[data-ot-quote-options] [data-tipo=Multifocal]');
  assert.equal(await expression("document.querySelector('#tn-tipo').value"),"Multifocal");

  await hash("ordens-servico/novo",form("novo"));
  const order = {nome:"OS QA · Armação Aurora",cliente:"cliente-helena",receita:"receita-helena",produto:"produto-aurora",
    quantidade:2,aro:54,ponte:18,diagonal:40,valor:240};
  await submit('[data-form="novo"]',order);
  await until("document.querySelector('.tn-form-error:not([hidden])')?.textContent.includes('maior diagonal')","Validação de aro e diagonal");
  await save({diagonal:58});
  const orderID = await currentId();
  await domainAction("reservar");
  assert.deepEqual(((x)=>[x.fisico,x.reservado,x.disponivel])(await balance()),[5,2,3]);
  await domainAction("laboratorio",{laboratorio:"laboratorio-demo",resultado:"Sucesso"});
  await domainAction("receber-lab");
  await domainAction("conferir-par",{resultado:"Refação"});
  await domainAction("laboratorio",{laboratorio:"laboratorio-demo",resultado:"Sucesso"});
  await domainAction("receber-lab");
  await domainAction("conferir-par",{resultado:"Aprovado"});
  await clickText("Criar venda");
  await until(form("ot-venda"),"PDV com ordem vinculada");
  await submit('[data-form="ot-venda"]',{meio:"Crediário",parcelas:2});
  await until("document.querySelector('.tn-notice')?.textContent.includes('Venda confirmada')","Venda confirmada");
  const sale = await currentId();
  assert.deepEqual(((x)=>[x.fisico,x.reservado,x.disponivel])(await balance()),[3,0,3]);
  assert.equal(await read("data['ordens-servico'].find(row=>row.id==="+JSON.stringify(orderID)+").status"),"Entregue");
  await hash("pdv?os="+orderID,form("ot-venda"));
  assert.equal(await expression("!!document.querySelector('[name=os] option[value=\""+orderID+"\"]')"),false);
  const bills = await read("data.receber.filter(row=>row.venda==="+JSON.stringify(sale)+")");
  assert.deepEqual(bills.map(row=>row.saldo),[120,120]);
  await hash("receber/detalhe/"+bills[0].id,"!!document.querySelector('.ot-tabs')");
  await domainAction("liquidar",{valor:60,meio:"Pix"});
  assert.equal(await read("data.receber.find(row=>row.id==="+JSON.stringify(bills[0].id)+").saldo"),60);

  await hash("compras/novo",form("novo"));
  await save({nome:"Compra QA",fornecedor:"fornecedor-demo",documento:"NF-QA-01",produto:"produto-aurora",quantidade:2,custo:62,conta:true});
  await domainAction("confirmar");
  assert.equal((await balance()).fisico,5);
  assert.equal(await read("data.pagar.find(row=>row.nome==='Compra · Compra QA').saldo"),124);
  await hash("transferencias/novo",form("novo"));
  await save({nome:"Transferência QA",produto:"produto-aurora",destino:"regional",quantidade:2});
  const transfer = await currentId();
  await domainAction("despachar");
  assert.equal((await balance()).fisico,3);
  await hash("entrar",form("contexto"));
  await submit('[data-form="contexto"]',{unit:"regional"});
  await until("!!document.querySelector('.ot-kpis')","Painel da unidade regional");
  await hash("transferencias/detalhe/"+transfer,"!!document.querySelector('.ot-tabs')");
  await domainAction("receber-transf",{recebido:1,motivo:"Uma peça não veio no lote de teste"});
  assert.equal(await read("data.estoque.find(row=>row.loja==='regional' && row.produto==='produto-aurora').fisico"),4);
  assert.equal((await balance()).fisico,3);
  await hash("entrar",form("contexto"));
  await submit('[data-form="contexto"]',{unit:"matriz"});
  await until("!!document.querySelector('.ot-kpis')","Retorno à matriz");
  await hash("vendas/novo",form("novo"));
  await save({nome:"Venda editável QA",cliente:"cliente-helena",produto:"produto-kit",quantidade:1,meio:"Pix"});
  const draftSale = await currentId();
  await domainAction("confirmar-venda");
  assert.equal(await read("data.vendas.find(row=>row.id==="+JSON.stringify(draftSale)+").status"),"Confirmada");
  assert.ok(await expression("[...document.querySelectorAll('button:disabled')].some(button=>button.textContent==='Editar')"));

  await auditCoverage(browser,{form,read,currentId,balance});

  await hash("pdv",form("ot-venda"));
  await expression("document.querySelector('[name=lente]').value='lente-pendente'");
  await action("ot-adicionar-lente");
  await text("Esta combinação ainda está sem preço");
  await hash("mapa",form("mapa"));
  const stats = await expression("TonniInventario.reduce((acc,system)=>{ for(const screen of system.telas) {acc[screen.id[0]]++;acc.campos+=screen.campos.length;}return acc;},{P:0,S:0,D:0,campos:0})");
  assert.deepEqual(stats,{P:34,S:472,D:162,campos:1688});
  const coverage = await expression("(async()=>{const missing=[];for(const system of TonniInventario) for(const screen of system.telas){"+
    "const hash='#/inventario/'+system.id+'/'+screen.id; if(location.hash!==hash)await new Promise(resolve=>{addEventListener('hashchange',resolve,{once:true});location.hash=hash;});"+
    "const page=document.querySelector('[data-screen-id]');if(page?.dataset.screenId!==screen.id || "+
    "(page.querySelectorAll('[data-captured-fields] .tn-form-grid label').length!==screen.campos.length)) missing.push(system.id+'/'+screen.id); }return missing;})()",45000);
  assert.deepEqual(coverage,[],"As prévias abrem e exibem todos os campos tabulados");
  await hash("acompanhar?empresa=horizonte&codigo=OT-1042","!!document.querySelector('.ot-portal')");
  await text("Saldo na retirada");
  const cadastros = await expression("Object.entries(TonniOticas.pages).filter(([path,page])=>page.create && path!=='clientes')"+
    ".map(([path,page],index)=>{const data=TonniOticas.seed('horizonte');const seed=data[path][0];"+
    "const required=Object.fromEntries(page.fields.filter(field=>field.required && !field.celula && !field.variant && field.id!=='status' && seed[field.id]!=null)"+
    ".map(field=>[field.id,seed[field.id]]));const values={...required,nome:'Cadastro QA '+index};"+
    "if(path==='produtos')values.sku='QA-OT-'+index;if(path==='agenda')values.inicio='2040-01-02T08:30';"+
    "if(path==='orcamentos')values.cliente=seed.cliente;"+
    "if(path==='receitas'||path==='exames')delete values.validade;return [path,values];})");
  for (const [path,values] of cadastros) {
    await hash(path+"/novo",form("novo"));
    await save(values);
    const id = await currentId();
    await assertEdit({nome:values.nome+" editado"},values.nome+" editado");
    await hash(path,"!!document.querySelector('.tn-table')");
    assert.equal(await expression("document.querySelector('[data-registro="+JSON.stringify(id)+"]')?.querySelectorAll('a,button').length===2"),true,path);
    await hash(path+"/detalhe/"+id,"!!document.querySelector('.ot-tabs')");
    await assertDelete();
  }
  const mappings = await expression("TonniInventarioUI.counters()");
  for (const [width,height] of [[360,800],[768,1000],[1024,900],[1440,900]]) {
    await call("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:1,mobile:false});
    for (const route of ["painel","clientes","clientes/detalhe/cliente-helena","receitas/novo","orcamentos/novo","pdv","producao","agenda","relatorios",
      "compras/novo","fluxo-financeiro","campanhas","foto-movel"]) {
      await nav("oticas/index.html#/"+route,"!!document.querySelector('.tn-main h1')");
      const actualWidth = await expression("document.documentElement.scrollWidth");
      assert.ok(actualWidth<=width,route+" em "+width+" px (largura de "+actualWidth+" px)");
    }
    if (width===360) {
      await hash("clientes/detalhe/cliente-helena","!!document.querySelector('.ot-tabs')");
      await screenshot("oticas-celular");
    }
  }
  await call("Emulation.setDeviceMetricsOverride",{width:1366,height:900,deviceScaleFactor:1,mobile:false});
  console.log("Óticas: "+(cadastros.length+1)+" cadastros com CRUD, receituário, laboratório, reserva, venda, baixa parcial, compra, transferência, portal, 668 prévias e quatro larguras. "+JSON.stringify(mappings));
}

async function auditCoverage(browser,{form,read,currentId,balance}) {
  const {action,click,domainAction,expression,hash,save,screenshot,submit,text,until} = browser;
  const id = JSON.stringify;
  async function gridFields(group,rows) {
    const selector = '[data-grid="'+group+'"]';
    if (!await expression("document.querySelector("+id(selector)+").open")) await click(selector+" summary");
    const values = {};
    for(const row of rows) {
      await click(selector+' > [data-action="ot-incluir-linha"]');
      const key = await expression("document.querySelector("+id(selector+" [data-grid-rows] > :last-child")+").dataset.gridRow");
      for(const [field,value] of Object.entries(row)) values[group+"-"+key+"-"+field] = value;
    }
    return values;
  }
  await hash("receber/novo",form("novo"));
  await save({nome:"Título avulso parcelado QA",cliente:"cliente-helena",valor:120,parcelas:2,parcelar:true,
    prazo:"2027-01-31",meio:"Crediário"});
  const primary = await currentId();
  let parts = await read("data.receber.filter(row=>row.grupoTitulo==="+id(primary)+")");
  assert.deepEqual(parts.map(row=>[row.valor,row.prazo]),[[60,"2027-01-31"],[60,"2027-02-28"]]);
  await domainAction("liquidar",{valor:30,meio:"Dinheiro",destino:"Somar à próxima parcela"});
  parts = await read("data.receber.filter(row=>row.grupoTitulo==="+id(primary)+")");
  assert.deepEqual(parts.map(row=>[row.saldo,row.status]),[[0,"Quitado"],[90,"Em aberto"]]);

  const openPart = parts[1].id;
  await hash("receber/detalhe/"+openPart,"!!document.querySelector('[data-action=dom-renegociar-titulo]')");
  await domainAction("renegociar-titulo",{parcelas:2,prazo:"2027-04-30",acrescimo:10,motivo:"Acordo QA"});
  const renegotiation = await read("data.renegociacoes.find(row=>row.origem==="+id(openPart)+")");
  assert.deepEqual(await read("data.receber.filter(row=>row.grupoTitulo==="+id(renegotiation.titulo)+").map(row=>row.saldo)"),[50,50]);
  await hash("renegociacoes/detalhe/"+renegotiation.id,"!!document.querySelector('[data-action=dom-cancelar-renegociacao]')");
  await domainAction("cancelar-renegociacao",{motivo:"Cancelamento QA"});
  assert.equal(await read("data.receber.find(row=>row.id==="+id(openPart)+").saldo"),90);
  assert.deepEqual(await read("data.receber.filter(row=>row.grupoTitulo==="+id(renegotiation.titulo)+").map(row=>row.status)"),["Cancelado","Cancelado"]);

  const before = await balance();
  await hash("compras/novo",form("novo"));
  const fields = await gridFields("itensCompra",[{produto:"produto-aurora",quantidade:3,custo:50},{produto:"produto-kit",quantidade:2,custo:10}]);
  await save({nome:"Pedido de duas linhas QA",fornecedor:"fornecedor-demo",documento:"PED-QA-02",conta:true,
    itensDeclarados:2,quantidadeDeclarada:5,totalDeclarado:170,parcelas:2,...fields});
  const order = await currentId();
  await domainAction("lancar-estoque");
  assert.equal((await balance()).fisico,before.fisico+3);
  assert.equal(await read("data.pagar.some(row=>row.referencia==="+id(order)+")"),false);
  await domainAction("lancar-financeiro");
  assert.deepEqual(await read("data.pagar.filter(row=>row.referencia==="+id(order)+").map(row=>row.valor)"),[85,85]);
  await domainAction("reverter-financeiro");
  assert.equal((await balance()).fisico,before.fisico+3);
  await domainAction("reverter-estoque");
  assert.equal((await balance()).fisico,before.fisico);

  await hash("inventarios/novo",form("novo"));
  const counts = await gridFields("itensContagem",[{produto:"produto-aurora",quantidade:before.fisico+1},{produto:"produto-kit",quantidade:7}]);
  await save({nome:"Inventário de duas linhas QA",motivo:"Contagem de aceitação",lote:true,...counts});
  await domainAction("conferir-lote");
  await text("Diferença");
  await domainAction("aplicar-lote");
  assert.equal((await balance()).fisico,before.fisico+1);

  await hash("clientes/novo",form("novo"));
  const phone = await gridFields("contatos",[{tipo:"Telefone",identificacao:"Teste",valor:"(00) 00000-0000",sms:true,principal:true}]);
  await save({nome:"Cliente SMS QA",cidade:"Cidade fictícia QA",...phone});
  const customer = await currentId();
  await hash("campanhas/novo",form("novo"));
  await save({nome:"Campanha QA",cidade:"Cidade fictícia QA",mensagem:"Mensagem de demonstração"});
  await domainAction("simular-campanha");
  assert.equal(await read("data['historico-sms'].filter(row=>row.cliente==="+id(customer)+" && row.status==='Simulado').length"),1);
  await hash("clientes/detalhe/"+customer+"?aba=historico-sms","!!document.querySelector('.ot-tabs')");
  await text("Campanha QA");

  await hash("capturas/novo?destino=clientes&alvo="+customer,form("novo"));
  await save({nome:"Captura QA"});
  const capture = await currentId();
  await action("ot-qr-captura");
  await until("document.querySelector('.ot-capture-code')?.naturalWidth>0","Código QR gerado localmente");
  const filename="foto-qa.png";
  const contents="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+Wl5cAAAAASUVORK5CYII=";
  await expression("(()=>{const transfer=new DataTransfer();const data={codigo:"+id(capture.slice(0,8).toUpperCase())+
    ",tipo:'image/png',nome:"+id(filename)+",imagem:"+id(contents)+"};transfer.items.add(new File([JSON.stringify(data)],'captura.json',{type:'application/json'}));"+
    "document.querySelector('[data-form=ot-importar-foto] input[type=file]').files=transfer.files;})()");
  await submit('[data-form="ot-importar-foto"]');
  await text("Imagem importada e vinculada");
  assert.equal(await read("data.clientes.find(row=>row.id==="+id(customer)+").fotoCaptura.name"),filename);

  await hash("fluxo-financeiro","!!document.querySelector('.tn-table')");
  await text("Entradas previstas");
  await screenshot("oticas-fluxo-financeiro");

  const position = await read("data.estoque.find(row=>row.loja==='matriz' && row.produto==='produto-kit')");
  await hash("estoque","!!document.querySelector('[data-action=ot-zerar-estoque]')");
  await action("ot-zerar-estoque");
  await submit('[data-form="ot-zerar-estoque"]',{selecionar:position.id,motivo:"Zeragem demonstrativa QA",confirmacao:"ZERAR"});
  await until("location.hash.includes('inventarios/detalhe/') && !!document.querySelector('.tn-detail-grid')","Zeragem concluída");
  assert.equal(await read("data.estoque.find(row=>row.id==="+id(position.id)+").fisico"),0);

  await hash("sessoes-caixa/novo",form("novo"));
  await save({nome:"Caixa origem QA",abertura:100});
  const source = await currentId();
  await hash("sessoes-caixa/novo",form("novo"));
  await save({nome:"Caixa destino QA",abertura:0});
  const target = await currentId();
  await action("ot-transferir-caixa");
  await submit('[data-form="ot-transferir-caixa"]',{sentido:"Suprimento",sessaoOutra:source,valor:25,historico:"Transferência QA"});
  await text("Transferência registrada nos dois caixas.");
  const entries = await read("data.caixa.filter(row=>row.historico==='Transferência QA')");
  assert.deepEqual(entries.map(row=>[row.sessao,row.tipo,row.valor]),[[source,"Saída",25],[target,"Entrada",25]]);
  await hash("caixa/detalhe/"+entries[1].id,"!!document.querySelector('.tn-detail-grid')");
  await domainAction("estornar-transferencia-caixa",{motivo:"Estorno demonstrativo QA"});
  assert.deepEqual(await read("data.caixa.filter(row=>row.historico==='Transferência QA').map(row=>row.status)"),["Cancelado","Cancelado"]);

  await hash("produtos/novo",form("novo"));
  const gallery = await gridFields("fotos",[{nome:"Foto QA"}]);
  const file = Object.keys(gallery)[0].replace(/-nome$/,"-arquivo");
  await expression("(()=>{const transfer=new DataTransfer(); const canvas=document.createElement('canvas'); canvas.width=4; canvas.height=4;"+
    "canvas.getContext('2d').fillRect(0,0,4,4); return new Promise(resolve=>canvas.toBlob(blob=>{transfer.items.add(new File([blob],'foto-grade.png',{type:'image/png'}));"+
    "document.querySelector('[data-form=novo]').elements["+id(file)+"].files=transfer.files; resolve(true);},'image/png'));})()");
  await save({nome:"Produto com galeria QA",sku:"GAL-QA",tipo:"Armação",valor:20,...gallery});
  const galleryProduct = await currentId();
  await action("ot-recortar-foto");
  await submit('[data-form="ot-recortar-foto"]',{largura:50,altura:50});
  await text("Recorte salvo na galeria.");
  assert.equal(await read("createImageBitmap(data.produtos.find(row=>row.id==="+id(galleryProduct)+").fotos[0].arquivo.blob).then(img=>img.width)"),2);
  console.log("Paridade Óticas: parcelamento, redistribuição do saldo, compra em etapas e reversão, inventário, zeragem, SMS consentido, QR, fluxo, caixa e recorte conferidos.");
}
