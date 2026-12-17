import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { Session } from "./local-http-session.mjs";

export async function verifyFieldReplay({ origin, socket, call, js, until, go }, mode) {
    assert.ok(mode === "browser-direct" || mode === "browser-approved", "Informe browser-direct ou browser-approved.");
    assert.ok(process.env.TONNI_LOCAL_FIELD_REPLAY_SCENARIOS, "Informe o arquivo de cenários fictícios.");
    const fixtures=JSON.parse((await readFile(process.env.TONNI_LOCAL_FIELD_REPLAY_SCENARIOS,"utf8")).replace(/^\uFEFF/,""));
    const slug="seguranca", fixture=fixtures[slug], root="/"+slug, base=root+"/api/v1";
    assert.match(fixture.owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
    assert.match(fixture.technician.user, /^qa-rot-[0-9a-f]{8}-tecnico$/);
    const item=fixture.orders.find(order=>order.mode===mode);
    assert.ok(item?.id);
    const admin=new Session(origin,slug);
    await admin.signIn(fixture.owner.user,fixture.owner.password);
    const scopePath=root+"/contexto";
    const page=await admin.request(scopePath);
    assert.equal((await admin.request(scopePath+"?handler=Selecionar",{
        __RequestVerificationToken:admin.token(page.html,scopePath),empresa:fixture.company,filial:fixture.head
    })).status,302);
    const csrf=JSON.parse((await admin.request(base+"/contexto")).html).csrf;
    async function adminJson(path, expected=200, payload=undefined) {
        const response=await admin.request(base+path,payload,payload ? {json:true,headers:{"X-Tonni-CSRF":csrf}} : {});
        assert.equal(response.status,expected,path);
        return JSON.parse(response.html);
    }
    const initial=root+"/campo";
    await go(root+"/login?voltar="+encodeURIComponent(initial));
    await js("(() => {const f=document.querySelector('.identity-card form');f.elements.usuario.value="+JSON.stringify(fixture.technician.user)
        +";f.elements.senha.value="+JSON.stringify(fixture.technician.password)+";f.requestSubmit()})()");
    await until("location.pathname==="+JSON.stringify(initial)+" && document.querySelector('[data-field-orders]').innerText.includes("+JSON.stringify(item.title)+")","Ordem carregada na fila");
    const key=await js("document.querySelector('[data-field-root]').dataset.context");
    const storeRead=()=>js("new Promise((done,fail)=>{const r=indexedDB.open('tonni-campo-seguranca',1);r.onerror=()=>fail(r.error);r.onsuccess=()=>{"
        +"const db=r.result;const txn=db.transaction('campo');const row=txn.objectStore('campo').get("+JSON.stringify(key)+");"
        +"row.onsuccess=()=>done(row.result);txn.oncomplete=()=>db.close();};})");
    await call("Network.enable");
    await until("!!navigator.serviceWorker.controller","Service worker controlando o modo de campo");
    const worker=(await call("Target.getTargets")).targetInfos.find(target=>target.type==="service_worker"&&target.url===origin+root+"/service-worker.js");
    assert.ok(worker);
    const {sessionId: workerSession}=await call("Target.attachToTarget",{targetId:worker.targetId,flatten:true});
    await call("Network.enable",{},workerSession);
    await call("Network.setBlockedURLs",{urls:[origin+root+"/*"]},workerSession);
    await call("Network.emulateNetworkConditions",{offline:true,latency:0,downloadThroughput:0,uploadThroughput:0});
    await until("!navigator.onLine","Dispositivo está sem conexão");
    async function openFieldScreen(screen) {
        const path = root + "/campo/" + screen + "?ordem=" + item.id;
        try { await go(path); }
        catch (error) { throw new Error("Não foi possível abrir " + screen + " sem conexão.", { cause: error }); }
    }
    const form="document.querySelector('[data-field-orders] form')";
    await openFieldScreen("checklist");
    await until("!!document.querySelector('[data-offline-shell] input[name=identified]')","Checklist disponível offline");
    await js("(() => {const f="+form+"; f.elements.resultado.value='Vistoria concluída'; f.elements.observacoes.value='Visita fictícia no navegador';"
        +"f.elements.identified.checked=true; f.elements.evidenceChecked.checked=true; f.elements.conclusionChecked.checked=true; f.requestSubmit();})()");
    await until("document.querySelector('.field-message')?.innerText.includes('Rascunho salvo')","Checklist salvo no dispositivo");
    await openFieldScreen("fotos");
    await until("!!document.querySelector('[data-field-orders] input[name="+fixture.fields[0]+"]')","Campos de anexo disponíveis sem conexão");
    const contents = ["Relato de campo fictício.\n","medida,valor\ncorrente,12\n"];
    for(const [i,id] of fixture.fields.entries()) {
        const name=i ? "medicoes.csv" : "relato.txt";
        await js("(() => {const f="+form+"; const t=new DataTransfer(); t.items.add(new File(["+JSON.stringify(contents[i])+"] ,"
            +JSON.stringify(name)+",{type:"+JSON.stringify(i ? "text/csv" : "text/plain")+"})); f.elements["
            +JSON.stringify(id)+"].files=t.files;})()");
    }
    await js(form+".requestSubmit()");
    await until("document.querySelector('.field-message')?.innerText.includes('Rascunho salvo')","Dois arquivos salvos no dispositivo");
    await openFieldScreen("andamento");
    await until("!!document.querySelector('[data-field-orders] select[name=fieldStatus]')","Formulário de conclusão carregado");
    await js("(() => {const f="+form+"; f.elements.fieldStatus.value='Concluído'; f.elements.note.value='Conclusão fictícia sem rede'; f.requestSubmit();})()");
    await until("document.querySelector('[data-field-orders]').innerText.includes('pendente de envio')","Conclusão colocada na fila");
    await openFieldScreen("sincronizacao");
    await until("document.querySelector('[data-field-pending]').innerText.includes('Pendente')","Fila com operação pendente");
    const [queued] = (await storeRead()).pending;
    assert.equal(Object.keys(queued.action.files).length,2);

    let lost, interceptError;
    const received=[];
    const syncUrl=origin+base+"/campo/"+item.id+"/sincronizar";
    await call("Fetch.enable",{patterns:[{urlPattern:syncUrl,requestStage:"Response"}]});
    socket.addEventListener("message",async event=>{
        const message=JSON.parse(event.data);
        if(message.method!=="Fetch.requestPaused") return;
        const {requestId,responseStatusCode}=message.params;
        try {
            assert.equal(responseStatusCode,200);
            const raw=await call("Fetch.getResponseBody",{requestId});
            const result=JSON.parse(raw.base64Encoded?Buffer.from(raw.body,"base64").toString("utf8"):raw.body);
            received.push(result);
            if(received.length===1) {
                const committed=await adminJson("/ordens/"+item.id);
                assert.equal(committed.order.version,result.version,"A versão ainda não estava gravada antes da interrupção.");
                if(mode==="browser-approved") {
                    const [request]=committed.approvals;
                    assert.ok(request.pending);
                    const decision=await adminJson("/ordens/"+item.id+"/aprovacoes/"+request.id+"/decisao",200,
                        {version:committed.order.version,approve:true,note:"Aprovação fictícia durante perda da resposta"});
                    assert.ok(decision.version>result.version);
                } else assert.equal(committed.history.length,1);
                await call("Fetch.failRequest",{requestId,errorReason:"ConnectionReset"});
                lost=true;
            } else await call("Fetch.continueRequest",{requestId});
        } catch(error) {
            interceptError=error;
            await call("Fetch.failRequest",{requestId,errorReason:"Failed"}).catch(()=>{});
        }
    });
    await call("Network.setBlockedURLs",{urls:[]},workerSession);
    await call("Network.emulateNetworkConditions",{offline:false,latency:0,downloadThroughput:-1,uploadThroughput:-1});
    await until("navigator.onLine&&document.querySelector('[data-field-status]')","Conexão restaurada");
    try {
        await until("document.querySelector('[data-field-pending] .pill')?.innerText==='Sincronizada'","Reenvio automático após perda da resposta");
    } catch(error) {
        if(interceptError) throw interceptError;
        assert.ok(lost,"A primeira resposta não foi interrompida.");
        assert.fail("A primeira gravação foi confirmada no MySQL e a sua resposta foi perdida. A fila permaneceu sem recuperar o resultado.");
    }
    if(interceptError) throw interceptError;
    assert.equal(lost,true);
    assert.equal(received.length,2);
    assert.equal(received[1].repeated,true);
    assert.equal(received[1].awaitingApproval,false);
    const stored=await storeRead();
    assert.equal(stored.pending.length,1);
    assert.equal(stored.pending[0].state,"Sincronizada");
    assert.equal(stored.pending[0].action.operationId,queued.action.operationId);
    assert.ok(!stored.pending[0].action.files && !Object.keys(stored.drafts).length);
    const result=await adminJson("/ordens/"+item.id);
    assert.equal(result.history.length,1);
    assert.equal(result.order.version,received[1].version);
    for(const [i,key] of fixture.fields.entries()){
        const file=await admin.request(base+"/ordens/"+item.id+"/arquivos/"+result.history[0].id+"/"+key);
        assert.equal(file.status,200);
        assert.equal(file.html,contents[i]);
    }
    console.log(mode+" · resposta interrompida depois de gravar, reenvio automático, dois anexos originais e um evento de campo.");
}
