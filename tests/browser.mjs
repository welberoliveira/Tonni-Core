import { totp } from "./totp.mjs";
import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { mkdtemp, readFile, mkdir, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";

const origin = process.env.TONNI_BROWSER_ORIGIN ?? "http://localhost:5200";
const twoFactorEnabled = process.env.TONNI_QA_TWO_FACTOR === "true";
const fieldReplay = process.argv[2] === "--reenvio-campo";
const fieldPagination = process.argv[2] === "--fila-campo";
const fieldLogout = process.argv[2] === "--encerrar-campo";
const fieldTimeout = process.argv[2] === "--tempo-campo";
const independentField = process.argv[2] === "--ordens-campo";
const pickingWave = process.argv[2] === "--ondas";
const blindReceipt = process.argv[2] === "--conferencia-cega";
const senderTest = process.argv[2] === "--remetente";
const lawOffice = process.argv[2] === "--agenda-juridica" || senderTest;
const charging = process.argv[2] === "--recarga";
const accounting = process.argv[2] === "--contabilidade";
const fleet = process.argv[2] === "--frota";
const optics = process.argv[2] === "--oticas";
const tenders = process.argv[2] === "--editais";
const products = ["extintores","sst","climatizacao","seguranca","dedetizacao","agua-e-gas","energia-solar","locacao"];
const profileRoot = process.env.TONNI_BROWSER_PROFILE_ROOT ?? tmpdir();
await mkdir(profileRoot, {recursive:true});
const profile = await mkdtemp(join(profileRoot, "tonni-web-qa-"));
const browser = process.env.TONNI_CHROME || "C:/Program Files/Google/Chrome/Application/chrome.exe";
const instance = spawn(browser, ["--headless=new","--disable-gpu","--no-first-run","--disable-ipc-flooding-protection","--remote-debugging-port=0","--user-data-dir="+profile,"about:blank"], {windowsHide:true,stdio:"ignore"});
const wait = ms => new Promise(resolve => setTimeout(resolve,ms));
let socket, id = 0;
const waiting = new Map();
const call = (method,params={},sessionId) => new Promise((resolve,reject) => {
    const number = ++id;
    const timer = setTimeout(() => { waiting.delete(number); reject(Error("Timeout CDP " + method)); }, fieldReplay || fieldPagination || fieldLogout || fieldTimeout || independentField || pickingWave || blindReceipt || lawOffice || charging || accounting || fleet || optics || tenders ? 30000 : 12000);
    waiting.set(number,{resolve,reject,timer});
    socket.send(JSON.stringify({id:number,method,params,sessionId}));
});
const js = async expression => {
    const response = await call("Runtime.evaluate", {expression,awaitPromise:true,returnByValue:true,userGesture:true});
    if (response.exceptionDetails) throw Error(response.exceptionDetails.exception?.description || response.exceptionDetails.text);
    return response.result.value;
};
const check = (condition, message) => { if (!condition) throw Error(message); };
const snap = () => js("({ url: location.pathname, title: document.querySelector('h1')?.innerText, body:document.body?.innerText.slice(0,400) })");
async function api(path, value, csrf, method = "POST") {
    return js("fetch(" + JSON.stringify(path) + "," + JSON.stringify(value === undefined ? {} : {
        method, headers:{"Content-Type":"application/json","X-Tonni-CSRF":csrf}, body:JSON.stringify(value)
    }) + ").then(async response=>({ok:response.ok,status:response.status,data:response.status===204?null:await response.json()}))");
}
async function until(expression, message) {
    const deadline = fieldLogout || fieldTimeout || independentField ? Date.now() + 30000 : Infinity;
    for (let attempt = 0; attempt < (fieldPagination || fieldLogout || fieldTimeout || independentField || pickingWave || blindReceipt || lawOffice || charging || accounting || fleet || optics || tenders ? 350 : 110) && Date.now() < deadline; attempt++) {
        try { if (await js(expression)) return; } catch {}
        await wait(80);
    }
    throw Error(message + " " + JSON.stringify(await snap()));
}
async function go(path, condition) {
    await call("Page.navigate", {url:origin+path});
    await until(condition || ("location.origin===" + JSON.stringify(origin) + " && location.pathname+location.search===" + JSON.stringify(path) + " && !!document.querySelector('h1')"), path);
}
async function signIn(slug, user="admin", destination="/") {
    await call("Page.navigate",{url:origin+"/"+slug+destination});
    await until("!!document.querySelector('.identity-card input[name=usuario]')", slug+" aguardando login");
    await js(`(() => {
        const form = document.querySelector(".identity-card form");
        form.elements.usuario.value=${JSON.stringify(user)};
        form.elements.senha.value=${JSON.stringify(user === "admin" ? "123" : "Tonni-Demo!2026")};
        form.requestSubmit();
    })()`);
    if (twoFactorEnabled && user !== "tecnico") {
        await until("location.pathname.endsWith('/login/verificacao') && !!document.querySelector('input[name=codigo]')", slug + " segundo fator");
        const secret = await js("document.querySelector('.identity-key code')?.textContent");
        const recovery = JSON.parse(process.env.TONNI_BROWSER_RECOVERY_CODES ?? "{}")[slug + "/" + user];
        const code = secret ? totp(secret) : recovery;
        check(code, slug + " precisa de um código de recuperação ou conta nova de teste");
        await js(`(() => {
            const form = document.querySelector(".identity-card form");
            form.elements.codigo.value = ${JSON.stringify(code)};
            form.requestSubmit();
        })()`);
        if (secret) {
            await until("document.querySelectorAll('.identity-codes li').length===10", slug + " códigos de recuperação");
            await js("Array.from(document.querySelectorAll('.identity-card a')).find(a=>a.textContent.trim()==='Continuar').click()");
        }
    }
    await until(`location.origin===${JSON.stringify(origin)} && location.pathname===${JSON.stringify("/"+slug+destination)} && !!document.querySelector('h1')`,slug+" aguardando retorno");
    const route = await snap();
    check(!route.body.includes("Acesso restrito") && !route.body.includes("O acesso às empresas é concedido por convite."),slug+" sem vínculo: "+JSON.stringify(route));
}
async function screenshot(name) {
    const output = process.env.TONNI_BROWSER_OUTPUT;
    if (!output) return;
    await mkdir(output,{recursive:true});
    const result = await call("Page.captureScreenshot",{format:"png"});
    await writeFile(join(output,name+".png"),Buffer.from(result.data,"base64"));
}
async function browserIntegration(slug) {
    const root = "/"+slug+"/integracoes";
    await js(`Array.from(document.querySelectorAll('aside a, nav a')).find(link=>link.pathname===${JSON.stringify(root)})?.click()`);
    await until(`location.pathname===${JSON.stringify(root)} && document.querySelector('main h1')?.innerText==='Integrações da empresa'
        && document.querySelectorAll('main tbody tr').length>=2`,"Catálogo de conectores em "+slug);
    if (slug!=="dedetizacao") return;
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    const click = label => js(`Array.from(document.querySelectorAll('main a, main button')).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid label'),label=>label.firstChild.textContent.trim())");
    try {
        await go(root+"/novo?conector=identidade");
        if (!(await js("location.pathname.endsWith('/novo')"))) {
            await click("Editar integração");
            await until("location.pathname.endsWith('/editar')","Edição da configuração já cadastrada");
        }
        await until("!!document.querySelector('main .form-grid input[name=\"Input.Operation\"]')","Formulário compartilhado de integrações");
        const before = await fields();
        await js(`(() => {
            const form=document.querySelector('main .form-grid');
            form.elements['Input.Environment'].value='Demonstração';
            form.elements['Input.Reference'].value='ref-browser-integracao';
        })()`);
        await click("Prévia de configuração");
        await until("!!document.querySelector('[aria-label=\"Resultado da prévia\"]') && document.querySelector('main').innerText.includes('ref-browser-integracao')",
            "Prévia com dados do formulário");
        await click("Salvar");
        await until("!!document.querySelector('main .record-form-notice') && document.querySelector('main').innerText.includes('Solicitar verificação')",
            "Configuração disponível para verificar");
        await click("Editar integração");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main .form-grid')","Edição na mesma página");
        check(JSON.stringify(await fields())===JSON.stringify(before),"Cadastro e edição de integração apresentam os mesmos campos.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de integração cabe na tela estreita.");
        await click("Cancelar");
        await click("Solicitar verificação");
        await until("location.search.includes('verificacao=') && document.querySelector('main').innerText.includes('Retorno da verificação')",
            "Retorno da fila disponível na ficha");
        for (let attempt=0;attempt<20 && !(await js("document.querySelector('main').innerText.includes('Demonstração concluída')"));attempt++) {
            await wait(250);
            await call("Page.reload");
            await until("!!document.querySelector('main .status-list') || document.querySelector('main').innerText.includes('Na fila')","Histórico da verificação");
        }
        check(await js("document.querySelector('main .status-list')?.innerText.includes('Tentativa 1') && document.querySelector('main').innerText.includes('Demonstração concluída')"),
            "Retorno da demonstração gravado pelo worker.");
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser dedetizacao integrações, prévia, formulário compartilhado e retorno da fila em tela estreita ok");
}

async function browserSecurityQuotes() {
    const root="/seguranca", base=root+"/api/v1", page=root+"/orcamentos";
    const marker=randomUUID().slice(0,8), unitName="Unidade de orçamento "+marker, services="Instalação e testes "+marker;
    const csrf=(await api(base+"/contexto")).data.csrf;
    const [client]=(await api(base+"/clientes")).data;
    const site=await api(base+"/unidades",{clientUnitId:client.localId,name:unitName,address:"Rua de atendimento de teste",reference:"Recepção de teste"},csrf);
    check(site.status===201,"Unidade fictícia para orçamento.");
    const system=await api(base+"/instalacoes",{siteId:site.data.id,name:"Câmera "+marker,kind:"CFTV"},csrf);
    check(system.status===201,"Equipamento vinculado à unidade de teste.");
    const date=new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"});
    const click=label=>js(`Array.from(document.querySelectorAll('main a, main button')).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    const fields=()=>js("Array.from(document.querySelectorAll('main form.form-grid label'), label=>label.firstChild.textContent.trim())");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(root+"/mapa");
        await click("Orçamentos técnicos");
        await until("location.pathname.endsWith('/orcamentos') && document.querySelector('main h1')?.innerText==='Orçamentos técnicos'","Carteira pelo mapa de telas");
        await go(root+"/unidades?id="+site.data.id);
        await click("Novo orçamento técnico");
        await until(`location.pathname.endsWith('/orcamentos/novo') && document.querySelector('[name="Input.SiteId"]')?.value===${JSON.stringify(site.data.id)}`,
            "Cadastro aberto com a unidade de origem");
        const labels=await fields();
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de orçamento cabe em tela estreita.");
        await js(`(() => {
            const form=document.querySelector('main form.form-grid');
            form.elements['Input.Equipment'].value=${JSON.stringify(system.data.id)};
            form.elements['Input.Services'].value=${JSON.stringify(services)};
            form.elements['Input.ValidUntil'].value=${JSON.stringify(date.format(new Date(Date.now()+15*86400000)))};
            form.elements.Total.value='765,50';
        })()`);
        await click("Salvar");
        await until("document.querySelector('main h2')?.innerText.includes('Rascunho') && document.querySelector('main dl.info')?.innerText.includes('765,50')","Orçamento salvo e saldo conferido");
        const saved=await js("location.pathname");
        await click("Editar orçamento");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Editar orçamento em página inteira");
        check(JSON.stringify(labels)===JSON.stringify(await fields()),"Cadastro e edição de orçamento exibem os mesmos campos.");
        await click("Cancelar");
        await until(`location.pathname===${JSON.stringify(saved)} && document.querySelector('main h2')?.innerText.includes('Rascunho')`,"Retorno à ficha do orçamento");
        await js("document.querySelector('main details summary').click()");
        await js("document.querySelector('main textarea[name=DecisionNote]').value='Aceite fictício do cliente'");
        await click("Aprovar orçamento");
        await until("document.querySelector('main h2')?.innerText.includes('Aprovado')","Aceite gravado no orçamento");
        await click("Revisar conversão");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('Prévia de conversão em ordem')","Prévia de geração da ordem");
        await click("Confirmar geração da ordem");
        await until(`location.pathname.startsWith('/seguranca/ordens/') && document.querySelector('main')?.innerText.includes(${JSON.stringify(services)})`,
            "Ordem recebe o escopo aprovado");
        check(await js(`!!document.querySelector('main a[href=${JSON.stringify(saved)}]')`),"Ordem aponta para o orçamento de origem.");
        await go(saved);
        await until("document.querySelector('main h2')?.innerText.includes('Convertido') && document.querySelector('main table')?.innerText.includes('Aceite fictício')",
            "Histórico preservado depois da conversão");
        await browserSecurityContract(root,base,site.data.id,system.data.id,marker,saved,csrf,date);
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser seguranca orçamento técnico, mesmo formulário, aprovação, prévia e ordem em tela estreita ok");
}

async function browserSecurityContract(root,base,site,system,mark,quote,csrf,date) {
    const day=offset=>date.format(new Date(Date.now()+offset*86400000));
    const click=label=>js(`Array.from(document.querySelectorAll('main a, main button')).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    const labels=()=>js("Array.from(document.querySelectorAll('main form.form-grid label'), label=>label.firstChild.textContent.trim())");
    const fill=values=>js(`(() => {
        const form=document.querySelector('main form.form-grid');
        for (const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    await click("Contrato de manutenção");
    await until(`location.pathname.endsWith('/contratos/novo') && document.querySelector('[name="Input.SiteId"]')?.value===${JSON.stringify(site)}
        && !!document.querySelector('[name="Input.Service"]')?.value`,"Contrato aberto com o serviço e a unidade do orçamento");
    const before=await labels();
    await fill({"Input.Coverage":"Cobertura fictícia "+mark,"Input.StartsOn":day(0),"Input.EndsOn":day(40)});
    await click("Salvar");
    await until("document.querySelector('main h2')?.innerText.includes('Rascunho') && document.querySelector('main')?.innerText.includes('Prévia do contrato em PDF')",
        "Contrato em rascunho com prévia disponível");
    check(await js(`!!document.querySelector('main a[href=${JSON.stringify(quote)}]')`),"Contrato aponta para seu orçamento.");
    const contract=await js("location.pathname");
    await click("Editar contrato");
    await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Editor do contrato em página inteira");
    check(JSON.stringify(before)===JSON.stringify(await labels()),"Cadastro e edição do contrato usam os mesmos campos.");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Contrato cabe em tela estreita.");
    await fill({"Input.Coverage":"Cobertura revisada "+mark});
    await click("Salvar");
    await until(`location.pathname===${JSON.stringify(contract)} && document.querySelector('main')?.innerText.includes('Cobertura revisada ')`,
        "Edição persistida no mesmo contrato");
    await js("document.querySelector('main details summary').click()");
    await js("document.querySelector('main textarea[name=DecisionNote]').value='Ativação do contrato QA'");
    await click("Ativar contrato");
    await until("document.querySelector('main h2')?.innerText.includes('Ativo')","Contrato ativado");
    const checklist=await api(base+"/checklists",{name:"Checklist do contrato "+mark,systemKind:"CFTV",questions:"Conferir cobertura"},csrf);
    check(checklist.status===201,"Checklist fictício do plano contratado.");
    await click("Cadastrar plano preventivo");
    await until(`location.pathname.endsWith('/preventivas/novo') && document.querySelector('[name="Input.SystemId"]')?.value===${JSON.stringify(system)}`,
        "Plano preenchido com o sistema coberto");
    const technician=await js("document.querySelector('[name=\"Input.TechnicianId\"]')?.options[1]?.value");
    check(technician,"Responsável disponível para a visita.");
    const calendar=(await api(base+"/agenda?inicio="+day(2)+"&fim="+day(8)+"&tecnico="+technician+"&size=100")).data;
    const nextDate=Array.from({length:7},(_,index)=>day(index+2)).find(date=>{
        const start=Date.parse(date+"T18:35:00-03:00");
        return calendar.every(({visit})=>visit.cancelled || Date.parse(visit.ends)<=start || Date.parse(visit.starts)>=start+3600000);
    });
    check(nextDate,"Horário livre para a visita de teste.");
    await fill({"Input.Name":"Preventiva da cobertura "+mark,"Input.ChecklistId":checklist.data.id,"Input.TechnicianId":technician,
        "Input.NextDate":nextDate,"Input.StartTime":"18:35"});
    await click("Salvar");
    await until(`location.pathname.endsWith('/preventivas') && !!document.querySelector('main a[href=${JSON.stringify(contract)}]')`,
        "Plano salvo com vínculo visível no detalhe");
    await click("Programar próxima visita");
    await until("location.pathname.endsWith('/agenda') && !!document.querySelector('main [name=id]')","Visita vinculada aberta na agenda");
    await go(contract);
    check(await js(`document.querySelector('main')?.innerText.includes(${JSON.stringify("Preventiva da cobertura "+mark)})`),
        "Plano e histórico disponíveis no contrato.");
    console.log("browser seguranca contrato, mesmo formulário, ativação e visita preventiva em tela estreita ok");
}

async function browserWaterPricing() {
    const root = "/agua-e-gas", base = root+"/api/v1", rates = root+"/precos";
    const stamp = randomUUID().slice(0,8), district = "Jardim QA "+stamp;
    const csrf = (await api(base+"/contexto")).data.csrf;
    const stock = await api(base+"/cadastros",{code:"QA"+stamp,name:"Galão QA "+stamp,balance:9,price:17},csrf);
    check(stock.status===201,"Produto de Água e Gás para testar a tabela.");
    await go(root+"/mapa");
    await js(`Array.from(document.querySelectorAll("main a")).find(link=>link.pathname===${JSON.stringify(rates)}).click()`);
    await until("location.pathname.endsWith('/precos') && document.querySelector('main h1')?.innerText.includes('áreas atendidas')","Acesso à tabela pelo mapa");
    const click = label => js(`Array.from(document.querySelectorAll("main button, main a")).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    const fill = values => js(`(() => {
        const form=document.querySelector('main form.form-grid');
        for (const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    const labels = () => js("Array.from(document.querySelectorAll('main form.form-grid label'),label=>label.firstChild.textContent.trim())");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await click("Nova tabela de preços");
        await until("location.pathname.endsWith('/precos/novo') && !!document.querySelector('main .form-grid')","Cadastro em página inteira");
        const initial = await labels();
        await fill({"Input.ProductId":stock.data.id,"Input.District":district,"Input.StartsOn":"2025-01-01",
            "Input.Exchange":"18","Input.WithoutExchange":"23.50","Input.SingleSale":"26","Input.DeliveryFee":"5",Mode:"Sem troca",Quantity:"2"});
        await click("Calcular prévia");
        await until("document.querySelector('main [role=status]')?.innerText.includes('52,00')","Prévia da tabela no navegador");
        await click("Salvar");
        await until(`!!document.querySelector("main .record-form-notice") && document.querySelector("main h2")?.innerText.includes(${JSON.stringify(district)})`,"Tabela salva");
        await click("Editar");
        await until("location.pathname.endsWith('/editar') && document.querySelector('main h1')?.innerText.startsWith('Editar tabela')","Edição em página inteira");
        check(JSON.stringify(initial)===JSON.stringify(await labels()),"Cadastro e edição de tabela têm os mesmos campos na mesma ordem.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de preços cabe na tela estreita.");
        await fill({"Input.Exchange":"20"});
        await click("Salvar");
        await until("document.querySelector('main dl.info')?.innerText.includes('20,00')","Alteração da tabela visível na ficha");

        const [client] = (await api(base+"/clientes")).data;
        const address = await api(base+"/enderecos",{clientId:client.localId,name:"Portaria "+stamp,postalCode:"30140071",
            street:"Rua das Palmeiras",number:"120",district,city:"Belo Horizonte",state:"MG"},csrf);
        check(address.status===201,"Endereço do cliente para o pedido.");
        const create = await api(base+"/ordens",{title:"Pedido QA "+stamp,clientUnit:client.localId,due:"2035-01-01"},csrf);
        check(create.status===201,"Abertura de pedido para o teste de preços.");
        const id = create.data.id, path = base+"/ordens/"+id;
        const order = (await api(path)).data.order;
        const selected = await api(path+"/eventos",{operationId:randomUUID(),version:order.version,stage:"produtos",
            values:{produto:"QA"+stamp,preco:"17",disponivel:"9"}},csrf);
        check(selected.status===200,"Produto escolhido para o pedido.");
        await go(root+"/operacao/pedidos/"+id);
        await fill({field_endereco_pedido:address.data.id,field_modalidade:"Com troca",field_canal:"Telefone",
            field_pagamento_previsto:"Pix",field_quantidade:"2"});
        await click("Calcular prévia");
        await until("document.querySelector('main .form-grid [role=status]')?.innerText.includes('45,00')","Prévia do pedido com a tarifa atual");
        await click("Registrar etapa");
        await until("document.querySelector('main .messages .message')?.innerText.includes('45,00')","Valor confirmado no histórico do pedido");
        await call("Page.reload");
        await until("document.querySelector('main .messages .message')?.innerText.includes('Rua das Palmeiras')","Endereço e valores preservados ao recarregar");
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser agua-e-gas cadastro e edição de preços, prévias e confirmação do pedido em tela estreita ok");
}

async function browserWaterInventory() {
    const root = "/agua-e-gas", base = root+"/api/v1", buy = root+"/compras", ledger = root+"/estoque";
    const stamp = randomUUID().slice(0,8), name = "Fornecedor de teste "+stamp;
    const csrf = (await api(base+"/contexto")).data.csrf;
    const stock = await api(base+"/cadastros",{code:"AG"+stamp,name:"Produto de teste "+stamp,balance:7,price:19},csrf);
    check(stock.status===201,"Produto para receber compra no estoque.");
    const click = text => js(`Array.from(document.querySelectorAll('main a,main button')).find(item=>item.innerText.trim()===${JSON.stringify(text)}).click()`);
    const fill = (selector, values) => js(`(() => {
        const form=document.querySelector(${JSON.stringify(selector)});
        for (const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    const editFields = () => js("Array.from(document.querySelectorAll('main form.form-grid label'),label=>label.firstChild.textContent.trim())");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(buy);
        await click("Fornecedores");
        await until("location.pathname.endsWith('/fornecedores')","Lista de fornecedores");
        await click("Novo fornecedor");
        await until("location.pathname.endsWith('/fornecedores/novo') && !!document.querySelector('main form.form-grid')","Formulário do fornecedor");
        const supplierFields = await editFields();
        await fill("main form.form-grid",{"Input.Name":name,"Input.Phone":"31 3333-1200"});
        await click("Salvar");
        await until("document.querySelector('main .record-form-notice')?.innerText==='Fornecedor salvo.'","Fornecedor persistido");
        await click("Editar");
        await until("location.pathname.endsWith('/editar')","Editor do fornecedor");
        check(JSON.stringify(await editFields())===JSON.stringify(supplierFields),"Fornecedor usa o mesmo formulário em cadastro e edição.");
        await fill("main form.form-grid",{"Input.Phone":"31 3333-3400"});
        await click("Salvar");
        await until("document.querySelector('main dl.info')?.innerText.includes('31 3333-3400')","Telefone atualizado na ficha");
        await click("Cadastrar compra deste fornecedor");
        await until("location.pathname.endsWith('/compras/novo') && !!document.querySelector('main [name=\"Input.SupplierId\"]')","Cadastro de compra pela ficha do fornecedor");
        const purchaseFields = await editFields();
        check(await js("!!document.querySelector('main [name=\"Input.SupplierId\"]').value"),"Fornecedor da origem preenchido.");
        await fill("main form.form-grid",{"Input.ProductId":stock.data.id,"Input.Quantity":"5","Input.Value":"42,50","Input.Expected":"2030-02-01"});
        await click("Salvar");
        await until("document.querySelector('main .record-form-notice')?.innerText==='Compra salva.'","Compra aberta sem entrada no estoque");
        await click("Editar compra");
        await until("location.pathname.endsWith('/editar')","Editor da compra");
        check(JSON.stringify(await editFields())===JSON.stringify(purchaseFields),"Compra usa o mesmo formulário em cadastro e edição.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário cabe na tela estreita.");
        await fill("main form.form-grid",{"Input.Quantity":"6"});
        await click("Salvar");
        await until("document.querySelector('main dl.info')?.innerText.includes('6 un.')","Quantidade atualizada");
        await click("Prévia de recebimento");
        await until("Array.from(document.querySelectorAll('main [role=status]')).some(row=>row.innerText.includes('13 un.'))","Prévia com saldo após entrada");
        await click("Confirmar recebimento");
        await until("document.querySelector('main h2')?.innerText.includes('Recebida')","Compra recebida e vinculada ao estoque");
        await click("Consultar entrada no estoque");
        await until("document.querySelector('main h2')?.innerText.includes('Compra') && document.querySelector('main dl.info')?.innerText.includes('13 un.')",
            "Movimento da compra com saldo persistido");
        await go(ledger+"?produto="+stock.data.id);
        await click("Ajustar estoque");
        await until("location.pathname.endsWith('/estoque/ajustar') && !!document.querySelector('main [name=\"Input.Reason\"]')","Formulário de ajuste iniciado pelo estoque");
        await fill("main form.form-grid",{"Input.Direction":"Saída","Input.Quantity":"2","Input.Reason":"Conferência de estoque "+stamp});
        await click("Calcular prévia");
        await until("document.querySelector('main [role=status]')?.innerText.includes('11 un.')","Prévia do ajuste");
        await click("Confirmar ajuste");
        await until("document.querySelector('main h2')?.innerText.includes('Ajuste') && document.querySelector('main dl.info')?.innerText.includes('11 un.')","Ajuste persistido");
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser agua-e-gas fornecedor, compra, recebimento, histórico e ajuste de estoque em tela estreita ok");
}

async function browserWaterVessels() {
    const root = "/agua-e-gas", base = root+"/api/v1", vessels = root+"/vasilhames", loans = root+"/comodato";
    const stamp = randomUUID().slice(0,8), label = "Galao teste "+stamp;
    const [client] = (await api(base+"/clientes")).data;
    const click = text => js(`Array.from(document.querySelectorAll('main a,main button')).find(item=>item.innerText.trim()===${JSON.stringify(text)}).click()`);
    const fill = (selector, values) => js(`(() => {
        const form=document.querySelector(${JSON.stringify(selector)});
        for (const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid label'),label=>label.firstChild.textContent.trim())");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(vessels);
        await click("Tipos de vasilhame");
        await until("document.querySelector('main h1')?.innerText==='Tipos de vasilhame'","Lista de tipos");
        await click("Novo tipo de vasilhame");
        await until("location.pathname.endsWith('/tipos/novo') && !!document.querySelector('main input[name=\"Input.Name\"]')","Cadastro de tipo");
        await fill("main form.form-grid",{"Input.Name":label});
        await click("Salvar");
        await until("location.pathname.endsWith('/editar') && document.querySelector('main .record-form-notice')?.innerText.includes('salvo')","Tipo salvo");
        const type = (await api(base+"/vasilhames/tipos")).data.find(item=>item.name===label);
        check(type?.id,"Tipo persistido.");
        await go(vessels);
        await click("Registrar movimento");
        await until("location.pathname.endsWith('/vasilhames/novo') && !!document.querySelector('main form.form-grid')","Formulário de movimento");
        await fill("main form.form-grid",{"Input.Client":client.localId,"Input.Type":type.id,"Input.Quantity":"2","Input.Condition":"Casco de teste"});
        await click("Prévia de movimentação");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('2 un.')","Prévia com saldo de cascos");
        await click("Confirmar movimento");
        await until("document.querySelector('main h2')?.innerText.includes('Casco pendente')","Pendência gravada");
        await click("Registrar retorno");
        await until("location.pathname.endsWith('/vasilhames/novo') && document.querySelector('main [name=\"Input.Kind\"]')?.value==='Retorno'","Retorno iniciado pela ficha");
        await click("Prévia de movimentação");
        await until("document.querySelector('main form [role=status] strong')?.innerText==='1 un.'","Prévia do retorno parcial");
        await click("Confirmar movimento");
        await until("document.querySelector('main h2')?.innerText.includes('Retorno')","Retorno gravado");

        await go(loans+"?cliente="+client.localId+"&vasilhame="+type.id);
        await click("Novo comodato");
        await until("location.pathname.endsWith('/comodato/novo') && !!document.querySelector('main form.form-grid')","Cadastro de comodato");
        const initial = await fields();
        await fill("main form.form-grid",{"Input.Quantity":"3","Input.Responsible":"Responsável de teste","Input.Due":"2030-02-01",
            "Input.ReplacementValue":"87,00","Input.Terms":"Termo fictício do navegador"});
        await click("Prévia da ficha");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('87,00')","Prévia da ficha do comodato");
        await click("Salvar");
        await until("document.querySelector('main h2')?.innerText.includes('Rascunho')","Ficha de comodato salva");
        await click("Editar comodato");
        await until("location.pathname.endsWith('/editar')","Editor de comodato");
        check(JSON.stringify(initial)===JSON.stringify(await fields()),"Cadastro e edição de comodato usam os mesmos campos.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de comodato cabe em tela estreita.");
        await fill("main form.form-grid",{"Input.Quantity":"4"});
        await click("Salvar");
        await until("document.querySelector('main dl.info')?.innerText.includes('4 un.')","Quantidade editada na ficha");
        await click("Prévia da entrega");
        await until("document.querySelector('main form [role=status] strong')?.innerText==='4 un.'","Prévia da entrega de comodato");
        await click("Confirmar entrega");
        await until("document.querySelector('main h2')?.innerText.includes('Em aberto')","Entrega de comodato confirmada");
        check(await js(`fetch(Array.from(document.querySelectorAll('main a')).find(a=>a.innerText==='Baixar termo em PDF').href)
            .then(response=>response.text()).then(content=>content.startsWith('%PDF')&&content.includes('Termo fict'))`),"Termo privado disponível.");
        await fill("main form.form-grid",{"Return.Quantity":"2","Return.Condition":"Bom estado"});
        await click("Prévia da devolução");
        await until("document.querySelector('main form [role=status] strong')?.innerText==='2 un.'","Prévia da devolução");
        await click("Confirmar devolução");
        await until("document.querySelector('main [role=status]')?.innerText==='Devolução registrada.'","Devolução confirmada");
        await call("Page.reload");
        await until("document.querySelector('main dl.info')?.innerText.includes('Restante em comodato\\n2 un.') && document.querySelector('main ul a')?.innerText.includes('Retorno')",
            "Saldo e histórico de comodato persistidos");
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser agua-e-gas tipos de vasilhame, retorno, comodato, termo PDF e devolução em tela estreita ok");
}

async function browserWaterSupply() {
    const root = "/agua-e-gas", base = root+"/api/v1", page = root+"/contratos";
    const stamp = randomUUID().slice(0,8), code = "CF"+stamp.toUpperCase();
    const csrf = (await api(base+"/contexto")).data.csrf;
    const stock = await api(base+"/cadastros",{code,name:"Produto contratado "+stamp,balance:8,price:65},csrf);
    check(stock.status===201,"Produto contratado criado.");
    const [client] = (await api(base+"/clientes")).data;
    const address = await api(base+"/enderecos",{clientId:client.localId,name:"Contrato "+stamp,postalCode:"30140071",
        street:"Rua da distribuidora",number:"20",district:"Centro",city:"Belo Horizonte",state:"MG"},csrf);
    check(address.status===201,"Endereço da entrega criado.");
    const click = label => js(`Array.from(document.querySelectorAll('main a,main button')).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    const fill = values => js(`(() => {
        const form=document.querySelector('main form.form-grid');
        for (const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid label'),label=>label.firstChild.textContent.trim())");
    let orderId;
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(root+"/mapa");
        await click("Contratos de fornecimento");
        await until("location.pathname.endsWith('/contratos') && document.querySelector('main h1')?.innerText==='Contratos de fornecimento'","Contratos pelo mapa do segmento");
        await click("Novo contrato");
        await until("location.pathname.endsWith('/contratos/novo') && !!document.querySelector('main form.form-grid')","Cadastro em página inteira");
        const initial = await fields();
        await fill({"Input.Client":client.localId,"Input.Product":stock.data.id,"Input.Quantity":"2","Input.UnitPrice":"9,50",
            "Input.DeliveryFee":"2","Input.PeriodAmount":"85","Input.Terms":"Termos de teste "+stamp});
        await click("Prévia de contrato");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('21,00')","Prévia com total da entrega");
        await click("Salvar");
        await until("document.querySelector('main h2')?.innerText.includes('Rascunho')","Contrato salvo");
        await click("Editar contrato");
        await until("location.pathname.endsWith('/editar') && document.querySelector('main h1')?.innerText.startsWith('Editar contrato')","Edição em página inteira");
        check(JSON.stringify(initial)===JSON.stringify(await fields()),"Cadastro e edição de contrato usam os mesmos campos.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário cabe em tela estreita.");
        await fill({"Input.UnitPrice":"9,75"});
        await click("Salvar");
        await until("document.querySelector('main dl.info')?.innerText.includes('21,50')","Alteração persistida");
        await click("Ativar contrato");
        await until("document.querySelector('main h2')?.innerText.includes('Vigente')","Contrato ativo");
        const contractPath = await js("location.pathname");
        check(await js(`fetch(Array.from(document.querySelectorAll('main a')).find(a=>a.innerText==='Baixar contrato em PDF').href)
            .then(response=>response.text()).then(content=>content.startsWith('%PDF')&&content.includes('Termos de teste'))`),"Contrato privado em PDF.");
        await js("document.querySelector('#faturamento-periodico summary').click()");
        await click("Salvar configuração");
        await until("location.pathname==="+JSON.stringify(contractPath)+" && !!document.querySelector('#faturamento-periodico input[name=period]')",
            "Primeira competência pronta para gerar após a configuração manual");
        await js("document.querySelector('#faturamento-periodico input[name=period]').form.querySelector('button').click()");
        await until("!!document.querySelector('#faturamento-periodico table a')","Cobrança gerada no histórico do contrato");
        await js("document.querySelector('#faturamento-periodico table a').click()");
        await until("location.pathname.includes('/contas-a-receber/') && document.querySelector('main dl.info')?.innerText.includes('85,00')",
            "Título privado com valor fixo da competência");
        check(await js(`!!document.querySelector('main a[href=${JSON.stringify(contractPath)}]')`),"Vínculo de volta ao contrato.");
        await go(contractPath);
        await until("!!document.querySelector('#faturamento-periodico table a')","Histórico preservado ao carregar a ficha novamente");
        await click("Iniciar pedido");
        await until("location.pathname.endsWith('/ordens/novo') && !!document.querySelector('main input[name=contrato]')","Pedido a partir do contrato");
        await click("Salvar");
        await until("/\\/ordens\\/[a-f0-9-]{36}$/.test(location.pathname) && document.querySelector('main h1')?.innerText.includes('Pedido de fornecimento')","Pedido criado com o cliente do contrato");
        orderId = await js("location.pathname.split('/').pop()");
        const order = base+"/ordens/"+orderId;
        await go(root+"/operacao/produtos/"+orderId);
        await until(`document.querySelector('main [name=field_produto]')?.value===${JSON.stringify(code)}`,"Produto do contrato sugerido");
        const select = await api(order+"/eventos",{operationId:randomUUID(),version:(await api(order)).data.order.version,
            stage:"produtos",values:{produto:code,preco:"0",disponivel:"0"}},csrf);
        check(select.status===200,"Produto vinculado ao pedido.");
        await go(root+"/operacao/pedidos/"+orderId);
        await until("document.querySelector('main [name=field_quantidade]')?.value==='2' && !!document.querySelector('main [name=field_endereco_pedido]')","Quantidade do contrato sugerida");
        await fill({field_endereco_pedido:address.data.id,field_modalidade:"Sem troca",field_canal:"Telefone",field_pagamento_previsto:"Pix"});
        await click("Calcular prévia");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('21,50')","Pedido usa o valor combinado");
        await click("Registrar etapa");
        await until("document.querySelector('main .messages .message')?.innerText.includes('21,50')","Resultado confirmado no histórico");
        await go(contractPath);
        await until(`!!document.querySelector('main a[href$=${JSON.stringify("/ordens/"+orderId)}]')`,"Contrato mostra o pedido vinculado");
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser agua-e-gas contrato, faturamento por período, recebível e pedido com preço combinado em tela estreita ok");
    return orderId;
}

async function browserWaterFiscal(id) {
    const root = "/agua-e-gas", order = root+"/ordens/"+id, fiscal = root+"/fiscal";
    const click = label => js(`Array.from(document.querySelectorAll('main a,main button')).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid label'),label=>label.firstChild.textContent.trim())");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(order);
        await click("Preparar documento fiscal");
        await until(`location.pathname===${JSON.stringify(fiscal+"/novo")} && document.querySelector('main select[name="Input.Source"]')?.value===${JSON.stringify("pedido:"+id)}`,
            "Origem fiscal preenchida pela entrega");
        const labels = await fields();
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário fiscal cabe em tela estreita.");
        await click("Gerar prévia");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('21,50')","Prévia com o valor confirmado na entrega");
        await click("Salvar");
        await until("document.querySelector('main h2')?.innerText.includes('Rascunho')","Rascunho disponível na carteira fiscal");
        const record = await js("location.pathname");
        await click("Editar documento");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição fiscal em página inteira");
        check(JSON.stringify(labels)===JSON.stringify(await fields()),"Criação e edição fiscal exibem os mesmos campos.");
        await click("Cancelar");
        await until("location.pathname==="+JSON.stringify(record),"Retorno à ficha fiscal");
        await click("Simular homologação");
        await until("document.querySelector('#retornos-fiscais table')?.innerText.includes('Conferido no teste')","Histórico da simulação persistido");
        check(await js("fetch(document.querySelector('#retornos-fiscais table a').href).then(r=>r.text()).then(pdf=>pdf.startsWith('%PDF') && pdf.includes('SEM VALOR FISCAL'))"),
            "Prévia privada da tentativa identificada como sem valor fiscal.");
        await click("Abrir operação de origem");
        await until("location.pathname==="+JSON.stringify(order),"O documento mantém o pedido de origem");
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser agua-e-gas preparação fiscal, formulário compartilhado, retorno simulado e prévia privada em tela estreita ok");
}

async function browserWaterFinance(id) {
    const root = "/agua-e-gas", base = root+"/api/v1", order = base+"/ordens/"+id;
    const csrf = (await api(base+"/contexto")).data.csrf, mark = randomUUID().slice(0,8);
    const {clientUnitId} = (await api(order)).data.order;
    const clientBalance = base+"/contas-a-receber/clientes/"+clientUnitId;
    const before = await api(clientBalance);
    check(before.ok,"Saldo anterior do cliente disponível.");
    const expectedOpen = new Intl.NumberFormat("pt-BR",{minimumFractionDigits:2,maximumFractionDigits:2}).format(before.data.open+11.5);
    const advance = async (stage,values) => {
        const version = (await api(order)).data.order.version;
        check((await api(order+"/eventos",{operationId:randomUUID(),version,stage,values},csrf)).status===200,"Etapa "+stage+" confirmada.");
    };
    await advance("separacao",{quantidade:"2",separador:"Operador fictício"});
    await advance("rotas",{parada:"1"});
    await advance("entregas",{entregue:"2",cascos:"0",recebedor:"Pessoa fictícia"});
    const date = new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"});
    const due = date.format(new Date(Date.now()+7*86400000));
    const click = label => js(`Array.from(document.querySelectorAll('main a,main button')).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    const fill = values => js(`(() => {
        const form=document.querySelector('main form.form-grid');
        for (const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid label'),label=>label.firstChild.textContent.trim())");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(root+"/operacao/receber/"+id);
        await fill({field_valor:"0",field_meio:"A prazo",field_vencimento:due});
        await click("Revisar recebível");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('21,50')","Prévia da venda a prazo com o total pactuado");
        await click("Registrar etapa");
        await until("Array.from(document.querySelectorAll('main a')).some(link=>link.innerText.includes('Abrir cobrança vinculada'))","Recebível criado pela etapa");
        await click("Abrir cobrança vinculada");
        await until("document.querySelector('main h1')?.innerText==='Recebíveis e venda a prazo'","Ficha do recebível aberta");
        const title = await js("location.pathname");
        await click("Registrar recebimento");
        await until("location.pathname.endsWith('/baixar') && !!document.querySelector('main form.form-grid')","Formulário de baixa");
        await fill({Amount:"10",Method:"Pix",Reference:"Baixa fictícia "+mark});
        await click("Prévia de baixa");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('11,50')","Saldo após baixa parcial");
        await click("Salvar");
        await until(`location.pathname===${JSON.stringify(title)} && document.querySelector('main dl.info')?.innerText.includes('11,50')`,"Baixa persistida");
        await click("Ver saldo do cliente");
        await until(`document.querySelector('main h2')?.innerText.startsWith('Saldo de') && document.querySelector('main dl.info dd')?.innerText.includes(${JSON.stringify(expectedOpen)})`,
            "Saldo do cliente atualizado");

        await go(root+"/financeiro");
        await until("document.querySelector('main h1')?.innerText==='Caixa, despesas e pagamentos'","Caixa pelo endereço financeiro");
        check(await js(`document.querySelector('main table')?.innerText.includes(${JSON.stringify(mark)})`),"Caixa mostra a baixa efetuada.");
        await click("Novo lançamento");
        await until("location.pathname.endsWith('/caixa/novo') && !!document.querySelector('main form.form-grid')","Despesa em página inteira");
        const original = await fields();
        await fill({Kind:"Saída avulsa",Amount:"8",Description:"Despesa de teste "+mark});
        await click("Prévia do lançamento");
        await until("document.getElementById('previa-avulso')?.innerText==='Prévia do lançamento'","Prévia da despesa no caixa");
        await click("Salvar");
        await until("document.querySelector('main .record-form-notice')?.innerText.includes('salvo')","Despesa registrada");
        await click("Editar lançamento");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição da despesa");
        check(JSON.stringify(original)===JSON.stringify(await fields()),"Despesa usa os mesmos campos no cadastro e na edição.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Editor do caixa cabe em tela estreita.");
        await fill({Amount:"9"});
        await click("Salvar");
        await until("document.querySelector('main dl.info')?.innerText.includes('9,00')","Edição da despesa persistida");
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser agua-e-gas venda a prazo, baixa parcial, saldo do cliente e formulário compartilhado do caixa em tela estreita ok");
}

async function browserWaterRouteCost(order) {
    const page = "/agua-e-gas/simulador", linked = page+"?pedido="+order;
    const click = label => js(`Array.from(document.querySelectorAll('main a,main button')).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go("/agua-e-gas/ferramentas");
        await click("Custo e margem da rota");
        await until(`location.pathname===${JSON.stringify(page)} && document.querySelector('main form [name="Input.Distance"]')?.value==='28'`,"Exemplo acessível pela roteirização de entregas");
        await click("Ver cenário comparativo");
        await until("['475,07','470,40'].every(value=>document.querySelector('main .table-scroll')?.innerText.includes(value))","Comparação dos dois preços de diesel");
        await browserWaterRouteSharing();
        await click("Restaurar valores de exemplo");
        await until("!document.querySelector('#comparativo') && document.querySelector('main form [name=\"Input.Units\"]')?.value==='36'","Restauração do exemplo");

        await go("/agua-e-gas/operacao/fechamento/"+order);
        await click("Custo e margem da rota");
        await until(`location.pathname+location.search===${JSON.stringify(linked)} && document.querySelector('main .panel')?.innerText.includes('Entrega confirmada')`,"Simulador abre com a entrega confirmada");
        check(await js(`(() => {
            const form=document.querySelector('main form.form-grid');
            return form.elements['Input.Revenue'].value==='21,5' && form.elements['Input.Units'].value==='2' && form.elements['Input.Stops'].value==='1';
        })()`),"O total e a quantidade entregues preenchem o simulador");
        await js(`(() => {
            const form=document.querySelector('main form.form-grid');
            for (const [name,value] of Object.entries({Distance:'12',Consumption:'6',Diesel:'6,20',UnitCost:'4'})) form.elements['Input.'+name].value=value;
        })()`);
        await click("Ver cenário comparativo");
        await until("document.querySelector('#comparativo') && document.querySelector('main .table-scroll')?.innerText.includes('1,10')","Resultado recalculado para a entrega selecionada");
        await click("Abrir pedido de origem");
        await until(`location.pathname===${JSON.stringify("/agua-e-gas/operacao/fechamento/"+order)}`,"Simulação retorna à ordem");
    } finally { await call("Emulation.clearDeviceMetricsOverride"); }
}

async function browserWaterRouteSharing() {
    const pdf = await js(`(async () => {
        const button=document.querySelector('[data-route-pdf]');
        const response=await fetch(button.formAction,{method:'POST',body:new FormData(button.form)});
        if (!response.ok || response.headers.get('content-type')!=='application/pdf' || response.headers.get('cache-control')!=='no-store') return null;
        const bytes=new Uint8Array(await response.arrayBuffer());
        return btoa(String.fromCharCode(...bytes));
    })()`);
    check(pdf?.startsWith("JVBER"),"O botão exporta o comparativo em PDF privado");
    await js(`(() => {
        Object.defineProperty(navigator,'canShare',{configurable:true,value:data=>data.files?.[0]?.type==='application/pdf'});
        Object.defineProperty(navigator,'share',{configurable:true,value:async ({title,files})=>{
            if (window.cancelRouteShare) throw new DOMException('','AbortError');
            const bytes=new Uint8Array(await files[0].arrayBuffer());
            window.sharedRouteSummary={title,name:files[0].name,bytes:btoa(String.fromCharCode(...bytes))};
        }});
        document.querySelector('[data-route-share]').click();
    })()`);
    await until("!document.querySelector('[data-route-share-open]').hidden","O PDF pronto habilita a escolha do aplicativo");
    await js("document.querySelector('[data-route-share-open]').click()");
    await until("!!window.sharedRouteSummary","Arquivo entregue ao recurso de compartilhamento simulado");
    const shared = await js("window.sharedRouteSummary");
    check(shared.title==="Custo e margem da rota" && shared.name==="custo-e-margem-da-rota.pdf" && shared.bytes===pdf,
        "O arquivo compartilhado é idêntico ao download da prévia");
    await js("window.cancelRouteShare=true; document.querySelector('[data-route-share-open]').click()");
    await until("!document.querySelector('[data-route-share-open]').disabled && !document.querySelector('[data-route-share-download]').hidden",
        "Cancelar a escolha de aplicativo mantém o PDF disponível");
    await js("Object.defineProperty(navigator,'canShare',{configurable:true,value:()=>false}); document.querySelector('[data-route-share]').click()");
    await until(`document.querySelector('[data-route-share-open]').hidden &&
        document.querySelector('[data-route-share-download]').href.startsWith('blob:') &&
        document.querySelector('[data-route-share-status]').textContent.includes('Baixe o PDF')`,"Sem suporte nativo, o usuário pode baixar o anexo");
    await js(`(() => {
        const field=document.querySelector('[name="Input.Stops"]');
        field.value='19';
        field.dispatchEvent(new Event('input',{bubbles:true}));
    })()`);
    check(await js(`document.querySelector('[data-route-share]').disabled &&
        !document.querySelector('[data-route-share-download]').hasAttribute('href') &&
        document.querySelector('[data-route-share-status]').textContent.includes('Calcule o comparativo')`),
        "Alterar a simulação invalida o arquivo preparado");
    console.log("browser agua-e-gas resumo idêntico ao PDF, compartilhamento simulado, alternativa e invalidação ok");
}

async function browserWaterPublicOrder() {
    const root = "/agua-e-gas", page = root+"/link-pedido", apiRoot = root+"/api/v1";
    const mark = randomUUID().slice(0,8), label = "Pedido pelo portal "+mark;
    const district = "Bairro do pedido "+mark, customer = "Recebedor do portal "+mark;
    const csrf = (await api(apiRoot+"/contexto")).data.csrf;
    const day = new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(new Date());
    const product = await api(apiRoot+"/cadastros",{code:"WP"+mark,name:"Galão QA "+mark,balance:5,price:19},csrf);
    check(product.status===201,"Produto fictício disponível no catálogo.");
    const rate = await api(apiRoot+"/precos",{productId:product.data.id,district,startsOn:day,exchange:"18",withoutExchange:"25",singleSale:"20",deliveryFee:"5"},csrf);
    check(rate.status===201,"Preço por bairro preparado para o catálogo.");
    const click = value => js(`Array.from(document.querySelectorAll('main a,main button')).find(item=>item.innerText.trim()===${JSON.stringify(value)}).click()`);
    const fill = values => js(`(() => {
        const form=document.querySelector('main form.form-grid');
        for (const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    const fields = () => js("Array.from(document.querySelector('main form.form-grid').elements).filter(field=>field.name && field.type!=='hidden').map(field=>field.name)");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(root+"/operacao/pedidos");
        await click("Solicitações recebidas pelo link");
        await until(`location.pathname===${JSON.stringify(page)} && location.search.includes('solicitacoes')`,"Pedidos da filial abrem solicitações do portal");
        await click("Links publicados");
        await until("Array.from(document.querySelectorAll('main a')).some(item=>item.innerText.trim()==='Cadastrar link')","Lista de links publicada");
        await click("Cadastrar link");
        await until("location.pathname.endsWith('/link-pedido/novo') && !!document.querySelector('main form.form-grid')","Formulário próprio de cadastro");
        const createFields = await fields();
        await fill({"Input.Reference":label,"Input.Placement":"Cartaz de QA"});
        await js(`document.querySelector('input[name="Input.Products"][value="${product.data.id}"]').checked=true`);
        await click("Salvar");
        await until("!!document.querySelector('main [data-water-public-address]')","Ficha com link publicado e QR");
        const detail = await js("location.pathname");
        check(await js("document.querySelector('main .water-public-qr img')?.naturalWidth > 0"),"QR renderizado no celular.");
        const publicPage = await js("new URL(document.querySelector('main [data-water-public-address]').value).pathname");
        await click("Editar");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição em página inteira");
        check(JSON.stringify(await fields())===JSON.stringify(createFields),"Cadastro e edição usam a mesma ordem dos campos.");
        check(await js(`document.querySelector('input[name="Input.Products"][value="${product.data.id}"]').checked`),"Produto publicado mantido na edição.");
        await click("Cancelar");
        await until(`location.pathname===${JSON.stringify(detail)}`,"Cancelamento retorna à mesma ficha");

        await go(publicPage);
        await fill({"Input.Product":product.data.id,"Input.Quantity":"2","Input.Customer":customer,"Input.Phone":"31 90000-0000",
            "Input.Street":"Rua fictícia","Input.Number":"14","Input.District":district,"Input.City":"Belo Horizonte","Input.State":"MG"});
        await click("Prévia de pedido");
        await until("document.querySelector('main [role=status]')?.innerText.includes('41,00')","Prévia de preço e taxa no catálogo público");
        await click("Enviar pedido");
        await until("document.querySelector('main [role=status]')?.innerText.includes('Solicitação recebida')","Protocolo público gerado");
        const protocol = await js("document.querySelector('main [role=status] strong')?.innerText");
        check(/^PP\d{3}$/.test(protocol),"Protocolo curto exibido ao cliente.");
        await go(page+"?guia=solicitacoes&q="+protocol);
        await click(protocol);
        await until("document.querySelector('main h1')?.innerText.startsWith('Pedido público')","Ficha na fila de solicitações");
        const requestPage = await js("location.pathname");
        await click("Cadastrar cliente");
        await until("location.pathname.endsWith('/clientes/novo') && !!document.querySelector('main form.form-grid')","Cadastro do cliente iniciado na solicitação");
        check(await js(`document.querySelector('main input[name=name]').value===${JSON.stringify(customer)}`),"Nome fictício reaproveitado no cadastro.");
        await click("Cancelar");
        await until(`location.pathname===${JSON.stringify(requestPage)}`,"Cancelar o cadastro retorna à solicitação");
        await click("Cadastrar cliente");
        await until("location.pathname.endsWith('/clientes/novo') && !!document.querySelector('main form.form-grid')","Cadastro reaberto");
        await click("Salvar");
        await until(`location.pathname===${JSON.stringify(requestPage)} && !!document.querySelector('main select[name=cliente]')?.value`,"Cliente cadastrado volta selecionado na solicitação");
        await click("Aceitar e abrir ordem");
        await until(`location.pathname.includes('/operacao/produtos/') && document.querySelector('main input[name=field_produto]')?.value===${JSON.stringify(("WP"+mark).toUpperCase())}`,"Ordem aberta com o produto do link");
        const id = await js("location.pathname.split('/').at(-1)");
        await fill({field_preco:"0",field_disponivel:"0"});
        await click("Registrar etapa");
        await until("document.querySelector('main .record-form-notice')?.innerText.includes('Etapa registrada')","Produto confirmado na ordem");
        await go(root+"/operacao/pedidos/"+id);
        check(await js("document.querySelector('main [name=field_canal]')?.value==='Link de pedido' && document.querySelector('main [name=field_quantidade]')?.value==='2' && !!document.querySelector('main [name=field_endereco_pedido]')?.value"),
            "Canal, quantidade e endereço preservados na etapa do pedido.");
        await click("Calcular prévia");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('41,00')","Preço público reaproveitado na operação");
        console.log("browser agua-e-gas link, QR, catálogo público, cadastro, encaminhamento e cotação em tela estreita ok");
    } finally { await call("Emulation.clearDeviceMetricsOverride"); }
}

async function browserWaterDispatch() {
    const root = "/agua-e-gas", base=root+"/api/v1", mark=randomUUID().slice(0,8), code=("DR"+mark).toUpperCase();
    const csrf=(await api(base+"/contexto")).data.csrf;
    const day=new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(new Date());
    const product=await api(base+"/cadastros",{code,name:"Item de rota "+mark,balance:8,price:18},csrf);
    const client=await api(base+"/clientes",{name:"Cliente de despacho "+mark,address:"Rua fictícia, 18 · Belo Horizonte/MG"},csrf);
    check(product.status===201 && client.status===201,"Produto e cliente de expedição preparados.");
    const created=await api(base+"/ordens",{title:"Rota de entrega "+mark,clientUnit:client.data.id,due:day},csrf);
    check(created.status===201,"Pedido fictício criado.");
    const id=created.data.id, order=base+"/ordens/"+id, codeOrder=(await api(order)).data.order.number;
    const advance = async (stage,values) => {
        const version=(await api(order)).data.order.version;
        check((await api(order+"/eventos",{operationId:randomUUID(),version,stage,values},csrf)).status===200,"Etapa preparada "+stage);
    };
    await advance("produtos",{produto:code,preco:"0",disponivel:"0"});
    await advance("pedidos",{quantidade:"2",taxa:"5"});
    const click = text => js(`Array.from(document.querySelectorAll('main a,main button')).find(node=>node.innerText.trim()===${JSON.stringify(text)}).click()`);
    const fill = values => js(`(() => {
        const form=document.querySelector('main form.form-grid');
        for(const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    const fields = () => js("Array.from(document.querySelector('main form.form-grid').elements).filter(node=>node.name && node.type!=='hidden').map(node=>node.name)");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(root+"/separacao?q="+codeOrder);
        await click("Conferir separação");
        await until("document.querySelector('main [name=field_quantidade]')?.value==='2' && document.querySelector('main [name=field_quantidade]')?.readOnly","Quantidade do pedido vem preenchida para separação");
        await click("Conferir separação");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('Saldo após a separação 6 un.')","Prévia do saldo de expedição");
        await click("Registrar etapa");
        await until("document.querySelector('main .record-form-notice')?.innerText.includes('Etapa registrada')","Separação confirmada");
        await go(root+"/separacao?situacao=Separado&q="+codeOrder);
        await click("Montar rota");
        await until(`location.pathname.endsWith('/rotas/novo') && document.readyState==='complete'
            && !!document.querySelector('main textarea[name="Input.Stops"]') && !!document.querySelector('[data-water-route-add="${codeOrder}"]')`,
            "Editor e inclusão de pedidos da rota carregados");
        const createFields = await fields();
        await click("Incluir "+codeOrder);
        await until(`document.querySelector('main textarea[name="Input.Stops"]')?.value===${JSON.stringify(codeOrder)}`,"Pedido separado disponível para a rota");
        const courier=await js("document.querySelector('main select[name=\"Input.Courier\"]').options[1].value");
        await fill({"Input.Courier":courier,"Input.Stops":codeOrder+" | 10:00-11:00","Input.Vehicle":"Veículo QA","Input.Distance":"12,5"});
        await click("Prévia da rota");
        await until("document.querySelector('main section[role=status]')?.innerText.includes('10:00-11:00')","Prévia com janela de entrega");
        await click("Salvar");
        await until("document.querySelector('main .pill')?.innerText==='Programada'","Rota programada");
        check(await js(`!!document.querySelector('main [aria-label="Mapa esquemático das paradas"] a[href$="${id}"]')`),"Mapa da sequência com acesso ao pedido.");
        const route=await js("location.pathname");
        await click("Editar");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main .form-grid')","Edição da rota aberta");
        check(JSON.stringify(await fields())===JSON.stringify(createFields),"Cadastro e edição reutilizam o mesmo formulário.");
        await click("Cancelar");
        await until(`location.pathname===${JSON.stringify(route)}`,"Cancelar volta para a ficha da rota programada");
        await click("Prévia de despacho");
        await until("Array.from(document.querySelectorAll('main h2')).some(node=>node.textContent.includes('Conferir despacho'))","Prévia do despacho aberta");
        await click("Despachar rota");
        await until("document.querySelector('main .pill')?.innerText==='Despachada'","Despacho confirmado");
        await click(codeOrder+" · Confirmar parada");
        await until("document.querySelector('main [name=field_parada]')?.value==='1' && document.querySelector('main [name=field_endereco]')?.value.includes('Rua fictícia')","Sequência e endereço reaproveitados na ordem");
        await click("Registrar etapa");
        await until("document.querySelector('main .record-form-notice')?.innerText.includes('Etapa registrada')","Parada confirmada");
        await go(route);
        await click(codeOrder+" · Registrar entrega");
        await until("!!document.querySelector('main [name=field_entregue]')","Entrega acessível a partir da rota");
        await fill({field_entregue:"2",field_cascos:"0",field_recebedor:"Pessoa fictícia"});
        await click("Registrar etapa");
        await until("document.querySelector('main .record-form-notice')?.innerText.includes('Etapa registrada')","Entrega registrada");
        await go(route);
        await click("Concluir rota");
        await until("document.querySelector('main .pill')?.innerText==='Concluída'","Rota concluída depois da entrega");
        console.log("browser agua-e-gas separação, prévia, rota, despacho e entrega em tela estreita ok");
        await advance("receber",{valor:"20",meio:"Pix"});
        await go(route);
        await click("Conciliação financeira da rota");
        await until("location.pathname.endsWith('/fechamento') && !!document.querySelector('main [name=\"Input.Cash\"]')","Conciliação acessível pela rota concluída");
        await fill({"Input.Cash":"0","Input.Pix":"20,00","Input.Card":"0","Input.OnAccount":"21"});
        await click("Gerar prévia da conciliação");
        await until("document.querySelector('#resumo-rota')?.innerText==='Prévia da conciliação' && !!document.querySelector('input[name=Fingerprint]')?.value","Prévia da conciliação em tela estreita");
        await click("Confirmar conciliação");
        await until("location.search.includes('revisao=1') && document.querySelector('#resumo-rota')?.innerText==='Revisão 1'","Revisão gravada após conferência");
        const files = await js(`(async () => {
            const links = Array.from(document.querySelectorAll('main a'));
            const pdf = await fetch(links.find(node=>node.innerText.trim()==='Baixar PDF da revisão').href).then(result=>result.text());
            const csv = await fetch(links.find(node=>node.innerText.trim()==='Baixar CSV da revisão').href).then(result=>result.text());
            return pdf.startsWith('%PDF') && pdf.includes('21,00') && csv.includes('"A prazo";0,00;0,00;21,00;21,00;0,00');
        })()`);
        check(files,"Arquivos da revisão mostram o mesmo saldo a prazo.");
        await js("document.querySelector('main details summary').click()");
        await fill({reason:"Revisão fictícia de caixa"});
        await click("Reabrir para nova revisão");
        await until("document.querySelector('main .record-form-notice')?.innerText.includes('reaberta') && !!document.querySelector('main [name=\"Input.Cash\"]')","Reabertura libera uma nova conferência e mantém o histórico");
        console.log("browser agua-e-gas conferência do caixa da rota, arquivos, revisão e reabertura em tela estreita ok");
    } finally { await call("Emulation.clearDeviceMetricsOverride"); }
}

async function browserWaterCounter() {
    const root = "/agua-e-gas", base = root+"/api/v1", page = root+"/balcao";
    const mark = randomUUID().slice(0,8), csrf = (await api(base+"/contexto")).data.csrf;
    const product = await api(base+"/cadastros",{code:"BL"+mark,name:"Galão de balcão "+mark,balance:5,price:18.75},csrf);
    check(product.status===201,"Produto de balcão criado.");
    const click = label => js(`Array.from(document.querySelectorAll('main a,main button,main summary')).find(item=>item.innerText.trim()===${JSON.stringify(label)}).click()`);
    const fill = values => js(`(() => {
        const form=document.querySelector('main form.form-grid');
        for (const [name,value] of Object.entries(${JSON.stringify(values)})) form.elements.namedItem(name).value=value;
    })()`);
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(root+"/mapa");
        await click("Vendas de balcão");
        await until("location.pathname.endsWith('/balcao') && document.querySelector('main h1')?.innerText==='Vendas de balcão'","Balcão acessível pelo mapa");
        await go(root+"/cadastros?id="+product.data.id);
        await click("Vender no balcão");
        await until(`location.pathname.endsWith('/balcao/novo') && document.querySelector('main [name="Input.Product"]')?.value===${JSON.stringify(product.data.id)}`,
            "Formulário de página inteira com produto preenchido");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de balcão cabe em tela estreita.");
        await fill({"Input.Quantity":"2","Input.Method":"Pix"});
        await click("Prévia de venda");
        await until("document.querySelector('main form [role=status]')?.innerText.includes('37,50') && document.querySelector('main form [role=status]')?.innerText.includes('3 un.')","Prévia mostra preço-base e saldo resultante");
        await click("Confirmar venda");
        await until("document.querySelector('main h2')?.innerText.includes('Confirmada') && document.querySelector('main dl.info')?.innerText.includes('37,50')","Venda confirmada");
        const sale = await js("location.pathname");
        const code = await js("document.querySelector('main h2').innerText.split(' ')[0]");
        check(await js(`fetch(Array.from(document.querySelectorAll('main a')).find(a=>a.innerText==='Comprovante em PDF').href)
            .then(response=>response.text()).then(content=>content.startsWith('%PDF')&&content.includes(${JSON.stringify(code)}))`),"Comprovante privado da venda.");
        await click("Saída de estoque");
        await until(`location.pathname.includes('/estoque/') && !!document.querySelector('main a[href=${JSON.stringify(sale)}]')`,"Movimento vincula venda de origem");
        await click(code);
        await until(`location.pathname===${JSON.stringify(sale)} && document.querySelector('main h2')?.innerText.includes('Confirmada')`,"Retorno da ficha de estoque para a venda");
        await click("Consultar no caixa");
        await until("location.pathname.endsWith('/caixa') && document.querySelector('main table')?.innerText.includes('37,50')","Caixa mostra entrada da venda à vista");
        await go(sale);
        await click("Cancelar venda");
        await fill({reason:"Devolução fictícia"});
        await click("Confirmar cancelamento");
        await until("document.querySelector('main h2')?.innerText.includes('Cancelada') && Array.from(document.querySelectorAll('main a')).some(link=>link.innerText==='Retorno ao estoque')",
            "Cancelamento e retorno de estoque aparecem na ficha");
        check((await api(base+"/cadastros/"+product.data.id)).data.balance===5,"Saldo de estoque restaurado.");
        await click("Consultar no caixa");
        await until("document.querySelector('main table')?.innerText.includes('Estorno de balcão')","Estorno da entrada aparece no caixa");
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    }
    console.log("browser agua-e-gas balcão, produto de origem, prévia, comprovante, caixa e cancelamento em tela estreita ok");
}

async function browserPestMonitoring() {
    const web = "/dedetizacao", service = web+"/api/v1";
    const stamp = Date.now().toString(36);
    const context = (await api(service+"/contexto")).data;
    const [customer] = (await api(service+"/clientes")).data;
    const name = "Área de demonstração "+stamp;
    const pointName = "Ponto de demonstração "+stamp;
    const click = label => js(`Array.from(document.querySelectorAll('main a')).find(link=>link.innerText.trim()===${JSON.stringify(label)}).click()`);
    const submit = values => js(`(() => {
        const form = document.querySelector('main form.form-grid');
        for (const [key, value] of Object.entries(${JSON.stringify(values)})) form.elements[key].value=value;
        form.requestSubmit();
    })()`);
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid label [name]'),node=>node.name)");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(web+"/areas-pragas");
        await click("Novo cadastro de manejo");
        await until("location.pathname.endsWith('/areas-pragas/novo') && !!document.querySelector('main .form-grid')","Área em página inteira");
        await submit({"Input.Client":customer.localId,"Input.Name":name,"Input.Reference":"AR-"+stamp});
        await until("location.pathname.includes('/areas-pragas/') && !!document.querySelector('main .record-form-notice')","Ficha da área");
        const areaPath = await js("location.pathname");
        await click("Novo ponto da área");
        await until("location.pathname.endsWith('/areas-pragas/novo') && !!document.querySelector('main .form-grid')","Formulário de ponto pela área");
        const originalFields = await fields();
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de manejo excede a largura móvel.");
        await submit({"Input.Name":pointName,"Input.Reference":"PO-"+stamp});
        await until(`location.pathname===${JSON.stringify(areaPath)} && !!document.querySelector('main .record-form-notice')`,"Volta à área após cadastrar um ponto");
        await click((await js(`Array.from(document.querySelectorAll('main a')).find(link=>link.innerText.includes(${JSON.stringify(pointName)})).innerText`)).trim());
        await until("!!document.querySelector('main a[href*=\"mip?ponto=\"]')","Ficha do ponto cadastrado");
        const pointPath = await js("location.pathname");
        const point = pointPath.split("/").at(-1);
        await click("Editar cadastro de manejo");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main .form-grid')","Edição do ponto em página inteira");
        check(JSON.stringify(await fields())===JSON.stringify(originalFields),"Criação e edição do ponto possuem os mesmos campos.");
        await submit({"Input.Notes":"Observação revisada no navegador"});
        await until(`location.pathname===${JSON.stringify(pointPath)} && !!document.querySelector('main .record-form-notice')`,"Volta ao ponto depois de editar");
        const orderResult = await api(service+"/ordens",{title:"Ordem no navegador "+stamp,clientUnit:customer.localId,
            due:new Date(Date.now()+2*86400000).toISOString().slice(0,10)},context.csrf);
        check(orderResult.ok,"Ordem fictícia de Dedetização");
        const orderPath = web+"/ordens/"+orderResult.data.id;
        await go(orderPath);
        await click("Nova despesa da ordem");
        await until("location.pathname.endsWith('/financeiro/novo') && !!document.querySelector('main form.form-grid')",
            "Cadastro de despesa em página inteira a partir da ordem");
        const expenseFields = await fields();
        const expenseName = "Reembolso de campo QA "+stamp;
        const proof = "%PDF-1.4\nComprovante fictício\n%%EOF\n";
        await js(`(() => {
            const picker = new DataTransfer();
            picker.items.add(new File([${JSON.stringify(proof)}], 'reembolso-qa.pdf', {type:'application/pdf'}));
            document.querySelector('main input[type=file]').files = picker.files;
        })()`);
        await submit({Type:"Reembolso",Payee:"Equipe em campo",Description:expenseName,Amount:"42,50"});
        await until(`location.pathname===${JSON.stringify(orderPath)} && document.querySelector('main').innerText.includes('Despesa salva')`,
            "Despesa vinculada e retorno à ordem");
        await click("Despesas da ordem");
        await until(`location.pathname==='/dedetizacao/financeiro' && document.querySelector('main').innerText.includes(${JSON.stringify(expenseName)})`,
            "Lista de despesas no recorte da ordem");
        await js(`Array.from(document.querySelectorAll('main tbody a')).find(link=>link.innerText.includes(${JSON.stringify(expenseName)})).click()`);
        await until("document.querySelector('main a[href*=\"/comprovantes/\"]')?.innerText==='reembolso-qa.pdf'", "Comprovante privado na ficha");
        const expensePath = await js("location.pathname");
        await click("Editar despesa");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição da despesa");
        check(JSON.stringify(await fields())===JSON.stringify(expenseFields),"Cadastro e edição da despesa usam os mesmos campos.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário financeiro cabe na largura móvel.");
        await submit({Reference:"Revisão de comprovante de campo"});
        await until(`location.pathname===${JSON.stringify(expensePath)} && !!document.querySelector('main .record-form-notice')`,"Despesa editada na mesma ficha");
        await js(`(() => {
            const form = document.querySelector('main form[action*="Pagar"]');
            form.elements.Value.value = '10,00';
            form.elements.Method.value = 'Pix';
            form.requestSubmit();
        })()`);
        await until("document.querySelector('main').innerText.includes('Pagamento registrado') && !!document.querySelector('main tbody tr')",
            "Pagamento parcial da despesa com lançamento no histórico");
        await go(orderPath);
        await click("Registrar inspeção de manejo");
        await until("location.pathname.endsWith('/mip/novo') && !!document.querySelector('main .form-grid')","Criação da inspeção diretamente pela ordem");
        const inspectionFields = await fields();
        await submit({"Input.Point":point,"Input.Evidence":"Alto","Input.Action":"Providência demonstrada"});
        await until(`location.pathname===${JSON.stringify(orderPath)} && !!document.querySelector('main .record-form-notice')`,"Volta à ordem após registrar a inspeção");
        await click("Inspeções de manejo da ordem");
        await until("location.pathname.endsWith('/mip') && !!document.querySelector('main tbody a')","Inspeções vinculadas na lista da ordem");
        await js("document.querySelector('main tbody a').click()");
        await until("!!Array.from(document.querySelectorAll('main a')).find(link=>link.innerText.trim()==='Editar inspeção')","Detalhe da inspeção");
        const inspectionUrl = await js("location.pathname+location.search");
        await click("Editar inspeção");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main .form-grid')","Edição da inspeção");
        check(JSON.stringify(await fields())===JSON.stringify(inspectionFields),"Criação e edição da inspeção possuem os mesmos campos.");
        await submit({"Input.Action":"Providência revisada no navegador"});
        await until(`location.pathname+location.search===${JSON.stringify(inspectionUrl)} && !!document.querySelector('main .record-form-notice')`,"Inspeção atualizada no mesmo registro");
        await js("document.querySelector('main button[value=Registrada]').click()");
        await until("document.querySelector('main .pill')?.innerText==='Registrada'","Inspeção confirmada");
        const inspectionId = inspectionUrl.split("?")[0].split("/").at(-1);
        await click("Gerar laudo ou termo");
        await until("location.pathname.endsWith('/laudos/novo') && !!document.querySelector('main form.form-grid')","Documento iniciado pela inspeção");
        check(await js(`document.querySelector('main [name="Input.Inspection"]').value===${JSON.stringify(inspectionId)}`),"Inspeção confirmada preenche o documento.");
        const technician = await js("Array.from(document.querySelectorAll('main [name=\"Input.Responsible\"] option')).find(option=>option.value).value");
        const documentFields = (await fields()).filter(name=>name!=="Input.Kind");
        const title = "Termo de vistoria QA "+stamp;
        await submit({"Input.Kind":"Termo de vistoria","Input.Responsible":technician,"Input.Title":title,"Input.Notes":"Vistoria demonstrada"});
        await until(`location.pathname==='/dedetizacao/laudos' && document.querySelector('main').innerText.includes(${JSON.stringify(title)})`,
            "Documento voltou à central da ordem como rascunho");
        const term = await js(`Array.from(document.querySelectorAll('main tbody a')).find(link=>link.innerText.includes(${JSON.stringify(title)})).pathname`);
        await go(term);
        await click("Editar");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição do termo em página inteira");
        check(JSON.stringify(await fields())===JSON.stringify(documentFields),"Cadastro e edição do termo usam os mesmos campos comuns.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de documentos cabe na largura móvel.");
        await submit({"Input.Notes":"Vistoria revisada no navegador"});
        await until(`location.pathname===${JSON.stringify(term)} && !!document.querySelector('main a[href$="/previa"]')`,"Prévia disponível na ficha");
        await js("document.querySelector('main form[action*=\"Registrar\"]').requestSubmit()");
        await until("document.querySelector('main .pill')?.innerText==='Registrado' && !!document.querySelector('main tbody a[href*=\"/arquivos/\"]')",
            "Termo registrado com PDF preservado no histórico");
        await go(web+"/laudos?ordem="+orderResult.data.id);
        await click("Registrar arquivo recebido");
        await until("location.pathname.endsWith('/laudos/novo') && !!document.querySelector('main input[type=file]')","Rascunho de arquivo recebido");
        const scanned = "Vistoria recebida QA "+stamp;
        const pdf = "%PDF-1.4\nVistoria recebida para teste\n%%EOF\n";
        await js(`(() => {
            const form = document.querySelector('main form.form-grid');
            const picker = new DataTransfer();
            picker.items.add(new File([${JSON.stringify(pdf)}], 'vistoria-recebida-qa.pdf', {type:'application/pdf'}));
            form.elements.Attachment.files = picker.files;
        })()`);
        await submit({"Input.Kind":"Termo de vistoria","Input.Responsible":technician,"Input.Title":scanned,"Input.RevisionLabel":"Original de teste"});
        await until(`location.pathname==='/dedetizacao/laudos' && document.querySelector('main').innerText.includes(${JSON.stringify(scanned)})`,"Anexo salvo e ligado à ordem");
        await js(`Array.from(document.querySelectorAll('main tbody a')).find(link=>link.innerText.includes(${JSON.stringify(scanned)})).click()`);
        await until("document.querySelector('main').innerText.includes('vistoria-recebida-qa.pdf')", "Histórico do arquivo recebido");
        await js("document.querySelector('main form[action*=\"Registrar\"]').requestSubmit()");
        await until("document.querySelector('main .pill')?.innerText==='Registrado'","Arquivo recebido registrado");
        await go(orderPath);
        await click("Relatório de atendimento da ordem");
        await until(`location.pathname.endsWith('/relatorios/atendimento') && location.search.includes(${JSON.stringify(orderResult.data.id)})
            && document.querySelector('main').innerText.includes('Inspeções confirmadas')`,"Indicadores com recorte da ordem");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Relatórios cabem na largura móvel.");
        await click("Receitas e despesas");
        await until(`location.search.includes('visao=financeiro') && document.querySelector('main').innerText.includes(${JSON.stringify(expenseName)})`,
            "A visão financeira mostra o reembolso da mesma ordem");
        await js("document.querySelector('main button[value=previa]').click()");
        await until("location.search.includes('formato=previa') && document.querySelector('main h2')?.innerText==='Prévia de exportação'",
            "Prévia do relatório com os mesmos filtros");
        check(await js("Array.from(document.querySelectorAll('main a')).filter(link=>link.href.includes('formato=')).every(link=>link.href.includes('ordem='))"),
            "O CSV e o PDF conservam o vínculo com a ordem.");
        await go(inspectionUrl);
        await click("Evolução do ponto");
        await until("location.search.includes('ponto=') && !!Array.from(document.querySelectorAll('main h2')).find(heading=>heading.innerText==='Evolução do ponto') && !!document.querySelector('main tbody a')","Histórico recuperado a partir do ponto");
    } finally {
        await call("Emulation.clearDeviceMetricsOverride");
    }
    console.log("browser dedetizacao áreas, ponto, edição móvel, inspeção vinculada à ordem e histórico ok");
    console.log("browser dedetizacao termo de vistoria e arquivo recebido, formulário compartilhado, prévia e registro em tela estreita ok");
    console.log("browser dedetizacao despesa da ordem, cadastro e edição, anexo e pagamento parcial em tela estreita ok");
    console.log("browser dedetizacao relatório de atendimento, receita e prévia de exportação da ordem em tela estreita ok");
}

async function browserPestStock() {
    const web = "/dedetizacao", service = web+"/api/v1";
    const context = (await api(service+"/contexto")).data;
    const stamp = Date.now().toString(36);
    const customer = (await api(service+"/clientes")).data[0];
    const product = await api(service+"/cadastros",{code:"QA-"+stamp,name:"Produto de demonstração "+stamp},context.csrf);
    check(product.ok,"Produto de demonstração criado.");
    const area = await api(service+"/areas-pragas",{client:customer.localId,category:"Área atendida",name:"Área QA "+stamp,reference:"AR-"+stamp},context.csrf);
    const point = await api(service+"/areas-pragas",{client:customer.localId,area:area.data.id,category:"Ponto de monitoramento",name:"Ponto QA "+stamp,
        reference:"PO-"+stamp},context.csrf);
    check(area.ok && point.ok,"Área e ponto fictícios preparados.");
    const pointCode = (await api(service+"/areas-pragas/"+point.data.id)).data.item.code;
    const lotName = "LOTE-"+stamp;
    const click = label => js(`Array.from(document.querySelectorAll('main a')).find(link=>link.innerText.trim()===${JSON.stringify(label)}).click()`);
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid label [name]'),node=>node.name).filter(name=>name!=='OpeningText')");
    const fill = (selector, values, submitter) => js(`(() => {
        const form = document.querySelector(${JSON.stringify(selector)});
        for (const [key, value] of Object.entries(${JSON.stringify(values)})) form.elements[key].value=value;
        const label = ${JSON.stringify(submitter ?? null)};
        form.requestSubmit(label ? Array.from(form.querySelectorAll('button')).find(button=>button.innerText.trim()===label) : undefined);
    })()`);
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    try {
        await go(web+"/cadastros?id="+product.data.id);
        await click("Cadastrar lote deste produto");
        await until("location.pathname.endsWith('/produtos/novo') && !!document.querySelector('main .form-grid')","Formulário do lote aberto pelo produto");
        const createFields = await fields();
        check(await js(`document.querySelector('main select[name="Input.Product"]').value===${JSON.stringify(product.data.id)}`),
            "Produto herdado da ficha de origem.");
        await fill("main form.form-grid",{"Input.Batch":lotName,"Input.Depot":"Depósito de demonstração","Input.Unit":"L","OpeningText":"2,75"});
        await until("!!document.querySelector('main .record-form-notice') && !!Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Editar lote')",
            "Lote criado e ficha em página inteira");
        const lotPath = await js("location.pathname");
        const lotId = lotPath.split("/").at(-1);
        await click("Editar lote");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main .form-grid')","Edição móvel do lote");
        check(JSON.stringify(await fields())===JSON.stringify(createFields),"Cadastro e edição compartilham a ordem dos campos.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário do lote cabe na tela móvel.");
        await fill("main form.form-grid",{"Input.Supplier":"Fornecedor de demonstração"});
        await until(`location.pathname===${JSON.stringify(lotPath)} && document.querySelector('main').innerText.includes('Fornecedor de demonstração')`,"Alteração preservada na ficha");
        const lot = (await api(service+"/produtos/lotes/"+lotId)).data.item;
        const due = new Date(Date.now()+86400000).toISOString().slice(0,10);
        const order = await api(service+"/ordens",{clientUnit:customer.localId,title:"Ordem de aplicação "+stamp,due},context.csrf);
        check(order.ok,"Ordem fictícia aberta.");
        const orderApi = service+"/ordens/"+order.data.id;
        for (const [stage,values] of [
            ["oportunidades",{local:"Área de teste",alvo:"Registro fictício"}],["orcamentos",{valor:"15",aceito:"true"}],
            ["contratos",{contrato:"QA "+stamp,frequencia:"10"}],["visitas",{visita:due,parada:"1"}],["ordens",{area:"Área de teste",metodo:"Registro de campo"}]
        ]) {
            const state = (await api(orderApi)).data;
            const result = await api(orderApi+"/eventos",{operationId:randomUUID(),version:state.order.version,stage,values},context.csrf);
            check(result.ok,"Etapa anterior à aplicação "+stage);
        }
        const application = web+"/operacao/aplicacoes/"+order.data.id;
        await go(application);
        await fill("main form.form-grid",{"field_lote":lot.code,"field_ponto_manejo":pointCode,"field_quantidade":"1.25","field_metodo_registrado":"Método fictício"},
            "Prévia da baixa");
        await until("document.querySelector('main').innerText.includes('Lote e saldo conferidos')","Prévia do lote e da aplicação");
        await fill("main form.form-grid",{},"Registrar etapa");
        await until("!!Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Consultar lote utilizado')","Aplicação confirmada");
        await click("Consultar lote utilizado");
        await until(`location.pathname==='/dedetizacao/produtos' && document.querySelector('main').innerText.includes(${JSON.stringify(lotName)})`,"Lote recuperado pela aplicação");
        await go(lotPath);
        check((await js("document.querySelector('main').innerText")).includes("1,5 L"),"O saldo da aplicação aparece na ficha.");
        const state = (await api(orderApi)).data;
        const certified = await api(orderApi+"/eventos",{operationId:randomUUID(),version:state.order.version,stage:"certificados",
            values:{responsavel:"Responsável de demonstração",validade:due}},context.csrf);
        check(certified.ok,"Certificado registrado para programar retorno.");
        await go(web+"/ordens/"+order.data.id);
        await click("Programar retorno");
        await until("location.pathname==='/dedetizacao/retornos/novo' && !!document.querySelector('main form.form-grid')","Retorno aberto pela ordem");
        const returnFields = await fields();
        const technician = await js("Array.from(document.querySelectorAll('main select[name=\"Input.Technician\"] option')).find(option=>option.value).value");
        await fill("main form.form-grid",{"Input.Technician":technician,"Input.Reason":"Revisita demonstrada","Input.Time":"09:45"});
        await until("location.pathname.startsWith('/dedetizacao/retornos/') && !!document.querySelector('main .record-form-notice')","Revisita agendada");
        const reopen = await js("location.pathname+location.search");
        await click("Editar visita");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição da revisita aberta");
        check(JSON.stringify(await fields())===JSON.stringify(returnFields),"Agendamento e edição da revisita usam os mesmos campos.");
        await fill("main form.form-grid",{"Input.Time":"10:45"});
        await until(`location.pathname+location.search===${JSON.stringify(reopen)} && document.querySelector('main').innerText.includes('10:45')`,
            "Horário remarcado na visita");
        await go(web+"/visitas?modo=Lista&ordem="+order.data.id);
        check(await js("document.querySelector('main').innerText.includes('10:45')"),"A revisita remarcada aparece na agenda.");
        const fleet = web+"/veiculos";
        await go(fleet);
        await click("Cadastrar recurso");
        await until("location.pathname.endsWith('/veiculos/novo') && !!document.querySelector('main form.form-grid')","Formulário móvel de recurso");
        const fleetFields = await fields();
        await fill("main form.form-grid",{"Input.Identification":"Equipe navegador "+stamp,"Input.Responsible":technician});
        await until("!!document.querySelector('main .record-form-notice') && !!Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Editar recurso')",
            "Equipe cadastrada em página própria");
        const teamPath = await js("location.pathname");
        const teamId = teamPath.split("/").at(-1);
        await click("Editar recurso");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição de equipe em página própria");
        check(JSON.stringify(await fields())===JSON.stringify(fleetFields),"Cadastro e edição do recurso têm o mesmo formulário.");
        const vehicle = await api(service+"/veiculos",{identification:"Veículo navegador "+stamp,kind:"Veículo",responsible:technician,
            available:true,operation:randomUUID()},context.csrf);
        check(vehicle.ok,"Veículo disponível para o roteiro de teste.");
        await go(reopen);
        await click("Programar roteiro desta visita");
        await until("location.pathname.endsWith('/rotas/novo') && !!document.querySelector('main textarea[name=\"Input.Sequence\"]').value",
            "Roteiro aberto da agenda com a visita na sequência");
        const routeFields = await fields();
        await fill("main form.form-grid",{"Input.Team":teamId,"Input.Vehicle":vehicle.data.id},"Prévia de roteiro");
        await until("!!document.querySelector('main section[aria-label=\"Prévia do roteiro\"] tbody a')","Prévia do roteiro mostra visita selecionada");
        await fill("main form.form-grid",{},"Salvar");
        await until("location.pathname.includes('/rotas/') && !!document.querySelector('main .record-form-notice')","Roteiro salvo");
        const routePath = await js("location.pathname");
        await click("Editar roteiro");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição do roteiro");
        check(JSON.stringify(await fields())===JSON.stringify(routeFields),"Cadastro e edição do roteiro têm o mesmo formulário.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Roteiro cabe na largura móvel.");
        await go(routePath);
        await fill("main form.form-grid",{"reason":"Cancelamento fictício após verificar o roteiro"},"Cancelar roteiro");
        await until("document.querySelector('main .pill')?.innerText==='Cancelado'","Cancelamento do roteiro preserva as paradas");
        await go(reopen);
        await fill("main form.form-grid",{"nota":"Cancelamento fictício da verificação"},"Cancelar visita");
        await until("document.querySelector('main .pill')?.innerText==='Cancelada'","Cancelamento preservado no histórico da visita");

        await go(web+"/oportunidades?origem=Telefone");
        await click("Nova oportunidade");
        await until("location.pathname.endsWith('/oportunidades/novo') && !!document.querySelector('main form.form-grid')","Cadastro de oportunidade em página própria");
        const opportunityFields = (await fields()).filter(name=>name!=="Input.Client");
        const site = "Recepção da demonstração "+stamp;
        const services = "Inspeção e manejo preventivo "+stamp;
        await fill("main form.form-grid",{"Input.Client":customer.localId,"Input.Origin":"Telefone","Input.Contact":"Atendimento",
            "Input.Site":site,"Input.Target":"Formigas","Input.Demand":services});
        await until("/oportunidades\\/[0-9a-f-]{36}$/.test(location.pathname) && !!document.querySelector('main .record-form-notice')","Oportunidade salva");
        const opportunity = await js("location.pathname");
        await click("Editar");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição da oportunidade");
        check(JSON.stringify((await fields()).filter(name=>name!=="Input.Client"))===JSON.stringify(opportunityFields),"Cadastro e edição usam os mesmos campos comerciais.");
        await click("Cancelar");
        await until(`location.pathname===${JSON.stringify(opportunity)} && !!document.querySelector('main .page-heading')`,"Retorno à oportunidade");
        await click("Novo orçamento");
        await until("location.pathname.endsWith('/orcamentos/novo') && !!document.querySelector('main form.form-grid')","Orçamento aberto da oportunidade");
        const quoteFields = await fields();
        check(await js(`document.querySelector('main [name="Input.Site"]').value===${JSON.stringify(site)}`),"Local reaproveitado da oportunidade.");
        const date = days => new Date(Date.now()+(days*24-3)*3600000).toISOString().slice(0,10);
        await fill("main form.form-grid",{"Input.Frequency":"Mensal","Input.Amount":"255.45","Input.ValidUntil":date(5)});
        await until(`location.pathname===${JSON.stringify(opportunity)} && location.search.includes('origem=Telefone') && !!document.querySelector('main .record-form-notice')`,
            "Orçamento vinculado à oportunidade com filtro preservado");
        const quote = await js("Array.from(document.querySelectorAll('main section ul a')).find(link=>/^[A-Z]{2}\\d{3}$/.test(link.innerText)).pathname");
        await go(quote);
        await click("Editar");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição do orçamento");
        check(JSON.stringify(await fields())===JSON.stringify(quoteFields),"Cadastro e edição do orçamento usam o mesmo formulário.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Orçamento cabe na largura móvel.");
        await click("Cancelar");
        await until(`location.pathname===${JSON.stringify(quote)} && !!document.querySelector('main form[action*="Decisao"]')`,"Ficha da proposta");
        await fill('main form[action*="Decisao"]',{"reason":"Aceite fictício em reunião"},"Registrar aprovação");
        await until("!!document.querySelector('main form[action*=\"Converter\"]')","Orçamento aprovado");
        await fill('main form[action*="Converter"]',{"Conversion.Due":date(1),"Conversion.Technician":technician},"Prévia de conversão em contrato");
        await until("document.querySelector('main section [role=\"status\"]')?.innerText.includes('Prévia de conversão')","Prévia de conversão em contrato");
        await fill('main form[action*="confirmar=true"]',{},"Confirmar conversão");
        await until("/ordens\\/[0-9a-f-]{36}$/.test(location.pathname) && document.querySelector('main').innerText.includes('Contratação aberta')","Ordem criada pela proposta");

        await click("Equipamentos e EPIs da ordem");
        await until("location.pathname.includes('/equipamentos/ordem/') && !!document.querySelector('main .page-heading')","Equipamentos da ordem vinculada");
        const gearOrder = await js("location.pathname");
        await click("Cadastrar e retirar item");
        await until("location.pathname.endsWith('/equipamentos/novo') && !!document.querySelector('main form.form-grid')","Cadastro do EPI iniciado pela ordem");
        const gearFields = (await fields()).filter(name=>name!=="Input.Kind");
        check(await js(`document.querySelector('main [name="Input.Responsible"]').value===${JSON.stringify(technician)}`),"Técnico vem da ordem.");
        const gearName = "Máscara de demonstração "+stamp;
        await fill("main form.form-grid",{"Input.Identification":gearName,"Input.Kind":"EPI","Input.NextReview":date(15),"Input.Notes":"EPI para a visita"});
        await until(`location.pathname===${JSON.stringify(gearOrder)} && document.querySelector('main .record-form-notice')?.innerText.includes('retirado')`,
            "Cadastro volta à ordem com EPI retirado");
        const gear = await js(`Array.from(document.querySelectorAll('main tbody a')).find(link=>link.innerText.includes(${JSON.stringify(gearName)})).pathname`);
        await go(gear);
        await click("Editar");
        await until("location.pathname.endsWith('/editar') && !!document.querySelector('main form.form-grid')","Edição de equipamento ou EPI");
        check(JSON.stringify(await fields())===JSON.stringify(gearFields),"Cadastro e edição de equipamento usam os mesmos campos comuns.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de EPI cabe na largura móvel.");
        await go(gearOrder);
        await js("document.querySelector('main input[name=\"block\"]').checked=true");
        await fill('main form[action*="Devolver"]',{"notes":"Fixação danificada"},"Registrar devolução");
        await until("document.querySelector('main').innerText.includes('Bloqueado para revisão')","Devolução com bloqueio registrada");
        await go(gear);
        check(await js("document.querySelector('main .pill').innerText==='Bloqueado'"),"EPI devolvido aguarda revisão.");
        await fill('main form[action*="Revisar"]',{"Review.Day":date(0),"Review.Ready":"true","Review.NextReview":date(30),"Review.Notes":"Fixação substituída"},"Registrar revisão");
        await until("document.querySelector('main .pill').innerText==='Disponível' && document.querySelector('main').innerText.includes('Fixação substituída')",
            "Revisão registrada e EPI disponível");

        const ready = (await api(orderApi)).data;
        const returned = await api(orderApi+"/eventos",{operationId:randomUUID(),version:ready.order.version,stage:"retornos",values:{data:date(1)}},context.csrf);
        check(returned.ok,"Retorno registrado antes da cobrança.");
        await go(web+"/operacao/recebiveis/"+order.data.id);
        await fill("main form.form-grid",{"field_valor":"190.50","field_vencimento":date(-45),"field_meio":"Pix"},"Registrar etapa");
        await until("Array.from(document.querySelectorAll('main a')).some(link=>/^\\/dedetizacao\\/contas-a-receber\\/[0-9a-f-]{36}$/.test(link.pathname))",
            "Cobrança vinculada à ordem certificada");
        await go(web+"/inadimplencia?q="+stamp);
        check(await js("document.querySelector('main').innerText.includes('31 a 60 dias') && document.querySelector('main').innerText.includes('190,50')"),
            "Inadimplência mostra o saldo na faixa de atraso.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Inadimplência cabe na largura móvel.");
        const receivableCode = await js("Array.from(document.querySelectorAll('main table a')).find(link=>/^[A-Z]{2}\\d{3}$/.test(link.innerText)).innerText");
        await click(receivableCode);
        await until("!!Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Registrar recebimento')","Ficha da cobrança");
        await click("Registrar recebimento");
        await until("location.pathname.endsWith('/baixar') && !!document.querySelector('main form.form-grid')","Formulário de baixa");
        await fill("main form.form-grid",{"Amount":"40,50","Method":"Pix","Reference":"Comprovante fictício"},"Prévia de baixa");
        await until("document.querySelector('main [role=\"status\"]')?.innerText.includes('150,00')","Prévia com saldo após baixa parcial");
        await fill("main form.form-grid",{},"Salvar");
        await until("document.querySelector('main [role=\"status\"]')?.innerText.includes('Recebimento registrado')","Baixa parcial registrada");
        check(await js("document.querySelector('main').innerText.includes('150,00') && !!Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Ver recibo')"),
            "Novo saldo e recibo aparecem na ficha.");
    } finally {
        await call("Emulation.clearDeviceMetricsOverride");
    }
    console.log("browser dedetizacao ficha do lote, edição móvel, prévia da aplicação e rastreabilidade de estoque ok");
    console.log("browser dedetizacao retorno pela ordem, edição móvel, agenda e cancelamento ok");
    console.log("browser dedetizacao equipe, veículo, prévia do roteiro, edição móvel e vínculo à visita ok");
    console.log("browser dedetizacao oportunidade, formulário de orçamento, aprovação e conversão em tela estreita ok");
    console.log("browser dedetizacao EPI, formulário de cadastro e edição, retirada, devolução com bloqueio e revisão em tela estreita ok");
    console.log("browser dedetizacao cobrança da ordem, inadimplência, prévia e baixa parcial em tela estreita ok");
}

async function browserClimateAssets() {
    const web = "/climatizacao";
    const service = web+"/api/v1";
    const context = (await api(service+"/contexto")).data;
    const [customer] = (await api(service+"/clientes")).data;
    const stamp = Date.now().toString(36).toUpperCase();
    const name = "Local navegador "+stamp;
    const room = "Sala navegador "+stamp;
    const model = await api(service+"/ativos/modelos-equipamentos",{name:"Modelo navegador "+stamp,manufacturer:"Fabricante de teste",
        kind:"Split",capacity:12000,refrigerant:"R-32"},context.csrf);
    check(model.ok,"Modelo de Climatização preparado para o navegador.");
    const click = label => js(`Array.from(document.querySelectorAll('main a')).find(link=>link.innerText.trim()===${JSON.stringify(label)}).click()`);
    const submit = values => js(`(() => {
        const form = document.querySelector('main form.form-grid');
        for (const [key, value] of Object.entries(${JSON.stringify(values)})) {
            const field = form.elements[key];
            if (Array.isArray(value)) for (const option of field.options) option.selected=value.includes(option.value);
            else field.value=value;
        }
        form.requestSubmit();
    })()`);
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    await go(web+"/clientes?id="+customer.localId);
    await click("Cadastrar local atendido");
    await until("document.querySelector('main h1')?.innerText==='Cadastrar local'","Formulário de local pelo cliente");
    check(await js(`document.querySelector('main select[name="Input.ParentId"]').value===${JSON.stringify(customer.localId)}`),
        "O cadastro de local perdeu o vínculo com o cliente.");
    await submit({"Input.Name":name,"Input.Address":"Rua de teste, 18"});
    await until("location.pathname.startsWith('/climatizacao/locais/') && !!document.querySelector('main .record-form-notice')","Ficha do local salvo");
    await click("Cadastrar ambiente");
    await until("document.querySelector('main h1')?.innerText==='Cadastrar ambiente'","Cadastro de ambiente a partir do local");
    await submit({"Input.Name":room,"Input.Kind":"Clínica",AreaText:"26,5","Input.Occupants":"5","Input.Notes":"Rotina QA"});
    await until("location.pathname.startsWith('/climatizacao/ambientes/') && !!document.querySelector('main .record-form-notice')","Ambiente salvo");
    check(await js("document.querySelector('main').innerText.includes('26,5 m²')"),"Área decimal não preservada no ambiente.");
    await click("Cadastrar equipamento");
    await until("document.querySelector('main h1')?.innerText==='Cadastrar equipamento'","Cadastro de equipamento a partir do ambiente");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Formulário de equipamento excede a largura móvel.");
    const code = "EQ-"+stamp;
    await submit({"Input.ModelId":model.data.id,"Input.Code":code,"Input.Serial":"SER-"+stamp});
    await until("location.pathname.startsWith('/climatizacao/equipamentos/') && !!document.querySelector('main .record-form-notice')","Equipamento salvo");
    const equipmentPath = await js("location.pathname");
    await click("Prévia da etiqueta QR");
    await until("document.querySelector('.equipment-label img')?.naturalWidth > 0","Etiqueta QR do equipamento carregada");
    check(await js(`document.querySelector('.equipment-label strong').textContent===${JSON.stringify(code)}
        && document.documentElement.scrollWidth===document.documentElement.clientWidth`),"Etiqueta incorreta ou mais larga que a tela.");
    await call("Emulation.setEmulatedMedia",{media:"print"});
    check(await js("getComputedStyle(document.querySelector('.topbar')).display==='none' && document.querySelector('.equipment-label').getClientRects().length===1"),
        "A impressão deve mostrar a etiqueta e ocultar a navegação.");
    const print = await call("Page.printToPDF", {displayHeaderFooter:false});
    check(Buffer.from(print.data,"base64").subarray(0,4).toString()==="%PDF","Etiqueta gerada na impressão do navegador.");
    await call("Emulation.setEmulatedMedia",{media:""});
    const otherUnit = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId
        && /^Filial (Contagem|Nova Lima)$/.test(unit.branch));
    check(otherUnit,"A leitura de QR usa outra filial no teste de isolamento.");
    const otherStatus = await js(`(async () => {
        const qr = document.querySelector('.equipment-label img');
        const canvas = document.createElement('canvas');
        canvas.width = canvas.height = 340;
        const ctx = canvas.getContext('2d');
        ctx.fillStyle='#fff';
        ctx.fillRect(0,0,340,340);
        ctx.drawImage(qr,50,50,240,240);
        const rgba = ctx.getImageData(0,0,340,340).data;
        const pixels = new Uint8Array(340*340);
        for (let i=0; i<pixels.length; i++) pixels[i] = rgba[i*4];
        const other = await fetch(${JSON.stringify(service+"/equipamentos/escanear")}, {
            method:'POST', body:pixels, headers:{'Content-Type':'application/octet-stream', 'X-Tonni-Largura':'340', 'X-Tonni-Altura':'340',
                'X-Tonni-CSRF':${JSON.stringify(context.csrf)}, 'X-Tonni-Empresa':${JSON.stringify(otherUnit.companyId)},
                'X-Tonni-Filial':${JSON.stringify(otherUnit.branchId)}}
        });
        const blob = await new Promise(resolve=>canvas.toBlob(resolve,'image/png'));
        const photo = document.querySelector('#foto-etiqueta');
        const files = new DataTransfer();
        files.items.add(new File([blob],'etiqueta-qa.png',{type:'image/png'}));
        photo.files = files.files;
        photo.dispatchEvent(new Event('change',{bubbles:true}));
        return other.status;
    })()`);
    check(otherStatus===404,"Uma etiqueta válida de outra filial deve retornar 404 após a leitura.");
    await until(`location.pathname===${JSON.stringify(equipmentPath)} && document.querySelector('main .panel h2')?.innerText.includes(${JSON.stringify(code)})`,
        "Ler a imagem do QR deve abrir a ficha do equipamento");
    await click("Nova ordem deste equipamento");
    await until("document.querySelector('main h1')?.innerText==='Iniciar operação'","Ordem aberta pelo equipamento");
    const tomorrow = new Date(Date.now()+86400000).toISOString().slice(0,10);
    await submit({due:tomorrow});
    await until("location.pathname.startsWith('/climatizacao/ordens/') && document.querySelector('main .record-form-notice')?.innerText.includes('Operação criada')",
        "Ordem vinculada ao equipamento");
    await click("Abrir página da etapa");
    await until(`document.querySelector('main input[name=field_local]')?.value===${JSON.stringify(name)}
        && document.querySelector('main input[name=field_ambiente]')?.value===${JSON.stringify(room)}`,"Local e ambiente preenchidos na ordem");
    await js("document.querySelector('main form.form-grid').requestSubmit()");
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Etapa registrada')","Vínculo confirmado na ordem");
    const assets = (await api(service+"/ativos/equipamentos?q="+code)).data;
    const equipment = assets.find(row=>row.form.code===code).id;
    const year = new Date().getUTCFullYear() + 1;
    await go(web+"/contratos");
    await click("Cadastrar contrato");
    await until("document.querySelector('main h1')?.innerText==='Cadastrar contrato'","Contrato em página inteira");
    const contractFields = await js("Array.from(document.querySelectorAll('main form.form-grid [name^=Input]:not([type=hidden])')).map(field=>field.name)");
    await submit({"Input.Name":"Contrato navegador "+stamp,"Input.Client":customer.localId,"Input.MonthlyValue":"105,25","Input.Equipment":[equipment],
        "Input.StartsOn":`${year}-01-01`,"Input.EndsOn":`${year}-12-31`,"Input.Instructions":"Revisão mensal de teste"});
    await until("location.pathname.startsWith('/climatizacao/contratos/') && !!document.querySelector('main .record-form-notice')","Contrato gravado");
    const contract = await js("location.pathname");
    await click("Editar contrato");
    await until("document.querySelector('main h1')?.innerText==='Editar contrato'","Edição do contrato");
    check(JSON.stringify(await js("Array.from(document.querySelectorAll('main form.form-grid [name^=Input]:not([type=hidden])')).map(field=>field.name)"))===JSON.stringify(contractFields),
        "Cadastro e edição do contrato devem usar o mesmo formulário.");
    await click("Cancelar");
    await until(`location.pathname===${JSON.stringify(contract)}`,"Retorno à ficha de contrato");
    await js("Array.from(document.querySelectorAll('main button')).find(item=>item.innerText==='Gerar mensalidade').click()");
    await until("location.pathname.startsWith('/climatizacao/recebimentos/') && document.querySelector('main').innerText.includes('Mensalidade disponível.')","Mensalidade gerada a partir do contrato");
    const climateBill = await js("location.pathname");
    const cashName = "Conta navegador " + stamp;
    await click("Nova conta");
    await until("location.pathname.endsWith('/financeiro/contas/nova') && document.querySelector('main h1')?.innerText==='Nova conta'",
        "Conta aberta em página inteira a partir da mensalidade");
    await submit({Name:cashName,Kind:"Bancária"});
    await until("location.pathname===" + JSON.stringify(climateBill) + " && new URLSearchParams(location.search).has('conta')",
        "Retorno à mensalidade com conta nova");
    check(await js("document.querySelector('main select[name=accountId]').selectedOptions[0].textContent===" + JSON.stringify(cashName)),
        "A conta nova deve voltar selecionada para a baixa.");
    await js(`(() => {
        const form=document.querySelector('main form[action*="handler=Baixar"]');
        form.elements.method.value='Pix';
        form.requestSubmit();
    })()`);
    await until("document.querySelector('main').innerText.includes('Quitado') && document.querySelector('main').innerText.includes('Comprovante em PDF')","Baixa e histórico da mensalidade");
    await click(cashName);
    await until("location.pathname.startsWith('/climatizacao/financeiro/contas/') && document.querySelector('main').innerText.includes('Saldo no fim do período')",
        "Extrato de Climatização acessível pelo histórico da baixa");
    await go(climateBill);
    await click("Abrir contrato");
    await until(`location.pathname===${JSON.stringify(contract)}`,"Retorno ao contrato pelo financeiro");
    await click("Cadastrar rotina deste contrato");
    await until("document.querySelector('main h1')?.innerText==='Cadastrar rotina'","Cadastro de rotina originado no contrato");
    check(await js("document.querySelector('main select[name=\\\"Input.Contract\\\"]').value===location.search.split('contrato=')[1].split('&')[0]"),"Contrato deve vir selecionado na rotina.");
    const tech = await js("document.querySelector('main select[name=\\\"Input.Technician\\\"] option[value]:not([value=\\\"\\\"])')?.value");
    const routine = "Preventiva navegador "+stamp;
    await js(`document.querySelector('main input[type="checkbox"][name="Input.Automatic"]').checked=true`);
    await submit({"Input.Name":routine,"Input.Asset":equipment,"Input.Technician":tech,"Input.NextDay":`${year}-01-31`,"Input.Instructions":"Limpeza do filtro"});
    await until(`location.pathname===${JSON.stringify(contract)} && !!document.querySelector('main .record-form-notice')`,"Rotina gravada com retorno ao contrato");
    await click("Rotinas vinculadas");
    await until(`document.querySelector('main').innerText.includes(${JSON.stringify(routine)})`,"Rotina visível na lista do contrato");
    await click(routine);
    await until("document.querySelector('main').innerText.includes('Histórico de ciclos') && document.querySelector('main').innerText.includes('Agendada')","Ficha com geração automática agendada");
    await js("Array.from(document.querySelectorAll('main button')).find(item=>item.innerText==='Gerar ordem deste ciclo').click()");
    await until("location.pathname.startsWith('/climatizacao/ordens/') && document.querySelector('main').innerText.includes('Limpeza do filtro')","Ordem gerada com procedimento da rotina");
    const agendaOrder = await js("location.pathname");
    const day = `${year}-01-31`;
    const scheduled = [];
    const schedule = `${service}/agenda?inicio=${day}&fim=${day}&tecnico=${tech}`;
    for (let page=1;;page++) {
        const nextPage = await api(schedule+"&page="+page);
        check(nextPage.ok,"Consulta da agenda preparada para o navegador.");
        scheduled.push(...nextPage.data);
        if (nextPage.data.length<30) break;
    }
    const hours = [...Array(30)].map((_,i)=>`${String(Math.floor(i/2)+6).padStart(2,"0")}:${i%2===0?"00":"30"}`);
    const slot = hours.find(time=>scheduled.every(row=>row.status==="Cancelada" || Date.parse(row.visit.starts)>=Date.parse(`${day}T${time}:00-03:00`)+1800000
        || Date.parse(row.visit.ends)<=Date.parse(`${day}T${time}:00-03:00`)));
    check(slot,"Horário de teste livre para a visita.");
    await click("Agendar visita desta ordem");
    await until("document.querySelector('main h1')?.innerText==='Agendar visita técnica'","Agenda abriu o formulário pela ordem");
    check(await js(`document.querySelector('main input[name="Input.Day"]').value===${JSON.stringify(day)}`),"Data do ciclo visível no formulário de visita.");
    await submit({"Input.Time":slot,"Input.Minutes":"30","Input.Note":"Visita pelo navegador"});
    await until("location.pathname.startsWith('/climatizacao/agenda/') && document.querySelector('main').innerText.includes('Visita salva.')","Visita gravada em página inteira");
    const visitPage = await js("location.pathname");
    await click("Editar visita técnica");
    await until("document.querySelector('main h1')?.innerText==='Editar visita técnica'","Formulário de edição da visita");
    check(await js(`document.querySelector('main input[name="Input.Time"]').value===${JSON.stringify(slot)}`),"Horário não preservado ao editar visita.");
    await click("Cancelar");
    await until(`location.pathname===${JSON.stringify(visitPage)}`,"Retorno à visita");
    await go(`${web}/agenda?inicio=${day}&fim=${day}&q=${code}`);
    await until("document.querySelector('main .climate-calendar td a') && document.querySelector('main').innerText.includes('Calendário de visitas')","Visita no calendário semanal");
    await js("document.querySelector('main .climate-calendar td a').click()");
    await until(`location.pathname===${JSON.stringify(visitPage)}`,"Ficha aberta pelo calendário");
    await js("Array.from(document.querySelectorAll('main a')).find(item=>item.innerText.startsWith('Abrir ordem')).click()");
    await until(`location.pathname===${JSON.stringify(agendaOrder)} && document.querySelector('main').innerText.includes('Visita técnica')`,"Visita na ordem vinculada");
    const endFebruary = String(new Date(Date.UTC(year,2,0)).getUTCDate()).padStart(2,"0");
    await go(`${web}/relatorio-pmoc?inicio=${year}-01-01&fim=${year}-02-${endFebruary}&equipamento=${code}`);
    await until("document.querySelector('main').innerText.includes('Conformidade por mês') && document.querySelector('main').innerText.includes('Sem ordem')","Conformidade do PMOC mostra ciclos previstos");
    await click("Carteira de ordens");
    await until("document.querySelector('main h1')?.innerText==='Carteira de ordens'","Aba da carteira abre com filtros próprios");
    const executionOrder = agendaOrder.split("/").at(-1);
    const orderApi = service+"/ordens/"+executionOrder;
    for (const stage of ["locais","equipamentos","contratos","pmoc","agenda","ordens","historico"]) {
        const current = (await api(orderApi)).data;
        check(current.next?.key===stage,"Etapa esperada da visita: "+stage);
        const values = stage==="pmoc" ? {responsavel:"Equipe de campo",revisao:day}
            : stage==="ordens" ? {servico:"Higienização em visita",temperatura:"22"}
            : stage==="historico" ? {conclusao:"Registro de manutenção conferido"} : {};
        const advanced = await api(orderApi+"/eventos",{operationId:randomUUID(),version:current.order.version,stage,values},context.csrf);
        check(advanced.ok,"Execução no fluxo da visita: "+stage);
    }
    await go(agendaOrder);
    await click("Abrir histórico de manutenção");
    await until("document.querySelector('main h1')?.innerText==='Histórico de manutenção'","Histórico de climatização no endereço do segmento");
    await click("Voltar à lista");
    await until("location.pathname==='/climatizacao/historico' && !!document.querySelector('main tbody a')","Lista do histórico de climatização");
    await go(agendaOrder);
    await click("Consultar visita realizada");
    await until("document.querySelector('main').innerText.includes('Registro de manutenção conferido')","Visita vinculada ao histórico");
    await click("Nova garantia");
    await until("document.querySelector('main h1')?.innerText==='Nova garantia'","Cadastro de garantia em página inteira");
    const formFields = "Array.from(document.querySelectorAll('main .form-grid input:not([type=hidden]), main .form-grid textarea')).map(f=>f.name)";
    const warrantyFields = await js(formFields);
    await submit({"Input.Days":"90","Input.Conditions":"Cobertura da manutenção conferida no celular"});
    await until("location.pathname.startsWith('/climatizacao/garantias/') && document.querySelector('main').innerText.includes('Rascunho')","Garantia salva");
    const warrantyPage = await js("location.pathname");
    await click("Editar");
    await until("document.querySelector('main h1')?.innerText==='Editar garantia'","Edição de garantia em página inteira");
    check(JSON.stringify(await js(formFields))===JSON.stringify(warrantyFields),"Os formulários móveis de criação e edição divergem.");
    await submit({"Input.Days":"120"});
    await until(`location.pathname===${JSON.stringify(warrantyPage)}`,"Edição da garantia gravada");
    await js("Array.from(document.querySelectorAll('main button')).find(item=>item.innerText==='Emitir termo').click()");
    await until("document.querySelector('main').innerText.includes('Termo de garantia em PDF')","Emissão da garantia concluída");
    check(await js("fetch(location.pathname+'?formato=pdf').then(async r=>r.ok && (await r.text()).startsWith('%PDF'))"),"PDF do termo emitido indisponível.");
    const equipmentVisits = `${web}/visitas?equipamento=${equipment}`;
    await go(equipmentVisits);
    await click("Registrar visita realizada");
    await until("document.querySelector('main h1')?.innerText==='Registrar visita realizada'","Cadastro da visita já realizada");
    check(await js(`document.querySelector('select[name="Input.Equipment"]').value===${JSON.stringify(equipment)}`),"O cadastro perdeu o equipamento de origem.");
    await click("Cancelar");
    await until(`location.pathname+location.search===${JSON.stringify(equipmentVisits)}`,"Retorno preserva filtro de equipamento");
    await click("Registrar visita realizada");
    await until("document.querySelector('main h1')?.innerText==='Registrar visita realizada'","Formulário retrospectivo em página inteira");
    await submit({"Input.Service":"Manutenção retrospectiva "+stamp,"Input.CleaningProduct":"Produto de teste","Input.Parts":"Filtro"});
    await until("location.pathname.startsWith('/climatizacao/visitas/') && document.querySelector('main').innerText.includes('revisão da ordem pendente')","A ordem vinculada aguarda revisão");
    const recorded = await js("location.pathname");
    await click("Editar visita realizada");
    await until("document.querySelector('main h1')?.innerText==='Editar visita realizada'","Edição da visita em página inteira");
    await submit({"Input.Note":"Correção feita no celular"});
    await until(`location.pathname===${JSON.stringify(recorded)} && document.querySelector('main').innerText.includes('Correção feita no celular')`,"Visita corrigida");
    const stockList = `${web}/estoque?cliente=${customer.localId}`;
    await go(stockList);
    await click("Cadastrar peça");
    await until("document.querySelector('main h1')?.innerText==='Cadastrar peça'","Cadastro de peça em página inteira");
    const stockName = "Peça de climatização "+stamp;
    await submit({"Input.Name":stockName,"Input.Location":"Depósito do cliente","Input.Model":model.data.id,
        "Input.Opening":"4","Input.UnitCost":"24,50"});
    await until("location.pathname.startsWith('/climatizacao/estoque/') && document.querySelector('main').innerText.includes('Peça salva.')","Peça salva no estoque do cliente");
    const partPage = await js("location.pathname");
    const stockCode = await js("document.querySelector('main h1').innerText.split(' · ')[0]");
    check(/^[A-Z]{2}\d{3}$/.test(stockCode),"O estoque deve usar um código curto.");
    await click("Editar peça");
    await until("document.querySelector('main h1')?.innerText==='Editar peça'","Edição de peça em página inteira");
    await submit({"Input.Supplier":"Fornecedor demonstrativo"});
    await until(`location.pathname===${JSON.stringify(partPage)} && document.querySelector('main').innerText.includes('Fornecedor demonstrativo')`,"Ficha da peça editada");
    const historicOrderId = recorded.split("/").at(-1);
    const historical = service+"/ordens/"+historicOrderId;
    const actualDay = (await api(service+"/visitas/"+historicOrderId+"/registro")).data.visit.day;
    for (const stage of ["locais","equipamentos","contratos","pmoc","agenda"]) {
        const current = (await api(historical)).data;
        check(current.next?.key===stage,"Etapa esperada da visita retrospectiva: "+stage);
        const values = stage==="contratos" ? {contrato:"Sem contrato",frequencia:"0"} :
            stage==="pmoc" ? {responsavel:"Equipe de campo",atividade:"Visita conferida",revisao:actualDay} : {};
        check((await api(historical+"/eventos",{operationId:randomUUID(),version:current.order.version,stage,values},context.csrf)).ok,
            "Revisão da visita até a baixa de peças: "+stage);
    }
    await go(web+"/operacao/ordens/"+historicOrderId);
    await js(`(() => {
        const form = document.querySelector("main form.form-grid");
        form.elements.field_pecas_estoque.value=${JSON.stringify(stockCode+": 1")};
        form.elements.field_temperatura.value="24";
        Array.from(form.querySelectorAll("button")).find(button=>button.innerText==="Prévia da baixa").click();
    })()`);
    await until("document.querySelector('main caption')?.innerText==='Prévia da baixa de peças' && document.querySelector('main').innerText.includes('Disponível')","Prévia do saldo na execução");
    await js("Array.from(document.querySelectorAll('main button')).find(item=>item.innerText==='Registrar etapa').click()");
    await until("document.querySelector('main').innerText.includes('Etapa registrada.')","Confirmação da execução com a peça");
    await go(partPage);
    await until("document.querySelector('main').innerText.includes('Baixa em ordem')","Histórico de baixa na ficha da peça");
    const costList = `${web}/custos?ordem=${historicOrderId}`;
    const ratePath=service+"/custos/tarifas";
    const prior=(await api(ratePath)).data;
    await go(costList);
    await click("Tarifas da filial");
    await until("document.querySelector('main h1')?.innerText==='Tarifas de custos da filial'","Configuração de custos da filial");
    await submit({Hourly:"82,00",Kilometer:"2,00"});
    await until("location.pathname==='/climatizacao/custos' && document.querySelector('main').innerText.includes('Tarifas da filial salvas.')","Tarifas gravadas");
    try {
        await click("Novo lançamento");
        await until("document.querySelector('main h1')?.innerText==='Novo lançamento de custo'","Lançamento de custo em página inteira");
        await js("(() => { const form=document.querySelector('main form.form-grid'); form.elements['Input.Description'].value='Mão de obra em campo'; form.elements['Input.Hours'].value='1,5'; Array.from(form.querySelectorAll('button')).find(b=>b.innerText.trim()==='Prévia de lançamento').click(); })()");
        await until("document.querySelector('main').innerText.includes('Valor calculado') && document.querySelector('main').innerText.includes('123,00')","Prévia pela hora configurada");
        await js("Array.from(document.querySelectorAll('main button')).find(button=>button.innerText.trim()==='Salvar').click()");
        await until("location.pathname.startsWith('/climatizacao/custos/') && document.querySelector('main').innerText.includes('Custo salvo.')","Lançamento confirmado após a prévia");
        const laborPage = await js("location.pathname");
        await click("Editar lançamento");
        await until("document.querySelector('main h1')?.innerText==='Editar lançamento de custo'","O mesmo formulário em edição");
        await submit({"Input.Description":"Mão de obra em campo revisada"});
        await until(`location.pathname===${JSON.stringify(laborPage)} && document.querySelector('main h1')?.innerText.includes('revisada')`,"Lançamento financeiro editado");
        await click("Voltar aos custos");
        await until("document.querySelector('main').innerText.includes('147,50') && document.querySelector('main').innerText.includes('Baixa em ordem')","Totais da ordem com mão de obra e estoque");
    } finally {
        const current=(await api(ratePath)).data;
        check((await api(ratePath,{hourly:prior.hourly,kilometer:prior.kilometer,version:current.version},context.csrf,"PUT")).ok,
            "Restaurar tarifas de teste.");
    }
    await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    console.log("Navegador · ativos, impressão e leitura de QR, agenda, visita, garantia, estoque e custos em Climatização.");
}
async function browserSstStructure() {
    const root = "/sst";
    const [client] = (await api(root+"/api/v1/clientes")).data;
    const stamp = Date.now().toString(36).toUpperCase();
    const roleName = "Função fictícia "+stamp;
    const workerName = "Trabalhador fictício "+stamp;
    const groupName = "Grupo fictício "+stamp;
    const click = label => js("Array.from(document.querySelectorAll('main a')).find(a=>a.innerText.trim()==="+JSON.stringify(label)+").click()");
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid [name]:not([type=hidden])')).map(field=>field.name)");
    const submit = (values, selector = "main form.form-grid") => js("(() => { const form=document.querySelector("+JSON.stringify(selector)+"); for (const [key,value] of Object.entries("
        +JSON.stringify(values)+")) { const field=form.elements[key]; if(Array.isArray(value)) for(const option of field.options) option.selected=value.includes(option.value);"
        +"else field.value=value; } form.requestSubmit(); })()");
    const path = () => js("location.pathname");
    const saved = resource => until("location.pathname.startsWith('/sst/"+resource+"/') && !!document.querySelector('.record-form-notice')","Ficha "+resource+" salva");
    const entered = title => until("document.querySelector('main h1')?.innerText==="+JSON.stringify(title),title);

    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    await go(root+"/clientes?id="+client.localId);
    await click("Cadastrar estabelecimento");
    await entered("Cadastrar estabelecimento");
    const establishmentFields = await fields();
    await submit({"Input.Name":"Unidade fictícia "+stamp,"Input.Responsible":"Responsável fictício","Input.Address":"Rua de teste, 17"});
    await saved("empregadores");
    const site = await path();
    await click("Editar estabelecimento");
    await entered("Editar estabelecimento");
    check(JSON.stringify(await fields())===JSON.stringify(establishmentFields),"Cadastrar e editar estabelecimento usam os mesmos campos.");
    await click("Cancelar");
    await until("location.pathname==="+JSON.stringify(site),"Retorno do formulário à ficha");
    await click("Cadastrar função");
    await entered("Cadastrar função");
    await submit({"Input.Name":roleName,"Input.Sector":"Atendimento"});
    await saved("setores");
    const roleId = (await path()).split("/").at(-1);
    await click("Ficha do estabelecimento");
    await until("location.pathname==="+JSON.stringify(site),"A função retorna ao estabelecimento");
    await click("Cadastrar trabalhador");
    await entered("Cadastrar trabalhador");
    await submit({"Input.Name":workerName,"Input.Code":"TR-"+stamp,"Input.Role":roleId,"Input.Employment":"Próprio"});
    await saved("trabalhadores");
    const worker = await path();
    const workerId = worker.split("/").at(-1);
    await click("Ficha do estabelecimento");
    await until("location.pathname==="+JSON.stringify(site),"O trabalhador retorna ao estabelecimento");
    await click("Cadastrar grupo de exposição");
    await entered("Cadastrar grupo de exposição");
    await submit({"Input.Name":groupName,"Input.Environment":"Ambiente fictício","Input.Roles":[roleId],"Input.Workers":[workerId]});
    await saved("ghe");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"A ficha do GHE cabe em tela estreita.");
    const group = await path();
    await click("Registrar risco deste grupo");
    await entered("Registrar avaliação");
    const riskFields = await fields();
    await submit({"Input.Name":"Ruído fictício "+stamp,"Input.Category":"Físico","Input.Probability":"2","Input.Severity":"2",
        "Input.Exposure":"Área de teste","Input.Control":"Controle fictício "+stamp});
    await saved("inventario-riscos");
    const risk = await path();
    await click("Editar avaliação");
    await entered("Editar avaliação");
    check(JSON.stringify(await fields())===JSON.stringify(riskFields),"Cadastro e edição da avaliação usam o mesmo formulário.");
    await click("Cancelar");
    await until("location.pathname==="+JSON.stringify(risk),"Cancelar edição retorna ao risco");
    await click("Abrir ação deste risco");
    await entered("Abrir ação");
    const assignee = await js("document.querySelector('[name=\"Input.Assignee\"] option[value]:not([value=\"\"])').value");
    const deadline = new Date(Date.now()+86400000).toISOString().slice(0,10);
    await js(`(() => {
        const files = new DataTransfer();
        files.items.add(new File(['Evidência fictícia SST'], 'prevencao-qa.txt', {type:'text/plain'}));
        document.querySelector('[name=Evidence]').files = files.files;
    })()`);
    await submit({"Input.Name":"Ação fictícia "+stamp,"Input.Deadline":deadline,"Input.Assignee":assignee,"Input.Control":"Ação preventiva para demonstração"});
    await saved("acoes");
    check(await js("document.querySelector('main').innerText.includes('prevencao-qa.txt')"),"O detalhe mostra o anexo da ação.");
    await click("Ruído fictício "+stamp);
    await until("location.pathname==="+JSON.stringify(risk),"O risco pode ser aberto pela ação.");
    await click("Consultar PGR do grupo");
    await entered("Programa de Gerenciamento de Riscos");
    await click("Cadastrar PGR");
    await entered("Cadastrar PGR");
    await submit({"Input.Responsible":"Equipe fictícia de SST","Input.Deadline":deadline,"Input.Notes":"Revisão de demonstração"});
    await saved("pgr");
    await click("Prévia do PGR");
    await until("document.querySelector('main').innerText.includes('Revisão de demonstração') && Array.from(document.querySelectorAll('main button')).some(b=>b.innerText==='Emitir revisão')","Prévia do PGR");
    check(await js("document.querySelector('main').innerText.includes("+JSON.stringify("Ação fictícia "+stamp)+")"),"A prévia traz a ação vinculada ao risco.");
    await js("Array.from(document.querySelectorAll('main button')).find(b=>b.innerText==='Emitir revisão').click()");
    await until("document.querySelector('main').innerText.includes('Revisão 1 · PDF')","PDF emitido no histórico do PGR");
    const file = await js("fetch(Array.from(document.querySelectorAll('main a')).find(a=>a.innerText.includes('Revisão 1 · PDF')).href).then(r=>r.text())");
    check(file.startsWith("%PDF-"),"O arquivo da revisão é um PDF autorizado.");

    await go(site);
    await click("Importar trabalhadores do estabelecimento");
    await entered("Importar trabalhadores");
    const template = "Matrícula;Nome;Setor;Função;Data de admissão;Vínculo\n";
    const code = "000BR-"+stamp;
    const importLine = code+";Pessoa fictícia de planilha "+stamp+";Atendimento;"+roleName+";10/01/2024;Próprio";
    const previewFile = value => js(`(() => {
        const form = document.querySelector('main form.form-grid');
        const files = new DataTransfer();
        files.items.add(new File([${JSON.stringify(template)}+${JSON.stringify(value)}], 'equipe-qa.csv', {type:'text/csv'}));
        form.elements.Sheet.files = files.files;
        form.requestSubmit();
    })()`);
    await previewFile(importLine.replace(roleName,"Função inexistente"));
    await until("document.querySelector('main h2')?.innerText==='Prévia da importação' && document.querySelector('main').innerText.includes('Corrija as linhas')",
        "Prévia com erro por linha");
    check(await js("!document.querySelector('main input[name=previa]')"),"A prévia com erro bloqueia a confirmação.");
    await previewFile(importLine);
    await until("!!document.querySelector('main input[name=previa]')","Prévia válida da importação");
    check(await js("document.querySelector('main').innerText.includes("+JSON.stringify(code)+")"),"A prévia preserva a matrícula com zeros à esquerda.");
    await js("Array.from(document.querySelectorAll('main button')).find(b=>b.innerText==='Confirmar importação').click()");
    await saved("trabalhadores/importacoes");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"O recibo de importação cabe em tela estreita.");
    await click("Abrir trabalhador da linha 2");
    await until("document.querySelector('main').innerText.includes("+JSON.stringify(code)+")","Trabalhador cadastrado pela planilha");

    await go(root+"/checklists");
    await click("Cadastrar checklist");
    await entered("Cadastrar checklist");
    const templateFields = await fields();
    const checkpoint = "A sinalização está visível "+stamp+"?";
    await js("document.querySelector('[name=\"Input.EvidenceRequired\"]').checked=true");
    await submit({"Input.Name":"Checklist fictício "+stamp,"Input.Kind":"Inspeção de campo","Input.Questions":checkpoint});
    await saved("checklists");
    const checklist = (await path()).split("/").at(-1);
    await click("Editar checklist");
    await entered("Editar checklist");
    check(JSON.stringify(await fields())===JSON.stringify(templateFields),"Cadastro e edição de checklist usam o mesmo formulário.");
    await go(site);
    await click("Cadastrar inspeção neste estabelecimento");
    await entered("Cadastrar inspeção");
    const inspector = await js("document.querySelector('[name=\"Input.Responsible\"] option[value]:not([value=\"\"])').value");
    const occurred = new Date(Date.now()-86400000).toISOString().slice(0,10);
    const location = "Corredor fictício "+stamp;
    await submit({"Input.Group":group.split("/").at(-1),"Input.Checklist":checklist,"Input.Responsible":inspector,
        "Input.Location":location,"Input.Day":occurred});
    await saved("inspecoes");
    const inspection = await path();
    await click("Editar inspeção");
    await entered("Editar inspeção");
    check(await js("document.querySelector('main legend')?.innerText.includes('revisão 1')"),"A inspeção usa a revisão de abertura.");
    await js(`(() => {
        const form = document.querySelector('main form.form-grid');
        form.elements['Input.Answers[1]'].value = 'Não';
        form.requestSubmit(form.querySelector('[name=concluir]'));
    })()`);
    await until("document.querySelector('main .record-form-error')?.innerText.includes('não conformidade')","Edição valida desvio de resposta negativa");
    await js(`(() => {
        const form = document.querySelector('main form.form-grid');
        const files = new DataTransfer();
        files.items.add(new File(['Evidência de inspeção fictícia'], 'inspecao-qa.txt', {type:'text/plain'}));
        form.elements.Evidence.files = files.files;
        form.elements['Input.Deviation'].value = 'Placa fictícia precisa de revisão';
        form.requestSubmit(form.querySelector('[name=concluir]'));
    })()`);
    await saved("inspecoes");
    check(await js("document.querySelector('main').innerText.includes('inspecao-qa.txt') && document.querySelector('main').innerText.includes('Desvio encontrado')"),
        "A inspeção concluída contém o desvio e sua evidência.");
    await click("Abrir ação desta inspeção");
    await entered("Abrir ação");
    await submit({"Input.Name":"Corrigir placa fictícia "+stamp,"Input.Deadline":deadline,"Input.Assignee":inspector});
    await saved("acoes");
    await click(location);
    await until("location.pathname==="+JSON.stringify(inspection),"A ação retorna à inspeção de origem");
    await go(root+"/inspecoes?pai="+site.split("/").at(-1));
    await click("Painel de inspeções");
    await entered("Painel de inspeções");
    check(await js("document.querySelector('main').innerText.includes('Totais por tipo')"),"Painel de inspeções disponível em tela estreita.");
    await js("document.querySelector('main a[href*=\"situacao=desvios\"][href*=\"tipo=Checklist\"]').click()");
    await entered("Inspeções e desvios");
    check(await js("document.querySelector('main table').innerText.includes("+JSON.stringify(location)+")"),"O total do painel abre a lista filtrada de desvios.");

    await go(root+"/acidentes/novo?pai="+site.split("/").at(-1));
    await entered("Registrar ocorrência");
    const accidentFields = await fields();
    await submit({"Input.Worker":workerId,"Input.Group":group.split("/").at(-1),"Input.Investigator":inspector,
        LocalTime:occurred+"T12:15","Input.Description":"Ocorrência fictícia perto do corredor"});
    await saved("acidentes");
    const accident = await path();
    await click("Editar investigação");
    await entered("Editar investigação");
    check(JSON.stringify(await fields())===JSON.stringify(accidentFields),"Cadastro e edição da ocorrência usam o mesmo formulário.");
    await submit({"Input.Status":"Em investigação"});
    await saved("acidentes");
    await click("Editar investigação");
    await entered("Editar investigação");
    await submit({"Input.Status":"Concluído","Input.Findings":"Instalar proteção de teste"});
    await saved("acidentes");
    check(await js("document.querySelector('main').innerText.includes('12:15') && !document.querySelector('#rascunho-esocial')"),
        "A investigação preserva o horário local e a revisão do S-2210 exige permissão adicional.");
    await click("Abrir ação corretiva");
    await entered("Abrir ação");
    await submit({"Input.Name":"Ação do acidente fictício "+stamp,"Input.Deadline":deadline,"Input.Assignee":inspector});
    await saved("acoes");
    await js("document.querySelector('main a[href="+JSON.stringify(accident)+"]').click()");
    await until("location.pathname==="+JSON.stringify(accident),"A ação corretiva retorna ao acidente de origem");
    await click("Voltar à lista");
    await until("location.pathname==='/sst/acidentes' && !!document.querySelector('main a[href*=\"/acidentes/painel\"]')","Lista de ocorrências");
    const dashboardHref = await js("document.querySelector('main a[href*=\"/acidentes/painel\"]').getAttribute('href')");
    await go(dashboardHref);
    await entered("Painel de acidentes");
    await submit({pai:site.split("/").at(-1),de:occurred,ate:occurred},"main form.filters");
    await until("!!document.querySelector('main a[href*=\"situacao=Conclu\"][href*=\"de="+occurred+"\"]')","Painel de acidentes filtrado");
    const filtered = await js("document.querySelector('main a[href*=\"situacao=Conclu\"]').getAttribute('href')");
    await go(filtered);
    await entered("Acidentes e investigação");
    check(await js("!!document.querySelector('main a[href^="+JSON.stringify(accident+"?")+"]') && document.querySelector('select[name=situacao]').value==='Concluído'"),
        "O painel de acidentes abre a lista com a investigação concluída no período e estabelecimento selecionados.");
    await go(root+"/epis");
    await click("Estoque de EPIs");
    await entered("Estoque de EPIs");
    await click("Cadastrar lote");
    await entered("Cadastrar lote de EPI ou material");
    const lotFields = await fields();
    await submit({"Input.Name":"Protetor fictício "+stamp,"Input.Approval":"12345","Input.Batch":"LOTE-"+stamp});
    await saved("epis/estoque");
    const lot = await path();
    await click("Editar lote");
    await entered("Editar lote de EPI ou material");
    check(JSON.stringify(await fields())===JSON.stringify(lotFields),"Cadastro e edição de lote de EPI usam o mesmo formulário.");
    await click("Cancelar");
    await until("location.pathname==="+JSON.stringify(lot),"Retorno ao lote de EPI");
    await click("Movimentar estoque");
    await entered("Movimentar estoque de EPI");
    await submit({"Input.Quantity":"4","Input.Note":"Entrada de teste"});
    await saved("epis/estoque");
    await go(worker);
    await click("Registrar entrega de EPI ou material");
    await entered("Registrar entrega de EPI ou material");
    const deliveryFields = await fields();
    await submit({"Input.Lot":lot.split("/").at(-1),"Input.Day":occurred,"Input.Quantity":"2"});
    await until("location.pathname==="+JSON.stringify(worker)+" && !!document.querySelector('.record-form-notice')","Retorno à ficha do trabalhador");
    await click("Entregas de EPI");
    await entered("Controle de EPIs");
    const delivery = await js("document.querySelector('main tbody th a').getAttribute('href')");
    await go(delivery);
    await click("Editar e confirmar");
    await entered("Editar entrega de EPI");
    check(JSON.stringify(await fields())===JSON.stringify(deliveryFields),"Cadastro e edição da entrega de EPI usam o mesmo formulário.");
    await js("document.querySelector('input[type=checkbox][name=\"Input.Confirm\"]').checked=true");
    await submit({"Input.Receiver":"Recebedor fictício "+stamp});
    await saved("epis");
    check(await js("document.querySelector('main').innerText.includes('Com o trabalhador')"),"A entrega de EPI ficou confirmada.");
    await go(root+"/epis/fichas?trabalhador="+workerId+"&de="+occurred+"&ate="+occurred+"&acao=previa");
    await entered("Fichas de entrega de EPI");
    check(await js("document.querySelector('main').innerText.includes('Recebedor fictício "+stamp+"')"),"A ficha de entrega inclui a confirmação.");
    await go(root+"/epis/painel?pai="+site.split("/").at(-1)+"&de="+occurred+"&ate="+occurred);
    await entered("Painel de EPIs");
    check(await js("document.querySelector('section.metrics').innerText.includes('Com o trabalhador')"),"Painel de EPIs disponível em tela estreita.");
    await go(root+"/treinamentos/catalogo?pai="+site.split("/").at(-1));
    await entered("Catálogo de treinamentos");
    await click("Cadastrar grupo");
    await entered("Cadastrar grupo de treinamento");
    await submit({"GroupInput.Name":"Grupo de capacitação fictício "+stamp,"GroupInput.Role":roleId});
    await until("document.querySelector('main').innerText.includes('Grupo de capacitação fictício "+stamp+"')","Grupo de treinamento salvo");
    await click("Novo modelo do grupo");
    await entered("Cadastrar modelo de treinamento");
    await submit({"CourseInput.Acronym":"TF-"+stamp,"CourseInput.Title":"Modelo de treinamento fictício "+stamp,"CourseInput.Hours":"8","CourseInput.RenewalMonths":"12"});
    await until("document.querySelector('main').innerText.includes('Modelo de treinamento fictício "+stamp+"') && !!document.querySelector('.record-form-notice')",
        "Modelo de treinamento salvo");
    await go(root+"/treinamentos/solicitacoes?pai="+site.split("/").at(-1));
    await entered("Solicitações de treinamento");
    await click("Solicitar treinamento");
    await entered("Solicitar treinamento");
    await submit({"Input.Title":"Solicitação fictícia "+stamp,"Input.Day":occurred,"Input.RequestNote":"Observação da solicitação"});
    await saved("treinamentos");
    const training = await path();
    await click("Programar turma solicitada");
    await entered("Programar turma solicitada");
    const trainingFields = await fields();
    await submit({"Input.Title":"Treinamento fictício "+stamp,"Input.Instructor":"Instrutor de teste","Input.ClassName":"Turma de teste",
        "Input.Hours":"8","Input.Workers":[workerId]});
    await saved("treinamentos");
    await click("Editar treinamento");
    await entered("Editar treinamento");
    check(JSON.stringify(await fields())===JSON.stringify(trainingFields),"Programação e edição do treinamento usam o mesmo formulário.");
    await click("Cancelar");
    await until("location.pathname==="+JSON.stringify(training),"Ficha da turma reaberta");
    await js("(() => { const form=document.querySelector('#presenca form'); form.querySelector('input[name=present]').checked=true; form.requestSubmit(); })()");
    await until("document.querySelector('main').innerText.includes('Turma realizada') && !!document.querySelector('a[href*=\"handler=Certificado\"]')",
        "Presença confirmada e certificado disponível");
    await go(root+"/treinamentos/calendario?pai="+site.split("/").at(-1)+"&mes="+occurred.slice(0,7));
    await entered("Calendário de treinamentos");
    check(await js("document.querySelector('table[aria-label=\"Calendário mensal\"]').innerText.includes('Treinamento fictício "+stamp+"')"),
        "A turma aparece no calendário mensal.");
    await go(worker);
    await click("Treinamentos do trabalhador");
    await entered("Participantes de treinamentos");
    check(await js("document.querySelector('main').innerText.includes('Presente') && !!document.querySelector('a[href*=\"handler=Certificado\"]')"),
        "A ficha do trabalhador abre seu histórico com certificado.");
    await go(worker);
    await click("Agendar convocação");
    await entered("Agendar atividade");
    const agendaFields = await fields();
    await submit({"Input.Title":"Convocação fictícia "+stamp,"Input.Day":occurred,"Input.DueOn":occurred,"Input.Responsible":inspector});
    await until("location.pathname==="+JSON.stringify(worker)+" && !!document.querySelector('.record-form-notice')","Convocação salva e vínculo com trabalhador mantido");
    await go(root+"/agenda?pai="+site.split("/").at(-1)+"&data="+occurred+"&modo=dia");
    await entered("Agenda de SST");
    const appointment = await js("Array.from(document.querySelectorAll('main table a')).find(link=>link.textContent.includes('Convocação fictícia "+stamp+"')).getAttribute('href')");
    await go(appointment);
    await click("Editar atividade");
    await entered("Editar atividade de SST");
    check(JSON.stringify(await fields())===JSON.stringify(agendaFields),"Cadastro e edição da agenda usam o mesmo formulário.");
    await click("Cancelar");
    await until("!!document.querySelector('button[name=status][value=Realizada]')","Ficha da atividade reaberta");
    await js("document.querySelector('button[name=status][value=Realizada]').click()");
    await until("!!document.querySelector('.record-form-notice') && document.querySelector('main').innerText.includes('Realizada')","Atividade concluída pela ficha");
    await go(root+"/agenda/obrigacoes?pai="+site.split("/").at(-1)+"&situacao=resolvidas");
    await entered("Obrigações e vencimentos");
    check(await js("document.querySelector('main').innerText.includes('Convocação fictícia "+stamp+"')"),"A convocação aparece entre as obrigações resolvidas.");

    await go(root+"/profissionais?empregador="+client.localId);
    await click("Novo profissional");
    await entered("Novo profissional");
    const professionalFields = await fields();
    const professionalName = "Instrutor fictício "+stamp;
    await submit({"Input.Name":professionalName,"Input.Category":"Técnico","Input.Credential":"QA-"+stamp,"Input.Scope":"Capacitação de teste"});
    await saved("profissionais");
    const professional = await path();
    await click("Editar profissional");
    await entered("Editar profissional");
    check(JSON.stringify(await fields())===JSON.stringify(professionalFields),"Novo e editar profissional usam o mesmo formulário.");
    await click("Cancelar");
    await until("location.pathname==="+JSON.stringify(professional)+" && location.search.includes('empregador=')","Volta à ficha com o filtro de empregador");

    await go(root+"/contratos?empregador="+client.localId);
    await click("Novo contrato");
    await entered("Novo contrato de SST");
    const contractFields = await fields();
    await js("(() => { const files = new DataTransfer(); files.items.add(new File(["
        +JSON.stringify("%PDF-1.4\nContrato fictício\n%%EOF\n")+
        "], 'contrato-qa.pdf', {type:'application/pdf'})); document.querySelector('main [name=Document]').files=files.files; })()");
    await submit({"Input.Name":"Contrato de SST "+stamp,"Input.Site":site.split("/").at(-1),"Input.Professional":professional.split("/").at(-1),
        "Input.Services":"Capacitação e vistoria da filial","Input.EndsOn":deadline});
    await saved("contratos");
    const contract = await path();
    check(await js("document.querySelector('main').innerText.includes('contrato-qa.pdf')"),"A ficha apresenta o PDF do contrato.");
    await click("Editar contrato");
    await entered("Editar contrato de SST");
    check(JSON.stringify(await fields())===JSON.stringify(contractFields),"Novo e editar contrato usam o mesmo formulário.");
    await click("Cancelar");
    await until("location.pathname==="+JSON.stringify(contract)+" && Array.from(document.querySelectorAll('main button')).some(button=>button.innerText==='Ativar contrato')","Volta à proposta");
    await js("Array.from(document.querySelectorAll('main button')).find(button=>button.innerText==='Ativar contrato').click()");
    await saved("contratos");
    await click("Agendar atividade no estabelecimento");
    await entered("Agendar atividade");
    check(await js("document.querySelector('main [name=\"Input.Site\"]').value==="+JSON.stringify(site.split("/").at(-1))),"A agenda recebe o estabelecimento do contrato.");
    await go(contract);
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"O contrato cabe em tela estreita.");

    await go(group);
    await click("Nova ordem deste trabalhador");
    await entered("Iniciar operação");
    check(await js("document.querySelector('main form').innerText.includes("+JSON.stringify(workerName)+")"
        +" && !!document.querySelector('main input[name=trabalhador]')"),"A ordem selecionou o trabalhador e o empregador.");
    await submit({due:new Date(Date.now()-3*3600000+86400000).toISOString().slice(0,10)});
    await saved("ordens");
    await click("Abrir página da etapa");
    await until("document.querySelector('[name=field_trabalhador]')?.readOnly && document.querySelector('[name=field_trabalhador]').value==="
        +JSON.stringify(workerName),"O trabalhador da etapa é preenchido pelo vínculo.");
    await js("document.querySelector('main form.form-grid').requestSubmit()");
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Etapa registrada')","Etapa ocupacional confirmada.");
    await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    console.log("Navegador · estrutura ocupacional, PGR, inspeções, acidentes, EPIs, treinamentos, agenda, profissionais e contratos em tela estreita.");
}

async function browserSstClinical() {
    if (twoFactorEnabled) return;
    const root = "/sst", service = root + "/api/v1", screen = root + "/permissoes-clinicas";
    const context = () => api(service+"/contexto").then(result=>result.data);
    const click = (label, tag="a") => js("Array.from(document.querySelectorAll('main "+tag+"')).find(e=>e.innerText.trim()==="+JSON.stringify(label)+").click()");
    const logout = async () => {
        await js("document.querySelector('form[data-logout=sst]').requestSubmit()");
        await until("!!document.querySelector('input[name=usuario]')","Saída do segmento de SST");
    };
    const select = async (unit) => {
        if ((await context()).current.branchId===unit.branchId) return;
        await go(root+"/contexto");
        await js("Array.from(document.querySelectorAll('main form')).find(form=>form.elements.filial?.value==="+JSON.stringify(unit.branchId)+").requestSubmit()");
        await until("location.pathname==='/sst/'","Filial de SST selecionada");
    };
    const original = (await context()).current;
    await go(screen);
    check((await snap()).body.includes("Acesso restrito"),"O administrador precisa de autorização clínica para abrir a gestão.");
    await go(root+"/");
    await logout();
    await signIn("sst","clinico");
    const branch = (await context()).current;
    await logout();
    await signIn("sst");
    await select(branch);
    const team = service + "/equipe";
    const [approver] = (await api(team+"?q=Helena%20Prado")).data;
    const [holder] = (await api(team+"?q="+encodeURIComponent("Patrícia Melo"))).data;
    const changeRole = async (role, permissions=approver.permissions) => {
        const address = team+"/"+approver.id;
        const current = (await api(address)).data;
        const result = await api(address,{role,active:true,permissions,version:current.version},(await context()).csrf,"PUT");
        check(result.ok,"Perfil fictício para revisar autorização clínica.");
    };
    await changeRole("Administrador",[...new Set([...approver.permissions,"relatorios"])]);
    const stamp = Date.now().toString(36).toUpperCase();
    const date = new Date(Date.now()+20*86400000).toISOString().slice(0,10);
    const person = await api(service+"/profissionais",{name:"Profissional de teste "+stamp,category:"Medicina",credential:"QA-"+stamp,
        scope:"Atendimento de demonstração",expiresOn:date},(await context()).csrf);
    check(person.ok,"Profissional fictício preparado para o navegador.");
    const [{localId}] = (await api(service+"/clientes")).data;
    const structure=service+"/estrutura", csrf=(await context()).csrf;
    const site=await api(structure+"/empregadores",{parent:localId,name:"Estabelecimento clinico "+stamp,responsible:"Equipe de teste"},csrf);
    check(site.ok,"Estabelecimento fictício para prontuário.");
    const role=await api(structure+"/setores",{parent:site.data.id,name:"Funcao clinica "+stamp,sector:"Teste"},csrf);
    check(role.ok,"Função fictícia para prontuário.");
    const worker=await api(structure+"/trabalhadores",{parent:site.data.id,role:role.data.id,name:"Trabalhador clinico "+stamp,
        code:"CL-QA-"+stamp,employment:"Próprio"},csrf);
    check(worker.ok,"Trabalhador fictício para prontuário.");
    await logout();
    await signIn("sst","clinico");
    let resultPath;
    try {
        await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
        const source = root+"/profissionais/"+person.data.id;
        await go(source);
        await click("Revisar autorização clínica");
        await until("document.querySelector('main h1')?.innerText==='Nova autorização clínica'","Autorização iniciada pela ficha do profissional");
        const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid [name]:not([type=hidden])')).map(field=>field.name)");
        const before = await fields();
        const prior = (await api(service+"/permissoes-clinicas?q="+encodeURIComponent(holder.name))).data.rows.find(row=>row.grant.accountId===holder.account);
        if (prior) await go(screen+"/"+prior.grant.id+"/editar");
        await js("(() => { const form=document.querySelector('main form.form-grid'); form.querySelector('select[name=\"Input.Account\"]').value="+JSON.stringify(holder.account)
            +"; form.querySelector('select[name=\"Input.Professional\"]').value="+JSON.stringify(person.data.id)
            +"; form.elements['Input.Scope'].value='Escopo clínico fictício'; form.elements['Input.ExpiresOn'].value="+JSON.stringify(date)+"; form.requestSubmit(); })()");
        await until("!!document.querySelector('#revisao-clinica') && document.querySelector('#revisao-clinica').innerText.includes('QA-"+stamp+"')","Prévia com a credencial profissional");
        await click("Confirmar os dados da prévia","button");
        await until("location.pathname==="+JSON.stringify(prior ? screen+"/"+prior.grant.id : source)+" && !!document.querySelector('.record-form-notice')","Concessão salva e retorno à origem");
        const [saved] = (await api(service+"/permissoes-clinicas?q=QA-"+stamp)).data.rows;
        check(saved.status==="Vigente","Autorização vigente após confirmação no navegador.");
        const detail = screen+"/"+saved.grant.id;
        resultPath = service+"/permissoes-clinicas/"+saved.grant.id;
        await go(detail);
        await click("Editar autorização");
        await until("document.querySelector('main h1')?.innerText==='Editar autorização clínica'","Formulário de edição de autorização");
        check(JSON.stringify(await fields())===JSON.stringify(before),"Nova autorização e edição usam os mesmos campos.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"A autorização clínica cabe no celular.");
        await click("Cancelar");
        await until("location.pathname==="+JSON.stringify(detail)+" && !!document.querySelector('main details')","Ficha clínica reaberta");
        await js("(() => { const details=document.querySelector('main details'); details.open=true; details.querySelector('[name=Reason]').value='Fim do teste no navegador'; details.querySelector('form').requestSubmit(); })()");
        await until("document.querySelector('main .pill')?.innerText==='Revogada'","Autorização revogada no navegador");
        check(await js("document.querySelector('main').innerText.includes('Fim do teste no navegador')"),"A revogação mantém o motivo no histórico.");
        const workerPage=root+"/trabalhadores/"+worker.data.id;
        const encounterTitle="Atendimento de teste "+stamp;
        await go(workerPage);
        await click("Novo atendimento deste trabalhador");
        await until("document.querySelector('main h1')?.innerText==='Novo atendimento clínico'","Cadastro iniciado no trabalhador");
        const encounterFields=await fields();
        await js("(() => { const form=document.querySelector('main form.form-grid'); form.elements['Input.Title'].value="+JSON.stringify(encounterTitle)
            +"; form.elements['Input.Professional'].value="+JSON.stringify(person.data.id)
            +"; form.elements['Input.Note'].value='Anotação fictícia de teste';const data=new DataTransfer();data.items.add(new File(["
            +JSON.stringify("%PDF-1.4\nProntuario ficticio QA\n%%EOF\n") +"], 'atendimento-qa.pdf', {type:'application/pdf'})); "
            +"form.elements.Evidence.files=data.files; form.requestSubmit(); })()");
        await until("location.pathname==="+JSON.stringify(workerPage)+" && !!document.querySelector('.record-form-notice')","Atendimento salvo e retorno ao trabalhador");
        await click("Prontuário do trabalhador");
        await until("document.querySelector('main').innerText.includes("+JSON.stringify(encounterTitle)+")","Atendimento aparece no prontuário");
        await js("Array.from(document.querySelectorAll('main table a')).find(link=>link.innerText.includes("+JSON.stringify(encounterTitle)+")).click()");
        await until("document.querySelector('main').innerText.includes('atendimento-qa.pdf')","Anexo exibido na ficha clínica");
        const encounterPage=await js("location.pathname");
        await click("Editar atendimento");
        await until("document.querySelector('main h1')?.innerText==='Editar atendimento clínico'","Formulário de edição do atendimento");
        check(JSON.stringify(await fields())===JSON.stringify(encounterFields),"Novo atendimento e editar usam os mesmos campos.");
        await click("Cancelar");
        await until("location.pathname==="+JSON.stringify(encounterPage)+" && document.querySelector('main .pill')?.innerText==='Triagem'","Ficha clínica reaberta");
        await click("Iniciar atendimento","button");
        await until("document.querySelector('main .pill')?.innerText==='Em atendimento'","Atendimento clínico iniciado");
        await click("Finalizar atendimento","button");
        await until("document.querySelector('main .pill')?.innerText==='Finalizado'","Atendimento clínico finalizado");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"A ficha clínica cabe no celular.");
        console.log("Navegador · prontuário do trabalhador, formulário compartilhado, anexo e encerramento em tela estreita.");
        await go(workerPage);
        await click("Agendar exame deste trabalhador");
        await until("document.querySelector('main h1')?.innerText==='Agendar exame'","Agendamento iniciado no trabalhador");
        const examFields=await fields();
        await js("(() => { const form=document.querySelector('main form.form-grid'); form.elements['Input.Kind'].value='Audiometria'; "
            +"form.elements['Input.Professional'].value="+JSON.stringify(person.data.id)
            +"; form.elements['Input.Origin'].value='Consulta interna de teste'; form.requestSubmit(); })()");
        await until("location.pathname==="+JSON.stringify(workerPage)+" && !!document.querySelector('.record-form-notice')","Exame salvo e retorno ao trabalhador");
        await click("Exames do trabalhador");
        await until("!!document.querySelector('main table a')","Audiometria aparece na carteira de exames");
        await js("document.querySelector('main table a').click()");
        await until("document.querySelector('main .pill')?.innerText==='Agendado'","Ficha do agendamento aberta");
        const examPage=await js("location.pathname");
        await click("Editar exame");
        await until("document.querySelector('main h1')?.innerText==='Editar exame'","Formulário de edição do exame");
        check(JSON.stringify(await fields())===JSON.stringify(examFields),"Agendar e editar exame usam o mesmo formulário.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"O formulário de exame cabe no celular.");
        await click("Cancelar");
        await until("location.pathname==="+JSON.stringify(examPage)+" && document.querySelector('main .pill')?.innerText==='Agendado'","Ficha de exame reaberta");
        await click("Registrar convocação","button");
        await until("document.querySelector('main .pill')?.innerText==='Convocado'","Convocação registrada no histórico");
        await js("document.querySelector('[name=medicoes]').value='1000 | 13,5 | 15';document.querySelector('[name=anotacoes]').value='Nota reservada de teste';");
        await click("Registrar realização","button");
        await until("document.querySelector('main .pill')?.innerText==='Realizado' && document.querySelector('main table')?.innerText.includes('13,5')","Audiometria concluída com medição decimal");
        check(await js("document.querySelector('main').innerText.includes('Nota reservada de teste')"),"A ficha clínica mostra a nota reservada.");
        console.log("Navegador · agenda de exames, formulário único, convocação e audiometria em tela estreita.");
        await go(encounterPage);
        await click("Registrar atestado deste atendimento");
        await until("document.querySelector('main h1')?.innerText==='Novo atestado'","Atestado iniciado no prontuário");
        const certificateFields=await fields();
        await js("(() => {const form=document.querySelector('main form.form-grid'); form.elements['Input.Issuer'].value='Emissor fictício'; "
            +"form.querySelector('input[type=checkbox][name=\"Input.CountsAsAbsence\"]').checked=true; "
            +"form.elements['Input.Classification'].value='QA-TESTE'; form.elements['Input.ClassificationGroup'].value='Grupo de teste'; "
            +"const data=new DataTransfer(); data.items.add(new File(["+JSON.stringify("%PDF-1.4\nAtestado ficticio QA\n%%EOF\n")
            +"], 'atestado-qa.pdf', {type:'application/pdf'})); form.elements.Document.files=data.files; form.requestSubmit(); })()");
        await until("location.pathname==="+JSON.stringify(encounterPage)+" && !!document.querySelector('.record-form-notice')","Atestado salvo e retorno ao prontuário");
        await click("Atestados deste atendimento");
        await until("!!document.querySelector('main table a')","Atestado presente na carteira do atendimento");
        await js("document.querySelector('main table a').click()");
        await until("document.querySelector('main').innerText.includes('atestado-qa.pdf')","Documento privado na ficha do atestado");
        const certificatePage=await js("location.pathname");
        await click("Editar atestado");
        await until("document.querySelector('main h1')?.innerText==='Editar atestado'","Edição de atestado em página inteira");
        check(JSON.stringify(await fields())===JSON.stringify(certificateFields),"Registro e edição de atestado usam o mesmo formulário.");
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"O formulário de atestado cabe no celular.");
        await click("Cancelar");
        await until("location.pathname==="+JSON.stringify(certificatePage)+" && document.querySelector('main .pill')?.innerText==='Rascunho'","Ficha de atestado reaberta");
        await click("Confirmar registro","button");
        await until("document.querySelector('main .pill')?.innerText==='Registrado'","Atestado confirmado");
        await click("Painel de absenteísmo");
        await until("document.querySelector('main h1')?.innerText==='Painel de absenteísmo' && document.querySelector('main').innerText.includes('Trabalhador clinico "+stamp+"')",
            "Painel reflete o atestado do atendimento");
        console.log("Navegador · atestado iniciado no prontuário, formulário compartilhado, PDF privado e painel de absenteísmo.");
        await logout();
        await signIn("sst");
        try {
            await select(branch);
            await go(root+"/pcmso");
            await click("Novo PCMSO");
            await until("document.querySelector('main h1')?.innerText==='Novo PCMSO'","Cadastro de PCMSO na página inteira");
            const programFields=await fields();
            await js("(() => { const form=document.querySelector('main form.form-grid'); form.elements['Input.Title'].value="+JSON.stringify("PCMSO fictício "+stamp)
                +"; form.elements['Input.Site'].value="+JSON.stringify(site.data.id)
                +"; form.elements['Input.Role'].value="+JSON.stringify(role.data.id)
                +"; form.elements['Input.Doctor'].value="+JSON.stringify(person.data.id)
                +"; form.elements['Input.EndsOn'].value="+JSON.stringify(date)
                +"; form.elements['Input.Protocols[0].Kind'].value='Periódico'; form.elements['Input.Protocols[0].Procedure'].value='Procedimento fictício'; "
                +"form.elements['Input.Protocols[0].IntervalMonths'].value='12'; form.requestSubmit(); })()");
            await until("document.querySelector('main .pill')?.innerText==='Rascunho'","PCMSO persistido em rascunho");
            const programPage=await js("location.pathname");
            await click("Editar PCMSO");
            await until("document.querySelector('main h1')?.innerText==='Editar PCMSO'","Edição do programa no mesmo formulário");
            check(JSON.stringify(await fields())===JSON.stringify(programFields),"O PCMSO compartilha o formulário de cadastro e edição.");
            check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"O formulário do PCMSO cabe no celular.");
            await click("Cancelar");
            await until("location.pathname==="+JSON.stringify(programPage)+" && document.querySelector('main .pill')?.innerText==='Rascunho'","A edição voltou ao programa");
            await click("Publicar revisão","button");
            await until("document.querySelector('main .pill')?.innerText==='Vigente'","Revisão atual publicada");
            await click("Planejar exames");
            await until("document.querySelector('main h1')?.innerText==='Planejar exames do PCMSO'","Planejamento da revisão publicada");
            await click("Conferir prévia do agendamento","button");
            await until("document.querySelector('main').innerText.includes('Trabalhador clinico "+stamp+"')","Prévia mostra o trabalhador da função");
            await click("Confirmar 1 agendamento(s)","button");
            await until("document.querySelector('main .record-form-notice')?.innerText==='1 exame(s) agendado(s).'","Agendamento confirmado");
            await click("Abrir exame agendado");
            await until("document.querySelector('main').innerText.includes('Programa de origem')","Exame com vínculo do PCMSO");
            await go(programPage);
            await click("Relatório anual");
            await until("document.querySelector('main h1')?.innerText==='Relatório anual do PCMSO' && document.querySelector('main table')?.innerText.includes('Periódico')",
                "Relatório anual contém o exame agendado");
            console.log("Navegador · PCMSO, cadastro e edição em tela estreita, revisão publicada, exame e relatório anual.");
        } finally {
            await logout();
            await signIn("sst","clinico");
        }
    } finally {
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
        if (resultPath) {
            const entry = (await api(resultPath)).data.record.grant;
            if (!entry.revokedAt) await api(resultPath+"/revogar",{version:entry.version,reason:"Encerramento do teste de navegador"},(await context()).csrf);
        }
        await logout();
        await signIn("sst");
        await select(branch);
        await changeRole(approver.role);
        await select(original);
    }
    console.log("Navegador · autorização clínica, prévia, confirmação, mesmo formulário e revogação em tela estreita.");
}

try {
    // Na primeira inicialização o perfil pode demorar e a porta aparece antes da primeira página.
    const deadline=Date.now()+30000;
    let target;
    while(Date.now()<deadline) {
        check(instance.exitCode===null && !instance.signalCode,"O Chrome encerrou antes de abrir a página de teste.");
        try {
            const port=(await readFile(join(profile,"DevToolsActivePort"),"utf8")).split(/\r?\n/)[0];
            if (/^\d+$/.test(port)) {
                const response=await fetch("http://127.0.0.1:"+port+"/json/list",{signal:AbortSignal.timeout(1500)});
                if(response.ok) target=(await response.json()).find(page=>page.type==="page" && page.webSocketDebuggerUrl);
                if(target) break;
            }
        } catch(error) {
            if(error.code!=="ENOENT" && error.name!=="TimeoutError" && error.cause?.code!=="ECONNREFUSED") throw error;
        }
        await wait(100);
    }
    check(target,"O Chrome não abriu a página de teste em 30 segundos.");
    socket = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise((resolve,reject) => {
        socket.addEventListener("open",resolve,{once:true}); socket.addEventListener("error",reject,{once:true});
    });
    socket.addEventListener("message",event => {
        const incoming = JSON.parse(event.data);
        const pending = waiting.get(incoming.id);
        if (!pending) return;
        waiting.delete(incoming.id);
        clearTimeout(pending.timer);
        if (incoming.error) pending.reject(Error(incoming.error.message)); else pending.resolve(incoming.result);
    });
    await call("Page.enable");
    await call("Runtime.enable");
    if (process.argv[2] === "--avaliacao") {
        const { verifyTrial } = await import("./local-browser-trial.mjs");
        await verifyTrial({origin,call,js,until,go,screenshot,signIn});
    } else if (senderTest) {
        const { verifySender } = await import("./local-browser-sender.mjs");
        await verifySender({origin, call, js, until, go, screenshot});
    } else if (optics) {
        const { verifyOpticalStore } = await import("./local-browser-optical.mjs");
        await verifyOpticalStore({ origin, call, js, until, go, screenshot });
    } else if (tenders) {
        const { verifyTenderFilters } = await import("./local-browser-tenders.mjs");
        await verifyTenderFilters({ call, js, until, go, screenshot });
    } else if (fleet) {
        const { verifyFleet } = await import("./local-browser-fleet.mjs");
        await verifyFleet({ origin, call, js, until, go, screenshot });
    } else if (accounting) {
        const { verifyAccounting } = await import("./local-browser-accounting.mjs");
        await verifyAccounting({ origin, call, js, until, go, screenshot });
    } else if (charging) {
        const { verifyCharging } = await import("./local-browser-charging.mjs");
        await verifyCharging({ origin, call, js, until, go, screenshot });
    } else if (lawOffice) {
        const { verifyLawOffice } = await import("./local-browser-law-office.mjs");
        await verifyLawOffice({ origin, call, js, until, go, screenshot });
    } else if (blindReceipt) {
        const { verifyBlindReceipt } = await import("./local-browser-blind-receipt.mjs");
        await verifyBlindReceipt({ origin, call, js, until, go, screenshot });
    } else if (pickingWave) {
        const { verifyPickingWave } = await import("./local-browser-picking-wave.mjs");
        await verifyPickingWave({ origin, call, js, until, go, screenshot });
    } else if (fieldReplay) {
        const { verifyFieldReplay } = await import("./local-browser-field-replay.mjs");
        await verifyFieldReplay({ origin, socket, call, js, until, go }, process.argv[3]);
    } else if (fieldPagination) {
        const { verifyFieldPagination } = await import("./local-browser-field-pagination.mjs");
        await verifyFieldPagination({ origin, socket, call, js, until, go });
    } else if (fieldLogout) {
        const { verifyFieldLogout } = await import("./local-browser-field-logout.mjs");
        await verifyFieldLogout({ origin, socket, call, js, until, go, wait }, process.argv[3]);
    } else if (fieldTimeout) {
        const { verifyFieldTimeout } = await import("./local-browser-field-timeout.mjs");
        await verifyFieldTimeout({ origin, socket, call, js, until, wait }, process.argv[3]);
    } else if (independentField) {
        const { verifyIndependentFieldOrders } = await import("./local-browser-field-independent.mjs");
        await verifyIndependentFieldOrders({ origin, socket, call, js, until, go, wait }, process.argv[3]);
    } else {
        await browserSuite();
    }
} catch (error) {
    console.error(error.stack);
    process.exitCode=1;
} finally {
    if (socket?.readyState === WebSocket.OPEN) { await Promise.race([call("Browser.close").catch(()=>{}),wait(800)]); socket.close(); }
    if (!instance.killed) instance.kill();
}

async function browserSuite() {
    await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
    await go("/");
    await until("document.querySelectorAll('.product-card').length===8 && Array.from(document.images).every(img=>img.complete && img.naturalWidth>0)","Catálogo ou logomarcas indisponíveis");
    await screenshot("catalogo");
    const tickets = {};
    for (const slug of products) {
        await signIn(slug);
        await until("document.querySelector('h1').innerText==='Visão geral'",slug+" sem painel");
        check(await js("Boolean(document.querySelector('[data-dialog=buscar-telas] + [data-dialog=abrir-chamado]'))"),"Atalhos ausentes");
        await js(`(() => {
            document.querySelector("[data-dialog=abrir-chamado]").click();
            const form=document.querySelector("#abrir-chamado form");
            form.elements.Subject.value="Validação local de suporte";
            form.elements.Text.value="Abertura com dados fictícios.";
            form.requestSubmit();
        })()`);
        await until("Boolean(document.querySelector('.composer'))",slug+" abertura do chamado");
        tickets[slug] = await js("location.pathname.split('/').at(-1)");
        await js(`(() => {
            const form=document.querySelector(".composer");
            const files=new DataTransfer();
            files.items.add(new File(["Arquivo de validação"],"validacao.txt",{type:"text/plain"}));
            form.elements.Files.files=files.files;
            form.elements.text.value="Nova mensagem de teste.";
            form.requestSubmit();
        })()`);
        await until("document.querySelectorAll('.message').length===2 && !!document.querySelector('.attachment-list a')",slug+" resposta com arquivo");
        check(await js("document.querySelector('#ultima-mensagem').innerText.includes('Patrícia Melo') && !!document.querySelector('#ultima-mensagem time[datetime]')"),"Registro de autor ou data ausente");
        check(await js("fetch(document.querySelector('.attachment-list a').href).then(response=>response.text()).then(text=>text==='Arquivo de validação')"),"Arquivo anexado inválido");
        await call("Page.reload");
        await until("document.querySelector('#ultima-mensagem')?.textContent.includes('Nova mensagem de teste.')",slug+" persistência");
        if (slug==="seguranca") await screenshot("chamado-com-resposta");
        await go("/"+slug+"/relatorios");
        check(await js("document.querySelectorAll('table tbody tr').length===1"),"Relatório por filial inválido");
        await browserIntegration(slug);
        await go("/"+slug+"/mapa");
        const stages = await js("Array.from(document.querySelectorAll('main a')).filter(link=>link.pathname.includes('/operacao/')).map(link=>({path:link.pathname,title:link.textContent.trim()}))");
        check(stages.length>0,"Mapa sem etapas em "+slug);
        for (const stage of stages) {
            await go(stage.path);
            check((await snap()).title===stage.title,"Página da etapa indisponível em "+stage.path);
        }
        await go("/"+slug+"/mapa");
        const fieldViews = [["checklist","Checklist de campo"],["fotos","Fotos e evidências de campo"],["assinatura","Assinatura de campo"],
            ["andamento","Atualização de status"],["sincronizacao","Fila de sincronização"]];
        const fieldLinks = await js("Array.from(document.querySelectorAll('main a')).filter(link=>link.pathname.includes('/campo/')).map(link=>link.pathname)");
        for (const [view, title] of fieldViews) {
            const route = "/" + slug + "/campo/" + view;
            check(fieldLinks.includes(route),"Tela de campo ausente no mapa: "+route);
            await go(route);
            await until(`document.querySelector('main h1')?.innerText===${JSON.stringify(title)} &&
                document.querySelector('[data-field-nav] [aria-current=page]')?.pathname===${JSON.stringify(route)}`,"Tela de campo "+route);
        }
        for (const [route,title] of [["/conta/perfil","Meu perfil"],["/conta/seguranca","Segurança da conta"],["/notificacoes","Notificações"]]) {
            await go("/"+slug+route);
            check((await snap()).title===title,"Tela da conta indisponível em "+slug+route);
        }
        if (slug === "sst") { await browserSstStructure(); await browserSstClinical(); }
        if (slug === "climatizacao") await browserClimateAssets();
        if (slug === "dedetizacao") { await browserPestMonitoring(); await browserPestStock(); }
        if (slug === "agua-e-gas") {
            await browserWaterPricing();
            await browserWaterInventory();
            await browserWaterVessels();
            const supplyOrder = await browserWaterSupply();
            await browserWaterFinance(supplyOrder);
            await browserWaterFiscal(supplyOrder);
            await browserWaterRouteCost(supplyOrder);
            await browserWaterCounter();
            await browserWaterPublicOrder();
            await browserWaterDispatch();
        }
        await go("/"+slug+"/mapa");
        const appearancePath = "/"+slug+"/configuracao/aparencia";
        check(await js(`Array.from(document.querySelectorAll('main a')).some(link=>link.pathname===${JSON.stringify(appearancePath)})`),"Configuração ausente no mapa: "+appearancePath);
        const directories = [["contatos","Contatos da filial","Cadastrar contato"],["enderecos","Endereços da filial","Cadastrar endereço"]];
        for (const [resource] of directories) {
            const path = "/"+slug+"/"+resource;
            check(await js(`Array.from(document.querySelectorAll('main a')).some(link=>link.pathname===${JSON.stringify(path)})`),"Diretório ausente no mapa: "+path);
        }
        for (const [path,title] of [["equipe","Equipe e convites"],["perfis","Perfis de acesso"],["permissoes","Permissões"],["equipe/convites/novo","Cadastrar convite"]]) {
            await go("/"+slug+"/"+path);
            check((await snap()).title===title,"Tela de equipe indisponível em "+slug+"/"+path);
        }
        check(await js("document.querySelectorAll('main input[name=\"Input.Branches\"]').length>=2 && !!document.querySelector('main textarea[name=\"Input.Message\"]')"),
            "Escolha das unidades e mensagem indisponíveis em "+slug);
        for (const [resource,title,formTitle] of directories) {
            const path = "/"+slug+"/"+resource;
            await go(path);
            check((await snap()).title===title,"Diretório indisponível em "+path);
            await go(path+"/novo");
            check((await snap()).title===formTitle,"Formulário indisponível em "+path);
            await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
            check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth && document.querySelector('main .record-form-actions')?.innerText.includes('Cancelar')"),"Formulário móvel inválido em "+path);
            await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
        }
        await go(appearancePath);
        check((await snap()).title==="Configuração do segmento" && await js("Boolean(document.querySelector('main input[type=color]') && document.querySelector('main input[type=file]'))"),
            "Campos da configuração indisponíveis em "+slug);
        const approvalPath = "/"+slug+"/configuracao/aprovacoes";
        await go(approvalPath);
        check((await snap()).title==="Regras de aprovação","Regras de aprovação indisponíveis em "+slug);
        await go(approvalPath+"/novo");
        check(await js("document.querySelector('main h1').innerText==='Cadastrar regra de aprovação' && !!document.querySelector('main select[name=\"Input.Approver\"]')"),
            "Formulário de aprovação indisponível em "+slug);
        const transitionsPath = "/"+slug+"/configuracao/etapas";
        await go(transitionsPath);
        check((await snap()).title==="Etapas e transições","Transições indisponíveis em "+slug);
        await js("document.querySelector('main tbody a').click()");
        await until("document.querySelector('main h1')?.innerText==='Configurar etapa' && !!document.querySelector('main select[name=\"Input.Destination\"]')",
            "Formulário de transição indisponível em "+slug);
        await go(transitionsPath);
        await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Nova etapa').click()");
        await until("document.querySelector('main h1')?.innerText==='Cadastrar etapa' && !!document.querySelector('main select[name=\"Input.After\"]')",
            "Criação de etapa adicional indisponível em "+slug);
        const customPath = "/"+slug+"/configuracao/campos";
        await go(customPath);
        check((await snap()).title==="Campos obrigatórios","Campos obrigatórios indisponíveis em "+slug);
        await go(customPath+"/novo");
        check(await js("document.querySelector('main h1').innerText==='Cadastrar campo' && document.querySelector('select[name=\"Input.Kind\"]').options.length===5"),
            "Formulário de campo personalizado indisponível em "+slug);
        await go("/"+slug+"/configuracao/emissao");
        check((await snap()).title==="Documentos por etapa" && await js("Boolean(document.querySelector('main select[name=revision]'))"),
            "Configuração de emissão indisponível em "+slug);
        const modelPath = "/"+slug+"/configuracao/modelos";
        await go(modelPath);
        check((await snap()).title==="Modelos de documentos","Modelos indisponíveis em "+slug);
        await go(modelPath+"/novo");
        check(await js("document.querySelector('main h1').innerText==='Cadastrar modelo de documento' && !!document.querySelector('main textarea[name=\"Input.Body\"]')"),
            "Formulário de modelo indisponível em "+slug);
        if (slug === "seguranca") {
            const modelName = "Modelo navegador QA " + Date.now();
            await js(`(() => {
                const form=document.querySelector('main form');
                form.elements['Input.Name'].value=${JSON.stringify(modelName)};
                form.elements['Input.Kind'].value='Relatório';
                form.elements['Input.Heading'].value='Relatório {{protocolo}}';
                form.elements['Input.Body'].value='Atendimento demonstrativo de {{cliente}}.';
                form.requestSubmit();
            })()`);
            await until("document.querySelector('main .record-form-notice')?.innerText.includes('Rascunho salvo')","Salvar rascunho do modelo");
            await js("Array.from(document.querySelectorAll('main a')).find(link=>link.textContent.trim()==='Editar modelo').click()");
            await until("document.querySelector('main h1')?.innerText==='Editar modelo de documento'","Editar modelo pelo mesmo formulário");
            await js("Array.from(document.querySelectorAll('main button')).find(button=>button.textContent.trim()==='Publicar revisão').click()");
            await until("document.querySelector('main .record-form-notice')?.innerText.includes('Revisão publicada') && document.querySelector('main table')?.innerText.includes('Revisão 1')",
                "Publicar e consultar revisão do modelo");
            await js("Array.from(document.querySelectorAll('main button')).find(button=>button.textContent.trim()==='Arquivar').click()");
            await until("document.querySelector('main .record-form-notice')?.innerText.includes('Modelo arquivado')","Arquivar modelo de QA");
            await browserSecurityQuotes();
        }
        if (slug === "extintores") {
            await go("/extintores/agenda");
            check((await snap()).title==="Agenda de coletas e serviços","Agenda de Extintores indisponível.");
            await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Agendar compromisso').click()");
            await until("location.pathname==='/extintores/agenda/novo' && document.querySelector('h1')?.innerText==='Agendar compromisso'", "Formulário de agenda de Extintores");
            await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
            check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth && document.querySelector('main input[name=\"Input.Day\"]').type==='date' && document.querySelector('main input[name=\"Input.Time\"]').type==='time'"),"Formulário de agendamento móvel.");
            await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
            await go("/extintores/recargas-programadas?q=Teste&situacao=vencidos&p=2");
            check((await snap()).title==="Recargas programadas","Lista de recargas programadas indisponível.");
            await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Novo plano').click()");
            await until("location.pathname==='/extintores/recargas-programadas/novo' && document.querySelector('h1')?.innerText==='Cadastrar plano de recarga'","Cadastro em página inteira");
            await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
            check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth && document.querySelector('main input[name=serie]').type==='search'"),"Cadastro de recarga no celular.");
            await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Cancelar').click()");
            await until(`location.pathname==='/extintores/recargas-programadas' && document.querySelector('main input[name=q]')?.value==='Teste' &&
                document.querySelector('main select[name=situacao]')?.value==='vencidos' && new URLSearchParams(location.search).get('p')==='2'`,"Retorno aos filtros de recargas programadas");
            await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
        }
        await go("/"+slug+"/clientes/novo");
        await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
        check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth && document.querySelector('main .record-form-actions')?.innerText.includes('Cancelar')"),"Formulário móvel inválido em "+slug);
        await call("Emulation.setDeviceMetricsOverride",{width:1400,height:920,deviceScaleFactor:1,mobile:false});
        console.log("Razor Pages · login, chamado, resposta e relatório · "+slug);
    }

    const forbidden = await js(`fetch("/sst/chamados/"+${JSON.stringify(tickets.seguranca)},{redirect:"manual"}).then(response=>response.status)`);
    check(forbidden===404,"Chamado apareceu em outro produto");
    async function selectSecurityBranch() {
        await go("/seguranca/contexto");
        await js(`(() => {
            const company = Array.from(document.querySelectorAll('main .panel')).find(panel=>panel.querySelector('h2')?.textContent.trim()==='Órbita Segurança Eletrônica');
            Array.from(company.querySelectorAll('form[action*=Selecionar]')).find(form=>form.textContent.includes('Filial Contagem')).requestSubmit();
        })()`);
        await until("document.querySelector('h1').innerText==='Visão geral'","Troca de filial");
    }
    await selectSecurityBranch();
    const denied = await js(`fetch("/seguranca/chamados/"+${JSON.stringify(tickets.seguranca)},{redirect:"manual"}).then(response=>response.status)`);
    check(denied===404,"Chamado apareceu em outra filial");

    const base = "/seguranca/api/v1";
    const identity = await api(base+"/contexto");
    const originalAppearance = await api(base+"/aparencia");
    check(originalAppearance.ok,"Configuração da empresa indisponível.");
    const fieldLabel = "Roteiro técnico QA";
    const addedLogo = !originalAppearance.data.logoPath;
    await go("/seguranca/configuracao/aparencia");
    await js(`(async () => {
        const form=document.querySelector('main form');
        form.elements['Input.FieldName'].value=${JSON.stringify(fieldLabel)};
        if (${JSON.stringify(addedLogo)}) {
            const image=document.createElement('canvas');
            image.width=64; image.height=48;
            const paint=image.getContext('2d');
            paint.fillStyle='#174b87'; paint.fillRect(0,0,64,48);
            paint.fillStyle='#ff914d'; paint.fillRect(10,10,44,28);
            const blob=await new Promise(resolve=>image.toBlob(resolve,'image/png'));
            const transfer=new DataTransfer();
            transfer.items.add(new File([blob],'logo-qa.png',{type:'image/png'}));
            form.elements.Logo.files=transfer.files;
        }
        form.requestSubmit();
    })()`);
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Configuração da empresa salva')","Salvamento da configuração pelo formulário");
    if (addedLogo) await until("document.querySelector('.sidebar .brand img')?.naturalWidth===64","Logotipo personalizado carregado no navegador");
    const clients = await api(base+"/clientes");
    const assigned = await api(base+"/ordens?q="+encodeURIComponent("exemplo 2"));
    check(clients.ok && clients.data.length && assigned.ok && assigned.data.length,"Dados da filial para testar modo de campo indisponíveis.");
    const existing = await api(base+"/ordens/"+assigned.data.at(-1).id);
    const fieldTitle = "Visita de campo QA " + Date.now();
    const site = await api(base+"/unidades",{name:fieldTitle,clientUnitId:clients.data[0].localId,address:"Rua de teste, 8"},identity.data.csrf);
    check(site.ok,"Falha ao cadastrar unidade de teste.");
    const installed = await api(base+"/instalacoes",{siteId:site.data.id,name:"Alarme de teste",kind:"Alarme"},identity.data.csrf);
    check(installed.ok,"Falha ao cadastrar sistema de teste.");
    const checklist = await api(base+"/checklists",{name:fieldTitle,systemKind:"Alarme",questions:"Testar sensor de presença\nConferir sinal sonoro",
        requirePhoto:true,requireSignature:true},identity.data.csrf);
    check(checklist.ok,"Falha ao cadastrar checklist de teste.");
    const [randomDay,randomTime] = crypto.getRandomValues(new Uint16Array(2));
    const startTime = "14:"+String(randomTime%60).padStart(2,"0");
    let visit;
    for (let attempt=0;attempt<8;attempt++) {
        const date = new Date(Date.now()+86400000*(2+(randomDay+attempt*7)%80)).toISOString().slice(0,10);
        visit = await api(base+"/agenda",{siteId:site.data.id,systemId:installed.data.id,checklistId:checklist.data.id,
            technicianId:existing.data.order.assignedId,kind:"Corretiva",date,startTime,duration:15},identity.data.csrf);
        if (visit.status!==409) break;
    }
    check(visit.ok,"Falha ao preparar visita de campo: "+JSON.stringify(visit));
    const fieldsPath = base+"/configuracao/campos";
    const rulesPath = base+"/configuracao/aprovacoes";
    for (const [endpoint, list] of [
        [fieldsPath, data => data.fields.filter(row=>row.stage==="checklists").map(row=>row.definition)
            .filter(field=>field.active && /^Arquivo offline QA \d+$/.test(field.name))],
        [rulesPath, data => data.rules.filter(rule=>rule.active && rule.stage==="checklists" && /^Revisao offline QA \d+$/.test(rule.name))]
    ]) {
        let previous = (await api(endpoint)).data;
        for (const item of list(previous)) {
            check((await api(endpoint+"/"+item.id+"/situacao",{active:false,version:previous.version},identity.data.csrf)).ok,
                "Não foi possível arquivar a configuração temporária de um teste interrompido.");
            previous = (await api(endpoint)).data;
        }
    }
    const configuredFields = await api(fieldsPath);
    const customFile = await api(fieldsPath,{name:"Arquivo offline QA "+Date.now(),stage:"checklists",kind:"file",required:true,
        condition:"Sempre",version:configuredFields.data.version},identity.data.csrf);
    check(customFile.ok,"Falha ao configurar campo de arquivo para trabalho offline: "+JSON.stringify(customFile));
    const fileKey = "personalizado_" + customFile.data.id.replaceAll("-", "");
    const configuredRules = await api(rulesPath);
    const policy = await api(rulesPath,{name:"Revisao offline QA "+Date.now(),stage:"checklists",approver:"Administrador da filial",
        condition:"Sempre",version:configuredRules.data.version},identity.data.csrf);
    check(policy.ok,"Falha ao configurar aprovação do trabalho offline.");
    const opened = await api(base+"/agenda/"+visit.data.id+"/ordem",{version:1},identity.data.csrf);
    check(opened.ok,"Falha ao abrir ordem de campo: "+JSON.stringify(opened));
    const orderId = opened.data.orderId;
    await go("/seguranca/contexto");
    await js("document.querySelector('form[action*=Sair]').requestSubmit()");
    await until("!!document.querySelector('.identity-card input[name=usuario]')","Logout do produto");
    await signIn("seguranca","tecnico","/campo");
    check((await snap()).title===fieldLabel,"A operação de campo não mostra o nome da empresa conectada.");
    const formSelector = "Array.from(document.querySelectorAll('[data-field-orders] form')).find(form=>form.innerText.includes(" + JSON.stringify(fieldTitle) + "))";
    await until("Boolean(" + formSelector + ")","Tarefa atribuída indisponível no modo de campo");
    check(await js(`(${formSelector}).elements.item_1?.required && (${formSelector}).innerText.includes('Testar sensor de presença')
        && (${formSelector}).elements[${JSON.stringify(fileKey)}].required && (${formSelector}).querySelector('input[capture]').required`),
        "Checklist, foto e campo de arquivo obrigatórios indisponíveis no formulário offline.");
    await call("Network.enable");
    await until("!!navigator.serviceWorker.controller","Service worker do modo de campo");
    const targets = (await call("Target.getTargets")).targetInfos;
    const worker = targets.find(item=>item.type==="service_worker" && item.url===origin+"/seguranca/service-worker.js");
    check(worker,"Service worker de Segurança Eletrônica indisponível no navegador de teste.");
    const {sessionId:workerSession} = await call("Target.attachToTarget",{targetId:worker.targetId,flatten:true});
    await call("Network.enable",{},workerSession);
    await call("Network.setBlockedURLs",{urls:[origin+"/seguranca/*"]},workerSession);
    await call("Network.emulateNetworkConditions",{offline:true,latency:0,downloadThroughput:0,uploadThroughput:0});
    await until("!navigator.onLine","Modo offline");
    const fieldPath = (screen) => "/seguranca/campo/"+screen+"?ordem="+orderId;
    await go(fieldPath("checklist"));
    await until(`document.querySelector('[data-field-root][data-offline-shell]') && Boolean(${formSelector})`,"Checklist carregado sem conexão");
    await js(`(() => {
        const form=${formSelector};
        form.elements.diagnostico.value="Registro de campo sem internet.";
        form.elements.teste.value="Checklist fictício concluído.";
        form.elements.conforme.checked=true;
        form.elements.item_1.value="Sim";
        form.elements.item_2.value="Não se aplica";
        form.elements.identified.checked=true;
        form.elements.evidenceChecked.checked=true;
        form.elements.note.value="Conferência visual executada";
        form.requestSubmit();
    })()`);
    await until("document.querySelector('.field-message')?.innerText.includes('Rascunho salvo')","Checklist armazenado localmente");
    await go(fieldPath("fotos"));
    await until("!!document.querySelector('[data-field-orders] input[name=photoDescription]')","Tela offline de fotos");
    await js(`(async () => {
        const form=${formSelector};
        form.elements.photoDescription.value="Fixação do sensor";
        form.elements.note.value="Após a inspeção";
        const image=document.createElement("canvas");
        image.width=48;image.height=48;
        image.getContext("2d").fillRect(5,5,30,30);
        const blob=await new Promise(resolve=>image.toBlob(resolve,"image/png"));
        const transfer=new DataTransfer();
        transfer.items.add(new File([blob],"evidencia-de-teste.png",{type:"image/png"}));
        form.querySelector("input[capture]").files=transfer.files;
        const documentTransfer=new DataTransfer();
        documentTransfer.items.add(new File(["Anexo registrado sem conexão."],"anexo-offline.txt",{type:"text/plain"}));
        form.elements[${JSON.stringify(fileKey)}].files=documentTransfer.files;
        form.requestSubmit();
    })()`);
    await until("document.querySelector('.field-message')?.innerText.includes('Rascunho salvo')","Foto e anexo armazenados localmente");
    await call("Page.reload");
    await until(`document.querySelector('.field-photo')?.getAttribute('src')?.startsWith('data:image/jpeg') &&
        document.querySelector('[data-field-orders] input[name=photoDescription]').value==='Fixação do sensor'`,"Captura e metadados preservados após recarga offline");
    await go(fieldPath("assinatura"));
    await until("!!document.querySelector('[data-field-orders] canvas')","Tela offline de assinatura");
    const point = await js(`(() => {
        const canvas=(${formSelector}).querySelector("canvas");
        canvas.scrollIntoView({block:"center"});
        const rect=canvas.getBoundingClientRect();
        return {x:Math.round(rect.left+20),y:Math.round(rect.top+20)};
    })()`);
    await call("Input.dispatchMouseEvent",{type:"mousePressed",button:"left",clickCount:1,...point});
    await call("Input.dispatchMouseEvent",{type:"mouseMoved",buttons:1,x:point.x+35,y:point.y+20});
    await call("Input.dispatchMouseEvent",{type:"mouseReleased",button:"left",clickCount:1,x:point.x+35,y:point.y+20});
    await js(`(() => {
        const form=${formSelector};
        form.elements.signerName.value="Pessoa fictícia";
        form.elements.signerRelation.value="Responsável pela visita";
        form.elements.acknowledged.checked=true;
        form.requestSubmit();
    })()`);
    await until("document.querySelector('.field-message')?.innerText.includes('Rascunho salvo')","Assinatura armazenada localmente");
    await go(fieldPath("andamento"));
    await until("!!document.querySelector('[data-field-orders] select[name=fieldStatus]')","Tela offline de andamento");
    await js(`(() => {
        const form=${formSelector};
        form.elements.fieldStatus.value="Em execução";
        form.elements.note.value="Atendimento em andamento";
        form.requestSubmit();
    })()`);
    await until("document.querySelector('.field-message')?.innerText.includes('salvo na fila')","Andamento adicionado");
    await go(fieldPath("sincronizacao"));
    await until(`document.querySelectorAll('[data-field-pending] .field-queue-entry').length===1 &&
        document.querySelector('[data-field-pending]').innerText.includes('Pendente')`,"Andamento gravado na fila offline");
    await go(fieldPath("andamento"));
    await until("!!document.querySelector('[data-field-orders] select[name=fieldStatus]')","Etapa continua disponível após gravar andamento");
    await js(`(() => {
        const form=${formSelector};
        form.elements.fieldStatus.value="Concluído";
        form.elements.note.value="Visita entregue para revisão";
        form.requestSubmit();
    })()`);
    await until("document.querySelector('[data-field-orders]').innerText.includes('pendente de envio')","Conclusão colocou o atendimento na fila");
    await go(fieldPath("sincronizacao"));
    await until(`document.querySelectorAll('[data-field-pending] .field-queue-entry').length===2 &&
        [...document.querySelectorAll('[data-field-pending] .field-queue-entry .pill')].every(item=>item.innerText==='Pendente')`,"Andamento e conclusão preservados na fila");
    await call("Page.reload");
    await until("document.querySelectorAll('[data-field-pending] .field-queue-entry').length===2","Persistência offline após recarga");
    check((await snap()).title==="Fila de sincronização" && await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),
        "Fila offline não abre a tela correta ou ultrapassa a largura.");
    await call("Network.setBlockedURLs",{urls:[]},workerSession);
    await call("Network.emulateNetworkConditions",{offline:false,latency:0,downloadThroughput:-1,uploadThroughput:-1});
    await until("document.querySelector('[data-field-pending]').innerText.includes('Aguardando aprovação')","Sincronização para a fila de aprovação após reconexão");
    const synced = await api(base+"/ordens/"+orderId);
    const checklists = synced.data?.approvals?.find(item=>item.stage==="checklists" && item.pending);
    const evidence = checklists?.evidence ? JSON.parse(checklists.evidence) : {};
    const answers = checklists?.values ? JSON.parse(checklists.values) : {};
    check(synced.ok && synced.data.checklist.revision===1 && answers.item_1==="Sim" && answers.item_2==="Não se aplica"
        && evidence.photo?.startsWith("data:image/jpeg") && evidence.signature?.startsWith("data:image/png") && answers[fileKey]==="anexo-offline.txt" && !evidence.files
        && evidence.field?.photo.description==="Fixação do sensor" && evidence.field?.signer.signer==="Pessoa fictícia"
        && evidence.field?.checklist.identified===true && evidence.field?.note==="Visita entregue para revisão",
        "Respostas, foto, assinatura e arquivo privado do checklist versionado não foram gravados no MySQL.");
    const progress = synced.data.history.filter(item=>item.stage==="checklists");
    check(progress.length===1 && progress[0].held && JSON.parse(progress[0].evidence).field.status==="Em execução",
        "O andamento deve ficar no histórico e a conclusão aguardar a decisão do administrador.");
    await go("/seguranca/contexto");
    await js("document.querySelector('form[action*=Sair]').requestSubmit()");
    await until("!!document.querySelector('.identity-card input[name=usuario]')","Logout do técnico");
    await signIn("seguranca");
    await selectSecurityBranch();
    const adminContext = await api(base+"/contexto");
    await go("/seguranca/notificacoes?situacao=nao-lidas");
    const approvalNotice = `Array.from(document.querySelectorAll('main tbody tr')).find(row=>row.innerText.includes(${JSON.stringify(fieldTitle)})
        && row.innerText.includes('Aprovação aguardando revisão'))`;
    check(await js(`!!(${approvalNotice})`),"Pedido de aprovação ausente nas notificações da filial.");
    await js(`(${approvalNotice}).querySelector('form').requestSubmit()`);
    await until(`!(${approvalNotice})`,"Notificação marcada como lida");
    await go("/seguranca/notificacoes?situacao=lidas");
    check(await js(`!!(${approvalNotice})`),"Leitura da notificação não persistiu.");
    await go("/seguranca/aprovacoes");
    check(await js(`document.querySelector('main').innerText.includes(${JSON.stringify(fieldTitle)})`),"Visita pendente ausente na fila de aprovação.");
    await go("/seguranca/ordens/"+orderId);
    const pendingDownload = base+"/ordens/"+orderId+"/arquivos/"+checklists.id+"/"+fileKey;
    check(await js(`fetch(${JSON.stringify(pendingDownload)}).then(response=>response.ok && response.headers.get('Content-Disposition').includes('anexo-offline.txt'))`),
        "Arquivo do checklist pendente indisponível para o aprovador.");
    await js(`(() => {
        const approve=document.querySelector('main button[name=approve][value=true]');
        approve.form.elements.note.value='Conferido no navegador';
        approve.click();
    })()`);
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Etapa aprovada')","Aprovação pelo formulário da ordem");
    const confirmed = await api(base+"/ordens/"+orderId);
    const recorded = confirmed.data.history.find(item=>item.stage==="checklists" && !item.held);
    check(recorded && JSON.parse(recorded.values).item_1==="Sim" && JSON.parse(recorded.evidence).signature,"Evidências ausentes após aprovação.");
    check(await js(`fetch(${JSON.stringify(base+"/ordens/"+orderId+"/arquivos/"+recorded.id+"/"+fileKey)}).then(response=>response.text())`)==="Anexo registrado sem conexão.",
        "Arquivo sincronizado indisponível após aprovação.");
    check(await js(`fetch(${JSON.stringify(pendingDownload)}).then(response=>response.status)` )===404,"Arquivo pendente ainda disponível após aprovação.");
    const completedReport = await api(base+"/ordens/"+orderId+"/eventos",{operationId:crypto.randomUUID(),version:confirmed.data.order.version,
        stage:"relatorio-visita",values:{conclusao:"Atendimento concluído e registrado para emissão."}},adminContext.data.csrf);
    check(completedReport.ok,"Falha ao concluir o relatório da visita.");
    await go("/seguranca/operacao/relatorio-visita/"+orderId);
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Documentos da etapa').click()");
    await until("document.querySelector('main h1')?.innerText==='Relatório técnico de visita'","Tela independente de emissão de visita");
    check(await js(`fetch(document.querySelector('main a[href*="handler=Previa"]').href).then(response=>response.ok && response.headers.get('content-type').includes('application/pdf'))`),
        "Prévia em PDF do relatório da visita indisponível.");
    await js("Array.from(document.querySelectorAll('main button')).find(button=>button.innerText==='Emitir e registrar').click()");
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Documento emitido')","Emissão da visita pelo formulário");
    check(await js(`fetch(document.querySelector('main a[href$="/pdf"]').href).then(response=>response.text()).then(pdf=>pdf.startsWith('%PDF') && pdf.includes('Testar sensor de'))`),
        "Relatório da visita com respostas do checklist indisponível no histórico.");
    const currentRules = await api(rulesPath);
    const archivedRule = await api(rulesPath+"/"+policy.data.id+"/situacao",{active:false,version:currentRules.data.version},adminContext.data.csrf);
    check(archivedRule.ok,"Falha ao arquivar a regra temporária.");
    const currentFields = await api(fieldsPath);
    const archivedField = await api(fieldsPath+"/"+customFile.data.id+"/situacao",{active:false,version:currentFields.data.version},adminContext.data.csrf);
    check(archivedField.ok,"Falha ao arquivar o campo temporário.");
    console.log("Navegador · telas de checklist, fotos, assinatura, andamento e fila abriram offline. Evidências e anexo aprovados após sincronizar.");
    const updatedAppearance = await api(base+"/aparencia");
    check(updatedAppearance.data.fieldName===fieldLabel,"Contexto original da configuração indisponível ao retornar.");
    const restored = await api(base+"/aparencia",{...originalAppearance.data,version:updatedAppearance.data.version},adminContext.data.csrf,"PUT");
    check(restored.ok,"Falha ao restaurar a configuração de QA.");
    if (addedLogo) {
        await go("/seguranca/configuracao/aparencia");
        await js(`(() => {
            const form=document.querySelector('main form');
            form.querySelector('input[name=RemoveLogo][type=checkbox]').checked=true;
            form.requestSubmit();
        })()`);
        await until("document.querySelector('main .record-form-notice') && !document.querySelector('main input[name=RemoveLogo][type=checkbox]')","Remoção do logotipo de QA");
    }
    await go("/seguranca/contexto");
    await js("document.querySelector('form[action*=Sair]').requestSubmit()");
    await until("!!document.querySelector('.identity-card input[name=usuario]')","Logout após restaurar configuração");
    await signIn("seguranca","suporte","/atendimento");
    await until("document.querySelector('h1').innerText==='Fila de atendimento Tonni'","Fila Tonni");
    check(await js("fetch('/sst/api/v1/contexto').then(response=>response.ok)"),"Logout afetou a sessão de outro produto");
    await go("/seguranca/atendimento/"+tickets.seguranca);
    await js(`(() => {
        const form=document.querySelector(".composer");
        form.elements.text.value="Atendimento de teste Tonni.";
        form.requestSubmit();
    })()`);
    await until("document.querySelector('#ultima-mensagem.from-support')?.textContent.includes('Atendimento de teste Tonni.')","Resposta da equipe Tonni");
    await call("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Chamado extrapolou o viewport móvel");
    await screenshot("chamado-mobile");
    await go("/seguranca/contexto");
    await js("document.querySelector('form[action*=Sair]').requestSubmit()");
    await until("!!document.querySelector('.identity-card input[name=usuario]')","Saída da equipe de atendimento");
    await signIn("seguranca");
    await go("/seguranca/notificacoes?situacao=nao-lidas");
    check(await js(`Array.from(document.querySelectorAll('main tbody a')).some(link=>link.pathname===
        ${JSON.stringify("/seguranca/chamados/"+tickets.seguranca)} && link.innerText.includes('Resposta do Suporte Técnico'))`),
        "Notificação do Suporte Técnico ausente para quem abriu o chamado.");
    await js("document.querySelector('main form[action*=LerTodas]').requestSubmit()");
    await until("document.querySelector('main .empty-state')?.innerText.includes('Nenhuma notificação')","Leitura em lote persistida");
    console.log("Navegador · oito segmentos, isolamento de chamado e fila Tonni aprovados.");

    const extinguisher = "/extintores/api/v1";
    const workshopAdmin = (await api(extinguisher+"/contexto")).data;
    const staff = await api(extinguisher+"/equipe?q=tecnico%40tonni.test&ativo=true");
    const workshopTechnician = staff.data.find(row=>row.email==="tecnico@tonni.test");
    check(workshopTechnician,"O técnico de Extintores precisa de um vínculo no ambiente de teste.");
    await go("/extintores/contexto");
    await js(`Array.from(document.querySelectorAll('main form[action*=Selecionar]')).find(form=>
        form.elements.filial?.value===${JSON.stringify(workshopTechnician.branch)}).requestSubmit()`);
    await until("location.pathname==='/extintores/'","Filial da oficina");
    const workshopClient = (await api(extinguisher+"/clientes")).data[0];
    const csrf = workshopAdmin.csrf;
    const stamp = crypto.randomUUID().slice(0,8).toUpperCase();
    const series = ["OFF-EXT-A-"+stamp,"OFF-EXT-B-"+stamp];
    const stockCode = "MAT-OFF-"+stamp;
    await go("/extintores/estoque");
    check((await snap()).title==="Controle de estoque", "Controle de estoque da oficina disponível pelo segmento.");
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Cadastrar material').click()");
    await until("location.pathname==='/extintores/estoque/novo' && document.querySelector('h1')?.innerText==='Cadastrar material'", "Formulário do lote de material");
    await js(`(() => {
        const form = document.querySelector('main form.form-grid');
        for (const [key, value] of Object.entries(${JSON.stringify({"Input.Code":stockCode,"Input.Name":"Material fictício offline",
            "Input.Category":"Peça","Input.Batch":"QA-"+stamp,"Input.Unit":"un.","Input.Location":"Depósito de teste",Opening:"2,5"})}))
            form.elements[key].value=value;
        form.requestSubmit();
    })()`);
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Material salvo')", "Saldo inicial cadastrado pelo formulário");
    const partPath = (await snap()).url;
    const partApi = extinguisher + partPath.slice("/extintores".length);
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Editar material').click()");
    await until(`location.pathname===${JSON.stringify(partPath+"/editar")} && document.querySelector('main input[name="Input.Name"]')?.value==='Material fictício offline'`,
        "Mesmo formulário de estoque carrega o material na edição");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"), "Formulário do material no viewport móvel.");
    await go(partPath);
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Conferir lote').click()");
    await until(`document.querySelector('main h1')?.innerText==='Nova contagem de inventário' &&
        document.querySelector('main textarea[name=CountText]')?.value.trim()===${JSON.stringify(stockCode+":")}`, "Contagem aberta pelo lote em estoque");
    await js(`(() => {
        const form=document.querySelector('main form.form-grid');
        form.elements.CountText.value=${JSON.stringify(stockCode+": 3")};
        form.elements.Reason.value='Contagem de teste pelo celular';
        form.requestSubmit();
    })()`);
    await until("document.querySelector('main [aria-label=\"Prévia da contagem\"]')?.innerText.includes('+0,5')", "Prévia da contagem mostra a diferença");
    check((await api(partApi)).data.balance===2.5,"A prévia da contagem preserva o saldo.");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"), "Prévia do inventário no viewport móvel.");
    await js("Array.from(document.querySelectorAll('main button')).find(button=>button.innerText==='Confirmar contagem').click()");
    await until(`document.querySelector('main .record-form-notice')?.innerText.includes('Contagem confirmada') &&
        document.querySelector('main tbody')?.innerText.includes('+0,5')`,"Contagem confirmada e consultável");
    const physicalCount = (await snap()).url;
    await go("/extintores/inventario?q="+stockCode+"&tipo=Ajuste");
    check(await js(`document.querySelector('main tbody').innerText.includes('Ajuste de inventário') &&
        [...document.querySelectorAll('main tbody a')].some(link=>new URL(link.href).pathname===${JSON.stringify(physicalCount)})`),
    "Histórico de movimentos aponta para a contagem confirmada.");
    console.log("Navegador · prévia, confirmação e histórico de inventário conferidos no celular.");
    const supplierName = "Fornecedor fictício "+stamp;
    await go("/extintores/fornecedores");
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Novo fornecedor').click()");
    await until("document.querySelector('main h1')?.innerText==='Cadastrar fornecedor'", "Cadastro de fornecedor em página inteira");
    await js(`(() => {
        const form=document.querySelector('main form.form-grid');
        form.elements['Input.Name'].value=${JSON.stringify(supplierName)};
        form.elements['Input.Category'].value='Materiais de oficina';
        form.elements['Input.City'].value='Contagem';
        form.requestSubmit();
    })()`);
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Fornecedor salvo')","Fornecedor gravado pelo formulário");
    const supplierPath = (await snap()).url;
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Editar fornecedor').click()");
    await until(`document.querySelector('main h1')?.innerText==='Editar fornecedor' &&
        document.querySelector('main input[name="Input.Name"]')?.value===${JSON.stringify(supplierName)}`,"Edição carrega os dados do fornecedor");
    await go(supplierPath);
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Nova compra').click()");
    await until(`document.querySelector('main h1')?.innerText==='Cadastrar compra' &&
        document.querySelector('main select[name=SupplierId] option:checked')?.innerText===${JSON.stringify(supplierName)}`,
        "Compra iniciada pelo fornecedor selecionado");
    await js(`(() => {
        const form=document.querySelector('main form.form-grid');
        form.elements.Items.value=${JSON.stringify(stockCode+": 1")};
        form.elements.Total.value='10,50';
        form.requestSubmit();
    })()`);
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Compra salva')", "Compra registrada sem entrada no estoque");
    const purchasePath = (await snap()).url;
    check((await api(partApi)).data.balance===3,"O cadastro da compra preserva o estoque.");
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Receber materiais').click()");
    await until(`document.querySelector('main h1')?.innerText==='Receber materiais' &&
        document.querySelector('main textarea[name=Items]')?.value.trim()===${JSON.stringify(stockCode+": 1")}`, "Recebimento usa o saldo da compra");
    await js("document.querySelector('main form.form-grid').requestSubmit()");
    await until("document.querySelector('main [aria-label=\"Prévia do recebimento\"] tbody')?.innerText.includes('4')", "Prévia da entrada mostra o saldo de destino");
    check((await api(partApi)).data.balance===3,"A prévia da entrada preserva o estoque.");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"), "Recebimento no viewport móvel.");
    await js("Array.from(document.querySelectorAll('main button')).find(button=>button.innerText==='Confirmar recebimento').click()");
    await until(`document.querySelector('main .record-form-notice')?.innerText.includes('Recebimento registrado') &&
        document.querySelector('main .pill')?.innerText==='Recebida'`, "Recebimento registrado pela tela");
    check((await api(partApi)).data.balance===4,"Uma unidade registrada na compra entrou no estoque.");
    await js("Array.from(document.querySelectorAll('main tbody a')).find(link=>/^RC[0-9]+$/.test(link.innerText)).click()");
    await until(`location.pathname==='/extintores/inventario' && document.querySelector('main tbody')?.innerText.includes('Recebimento de compra') &&
        [...document.querySelectorAll('main tbody a')].some(link=>new URL(link.href).pathname===${JSON.stringify(purchasePath)})`,
        "Histórico de movimentos liga a entrada à compra");
    console.log("Navegador · fornecedor, compra, prévia e entrada no estoque conferidos no celular.");
    await go(purchasePath);
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Gerar conta a pagar').click()");
    await until(`document.querySelector('main h1')?.innerText==='Cadastrar conta a pagar' &&
        document.querySelector('main textarea[name=Parts]')?.value.trim().endsWith('10,50')`, "Conta usa o valor da compra recebida");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"), "Cadastro de conta no viewport móvel.");
    await js("document.querySelector('main form.form-grid').requestSubmit()");
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Conta salva')","Conta vinculada à compra gravada pela tela");
    const billPath = (await snap()).url;
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Registrar pagamento').click()");
    await until(`document.querySelector('main h1')?.innerText==='Registrar pagamento' && document.querySelector('main input[name=Amount]')?.value==='10,50'`,
        "Formulário de pagamento traz saldo da parcela");
    await js(`(() => {
        const form=document.querySelector('main form.form-grid');
        form.elements.Amount.value='4,50';
        form.elements.Method.value='Pix';
        form.elements.Reference.value='Registro fictício pelo celular';
        form.requestSubmit();
    })()`);
    await until(`location.pathname===${JSON.stringify(billPath)} && document.querySelector('main .record-form-notice')?.innerText.includes('Pagamento registrado') &&
        [...document.querySelectorAll('main tbody tr')].some(row=>row.innerText.includes('Parcial')&&row.innerText.includes('6,00'))`,
        "Pagamento parcial reduz saldo e registra histórico");
    await go(purchasePath);
    check(await js(`[...document.querySelectorAll('main a')].some(link=>link.innerText==='Abrir conta a pagar' &&
        new URL(link.href).pathname===${JSON.stringify(billPath)})`),"A compra abre a conta registrada.");
    console.log("Navegador · conta vinculada à compra e pagamento parcial conferidos no celular.");
    for (const code of series) check((await api(extinguisher+"/cadastros",{code,name:"Extintor de teste"},csrf)).ok,"Cadastro de extintor para inspeção offline");
    const due = new Date(Date.now()+86400000*3).toISOString().slice(0,10);
    const workshopTitle = "Inspeção offline QA " + stamp;
    const caseOpened = await api(extinguisher+"/ordens",{title:workshopTitle,clientUnit:workshopClient.localId,assigned:workshopTechnician.account,due},csrf);
    check(caseOpened.ok,"Abertura da ordem de inspeção offline.");
    const workshopOrder = extinguisher+"/ordens/"+caseOpened.data.id;
    for (const [stage, values] of [
        ["recebimentos",{ponto:"Recepção QA",data:due,origem:"Balcão",responsavel_entrada:"Recepção",equipamentos:series.join("\n")}],
        ["lotes",{}]
    ]) {
        const version = (await api(workshopOrder)).data.order.version;
        const event = await api(workshopOrder+"/eventos",{stage,values,version,operationId:crypto.randomUUID()},csrf);
        check(event.ok,"Preparação do lote para inspeção offline: "+JSON.stringify(event));
    }
    await go("/extintores/operacao/inspecoes/"+caseOpened.data.id);
    check(await js("document.querySelectorAll('main .stage-field-group').length===2 && document.documentElement.scrollWidth===document.documentElement.clientWidth"),
        "Formulário por extintor indisponível no viewport móvel.");
    await js("document.querySelector('form[action*=Sair]').requestSubmit()");
    await until("!!document.querySelector('.identity-card input[name=usuario]')","Logout de Extintores");
    await signIn("extintores","tecnico","/campo");
    const workshopForm = `Array.from(document.querySelectorAll('[data-field-orders] form')).find(form=>form.innerText.includes(${JSON.stringify(workshopTitle)}))`;
    await until(`(${workshopForm})?.querySelectorAll('fieldset').length===2 && !!navigator.serviceWorker.controller`,"Inspeção por série no modo de campo");
    await call("Network.emulateNetworkConditions",{offline:true,latency:0,downloadThroughput:0,uploadThroughput:0});
    await until("!navigator.onLine","Offline na inspeção por série");
    await js(`(async () => {
        const form=${workshopForm};
        for(const [index,group] of Array.from(form.querySelectorAll('fieldset')).entries()) {
            group.querySelector('[name$="_lacre"]').value=index?'Não':'Sim';
            group.querySelector('[name$="_visual"]').value=index?'Requer revisão':'Adequada';
            group.querySelector('[name$="_manometro"]').value='Não se aplica';
            group.querySelector('[name$="_resultado"]').value=index?'Manutenção indicada':'Aprovado';
            if (!index) group.querySelector('[name$="_revisao"]').value=${JSON.stringify(due)};
        }
        const image=document.createElement('canvas');
        image.width=48;image.height=48;
        image.getContext('2d').fillRect(2,2,25,25);
        const photo=await new Promise(resolve=>image.toBlob(resolve,'image/png'));
        const transfer=new DataTransfer();
        transfer.items.add(new File([photo],'lacre-offline.png',{type:'image/png'}));
        form.querySelector('fieldset input[type=file]').files=transfer.files;
        form.requestSubmit();
    })()`);
    const statusLine = `Array.from(document.querySelectorAll('[data-field-pending] li')).find(row=>row.innerText.includes(${JSON.stringify(workshopTitle)}))`;
    await until(`(${statusLine})?.innerText.includes('Pendente')`,"Inspeção salva no dispositivo sem internet");
    await call("Page.reload");
    await until(`(${statusLine})?.innerText.includes('Pendente')`,"Inspeção preservada após recarregar sem internet");
    await call("Network.emulateNetworkConditions",{offline:false,latency:0,downloadThroughput:-1,uploadThroughput:-1});
    await until(`(${statusLine})?.innerText.includes('Sincronizada')`,"Envio das inspeções após reconectar");
    const syncedWorkshop = (await api(workshopOrder+"/oficina")).data;
    check(syncedWorkshop.items[0].inspection.result==="Aprovado" && syncedWorkshop.items[0].inspection.photoName==="lacre-offline.png"
        && syncedWorkshop.items[1].inspection.result==="Manutenção indicada", "Resultados e evidência da inspeção offline não persistiram por série.");
    console.log("Navegador · inspeção de dois extintores e foto por série preservadas offline e sincronizadas.");
    await go(`/extintores/validade?q=${stamp}&situacao=todos&data=${due}`,
        "location.pathname==='/extintores/validade' && document.querySelector('h1')?.innerText==='Painel de validades'");
    check(await js(`document.querySelector('main table').innerText.includes(${JSON.stringify(series[0])})
        && document.querySelector('main table').innerText.includes('Vence hoje')
        && document.querySelectorAll('main tbody tr').length===2
        && document.documentElement.scrollWidth===document.documentElement.clientWidth`),"Painel de validades por número de série no viewport móvel.");
    await js("document.querySelector('main tbody a[href*=previa-aviso]').click()");
    await until("document.querySelector('#previa-aviso')?.innerText.includes('Vence hoje')","Prévia do aviso de revisão");
    check(await js(`fetch(document.querySelector('main a[href*="formato=pdf"]').href).then(response=>response.text()).then(pdf=>pdf.startsWith('%PDF'))`),"Exportação PDF de validades.");
    console.log("Navegador · painel de validades móvel, prévia e exportação PDF conferidos.");
    await js("document.querySelector('form[action*=Sair]').requestSubmit()");
    await until("!!document.querySelector('.identity-card input[name=usuario]')","Logout do técnico");
    await signIn("extintores");
    await go("/extintores/contexto");
    await js(`Array.from(document.querySelectorAll('main form[action*=Selecionar]')).find(form=>
        form.elements.filial?.value===${JSON.stringify(workshopTechnician.branch)}).requestSubmit()`);
    await until("location.pathname==='/extintores/'","Retorno à filial da oficina");
    const officeOrder = (await api(workshopOrder)).data;
    const officeCsrf = (await api(extinguisher+"/contexto")).data.csrf;
    const sealStockCode = "ST-SELO-"+stamp;
    const sealIds = ["SG-A-"+stamp,"SG-B-"+stamp];
    const sealStock = await api(extinguisher+"/estoque",{code:sealStockCode,name:"Selos fictícios",category:"Selo",batch:"SL-"+stamp,
        unit:"un.",location:"Armário QA",openingBalance:2},officeCsrf);
    check(sealStock.ok, "Lote de selos preparado no estoque.");
    const quotePath = extinguisher+"/orcamentos";
    const workshopQuote = await api(quotePath,{
        operation:crypto.randomUUID(), order:caseOpened.data.id,
        validUntil:new Date(Date.now()+15*86400000).toISOString().slice(0,10),
        items:syncedWorkshop.items.map((item,index)=>({
            asset:item.assetId, service:index?"Manutenção":"Sem intervenção",
            description:index?"Serviço fictício offline":"Conferência fictícia", amount:index?"72.50":"0.00"
        }))
    },officeCsrf);
    check(workshopQuote.ok,"Orçamento preparado com os itens da inspeção.");
    const workshopQuotePath = quotePath+"/"+workshopQuote.data.id;
    check((await api(workshopQuotePath+"/apresentar",{version:1},officeCsrf)).ok,"Apresentação do orçamento registrada.");
    check((await api(workshopQuotePath+"/decisao",{version:2,approved:true,respondent:"Cliente de teste",method:"Presencial"},
        officeCsrf)).ok,"Aceite do cliente registrado.");
    check((await api(workshopOrder+"/eventos",{stage:"orcamentos",values:{},
        version:officeOrder.order.version,operationId:crypto.randomUUID()},officeCsrf)).ok, "Liberação do orçamento para execução");
    await js("document.querySelector('form[action*=Sair]').requestSubmit()");
    await until("!!document.querySelector('.identity-card input[name=usuario]')","Logout do administrador");
    await signIn("extintores","tecnico","/campo");
    await until(`!!(${workshopForm})?.querySelector('fieldset [name$="_materiais"]') && !!navigator.serviceWorker.controller`,
        "Baixa de materiais disponível no modo de campo");
    await call("Network.emulateNetworkConditions",{offline:true,latency:0,downloadThroughput:0,uploadThroughput:0});
    await until("!navigator.onLine","Offline no registro da manutenção");
    await js(`(() => {
        const form=${workshopForm};
        for (const [index, group] of Array.from(form.querySelectorAll('fieldset')).entries()) {
            group.querySelector('[name$="_tipo"]').value=index?'Manutenção':'Sem intervenção';
            group.querySelector('[name$="_data"]').value=${JSON.stringify(due)};
            if (index) {
                group.querySelector('[name$="_servico"]').value='Serviço fictício offline';
                group.querySelector('[name$="_materiais"]').value=${JSON.stringify(stockCode+": 0,5")};
            }
        }
        form.requestSubmit();
    })()`);
    await until(`[...document.querySelectorAll('[data-field-pending] li')].some(row=>row.innerText.includes(${JSON.stringify(workshopTitle)})
        && row.innerText.includes('Pendente'))`,"Baixa de material aguardando sincronização");
    await call("Network.emulateNetworkConditions",{offline:false,latency:0,downloadThroughput:-1,uploadThroughput:-1});
    await until(`!(${workshopForm}) && (${statusLine})?.innerText.includes('Sincronizada')`, "Baixa sincronizada ao reconectar");
    const serviced = (await api(workshopOrder+"/oficina")).data.items;
    check(serviced[0].service.kind==="Sem intervenção" && serviced[1].service.materials[0].quantity===0.5 &&
        serviced[1].service.materials[0].code===stockCode && (await api(partApi)).data.balance===3.5, "Saldo e consumo por série persistidos ao sincronizar.");
    console.log("Navegador · cadastro e edição do estoque no celular, baixa por série e sincronização offline conferidos.");
    const sealsPage = "/extintores/operacao/selos/"+caseOpened.data.id;
    await go(sealsPage);
    check(await js("document.querySelectorAll('main .stage-field-group').length===2 && document.documentElement.scrollWidth===document.documentElement.clientWidth"),
        "Campos de selos por série no celular.");
    await js(`(() => {
        const form = document.querySelector('main form.form-grid');
        for (const [index, group] of Array.from(form.querySelectorAll('fieldset')).entries()) {
            group.querySelector('[name$="_situacao"]').value='Aplicado';
            group.querySelector('[name$="_numero"]').value=${JSON.stringify(sealIds)}[index];
            group.querySelector('[name$="_material"]').value=${JSON.stringify(sealStockCode)};
            group.querySelector('[name$="_data"]').value=${JSON.stringify(due)};
        }
        form.requestSubmit();
    })()`);
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Etapa registrada')", "Aplicação dos selos registrada");
    check((await api(extinguisher+"/estoque/"+sealStock.data.id)).data.balance===0, "Aplicação dos dois selos abateu o saldo do lote.");
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Consultar rastreabilidade').click()");
    await until("location.pathname==='/extintores/selos' && document.querySelector('main h1')?.innerText==='Rastreabilidade de selos'",
        "Consulta de selos pelo fluxo da ordem");
    await js(`(() => {
        const filters = document.querySelector('main form.filters');
        filters.elements.q.value=${JSON.stringify(sealStockCode)};
        filters.elements.situacao.value='Aplicado';
        filters.requestSubmit();
    })()`);
    await until(`location.search.includes('situacao=Aplicado') && document.querySelectorAll('main tbody tr').length===2 &&
        ${JSON.stringify(sealIds)}.every(number=>document.querySelector('main tbody').innerText.includes(number))`,
        "Dois selos do lote encontrados na rastreabilidade");
    console.log("Navegador · selos por série no celular, débito de estoque e consulta por lote conferidos.");
    check(await js("!Array.from(document.querySelectorAll('nav a')).some(link=>link.pathname==='/extintores/contas-a-receber')"),
        "Menu financeiro oculto para o técnico de Extintores.");
    await js("document.querySelector('form[action*=Sair]').requestSubmit()");
    await until("!!document.querySelector('.identity-card input[name=usuario]')","Saída do técnico após aplicar os selos");
    await signIn("extintores");
    await go("/extintores/contexto");
    await js(`Array.from(document.querySelectorAll('main form[action*=Selecionar]')).find(form=>
        form.elements.filial?.value===${JSON.stringify(workshopTechnician.branch)}).requestSubmit()`);
    await until("location.pathname==='/extintores/'","Filial da cobrança da oficina");
    const billingCsrf = (await api(extinguisher+"/contexto")).data.csrf;
    for (const [stage, values] of [
        ["certificados",{responsavel:"Oficina de teste",validade:due}],
        ["expedicao",{recebedor:"Cliente de teste",data:due}]
    ]) {
        const version = (await api(workshopOrder)).data.order.version;
        const result = await api(workshopOrder+"/eventos",{stage,values,version,operationId:crypto.randomUUID()},billingCsrf);
        check(result.ok,"Preparação da cobrança da oficina: "+JSON.stringify(result));
    }
    const chargeStage = "/extintores/operacao/cobranca/"+caseOpened.data.id;
    const chargeDue = new Date(Date.now()+4*86400000).toISOString().slice(0,10);
    await go(chargeStage);
    check(await js("document.querySelector('main [name=field_valor]').readOnly && Number(document.querySelector('main [name=field_valor]').value)===72.5"),
        "Cobrança preserva o valor aprovado no orçamento.");
    await js(`(() => {
        const form = document.querySelector('main form.form-grid');
        form.elements.field_vencimento.value=${JSON.stringify(chargeDue)};
        form.elements.field_meio.value='Pix';
        form.requestSubmit();
    })()`);
    await until("Array.from(document.querySelectorAll('main a')).some(link=>link.innerText==='Abrir cobrança vinculada')",
        "Cobrança vinculada disponível após concluir a ordem");
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Abrir cobrança vinculada').click()");
    await until("location.pathname.startsWith('/extintores/contas-a-receber/') && document.querySelector('main h1')?.innerText==='Contas a receber'",
        "Ficha da cobrança de extintores");
    const chargePage = await js("location.pathname");
    check(await js(`document.querySelector('main a[href="${chargeStage}"]') && document.documentElement.scrollWidth===document.documentElement.clientWidth`),
        "Origem da cobrança e ficha ajustada para tela estreita.");
    await js(`document.querySelector('main a[href$="/baixar"]').click()`);
    await until("document.querySelector('main h1')?.innerText==='Registrar recebimento'","Formulário de recebimento");
    check(await js("document.querySelector('main select[name=Method]').value==='Pix'"),"Forma prevista sugerida na baixa.");
    await js(`(() => {
        const form = document.querySelector('main form.form-grid');
        form.elements.Amount.value='20,00';
        form.elements.Reference.value='Recebimento fictício no navegador';
        form.requestSubmit();
    })()`);
    await until(`location.pathname===${JSON.stringify(chargePage)} && document.querySelector('main tbody')?.innerText.includes('Recebimento fictício no navegador')`,
        "Baixa parcial registrada na ficha");
    check(await js("document.querySelector('main .pill')?.innerText==='Parcial'"),"Situação parcial após baixa.");
    await js(`document.querySelector('main a[href*="/recibos/"]').click()`);
    await until("document.querySelector('main h1')?.innerText.startsWith('Recibo RR')","Prévia de recibo");
    check(await js(`fetch(document.querySelector('main a[href*="formato=pdf"]').href).then(async response=>
        response.headers.get('content-type')==='application/pdf' && (await response.text()).startsWith('%PDF'))`),
        "Download PDF do recibo registrado.");
    console.log("Navegador · cobrança da ordem, baixa parcial, prévia e recibo PDF de Extintores conferidos no celular.");

    const receiveWeb = "/extintores/contas-a-receber";
    const [receiptClient] = (await api("/extintores/api/v1/clientes")).data;
    const localDay = offset => new Date(Date.now()-3*3600000+offset*86400000).toISOString().slice(0,10);
    await go(receiveWeb+"/nova");
    await js(`(() => {
        const form = document.querySelector('main form.form-grid');
        form.elements.ClientUnitId.value=${JSON.stringify(receiptClient.localId)};
        form.elements.Description.value='Parcelamento fictício no navegador';
        form.elements.DueOn.value=${JSON.stringify(localDay(2))};
        form.elements.Amount.value='100,01';
        form.elements.ExpectedMethod.value='Pix';
        form.requestSubmit();
    })()`);
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Cobrança salva')","Cobrança para parcelar salva");
    const splitPage = await js("location.pathname");
    await js("Array.from(document.querySelectorAll('main a')).find(link=>link.innerText==='Parcelar cobrança').click()");
    await until("document.querySelector('main h1')?.innerText==='Parcelar cobrança'","Página de parcelamento");
    const planned = localDay(2)+": 40,00\n"+localDay(33)+": 60,01";
    await js(`(() => {
        const form = document.querySelector('main form.form-grid');
        form.elements.Schedule.value=${JSON.stringify(planned)};
        form.querySelector('button[formaction]').click();
    })()`);
    await until("document.querySelector('#previa-parcelas') && document.querySelector('main table').innerText.includes('60,01')","Prévia de duas parcelas");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Parcelamento cabe na largura móvel.");
    await js("Array.from(document.querySelectorAll('main button')).find(button=>button.innerText==='Salvar parcelas').click()");
    await until(`location.pathname===${JSON.stringify(splitPage)} && document.querySelector('#parcelas tbody')?.rows.length===2`,"Parcelas confirmadas");
    await js("Array.from(document.querySelectorAll('#parcelas a')).find(link=>link.innerText==='Registrar recebimento da parcela 2').click()");
    await until("location.pathname.endsWith('/parcelas/2/baixar') && document.querySelector('main input[name=Amount]')?.value==='60,01'","Baixa pelo saldo da segunda parcela");
    await js("document.querySelector('main form.form-grid').requestSubmit()");
    await until(`location.pathname===${JSON.stringify(splitPage)} && document.querySelector('#parcelas tbody tr:nth-child(2)')?.innerText.includes('Quitada')`,
        "Somente a segunda parcela quitada");
    check(await js("document.querySelector('#parcelas tbody tr:first-child').innerText.includes('A receber')"),"Primeira parcela preservada.");
    await js("document.querySelector('main a[href*=recibos]').click()");
    await until("document.querySelector('main h1')?.innerText.startsWith('Recibo RR') && document.querySelector('main .info')?.innerText.includes('2/2')",
        "Recibo identifica a parcela recebida");
    console.log("Navegador · prévia, confirmação e baixa seletiva do parcelamento de extintores em tela estreita.");

    const cashPage = "/extintores/caixa";
    const monthsPage = "/extintores/fechamentos";
    const local = new Date(Date.now()-3*3600000);
    const previousDay = new Date(Date.UTC(local.getUTCFullYear(),local.getUTCMonth()-1,9)).toISOString().slice(0,10);
    const cashName = "Reforço fictício de caixa no navegador "+randomUUID().slice(0,8);
    const fields = () => js("Array.from(document.querySelectorAll('main form.form-grid [name]:not([type=hidden])')).map(field=>field.name)");
    await go(cashPage+"/novo");
    const newCashFields = await fields();
    await js("(() => { const form=document.querySelector('main form.form-grid');"
        +"form.elements.Kind.value='Entrada avulsa'; form.elements.Day.value="+JSON.stringify(previousDay)+";"
        +"form.elements.Amount.value='37,42'; form.elements.Description.value="+JSON.stringify(cashName)+"; form.querySelector('button[formaction]').click(); })()");
    await until("document.querySelector('#previa-avulso') && document.querySelector('main .info').innerText.includes('37,42')","Prévia do lançamento avulso");
    await js("Array.from(document.querySelectorAll('main button')).find(button=>button.innerText==='Salvar').click()");
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Lançamento de caixa salvo')","Lançamento avulso salvo");
    await js("Array.from(document.querySelectorAll('main a')).find(a=>a.innerText==='Editar lançamento').click()");
    await until("document.querySelector('main h1')?.innerText==='Editar lançamento de caixa'","Edição em página inteira");
    check(JSON.stringify(await fields())===JSON.stringify(newCashFields),"Caixa usa os mesmos campos no cadastro e edição.");
    await go(monthsPage);
    await js("(() => {const form=document.querySelector('main form[action*=Prever]');"
        +"form.elements.Month.value="+JSON.stringify(previousDay.slice(0,7))+"; form.requestSubmit();})()");
    await until("document.querySelector('#previa-cx') && document.querySelector('main table').innerText.includes("+JSON.stringify(cashName)+")","Prévia inclui o movimento");
    check(await js("document.documentElement.scrollWidth===document.documentElement.clientWidth"),"Fechamento cabe na largura móvel.");
    await js("document.querySelector('main form[action*=Confirmar]').requestSubmit()");
    await until("document.querySelector('main .record-form-notice')?.innerText.includes('Fechamento mensal confirmado')","Fechamento mensal gravado");
    check(await js("fetch(document.querySelector('main a[href*=formato][href$=csv]').href).then(r=>r.text()).then(csv=>csv.includes("+JSON.stringify(cashName)+"))"),
        "CSV da revisão contém o lançamento fechado.");
    await js("(() => {document.querySelector('main details summary').click(); const form=document.querySelector('main form[action*=Reabrir]');"
        +"form.elements.reason.value='Reabertura fictícia no navegador'; form.requestSubmit();})()");
    await until("document.querySelector('main .pill')?.innerText==='Reaberta' && document.querySelector('main .info').innerText.includes('Reabertura fictícia')",
        "Reabertura auditável na ficha");
    console.log("Navegador · lançamento de caixa, fechamento mensal, CSV e reabertura conferidos em tela estreita.");
}
