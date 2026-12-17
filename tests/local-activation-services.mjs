import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { setTimeout as delay } from "node:timers/promises";
import { readForm, Session } from "./local-http-session.mjs";

const origin = process.env.TONNI_ACTIVATION_TEST_ORIGIN;
const password = process.env.TONNI_DEMO_ADMIN_PASSWORD;
const fixture = process.env.TONNI_ACTIVATION_TEST_PNG;
const unavailableScanner = process.env.TONNI_ACTIVATION_TEST_NO_SCANNER === "1";
const cutover = process.env.TONNI_ACTIVATION_TEST_CUTOVER === "1";
assert.ok(!cutover || !unavailableScanner, "A virada local exige o scanner ativo.");
const allowedPort = cutover ? "5100" : unavailableScanner ? "53736" : "53735";
const product = cutover ? process.env.TONNI_ACTIVATION_TEST_PRODUCT ?? "logistica" : "logistica";
assert.ok(["logistica", "extintores"].includes(product), "Escolha um módulo de prova local.");
assert.match(origin ?? "", new RegExp("^http://(?:127\\.0\\.0\\.1|localhost):" + allowedPort + "$"));
assert.ok(password && fixture, "Informe a senha fictícia e o caminho da imagem de teste.");

const session = new Session(origin, product, 30_000);
const base = session.base;
const login = await session.request(base + "/login");
assert.equal((await session.request(base + "/login", {
    __RequestVerificationToken: session.token(login.html, base + "/login"),
    usuario: "admin", senha: password, voltar: base + "/"
})).status, 302);
const context = readForm((await session.request(base + "/contexto")).html, 'name="filial"');
assert.equal((await session.request(base + "/contexto?handler=Selecionar", context.hidden)).status, 302);
const ticketList = await session.request(base + "/chamados");
assert.equal(ticketList.status, 200);
const modal = ticketList.html.match(/<dialog id="abrir-chamado"[\s\S]*?<\/dialog>/i)?.[0];
const ticket = readForm(modal ?? ticketList.html, 'name="Subject"');
const subject = "Anexo fictício " + randomUUID();
const png = await readFile(fixture);
const cookie = () => [...session.cookies.values()].join("; ");

async function open(content) {
    const body = new FormData();
    for (const [name, value] of Object.entries(ticket.hidden)) body.set(name, value);
    body.set("Subject", subject);
    body.set("Category", "Dúvida de uso");
    body.set("Priority", "Normal");
    body.set("Text", "Conferência fictícia de anexo no armazenamento local.");
    body.set("Files", new Blob([content], { type: "image/png" }), "ativacao-ficticia.png");
    return fetch(origin + base + "/chamados?handler=Open", {
        method: "POST", body, redirect: "manual", signal: AbortSignal.timeout(30_000),
        headers: { cookie: cookie(), "X-Tonni-Support-Form": "1" }
    });
}

const refused = await open(Buffer.from("Conteúdo incompatível com PNG."));
assert.equal(refused.status, 400, "Arquivo incompatível");
await refused.arrayBuffer();
const saved = await open(png);
if (unavailableScanner) {
    assert.ok([400, 500, 503].includes(saved.status), "O envio deve falhar se o scanner obrigatório estiver inacessível.");
    await saved.arrayBuffer();
    const list = await session.request(base + "/api/v1/chamados?q=" + encodeURIComponent(subject));
    assert.equal(list.status, 200);
    assert.deepEqual(JSON.parse(list.html), [], "A indisponibilidade não pode gravar o chamado.");
    console.log("Tonni · scanner inacessível bloqueou o envio sem gravar o chamado. HTTP " + saved.status + ".");
    process.exit(0);
}
assert.equal(saved.status, 200, "Envio de arquivo válido");
const path = (await saved.json()).redirect;
assert.match(path, new RegExp(`^${base}/chamados/[0-9a-f-]{36}$`));
const id = path.split("/").at(-1);
const detail = await session.request(base + "/api/v1/chamados/" + id);
assert.equal(detail.status, 200);
const files = JSON.parse(detail.html).messages[0].files;
assert.equal(files.length, 1);
const fileUrl = origin + path + "?handler=File&file=" + files[0].id;
const preview = await fetch(fileUrl + "&preview=true", {
    headers: { cookie: cookie() }, signal: AbortSignal.timeout(30_000)
});
assert.equal(preview.status, 200);
assert.equal(preview.headers.get("content-type"), "image/png");
assert.match(preview.headers.get("cache-control") ?? "", /\bno-store\b/);
assert.deepEqual(Buffer.from(await preview.arrayBuffer()), png);
const download = await fetch(fileUrl, {
    headers: { cookie: cookie() }, signal: AbortSignal.timeout(30_000)
});
assert.equal(download.status, 200);
assert.deepEqual(Buffer.from(await download.arrayBuffer()), png);
const anonymous = await fetch(fileUrl, {
    redirect: "manual", signal: AbortSignal.timeout(15_000)
});
assert.ok([302, 401, 403, 404].includes(anonymous.status));
await anonymous.arrayBuffer();
console.log("Tonni · arquivo incompatível recusado, prévia e download do PNG com os mesmos bytes, acesso anônimo recusado.");
if (cutover) console.log("Chamado de validação · " + path);

async function inbox() {
    const result = await fetch("http://127.0.0.1:58125/api/v1/messages", { signal: AbortSignal.timeout(8000) });
    assert.equal(result.status, 200);
    return (await result.json()).messages;
}

if (product === "logistica") await verifyRecoveryEmail();

async function verifyRecoveryEmail() {
    const existing = new Set((await inbox()).map(message => message.ID));
    const guest = new Session(origin, product);
    const recovery = base + "/esqueci-a-senha";
    const page = await guest.request(recovery);
    assert.equal(page.status, 200);
    const submitted = await guest.request(recovery + "?handler=Solicitar", {
        __RequestVerificationToken: guest.token(page.html, recovery), usuario: "admin"
    });
    assert.ok([200, 302].includes(submitted.status), "Solicitação fictícia de recuperação");
    let captured = false;
    const expires = Date.now() + 40_000;
    while (Date.now() < expires) {
        const messages = await inbox();
        if (messages.some(message => !existing.has(message.ID) &&
            message.To?.some(recipient => recipient.Address === "admin@tonni.test"))) {
            captured = true;
            break;
        }
        await delay(800);
    }
    assert.ok(captured, "O worker deve entregar o e-mail fictício ao Mailpit.");
    console.log("Tonni · e-mail do worker recebido no Mailpit.");
}
