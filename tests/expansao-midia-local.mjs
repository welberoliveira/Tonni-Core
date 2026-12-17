import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { mkdtemp, readFile, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { Session, readForm } from "./local-http-session.mjs";

const { TONNI_TEST_VIDEO_ORIGIN: origin, TONNI_TEST_WORK: work, TONNI_DEMO_ADMIN_PASSWORD: password } = process.env;
assert.ok(origin && work && password, "Configure a origem de mídia local, a pasta de testes e a senha fictícia.");
const host = new Session(origin,"videoconferencia");
const guest = new Session(origin,"videoconferencia");
const module = host.base;
const list = module + "/gestao/reunioes";
const login = module + "/login";
const loginPage = await host.request(login);
assert.equal((await host.request(login,{
    __RequestVerificationToken:host.token(loginPage.html,login),usuario:"admin",senha:password,voltar:module + "/",
})).status,302);
const context = await host.request(module + "/contexto");
assert.equal((await host.request(module + "/contexto?handler=Selecionar",readForm(context.html,'name="empresa"').hidden)).status,302);

const form = readForm((await host.request(list + "/novo")).html,'name="company"');
const meetingPassword = randomUUID();
const created = await host.request(list + "/novo",{...form.hidden,"f.nome":"Reunião de mídia " + randomUUID().slice(0,8),
    "f.aprovacao":"true","f.protegida":"true","f.senha":meetingPassword});
assert.equal(created.status,302,"Cadastro da reunião de teste");
const detail = created.location;
const roomId = detail.split("/").at(-1);
const room = module + "/sala/" + roomId;

async function transition(action) {
    const page = await host.request(detail);
    const form = readForm(page.html,"action=" + action);
    const path = form.markup.match(/<form\b[^>]*\baction="([^"]+)"/i)?.[1]?.replaceAll("&amp;","&");
    assert.ok(path,"Transição " + action);
    assert.equal((await host.request(path,form.hidden)).status,302,"Executar " + action);
}

await transition("abrir");
const invitation = readForm((await host.request(room)).html,'name="role"');
assert.equal((await host.request(room + "?handler=Invite",{...invitation.hidden,name:"Convidado de teste",role:"Ouvinte"})).status,302);
const lobby = await host.request(room);
const code = lobby.html.match(/\/participar\/([0-9A-F]{48})/)?.[1];
assert.ok(code,"Convite individual para o ouvinte");
const guestPath = module + "/participar/" + code;
assert.match((await guest.request(guestPath)).html,/Aguarde a admissão/);
const admission = readForm(lobby.html,'name="guest"').hidden;
const guestChat = module + "/chat-convidado/" + admission.guest;
assert.equal((await guest.request(guestChat)).status,401);
assert.equal((await host.request(room + "?handler=Admit",admission)).status,302);
const gate = await guest.request(guestPath);
assert.equal((await guest.request(guestPath, {__RequestVerificationToken:guest.token(gate.html, guestPath),password:"Incorreta"})).status,403);
assert.equal((await guest.request(guestChat)).status,401,"O link sem a senha não concede acesso ao chat");
assert.equal((await guest.request(room + "?handler=Chat")).status,302,"A consulta do organizador exige uma sessão interna");
const allowed = await guest.request(guestPath, {__RequestVerificationToken:guest.token(gate.html,guestPath),password:meetingPassword});
assert.equal(allowed.status,200);
assert.equal((await guest.request(guestChat)).status,200,"Convidado admitido com senha correta");
assert.equal((await guest.request(module + "/chat-convidado/" + randomUUID())).status,401,"Autorização vinculada a um único convite");
const chatToken = guest.token(allowed.html, guestChat);
assert.equal((await guest.request(guestChat,{command:"leave",__RequestVerificationToken:chatToken})).status,204);
assert.equal((await guest.request(guestChat)).status,401,"Sair da reunião remove a autorização daquele navegador");

const profile = await mkdtemp(join(work,"navegador-midia-"));
const chrome = spawn(process.env.TONNI_CHROME || "C:/Program Files/Google/Chrome/Application/chrome.exe",[
    "--headless=new","--disable-gpu","--no-first-run","--disable-background-networking","--disable-background-timer-throttling","--disable-renderer-backgrounding",
    "--use-fake-device-for-media-stream","--use-fake-ui-for-media-stream","--autoplay-policy=no-user-gesture-required",
    ...(process.env.TONNI_TEST_MEDIA_LOOPBACK === "1" ? ["--allow-loopback-in-peer-connection"] : []),
    "--remote-debugging-port=0","--user-data-dir=" + profile,"about:blank",
],{windowsHide:true,stdio:"ignore"});

const browserClosed = once(chrome,"close");
const pending = new Map();
let connection;
let sequence = 0;

async function eventually(check,message) {
    const limit = Date.now() + 60000;
    while (Date.now() < limit) {
        const value = await check();
        if (value) return value;
        await delay(250);
    }
    throw Error(message);
}

function cdp(method,params = {},sessionId) {
    return new Promise((resolve,reject) => {
        const id = ++sequence;
        const timer = setTimeout(() => {
            pending.delete(id);
            reject(Error("Tempo de resposta do navegador ao executar " + method));
        },15000);
        pending.set(id,({result,error}) => {
            clearTimeout(timer);
            if (error) reject(Error(method + " · " + error.message));
            else resolve(result);
        });
        connection.send(JSON.stringify({id,method,params,sessionId}));
    });
}

async function tab() {
    const {browserContextId} = await cdp("Target.createBrowserContext");
    const {targetId} = await cdp("Target.createTarget",{url:"about:blank",browserContextId});
    const {sessionId} = await cdp("Target.attachToTarget",{targetId,flatten:true});
    return sessionId;
}

async function run(sessionId,expression) {
    const value = await cdp("Runtime.evaluate",{expression,returnByValue:true,awaitPromise:true,userGesture:true},sessionId);
    return value.result?.value;
}

const connected = `document.querySelector('[data-room-status]')?.textContent === 'Conectado à sala.'`;
const disconnected = `document.querySelector('[data-room-status]')?.textContent === 'Conexão encerrada.'`;
const chatReady = `!!document.querySelector('[data-chat-form] textarea:enabled')`;
const hasMessage = text => `[...document.querySelectorAll('[data-chat-list] li p')].some(item => item.innerText === ${JSON.stringify(text)})`;
async function sendChat(tabId, text) {
    await eventually(() => run(tabId,chatReady),"O chat não ficou disponível para envio.");
    await run(tabId,`(() => {
        const form = document.querySelector('[data-chat-form]');
        form.elements.text.value = ${JSON.stringify(text)};
        form.requestSubmit();
    })()`);
    await eventually(() => run(tabId,hasMessage(text)),"O remetente não recebeu a confirmação da mensagem.");
}
async function guestRequest(tabId, path, command, csrf = true) {
    return run(tabId,`(async () => {
        const form = document.querySelector('[data-chat-form]');
        const fields = new URLSearchParams({ command:${JSON.stringify(command)}, operation:crypto.randomUUID(), text:"Tentativa de teste" });
        if (${csrf}) fields.set("__RequestVerificationToken", form.elements.__RequestVerificationToken.value);
        const response = await fetch(${JSON.stringify(path)}, { method:"POST", body:fields });
        return response.status;
    })()`);
}

try {
    const [port,endpoint] = await eventually(async () => {
        const portFile = await readFile(join(profile,"DevToolsActivePort"),"utf8").catch(() => "");
        return portFile.trim() ? portFile.trim().split(/\r?\n/) : null;
    },"O Chrome de teste não abriu a porta de depuração.");
    connection = new WebSocket("ws://127.0.0.1:" + port + endpoint);
    await once(connection,"open");
    connection.addEventListener("message",event => {
        const response = JSON.parse(event.data);
        const complete = pending.get(response.id);
        if (complete) { pending.delete(response.id); complete(response); }
    });
    const presenter = await tab();
    const listener = await tab();
    await cdp("Page.enable",{},presenter);
    connection.addEventListener("message",event => {
        const message = JSON.parse(event.data);
        if (message.sessionId === presenter && message.method === "Page.javascriptDialogOpening" && message.params.type === "confirm")
            void cdp("Page.handleJavaScriptDialog",{accept:true},presenter);
    });
    for (const [name,raw] of host.cookies) {
        const cookies = await cdp("Network.setCookie",{name,value:raw.slice(name.length + 1),url:origin + module,path:module,httpOnly:true},presenter);
        assert.ok(cookies.success,"Restaurar sessão de teste no navegador");
    }
    await cdp("Emulation.setDeviceMetricsOverride",{width:1366,height:1060,deviceScaleFactor:1,mobile:false},presenter);
    await cdp("Page.navigate",{url:origin + module + "/gestao/preferencias"},presenter);
    await eventually(()=>run(presenter,`document.readyState==='complete' && !!document.querySelector('[data-save-devices]')`),"Preferências da reunião");
    await run(presenter,`document.querySelector('[data-check-devices]').click()`);
    await eventually(()=>run(presenter,`document.querySelector('[data-preview] video')?.videoWidth>0`),"Prévia antes da reunião");
    await run(presenter,`document.querySelector('[data-devices]').scrollIntoView({block:"center",behavior:"instant"})`);
    const devices=await cdp("Page.captureScreenshot",{format:"png"},presenter);
    await writeFile(join(work,"sala-dispositivos.png"),Buffer.from(devices.data,"base64"));
    await run(presenter,`document.querySelector('[data-save-devices]').click()`);
    assert.ok(await run(presenter,`document.querySelector('[data-preview] video').srcObject===null`));
    for(const invite of [code.toLowerCase(),origin+guestPath]){
        await cdp("Page.navigate",{url:origin + module + "/gestao/participar"},presenter);
        await eventually(()=>run(presenter,`!!document.querySelector('[data-invite-entry] button:enabled')`),"Entrada por convite");
        const enter=value=>run(presenter,`(()=>{const f=document.querySelector('[data-invite-entry]');f.querySelector('input').value=${JSON.stringify(value)};f.requestSubmit();return !f.querySelector('[role=alert]').hidden;})()`);
        assert.equal(await enter("https://example.test"+guestPath),true,"Convite de outra origem recusado");
        await enter(invite);
        await eventually(()=>run(presenter,`document.readyState==='complete' && location.pathname===${JSON.stringify(guestPath)} && !!document.querySelector("input[name=password]")`),"Convite local reconhecido");
    }
    console.log("Pré-reunião · teste de dispositivos, bloqueio de outra origem e acesso por código e link local.");
    await cdp("Page.navigate",{url:origin + room},presenter);
    await cdp("Page.navigate",{url:origin + guestPath},listener);
    // Entrar na mídia substitui a página. Espere as duas consultas iniciais da sala
    // para não interromper uma transação ao enviar o formulário de entrada.
    await eventually(() => run(presenter,`document.readyState==='complete' &&
        !!document.querySelector('form[action*="handler=Join"] button') &&
        !!document.querySelector('[data-stage][data-space]') && ${chatReady} &&
        ['Stage','Chat'].every(handler=>performance.getEntriesByType('resource')
            .some(item=>new URL(item.name).searchParams.get('handler')===handler && item.responseEnd>0))`),
        "O organizador precisa receber as ferramentas e o chat antes da entrada na mídia.");
    console.log("Sala no Chrome · ferramentas e chat carregados antes de conectar câmera e áudio.");
    await eventually(() => run(listener,`document.readyState==='complete' && Array.from(document.querySelectorAll('button')).some(button => button.textContent === 'Participar')`),"O ouvinte não recebeu o formulário de participação.");
    await run(presenter,`document.querySelector('form[action*="handler=Join"] button').click()`);
    await run(listener,`document.querySelector('input[name=password]').value=${JSON.stringify(meetingPassword)}`);
    await run(listener,`Array.from(document.querySelectorAll('button')).find(button => button.textContent === 'Participar').click()`);
    await eventually(async () => await run(presenter,connected) && await run(listener,connected),"Organizador e ouvinte não conectaram na mesma sala.");
    assert.equal(await run(listener,`document.querySelectorAll('[data-media-control="camera"],[data-media-control="microphone"]').length`),0);
    await run(presenter,`document.querySelector('[data-media-control="camera"]').click()`);
    await run(presenter,`document.querySelector('[data-media-control="microphone"]').click()`);
    await eventually(() => run(listener,`[...document.querySelectorAll('[data-remote-media] audio,[data-remote-media] video')].some(element => element.srcObject?.getAudioTracks().some(track => track.readyState === 'live'))`),"O ouvinte não recebeu a trilha sintética de áudio.");
    await eventually(() => run(listener,`[...document.querySelectorAll('[data-remote-media] video')].some(element => element.videoWidth > 0 && element.readyState >= 2)`),"O ouvinte não recebeu a imagem da câmera sintética.");
    await eventually(() => run(listener,chatReady),"O chat não abriu para o ouvinte admitido.");
    assert.equal(await guestRequest(listener, guestChat, "pause"),403,"Convidado não pode moderar");
    assert.equal(await guestRequest(listener, guestChat, "send",false),400,"O envio exige proteção do formulário");
    assert.equal(await run(listener,`fetch('${module}/chat-convidado/${randomUUID()}').then(r=>r.status)`),401);
    const greeting = "Olá, participantes! Vamos começar.";
    const reply = "Mensagem de teste <strong>sem formatação</strong>";
    await sendChat(presenter, greeting);
    await eventually(() => run(listener,hasMessage(greeting)),"O ouvinte não recebeu a mensagem do organizador.");
    await sendChat(listener,reply);
    await eventually(() => run(presenter,hasMessage(reply)),"A organização não recebeu a resposta do ouvinte.");
    assert.equal(await run(presenter,`document.querySelectorAll('[data-chat-list] p strong').length`),0);
    await run(listener,`document.querySelector('[data-chat-tool="collapse"]').click()`);
    assert.equal(await run(listener,`document.querySelector('[data-chat-list]').offsetHeight`),0);
    await run(listener,`document.querySelector('[data-chat-tool="collapse"]').click()`);
    await run(listener,`document.querySelector('[data-chat-tool="enlarge"]').click()`);
    assert.equal(await run(listener,`!!document.querySelector('dialog[open] [data-chat-list]')`),true);
    assert.equal(await run(listener,`(() => {
        const search = document.querySelector('.chat-tools input');
        search.value = "ola";
        search.dispatchEvent(new Event("input"));
        const visible = document.querySelectorAll('[data-chat-list] li:not([hidden])').length;
        search.value = "";
        search.dispatchEvent(new Event("input"));
        return visible;
    })()`),1);
    await run(listener,`document.querySelector('[data-chat-tool="enlarge"]').click()`);
    assert.equal(await run(listener,`(() => {
        const emoji = document.querySelector('.chat-tools select');
        emoji.selectedIndex = 1;
        emoji.dispatchEvent(new Event("change"));
        return document.querySelector('[data-chat-form] textarea').value;
    })()`),"👍");
    await run(listener,`document.querySelector('[data-chat-tool="clear"]').click()`);
    assert.equal(await run(listener,`document.querySelector('[data-chat-form] textarea').value`),"");
    console.log("Chat recolhido, ampliado e restaurado com busca sem acentos, emoji e limpeza do texto.");
    await run(presenter,`document.querySelector('[data-chat-pause]').click()`);
    await eventually(() => run(listener,`document.querySelector('[data-chat-form] textarea')?.disabled`),"A pausa não chegou ao convidado.");
    assert.equal(await guestRequest(listener, guestChat, "send"),400,"O servidor também exige a pausa");
    await run(presenter,`document.querySelector('[data-chat-pause]').click()`);
    await eventually(() => run(listener,chatReady),"O convidado não voltou a escrever.");
    await run(presenter,`document.querySelector('[data-chat-list] li:last-child button').click()`);
    await eventually(() => run(listener,hasMessage("Mensagem removida pela organização.")),"Remoção não propagada ao ouvinte.");
    assert.equal(await run(listener,hasMessage(reply)),false);
    assert.equal(await run(presenter,connected),true);
    assert.equal(await run(listener,connected),true);
    await cdp("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true},listener);
    assert.equal(await run(listener,"document.documentElement.scrollWidth <= document.documentElement.clientWidth"),true);
    await sendChat(listener,"Conferência concluída.");
    await eventually(() => run(presenter,hasMessage("Conferência concluída.")),"Mensagem após a retomada não chegou.");
    console.log("Chat da sala validado com senha, admissão, ouvinte em tela estreita, mensagens nos dois sentidos, pausa, retomada e remoção.");
    const {checkMeetingTools}=await import("./local-browser-meeting.mjs");
    await checkMeetingTools({run,cdp,eventually,work,presenter,listener,connected,sendChat,hasMessage,roomId});
    await transition("encerrar");
    assert.equal((await guest.request(guestPath)).status,404,"Uma reunião encerrada recusa novos acessos pelo convite");
    await eventually(async () => await run(presenter,disconnected) && await run(listener,disconnected),"O worker não encerrou a mídia dos dois participantes.");
    await eventually(() => run(listener,`document.querySelector('[data-chat-status]')?.textContent === "Acesso ao chat encerrado."`),"O convidado ainda acessa a conversa encerrada.");
    assert.equal(await run(listener,"document.querySelectorAll('[data-chat-list] li').length"),0);
    await cdp("Page.navigate",{url:origin + room},presenter);
    await eventually(() => run(presenter,`!document.querySelector('[data-chat-form]') && ${hasMessage(greeting)} && ${hasMessage("Conferência concluída.")}`),"Histórico indisponível depois de reabrir a ficha.");
    assert.equal(await run(presenter,"document.querySelectorAll('[data-chat-list] li').length"),3);
    assert.equal(await run(presenter,hasMessage(reply)),false);
    await cdp("Emulation.setDeviceMetricsOverride",{width:1280,height:900,deviceScaleFactor:1,mobile:false},presenter);
    const capture = await cdp("Page.captureScreenshot",{format:"png"},presenter);
    await writeFile(join(work,"chat-encerrado.png"),Buffer.from(capture.data,"base64"));
    console.log("Histórico somente para consulta após encerramento e perda do acesso pelo convidado verificados.");
    console.log("Videoconferência local: admissão, áudio e vídeo sintéticos e encerramento dos dois participantes pelo worker.");
} finally {
    connection?.close();
    chrome.kill();
    await browserClosed;
}
