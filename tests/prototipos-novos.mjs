import {spawn} from "node:child_process";
import {createServer} from "node:http";
import {mkdir,mkdtemp,readFile,stat,writeFile} from "node:fs/promises";
import {tmpdir} from "node:os";
import {dirname,extname,join,resolve,sep} from "node:path";
import {fileURLToPath,pathToFileURL} from "node:url";
import assert from "node:assert/strict";
import {auditCrud,crudPages} from "./prototipos-crud.mjs";
import {auditPreviewCrud,auditPublicDetails,auditSeededPaths} from "./prototipos-previews.mjs";
import {auditOticas} from "./prototipos-oticas.mjs";

const root = resolve(dirname(fileURLToPath(import.meta.url)),"..");
const work = await mkdtemp(join(tmpdir(),"tonni-prototipo-"));
const capture = process.env.TONNI_CAPTURAS;
const browserPath = process.env.TONNI_CHROME || "C:/Program Files/Google/Chrome/Application/chrome.exe";
const types = {".html":"text/html;charset=utf-8",".js":"text/javascript;charset=utf-8",".css":"text/css;charset=utf-8",
  ".png":"image/png",".jpg":"image/jpeg",".md":"text/plain;charset=utf-8"};
const server = createServer(async (request,response) => {
  try {
    const requested = decodeURIComponent(new URL(request.url,"http://localhost").pathname);
    if (!requested.startsWith("/protótipo/") && !requested.startsWith("/Sistemas/Analises/")) {response.writeHead(404).end();return;}
    const path = resolve(root,"."+requested);
    if (path!==root && !path.startsWith(root+sep)) {response.writeHead(403).end();return;}
    const target = (await stat(path)).isDirectory() ? join(path,"index.html") : path;
    response.writeHead(200,{"Content-Type":types[extname(target)] || "application/octet-stream"}).end(await readFile(target));
  } catch {response.writeHead(404).end();}
});
await new Promise(resolve=>server.listen(0,"127.0.0.1",resolve));
const origin = "http://127.0.0.1:"+server.address().port;
const child = spawn(browserPath,["--headless=new","--disable-gpu","--disable-ipc-flooding-protection","--no-first-run","--remote-debugging-port=0",
  "--user-data-dir="+work,"about:blank"],{windowsHide:true,stdio:"ignore"});
const wait = ms=>new Promise(resolve=>setTimeout(resolve,ms));
const expected = {
  logistica:[246,989,3931,311],advocacia:[123,494,883,435],contabilidade:[140,557,1870,443],
  recarga:[50,194,364,260],editais:[28,336,279,0],videoconferencia:[31,55,344,0],
};
const expectedPreviewCrud = {
  logistica:[54,2],advocacia:[38,17],contabilidade:[17,5],recarga:[10,5],editais:[0,0],videoconferencia:[0,3],
};
let socket, requestID = 0;
const inflight = new Map();
const errors = [];
const expression = async (code,timeout)=>{
  const result = await call("Runtime.evaluate",{expression:code,awaitPromise:true,userGesture:true,returnByValue:true},timeout);
  if (result.exceptionDetails) throw Error(result.exceptionDetails.exception?.description || result.exceptionDetails.text);
  return result.result.value;
};
function call(method,params={},timeout=20000) {
  return new Promise((resolve,reject)=>{
    const id = ++requestID;
    const timer = setTimeout(()=>reject(Error("Timeout CDP "+method)),timeout);
    inflight.set(id,{resolve,reject,timer});
    socket.send(JSON.stringify({id,method,params}));
  });
}
const q = JSON.stringify;
const currentText = () => expression("document.querySelector('main')?.innerText || ''");
async function until(code, message) {
  for (let i=0;i<100;i++) {
    if (await expression(code)) return;
    await wait(35);
  }
  throw Error(message+"\n"+(await currentText()).slice(0,850));
}
async function nav(path, ready = "!!document.querySelector('h1')") {
  const url = origin+"/prot%C3%B3tipo/"+path;
  await call("Page.navigate",{url});
  await until("location.href==="+q(url)+" && ("+ready+")",path);
}
async function hash(path, ready = "true") {
  await expression("location.hash="+q("#/"+path));
  await until("location.hash==="+q("#/"+path)+" && ("+ready+")",path);
}
async function click(selector) {
  await expression("(() => { const x=document.querySelector("+q(selector)+"); if(!x) throw Error("+q(selector)+"); x.click(); })()");
}
async function clickText(text, selector="a,button") {
  await expression("(() => { const x=[...document.querySelectorAll("+q(selector)+")].find(x=>x.textContent.trim()==="+q(text)+"); if(!x) throw Error("+q(text)+"); x.click(); })()");
}
const action = id=>click('[data-action="'+id+'"]');
async function fill(selector, values) {
  await expression("(() => { const f=document.querySelector("+q(selector)+"); if(!f) throw Error('Formulário ausente');\n"+
    "for (const [k,v] of Object.entries("+q(values)+")) { const n=f.elements[k]; if(!n) throw Error(k);"+
    "if(n.type==='checkbox') n.checked=v; else n.value=v; n.dispatchEvent(new Event('change',{bubbles:true})); } })()");
}
async function submit(selector, values = {}) {
  await fill(selector,values);
  await expression("document.querySelector("+q(selector)+").requestSubmit()");
}
async function text(label) {
  await until("document.querySelector('main')?.innerText.includes("+q(label)+")",label);
}
async function save(values) {
  await submit('[data-form="novo"]',values);
  await until("location.hash.includes('/detalhe/') && document.querySelector('.tn-detail-grid')", "Salvar registro");
}
async function assertEdit(values,expectedText) {
  await clickText("Editar");
  await until("!!document.querySelector('[data-form=editar]')","Abrir edição");
  await submit('[data-form="editar"]',values);
  await until("!!document.querySelector('.tn-detail-grid') && location.hash.includes('/detalhe/')","Salvar edição");
  await text(expectedText);
}
async function assertDelete(resultText="Registro excluído.") {
  await action("registro-excluir");
  await until("!!document.querySelector('[data-form=excluir]')","Confirmação de exclusão");
  await submit('[data-form="excluir"]');
  await until("document.querySelector('.tn-notice, .tn-form-error:not([hidden])')?.textContent.includes("+q(resultText)+") || "+
    "document.querySelector('dialog .tn-form-error:not([hidden])')?.textContent.includes("+q(resultText)+")",resultText);
}
async function login(product) {
  await nav(product+"/index.html#/entrar");
  await submit('[data-form="contexto"]',{nome:"Pessoa de teste"});
  await until("location.hash==='#/painel' && !!document.querySelector('.tn-hero')",product+" login");
}
async function role(name) {
  await expression("(() => { const x=document.querySelector('[data-role]'); x.value="+q(name)+"; x.dispatchEvent(new Event('change',{bubbles:true})); })()");
}
async function domainAction(id, values = {}) {
  await action("dom-"+id);
  await submit('[data-form="dominio"]',values);
  await until("!document.querySelector('dialog[open]') && document.querySelector('.tn-notice')?.innerText.includes('Concluído')",id);
}
async function screenshot(name) {
  if (!capture) return;
  await mkdir(capture,{recursive:true});
  const result = await call("Page.captureScreenshot",{format:"png"});
  await writeFile(join(capture,name+".png"),Buffer.from(result.data,"base64"));
}

async function downloaded(name) {
  for (let i=0;i<100;i++) {
    try { return await readFile(join(work,name)); } catch (error) {
      if (error.code!=="ENOENT") throw error;
      await wait(35);
    }
  }
  throw Error("Download não concluído: "+name);
}

try {
  let port;
  for (let i=0;i<100 && !port;i++) {
    try {port=(await readFile(join(work,"DevToolsActivePort"),"utf8")).split(/\r?\n/)[0];} catch {await wait(65);}
  }
  assert.ok(port,"Chrome iniciou");
  const [target] = await (await fetch("http://127.0.0.1:"+port+"/json/list")).json();
  socket = new WebSocket(target.webSocketDebuggerUrl);
  socket.addEventListener("message",event=>{
    const result = JSON.parse(event.data);
    if (result.method==="Runtime.exceptionThrown") errors.push(result.params.exceptionDetails.exception?.description || result.params.exceptionDetails.text);
    if (!inflight.has(result.id)) return;
    const req = inflight.get(result.id);
    inflight.delete(result.id);
    clearTimeout(req.timer);
    if (result.error) req.reject(Error(result.error.message));
    else req.resolve(result.result);
  });
  await new Promise((resolve,reject)=>{socket.addEventListener("open",resolve,{once:true});socket.addEventListener("error",reject,{once:true});});
  await call("Runtime.enable");
  await call("Page.enable");
  await call("Browser.setDownloadBehavior",{behavior:"allow",downloadPath:work});
  await call("Emulation.setDeviceMetricsOverride",{width:1366,height:900,deviceScaleFactor:1,mobile:false});
  await nav("index.html");
  assert.equal(await expression("document.querySelectorAll('.product-card').length"),15);
  await until("[...document.querySelectorAll('.product-card img')].length===15 && [...document.querySelectorAll('.product-card img')].every(img=>img.complete && img.naturalWidth>0)","Marcas no catálogo");
  await screenshot("catalogo");
  await auditOticas({action,assertDelete,assertEdit,call,click,clickText,domainAction,expression,hash,nav,role,save,screenshot,submit,text,until});
  for (const old of ["extintores","sst","climatizacao","seguranca","dedetizacao","agua-e-gas","energia-solar","locacao"]) {
    await nav(old+"/index.html#/login","!!document.querySelector('h1')");
    assert.ok((await currentText()).length>20,old);
    await submit('[data-form="auth-login"]',{"Perfil de demonstração":"Técnico"});
    await until("location.hash==='#/painel' && !!document.querySelector('.workspace')",old+" painel anterior");
    await hash("mapa","document.querySelector('h1')?.textContent.includes('Mapa de telas')");
  }
  console.log("Catálogo com 15 entradas e 8 logins anteriores.");

  await login("logistica");
  await hash("recebimento/novo","!!document.querySelector('[data-form=novo]')");
  await save({depositante:"depositante-1",nome:"Entrada alocada de teste",lote:"QA-ALOCADO",quantidade:7,local:"A-01-04"});
  const directReceipt = (await expression("location.hash")).split("/").at(-1);
  await until("document.querySelector('.tn-heading a[href*=\"/editar/\"]') && document.querySelector('[data-action=registro-excluir]')",
    "Editar e Excluir na entrada criada com localização");
  await assertEdit({nome:"Entrada alocada revisada",quantidade:9},"Entrada alocada revisada");
  const receiptData = "(async()=>await TonniDados.read('logistica','horizonte','logistica/horizonte/matriz'))()";
  const receipt = await expression(receiptData+".then(data=>({lote:data.lotes.find(item=>item.id==="+q(directReceipt)+
    "),entrada:data.movimentacoes.find(item=>item.lote==="+q(directReceipt)+")}))");
  assert.equal(receipt.lote.saldo,9);
  assert.equal(receipt.entrada.quantidade,9);
  await assertDelete();
  assert.ok(await expression(receiptData+".then(data=>!data.lotes.some(item=>item.id==="+q(directReceipt)+
    ") && !data.movimentacoes.some(item=>item.lote==="+q(directReceipt)+"))"));

  await hash("recebimento/novo","!!document.querySelector('[data-form=novo]')");
  await submit('[data-form="novo"]',{depositante:"depositante-1",nome:"Lote de teste",lote:"QA-001",quantidade:10,custo:11.2});
  await until("document.querySelector('.tn-form-error:not([hidden])')?.textContent.includes('localização')","Validação de localização");
  await save({depois:true});
  await hash("estoque","!!document.querySelector('.tn-table')");
  await clickText("Lote de teste");
  await until("!!document.querySelector('[data-action=dom-alocar]')","Alocação pendente");
  const lot = (await expression("location.hash")).split("/").at(-1);
  await domainAction("alocar",{local:"C-02-01"});
  await hash("recebimento/detalhe/"+lot,"!!document.querySelector('[data-action=registro-excluir]')");
  await assertEdit({local:"C-02-02"},"C-02-02");
  await hash("pedidos/novo","!!document.querySelector('[data-form=novo]')");
  await save({lote:lot,quantidade:4,nome:"Pedido teste"});
  const pendingOrder = (await expression("location.hash")).split("/").at(-1);
  await hash("recebimento/detalhe/"+lot,"document.querySelector('#tn-crud-lock')?.textContent.includes('Pedidos e separação')");
  assert.equal(await expression("document.querySelectorAll('.tn-heading button:disabled').length"),2);
  await hash("recebimento/editar/"+lot,"document.querySelector('.tn-empty h2')?.textContent==='Edição indisponível'");
  await hash("pedidos/detalhe/"+pendingOrder,"!!document.querySelector('[data-action=dom-separar]')");
  await domainAction("separar");
  await hash("recebimento/detalhe/"+lot,"document.querySelector('#tn-crud-lock')?.textContent.includes('movimentações posteriores')");
  await hash("pedidos/detalhe/"+pendingOrder,"!!document.querySelector('[data-action=dom-romaneio]')");
  await domainAction("romaneio",{veiculo:"frota-1",destino:"Rua de teste, 40"});
  await hash("entregas","!!document.querySelector('.tn-table')");
  await clickText("Romaneio · Pedido teste");
  await until("!!document.querySelector('[data-action=dom-entregar]')","Romaneio aberto");
  const delivery = (await expression("location.hash")).split("/").at(-1);
  await domainAction("entregar",{recebedor:"Pessoa de teste"});
  await hash("transporte/novo","!!document.querySelector('[data-form=novo]')");
  await save({entrega:delivery,tipo:"CT-e",nome:"Registro de transporte",serie:"01"});
  await domainAction("emitir-transporte");
  await text("Autorizado em simulação");
  await hash("ocorrencias/novo","!!document.querySelector('[data-form=novo]')");
  await save({entrega:delivery,nome:"Atraso",obs:"Parada para conferência."});
  await hash("relatorio","!!document.querySelector('.tn-table')");
  await text("Saída para separação");
  assert.ok(await expression("[...document.querySelectorAll('tr')].some(r=>r.innerText.includes('QA-001') && r.cells[2]?.innerText==='6')"));
  await nav("logistica/index.html#/estoque","!!document.querySelector('.tn-table')");
  await text("Lote de teste");
  await hash("frota","!!document.querySelector('form[data-form=lista]')");
  await submit('[data-form="lista"]',{q:"VUC"});
  await until("location.hash.includes('q=VUC')","Filtro da frota");
  assert.ok(!(await currentText()).includes("Furgão 08"));
  await screenshot("logistica-frota");
  await hash("transferencias/novo","!!document.querySelector('[data-form=novo]')");
  await save({lote:lot,nome:"C-03-02"});
  await hash("estoque/detalhe/"+lot,"!!document.querySelector('.tn-detail-grid')");
  await text("C-03-02");
  await hash("cotacoes/novo","!!document.querySelector('[data-form=novo]')");
  await save({nome:"Frete novo",origem:"Ponto A",destino:"Ponto B",distancia:100,peso:50,tarifa:2});
  await assertEdit({distancia:150},"306,00");
  await assertDelete();
  await until("!document.querySelector('main').innerText.includes('Frete novo')","Excluir cotação");
  console.log("Logística: CRUD do recebimento alocado, vínculos e movimentações do lote, alocação, pedido, romaneio, entrega e saldo.");

  await login("advocacia");
  await hash("clientes/novo","!!document.querySelector('[data-form=novo]')");
  await save({nome:"Ana Teste",email:"ana@example.invalid",relato:"Relato reservado para teste"});
  const client = (await expression("location.hash")).split("/").at(-1);
  await hash("processos/novo","!!document.querySelector('[data-form=novo]')");
  await save({cliente:client,nome:"Carteira de teste",cnj:"0000010-00.2026.8.00.0000",area:"Cível",classe:"Procedimento comum",
    fase:"Inicial",tribunal:"Tribunal de teste",responsavel:"Ana",relato:"Dado sigiloso do processo"});
  const process = (await expression("location.hash")).split("/").at(-1);
  await hash("publicacoes/novo","!!document.querySelector('[data-form=novo]')");
  await save({processo:process,nome:"Diário de teste",texto:"Ciência do documento de teste."});
  await domainAction("prazo",{data:"2026-12-15",responsavel:"Ana"});
  await hash("documentos/novo","!!document.querySelector('[data-form=novo]')");
  await expression("(() => {const transfer=new DataTransfer(); transfer.items.add(new File(['Minuta fictícia'],'minuta.txt',{type:'text/plain'})); document.querySelector('input[type=file]').files=transfer.files;})()");
  await save({processo:process,nome:"Minuta de teste"});
  await action("anexo-open");
  await until("document.querySelector('dialog[open]')?.innerText.includes('Minuta fictícia')","Anexo de advocacia");
  await action("dialog-close");
  await hash("honorarios/novo","!!document.querySelector('[data-form=novo]')");
  await save({processo:process,nome:"Honorário inicial",valor:400,parcelas:2});
  await hash("agenda","!!document.querySelector('.tn-table')");
  await text("Diário de teste");
  await nav("advocacia/index.html#/processos/detalhe/"+process,"!!document.querySelector('.tn-detail-grid')");
  await text("Dado sigiloso do processo");
  await role("Cliente");
  await text("Registro indisponível");
  await hash("processos/detalhe/processo-1","!!document.querySelector('.tn-detail-grid')");
  assert.ok(!(await currentText()).includes("Parecer sigiloso"));
  await hash("processos/novo","!!document.querySelector('h1')");
  await text("Acesso restrito");
  await role("Administrador");
  await hash("projetos/novo","!!document.querySelector('[data-form=novo]')");
  await save({nome:"Projeto de teste",responsavel:"Equipe",status:"Em andamento"});
  const project = (await expression("location.hash")).split("/").at(-1);
  await clickText("Editar");
  await until("!!document.querySelector('[data-form=editar]')","Editar projeto");
  await submit('[data-form="editar"]',{status:"Em revisão"});
  await until("!!document.querySelector('.tn-detail-grid') && location.hash.includes('/detalhe/')","Salvar edição do projeto");
  await text("Em revisão");
  await hash("conversas/novo","!!document.querySelector('[data-form=novo]')");
  await save({projeto:project,nome:"Revisão do projeto",texto:"Precisamos revisar a minuta."});
  await domainAction("responder-conversa",{texto:"Minuta em revisão."});
  await text("Minuta em revisão.");
  await hash("projetos/detalhe/"+project,"document.querySelector('#tn-remove-lock')?.textContent.includes('Conversas do escritório')");
  assert.ok(await expression("!!document.querySelector('.tn-heading a[href*=\"/editar/\"]') && "+
    "document.querySelector('.tn-heading button:disabled')?.textContent==='Excluir'"));
  await hash("clientes/novo","!!document.querySelector('[data-form=novo]')");
  await save({nome:"Contato descartável"});
  await assertEdit({nome:"Contato atualizado"},"Contato atualizado");
  await assertDelete();
  console.log("Advocacia: processo, publicação, prazo, anexo, honorário e escopo de cliente.");

  await login("contabilidade");
  await hash("lancamentos/novo","!!document.querySelector('[data-form=novo]')");
  await submit('[data-form="novo"]',{empresa:"empresa-1",nome:"Lançamento de teste",debito:"caixa",credito:"receita",valorDebito:123.45,valorCredito:110});
  await until("document.querySelector('.tn-form-error:not([hidden])')?.innerText.includes('mesmo valor')","Partidas dobradas");
  await save({valorCredito:123.45});
  await hash("razao","!!document.querySelector('.tn-table')");
  await text("Lançamento de teste");
  await hash("balancete","!!document.querySelector('.tn-table')");
  await text("773,45");
  await hash("dre","!!document.querySelector('.tn-table')");
  await text("773,45");
  await action("relatorio-csv");
  await screenshot("contabilidade-dre");
  await hash("entrar","!!document.querySelector('[data-form=contexto]')");
  await submit('[data-form="contexto"]',{org:"aurora"});
  await until("location.hash==='#/painel'","Trocar contexto contábil");
  await hash("razao","!!document.querySelector('.tn-table')");
  assert.ok(!(await currentText()).includes("Lançamento de teste"));
  await hash("financeiro/novo","!!document.querySelector('[data-form=novo]')");
  await save({empresa:"empresa-1",nome:"Título de teste",tipo:"A receber",valor:210});
  const payable = (await expression("location.hash")).split("/").at(-1);
  await domainAction("liquidar-titulo");
  await hash("conciliacao/novo","!!document.querySelector('[data-form=novo]')");
  await save({empresa:"empresa-1",nome:"Movimento de teste",banco:"Banco fictício",valor:210});
  await domainAction("conciliar-titulo",{titulo:payable});
  await hash("financeiro/detalhe/"+payable,"!!document.querySelector('.tn-detail-grid')");
  await text("Conciliado");
  assert.equal(await expression("!!document.querySelector('[data-action=registro-excluir]')"),false);
  await hash("lancamentos/novo","!!document.querySelector('[data-form=novo]')");
  await save({empresa:"empresa-1",nome:"Lançamento descartável",debito:"caixa",credito:"receita",valorDebito:25,valorCredito:25});
  await assertEdit({valorDebito:30,valorCredito:30},"30,00");
  await assertDelete();
  console.log("Contabilidade: partidas dobradas, razão, balancete, DRE e isolamento.");

  await login("recarga");
  await role("Motorista");
  await hash("mapa-rede","!!document.querySelector('.tn-stations')");
  await clickText("Estação Parque das Águas");
  await until("!!document.querySelector('.tn-detail-grid')","Detalhe da estação");
  await clickText("Iniciar recarga");
  await until("document.querySelector('[name=estacao]')?.value==='estacao-1'","Estação pré-selecionada");
  await submit('[data-form="novo"]',{estacao:"estacao-1",conector:"plug-2",pagamento:"Carteira de teste"});
  await until("document.querySelector('.tn-form-error:not([hidden])')?.innerText.includes('indisponível')","Conector indisponível");
  await save({conector:"plug-1"});
  await text("Em recarga");
  await domainAction("pausar");
  await domainAction("retomar");
  await domainAction("encerrar-recarga");
  await text("1 kWh");
  await hash("operacao","!!document.querySelector('h1')");
  await text("Acesso restrito");
  await role("Operador");
  await text("Disponível");
  await hash("transacoes","!!document.querySelector('.tn-table')");
  await text("1,89");
  await hash("relatorio","!!document.querySelector('.tn-table')");
  await text("1 kWh");
  await hash("faturas/novo","!!document.querySelector('[data-form=novo]')");
  await save({nome:"Fatura de teste",valor:220});
  await assertEdit({nome:"Fatura revisada",valor:240},"240,00");
  await assertDelete();
  const legacyKept = await expression("(async()=>{const key='recarga/aurora/regional';"+
    "const old=await TonniDados.read('recarga','aurora',key); delete old.faturas; old.estacoes[0].nome='Estação já cadastrada';"+
    "await new Promise((resolve,reject)=>{const req=indexedDB.open('tonni-prototipos',1);req.onerror=()=>reject(req.error);"+
    "req.onsuccess=()=>{const db=req.result;const tx=db.transaction('contextos','readwrite');"+
    "tx.objectStore('contextos').put({version:1,data:old},key);tx.oncomplete=()=>{db.close();resolve();};tx.onerror=()=>reject(tx.error);};});"+
    "const upgraded=await TonniDados.read('recarga','aurora',key);"+
    "return upgraded.estacoes[0].nome==='Estação já cadastrada' && upgraded.faturas.some(item=>item.id==='ex-fatura');})()");
  assert.equal(legacyKept,true,"Os exemplos são acrescentados a registros da versão anterior");
  console.log("Recarga: indisponibilidade, início, pausa, retomada, encerramento e transação.");

  await nav("editais/index.html#/editais");
  for (const esfera of ["Municipal","Estadual","Federal"]) {
    await submit('[data-form="editais-filtro"]',{palavra:"equipamentos",esfera});
    await until("location.hash.includes("+q("esfera="+esfera)+") && document.querySelector('.tn-table-head')?.innerText.includes('1 resultado')",esfera);
  }
  await click(".tn-cell-link");
  await text("Identificação");
  await clickText("Documentos");
  await until("!!document.querySelector('[data-action=ed-open]')","Aba de documentos");
  await action("ed-open");
  await until("document.querySelector('dialog[open]')?.innerText.includes('Instrumento de demonstração')","Instrumento público");
  await action("dialog-close");
  await clickText("Voltar à lista");
  await until("document.querySelector('[name=esfera]')?.value==='Federal'","Preservação dos filtros");
  await action("ed-csv");
  await action("ed-xlsx");
  await submit('[data-form="editais-filtro"]',{palavra:"termo inexistente"});
  await text("Nenhum registro encontrado");
  await hash("editais/detalhe/editais-0-3","!!document.querySelector('h1')");
  await text("temporariamente indisponível");
  await clickText("Tentar novamente");
  await text("Identificação");
  await hash("editais","!!document.querySelector('.tn-table')");
  await screenshot("editais");
  assert.ok((await downloaded("editais.csv")).toString("utf8").includes("Federal"));
  assert.equal((await downloaded("editais.xlsx")).readUInt32LE(0),0x04034b50);
  await hash("alertas/novo","!!document.querySelector('[data-form=novo]')");
  await save({nome:"Alerta de teste",esfera:"Estadual"});
  await assertEdit({nome:"Alerta revisado",esfera:"Federal"},"Alerta revisado");
  await assertDelete();
  console.log("Editais: três esferas, filtros, detalhe, anexo, CSV, Excel e retentativa.");

  await nav("videoconferencia/index.html#/reunioes");
  await hash("reunioes/novo","!!document.querySelector('[data-form=novo]')");
  await save({nome:"Reunião de QA",aprovacao:true,protegida:true,senha:"senha-de-teste"});
  await clickText("Abrir sala");
  await until("!!document.querySelector('.tn-call-grid')","Sala de conferência");
  const room = (await expression("location.hash")).split("/").at(-1);
  await role("Ouvinte");
  await until("!!document.querySelector('[data-form=vc-entrar]')","Pré-entrada");
  await submit('[data-form="vc-entrar"]',{nome:"Ouvinte de QA",senha:"incorreta"});
  await until("document.querySelector('.tn-form-error:not([hidden])')?.innerText.includes('Senha incorreta')","Senha da reunião");
  await submit('[data-form="vc-entrar"]',{senha:"senha-de-teste"});
  await text("Aguardando aprovação");
  await role("Organizador");
  await until("!!document.querySelector('[data-action=vc-admitir]')","Pedido de admissão");
  await action("vc-admitir");
  await text("Participante admitido");
  await clickText("Chat");
  await until("!!document.querySelector('[data-form=vc-chat]')","Chat");
  await submit('[data-form="vc-chat"]',{texto:"Olá, equipe."});
  await text("Olá, equipe.");
  await clickText("Salas simultâneas");
  await until("!!document.querySelector('[data-form=vc-salas]')","Salas simultâneas");
  await submit('[data-form="vc-salas"]',{mensagem:"Bem-vindos!",escolher:true});
  await text("Sala 2");
  await screenshot("videoconferencia");
  await role("Ouvinte");
  await until("!!document.querySelector('[data-form=vc-entrar]')","Pré-entrada após troca de papel");
  await submit('[data-form="vc-entrar"]',{senha:"senha-de-teste"});
  await until("!!document.querySelector('.tn-call-grid')","Ouvinte admitido");
  assert.equal(await expression("!!document.querySelector('[data-action=vc-camera]')"),false);
  await role("Organizador");
  await action("vc-encerrar");
  await text("A reunião foi encerrada");
  await nav("videoconferencia/index.html#/sala/"+room,"!!document.querySelector('h1')");
  await text("A reunião foi encerrada");
  await hash("reunioes/novo","!!document.querySelector('[data-form=novo]')");
  await save({nome:"Reunião descartável",protegida:true,senha:"senha-de-teste"});
  await assertEdit({nome:"Reunião editada"},"Reunião editada");
  await assertDelete();
  console.log("Videoconferência: senha, espera, admissão, papéis, chat, salas e encerramento.");

  for (const [id,counts] of Object.entries(expected)) {
    const previousRoles = {logistica:"Administrador",advocacia:"Administrador",contabilidade:"Administrador",recarga:"Operador",videoconferencia:"Organizador"};
    await nav(id+"/index.html#/mapa","!!document.querySelector('h1')");
    if (previousRoles[id]) await role(previousRoles[id]);
    const unpopulated = await expression("(async()=>{const routes=[];const pages=TonniDominios[document.documentElement.dataset.produto].pages;"+
      "for(const [id,page] of Object.entries(pages)){if(!page.columns && !page.notice && !page.report) continue;"+
      "await new Promise(resolve=>{addEventListener('hashchange',resolve,{once:true});location.hash='#/'+id;});"+
      "if(!document.querySelector('.tn-main .tn-table tbody tr')) routes.push(id); } return routes;})()");
    assert.deepEqual(unpopulated,[],id+" dados em listas, consultas e relatórios");
    const checked = await expression("(async()=>{ const totals=[0,0,0,0]; const failures=[];\n"+
      "for(const system of window.TonniInventario) for(const screen of system.telas){const hash='#/inventario/'+system.id+'/'+screen.id;"+
      "if(location.hash!==hash) await new Promise(resolve=>{addEventListener('hashchange',resolve,{once:true}); location.hash=hash;});"+
      "const body=document.querySelector('[data-screen-id]'); const fields=body?.querySelectorAll('[data-captured-fields] .tn-form-grid label').length;"+
      "const actions=body?.querySelectorAll('[data-iv-index]').length; const observed=body?.querySelector('[data-colunas-observadas]');"+
      "const columns=(observed?.querySelectorAll('thead th').length ?? 0)-Number(observed?.hasAttribute('data-coluna-acoes') ?? false);"+
      "const demo=body?.querySelector('[data-example-context] dd')?.textContent.trim();"+
      "if(body?.dataset.screenId!==screen.id || fields!==screen.campos.length || actions!==screen.acoes.length+system.recorrentes.length || columns!==screen.colunas.length || !demo) failures.push(system.id+' '+screen.id+' '+[fields,actions,columns,demo]);"+
      "totals[0]++;totals[1]+=screen.campos.length;totals[2]+=screen.acoes.length;totals[3]+=screen.colunas.length;"+
      "} return {totals,failures};})()");
    assert.deepEqual(checked.totals,counts,id+" totais");
    assert.deepEqual(checked.failures,[],id+" rotas");
    const bindings = await expression("window.TonniInventarioUI.counters()");
    console.log(id+": "+counts.join(" / ")+" rotas, campos, ações e colunas conferidos estruturalmente. "+JSON.stringify(bindings));
  }
  for (const [width,height] of [[390,844],[768,1024],[1366,900]]) {
    await call("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:1,mobile:false});
    for (const id of Object.keys(expected)) {
      await nav(id+"/index.html#/painel","!!document.querySelector('.tn-hero')");
      assert.ok(await expression("document.documentElement.scrollWidth<=window.innerWidth"),id+" "+width+" px");
    }
  }
  await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:false});
  await nav("logistica/index.html#/recebimento","!!document.querySelector('.tn-row-management')");
  assert.ok(await expression("(() => { const row=document.querySelector('.tn-row-management');"+
    "const table=row.closest('.tn-table-wrap'); table.scrollLeft=table.scrollWidth; const viewport=table.getBoundingClientRect();"+
    "return document.documentElement.scrollWidth<=window.innerWidth && ['Editar','Excluir'].every(label=>{"+
    "const control=[...row.querySelectorAll('a,button')].find(element=>element.textContent===label);"+
    "const rect=control?.getBoundingClientRect(); return rect && rect.left>=viewport.left && rect.right<=viewport.right;});})()"),
    "Ações de Recebimento acessíveis no celular pela rolagem da tabela");
  await nav("logistica/index.html#/estoque","!!document.querySelector('.tn-table')");
  await action("menu");
  assert.equal(await expression("document.querySelector('.tn-mobile-menu').getAttribute('aria-expanded')"),"true");
  await action("menu");
  await call("Input.dispatchKeyEvent",{type:"keyDown",key:"k",code:"KeyK",modifiers:2,windowsVirtualKeyCode:75});
  await call("Input.dispatchKeyEvent",{type:"keyUp",key:"k",code:"KeyK",modifiers:2,windowsVirtualKeyCode:75});
  await until("document.activeElement?.hasAttribute('data-search')","Busca por teclado");
  await call("Input.dispatchKeyEvent",{type:"keyDown",key:"Escape",code:"Escape",windowsVirtualKeyCode:27});
  await until("!document.querySelector('dialog[open]')","Fechar busca");
  await screenshot("logistica-celular");
  await hash("guia","document.querySelector('h1')?.textContent==='Fluxo guiado'");
  await clickText("Recebimento",".tn-guide a");
  await until("document.querySelector('.tn-guide-bar')?.innerText.includes('Etapa 1 de')","Fluxo guiado");
  await clickText("Próxima etapa");
  await until("document.querySelector('.tn-guide-bar')?.innerText.includes('Etapa 2 de')","Próxima etapa do fluxo guiado");
  await expression("document.querySelector('.tn-settings').open=true");
  await action("restaurar");
  await action("confirmar-restauro");
  await text("Dados de exemplo restaurados");
  await hash("estoque","!!document.querySelector('.tn-table')");
  assert.ok(!(await currentText()).includes("Lote de teste"));
  await nav("advocacia/index.html#/projetos","!!document.querySelector('.tn-table')");
  await text("Projeto de teste");
  await nav("logistica/index.html#/mapa","!!document.querySelector('[data-form=mapa]')");
  await submit('[data-form="mapa"]',{q:"Definir localização depois",sistema:"wms-pro"});
  await until("location.hash.includes('sistema=wms-pro') && !!document.querySelector('.tn-table')","Filtro por campo no mapa");
  await clickText("Recebimento · Nova Entrada Manual");
  await until("!!document.querySelector('[data-screen-id=S-50]')","Rota de origem do WMS");
  await text("Definir localização depois");
  await click("[data-iv-edit]");
  await until("!!document.querySelector('[data-example-context]') && !!document.querySelector('[data-form=inventario]')","Exemplo de recebimento");
  await submit('[data-form="inventario"]');
  await until("location.hash.includes('registro=demonstracao') && !location.hash.includes('modo=editar') && "+
    "document.querySelector('.tn-notice')?.textContent.includes('salvo')","Editar exemplo predefinido");
  await action("iv-delete");
  await until("!!document.querySelector('[data-form=inventario-excluir]')","Confirmação para remover exemplo");
  await submit('[data-form="inventario-excluir"]');
  await until("document.querySelector('.tn-notice')?.textContent.includes('removido')","Exclusão no Mapa de telas");
  await clickText("Voltar ao mapa");
  await until("document.querySelector('[name=q]')?.value==='Definir localização depois'","Retorno ao filtro do mapa");
  await action("iv-export");
  const matrix = JSON.parse((await downloaded("tonni-cobertura-logistica.json")).toString("utf8"));
  assert.equal(matrix.fontes.length,3);
  const documented = matrix.fontes.find(source=>source.id==="wms-pro").telas.find(screen=>screen.id==="S-50");
  assert.equal(documented.rota,"#/inventario/wms-pro/S-50");
  assert.ok(documented.campos.some(field=>field.rotulo==="Definir localização depois"));
  const fileCatalog = pathToFileURL(join(root,"protótipo","index.html")).href;
  const roleChecks = {
    logistica:["depositantes","Cliente","Administrador"],
    advocacia:["clientes","Cliente","Administrador"],
    contabilidade:["empresas","Cliente","Administrador"],
    recarga:["estacoes","Motorista","Operador"],
    videoconferencia:["reunioes","Ouvinte","Organizador"],
  };
  for (const id of Object.keys(expected)) {
    await call("Page.navigate",{url:fileCatalog});
    await until("location.href==="+q(fileCatalog)+" && document.querySelectorAll('.product-card').length===15","Catálogo em arquivo local");
    await click('.product-card a[href^="./'+id+'/index.html"]');
    const productReady = id==="editais" ? "!!document.querySelector('[data-form=editais-filtro]')" :
      id==="videoconferencia" ? "document.querySelector('h1')?.textContent==='Reuniões' && !!document.querySelector('.tn-table')" :
        "!!document.querySelector('[data-form=contexto]')";
    await until("location.protocol==='file:' && document.documentElement.dataset.produto==="+q(id)+" && ("+productReady+")",id+" abriu pelo catálogo");
    if (id!=="editais" && id!=="videoconferencia") {
      await submit('[data-form="contexto"]',{nome:"Pessoa de teste"});
      await until("location.hash==='#/painel' && !!document.querySelector('.tn-hero')",id+" painel após entrar");
    }
    console.log(id+": abriu pelo catálogo em arquivo local.");
    const seeded = await expression("("+auditSeededPaths.toString()+")("+q(crudPages(id))+")");
    console.log(id+": "+seeded.pages+" telas de navegação, "+seeded.records+" detalhes com histórico e "+seeded.extra+" painéis conferidos.");
    console.log(id+": Editar e Excluir em "+seeded.crudRecords+" linhas e detalhes de exemplo, com "+seeded.disabledActions+" ações bloqueadas com motivo visível nas duas telas.");
    if (roleChecks[id]) {
      const [page,reader,writer] = roleChecks[id];
      await hash(page,"!!document.querySelector('.tn-row-management')");
      await role(reader);
      assert.equal(await expression("!!document.querySelector('.tn-row-management') || "+
        "[...document.querySelectorAll('.tn-table th')].some(th=>th.textContent==='Ações')"),false,id+" lista para "+reader);
      const detail = await expression("document.querySelector('tbody a[href*=\"/detalhe/\"]')?.getAttribute('href')");
      assert.ok(detail,id+" consulta de "+reader);
      await hash(detail.slice(2),"!!document.querySelector('.tn-detail-grid')");
      assert.equal(await expression("[...document.querySelectorAll('.tn-heading a,.tn-heading button')].some(control=>"+
        "['Editar','Excluir'].includes(control.textContent.trim()))"),false,id+" detalhe para "+reader);
      await hash(detail.slice(2).replace("/detalhe/","/editar/"),"document.querySelector('h1')?.textContent==='Acesso restrito'");
      if (id==="logistica") {
        await hash("inventario/wms-pro/S-50?registro=demonstracao&modo=editar","!!document.querySelector('[data-screen-id=S-50]')");
        assert.equal(await expression("!!document.querySelector('.tn-preview-row-actions, [data-iv-edit], [data-form=inventario]')"),
          false,"Prévia de cadastro para perfil Cliente");
      }
      await role(writer);
      console.log(id+": perfil "+reader+" sem ações de escrita nas telas de consulta.");
    }
    if (id==="editais") {
      const publicDetails = await expression("("+auditPublicDetails.toString()+")()");
      assert.deepEqual(publicDetails,{records:48,details:192,retries:4});
      console.log("Consultas públicas: "+publicDetails.records+" registros, "+publicDetails.details+" abas e "+publicDetails.retries+" recuperações testadas.");
    }
    const audited = await auditCrud(id,{expression,hash,click,clickText,until,save,submit,domainAction});
    console.log(id+": "+audited.crud+" cadastros com edição e exclusão pela linha e "+audited.event+" operações com histórico preservado.");
    const inventoryCrud = await expression("("+auditPreviewCrud.toString()+")()",50000);
    console.log(id+": "+inventoryCrud.read+" prévias acessíveis, "+inventoryCrud.crud+" ciclos CRUD nas prévias e "+inventoryCrud.operational+" atalhos de cadastro operacional.");
    assert.deepEqual(inventoryCrud.failures,[],id+" CRUD de prévias");
    assert.equal(inventoryCrud.read,expected[id][0],id+" todas as prévias abertas");
    assert.deepEqual([inventoryCrud.crud,inventoryCrud.operational],expectedPreviewCrud[id],id+" cadastros no mapa");
  }
  await call("Page.navigate",{url:fileCatalog});
  await until("location.href==="+q(fileCatalog)+" && document.querySelectorAll('.product-card').length===15","Catálogo para Óticas");
  await click('.product-card a[href^="./oticas/index.html"]');
  await until("location.protocol==='file:' && document.documentElement.dataset.produto==='oticas' && !!document.querySelector('[data-form=contexto]')",
    "Óticas abriu pelo catálogo em arquivo local");
  await submit('[data-form="contexto"]',{nome:"Pessoa de teste"});
  await until("!!document.querySelector('.ot-kpis')","Óticas abriu painel em arquivo local");
  await call("Storage.clearDataForOrigin",{origin,storageTypes:"indexeddb"});
  const missing = await call("Page.addScriptToEvaluateOnNewDocument",{
    source:"Object.defineProperty(window,'TonniDadosExemplo',{set(){}, configurable:true});",
  });
  await nav("editais/index.html#/editais","!!document.querySelector('[data-action=atualizar]')");
  await text("Armazenamento indisponível");
  await call("Page.removeScriptToEvaluateOnNewDocument",missing);
  await call("Page.reload");
  await until("!!document.querySelector('[data-form=editais-filtro]')","Recuperação depois da dependência ausente");
  assert.deepEqual(errors,[],"Erros de JavaScript no navegador");
  console.log("Celular, tablet, desktop, menu, Ctrl+K, matriz JSON e abertura em arquivo local conferidos.");
} finally {
  socket?.close();
  child.kill();
  server.close();
}
