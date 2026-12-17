import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { randomUUID } from "node:crypto";

const products = ["extintores", "sst", "climatizacao", "seguranca", "dedetizacao", "agua-e-gas", "energia-solar", "locacao"];
const selected = process.argv.slice(2);
assert.ok(selected.every(slug => products.includes(slug)), "Segmento de teste inválido.");
const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const fixturePath = process.env.TONNI_LOCAL_SUPPORT_SCENARIOS;
assert.ok(fixturePath, "Informe o arquivo de contas e filiais fictícias em TONNI_LOCAL_SUPPORT_SCENARIOS.");
const fixtures = JSON.parse((await readFile(fixturePath, "utf8")).replace(/^\uFEFF/, ""));
const png = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a3KQAAAAASUVORK5CYII=", "base64");
const pdf = Buffer.from("%PDF-1.4\n% Comprovante ficticio do suporte\n%%EOF\n");

class Session {
    #cookies = new Map();

    constructor(slug) {
        this.base = "/" + slug;
        this.origin = origins[slug];
        assert.match(this.origin ?? "", /^http:\/\/(?:127\.0\.0\.1|localhost):\d+$/, "Use apenas o host local de teste.");
    }

    async request(path, body, enhanced = false, apiCsrf) {
        const url = new URL(path, this.origin);
        assert.equal(url.origin, this.origin);
        assert.ok(url.pathname.startsWith(this.base + "/"));
        const headers = { cookie: [...this.#cookies.values()].join("; ") };
        if (enhanced) headers["X-Tonni-Support-Form"] = "1";
        if (apiCsrf) headers["X-Tonni-CSRF"] = apiCsrf;
        const reply = await fetch(url, { method: body ? "POST" : "GET", body, redirect: "manual", headers, signal: AbortSignal.timeout(20000) });
        for (const header of reply.headers.getSetCookie()) {
            const [cookie] = header.split(";");
            const name = cookie.split("=")[0];
            if (cookie === name + "=") this.#cookies.delete(name);
            else this.#cookies.set(name, cookie);
        }
        const bytes = Buffer.from(await reply.arrayBuffer());
        return {
            status: reply.status, location: reply.headers.get("location"), cache: reply.headers.get("cache-control"),
            type: reply.headers.get("content-type"), disposition: reply.headers.get("content-disposition"),
            bytes, html: bytes.toString("utf8"), json: () => JSON.parse(bytes)
        };
    }

    async signIn(account, next, verification = next) {
        assert.match(account.user, /^qa-rot-[0-9a-f]{8}-[a-z]+$/);
        const login = this.base + "/login";
        const page = await this.request(login);
        const reply = await this.request(login, new URLSearchParams({
            __RequestVerificationToken: token(page.html), usuario: account.user, senha: account.password, voltar: next
        }));
        assert.equal(reply.status, 302);
        assert.equal(reply.location, next);
        assert.equal((await this.request(verification)).status, 200);
    }
}

function token(html) { return input(html, "__RequestVerificationToken"); }

function input(html, name) {
    const field = [...html.matchAll(/<input\b[^>]*>/gi)].map(match => match[0])
        .find(tag => tag.includes('name="' + name + '"'));
    const value = field?.match(/\bvalue="([^"]+)"/i)?.[1];
    assert.ok(value, "Campo ausente no formulário: " + name);
    return value;
}

function multipart(fields, csrf, file) {
    const form = new FormData();
    for (const [name, value] of Object.entries(fields)) form.append(name, String(value));
    form.append("__RequestVerificationToken", csrf);
    if (file) form.append("Files", new Blob([file.bytes], { type: file.type }), file.name);
    return form;
}

async function context(session, company, branch) {
    const page = await session.request(session.base + "/contexto");
    assert.equal(page.status, 200);
    const result = await session.request(session.base + "/contexto?handler=Selecionar", new URLSearchParams({
        __RequestVerificationToken: token(page.html), empresa: company, filial: branch
    }));
    assert.equal(result.status, 302);
    const current = (await session.request(session.base + "/api/v1/contexto")).json().current;
    assert.equal(current.branchId, branch);
}

function problem(reply, status, title) {
    assert.equal(reply.status, status);
    assert.match(reply.type, /^application\/problem\+json/);
    assert.match(reply.json().title, title);
}

async function verify(slug) {
    const fixture = fixtures[slug];
    assert.ok(fixture?.owner && fixture?.support && fixture?.head && fixture?.other, slug + " exige duas contas e duas filiais fictícias.");
    const client = new Session(slug);
    const agent = new Session(slug);
    const base = client.base;
    await client.signIn(fixture.owner, base + "/");
    const page = await client.request(base + "/");
    const modal = page.html.match(/<dialog id="abrir-chamado"[\s\S]*?<\/dialog>/i)?.[0];
    assert.ok(modal && modal.includes("data-support-form") && modal.includes(base + "/chamados"));
    const fields = {
        company: input(modal, "company"), branch: input(modal, "branch"), operation: input(modal, "operation"),
        subject: "Chamado fictício " + randomUUID(), category: "Dúvida de uso", priority: "Normal", text: "Abertura com imagem fictícia"
    };
    assert.equal(fields.company, fixture.company);
    assert.equal(fields.branch, fixture.head);
    const csrf = token(modal);
    const open = base + "/chamados?handler=Open";
    const image = { bytes: png, name: "imagem-teste.png", type: "image/png" };

    await context(client, fixture.company, fixture.other);
    problem(await client.request(open, multipart(fields, csrf, image), true), 409, /filial mudou/i);
    const search = base + "/api/v1/chamados?q=" + encodeURIComponent(fields.subject);
    assert.deepEqual((await client.request(search)).json(), []);
    await context(client, fixture.company, fixture.head);
    problem(await client.request(open, multipart(fields, csrf, { ...image, bytes: Buffer.from("arquivo invalido") }), true),
        400, /Envie imagens PNG/i);
    assert.deepEqual((await client.request(search)).json(), []);
    if (slug === products[0]) {
        const oversized = { bytes: Buffer.alloc(3 * 1024 * 1024 + 1, 65), name: "grande.txt", type: "text/plain" };
        problem(await client.request(open, multipart(fields, csrf, oversized), true), 400, /no máximo 3 MB/i);
        assert.deepEqual((await client.request(search)).json(), []);
    }
    problem(await client.request(open, multipart({ ...fields, operation: "00000000-0000-0000-0000-000000000000" }, csrf, image), true),
        400, /chave de abertura válida/i);
    // A segunda tentativa não depende do retorno da primeira.
    const [opened, concurrent] = await Promise.all([
        client.request(open, multipart(fields, csrf, image), true),
        client.request(open, multipart(fields, csrf, image), true)
    ]);
    assert.equal(opened.status, 200);
    assert.equal(concurrent.status, 200);
    const path = opened.json().redirect;
    assert.equal(concurrent.json().redirect, path);
    assert.equal((await client.request(search)).json().length, 1);
    problem(await client.request(open, multipart({ ...fields, text: "Dados diferentes" }, csrf, image), true),
        409, /abertura já foi usada com outros dados/i);
    const apiCsrf = (await client.request(base + "/api/v1/contexto")).json().csrf;
    assert.ok(apiCsrf);
    const mobileReplay = await client.request(base + "/api/v1/chamados", multipart(fields, csrf, image), false, apiCsrf);
    assert.equal(mobileReplay.status, 201);
    assert.equal(mobileReplay.json().id, path.split("/").at(-1));
    assert.match(path, new RegExp("^" + base + "/chamados/[0-9a-f-]{36}$"));
    const id = path.split("/").at(-1);
    const api = base + "/api/v1/chamados/" + id;

    const detail = await client.request(path);
    assert.match(detail.html, /data-support-form/);
    assert.match(detail.html, /<time datetime=/);
    assert.match(detail.html, /preview=true/);
    const initial = (await client.request(api)).json();
    assert.equal(initial.header.ticket.branchId, fixture.head);
    assert.equal(initial.messages.length, 1);
    assert.equal(initial.statusHistory.length, 1);
    assert.equal(initial.messages[0].files.length, 1);
    assert.equal(initial.messages[0].message.text, fields.text);
    assert.ok(!("openingHash" in initial.header.ticket));
    assert.ok(!("openingOperationId" in initial.header.ticket));
    const alteredImage = { ...image, bytes: Buffer.concat([image.bytes, Buffer.from([0])]) };
    problem(await client.request(open, multipart(fields, csrf, alteredImage), true), 409, /abertura já foi usada com outros dados/i);
    const imagePath = path + "?handler=File&file=" + initial.messages[0].files[0].id;
    const preview = await client.request(imagePath + "&preview=true");
    assert.equal(preview.status, 200);
    assert.equal(preview.type, "image/png");
    assert.match(preview.cache, /no-store/);
    assert.equal(preview.disposition, null);
    assert.deepEqual(preview.bytes, png);
    assert.match((await client.request(imagePath)).disposition, /attachment.+imagem-teste\.png/);

    const replyFields = { version: initial.header.ticket.version, text: "Resposta com arquivo fictício" };
    const file = { bytes: Buffer.from("Arquivo local de validação"), name: "rascunho.txt", type: "text/plain" };
    problem(await client.request(path + "?handler=Reply", multipart({ ...replyFields, version: 0 }, token(detail.html), file), true),
        409, /recebeu uma atualização/i);
    const replied = await client.request(path + "?handler=Reply", multipart(replyFields, token(detail.html), file), true);
    assert.equal(replied.status, 200);
    assert.equal(replied.json().redirect, path + "#ultima-mensagem");
    problem(await client.request(path + "?handler=Reply", multipart(replyFields, token(detail.html), file), true), 409, /recebeu uma atualização/i);
    const conversation = (await client.request(api)).json();
    assert.deepEqual(conversation.messages.map(row => row.message.text), [fields.text, replyFields.text]);
    assert.deepEqual((await client.request(api + "/anexos/" + conversation.messages[1].files[0].id)).bytes, file.bytes);

    const edited = await client.request(path + "?handler=Editar", new URLSearchParams({
        __RequestVerificationToken: token(detail.html), subject: fields.subject + " revisado",
        category: "Sugestão", priority: "Alta", version: conversation.header.ticket.version
    }));
    assert.equal(edited.status, 302);
    const updated = (await client.request(api)).json();
    assert.equal(updated.header.ticket.subject, fields.subject + " revisado");
    const lateReplay = await client.request(open, multipart(fields, csrf, image), true);
    assert.equal(lateReplay.status, 200);
    assert.equal(lateReplay.json().redirect, path);
    assert.equal((await client.request(api)).json().header.ticket.version, updated.header.ticket.version);

    const queue = base + "/atendimento";
    assert.equal((await client.request(queue)).status, 403);
    await agent.signIn(fixture.support, queue, queue + "?q=" + encodeURIComponent(fields.subject));
    const attending = queue + "/" + id;
    const work = await agent.request(attending);
    assert.equal(work.status, 200);
    const staffMessage = "Resposta fictícia da equipe Tonni";
    const answered = await agent.request(attending + "?handler=Reply", multipart({
        text: staffMessage, version: updated.header.ticket.version
    }, token(work.html), { bytes: pdf, name: "comprovante.pdf", type: "application/pdf" }), true);
    assert.equal(answered.status, 200);
    assert.equal(answered.json().redirect, attending + "#ultima-mensagem");
    for (const status of ["Em atendimento", "Resolvido"]) {
        const current = (await client.request(api)).json();
        const changed = await agent.request(attending + "?handler=Status", new URLSearchParams({
            __RequestVerificationToken: token(work.html), version: current.header.ticket.version, status
        }));
        assert.equal(changed.status, 302);
        assert.equal(changed.location, attending);
    }
    const final = (await client.request(api)).json();
    assert.equal(final.header.ticket.status, "Resolvido");
    assert.deepEqual(final.statusHistory.map(entry => entry.status), ["Aberto", "Em atendimento", "Resolvido"]);
    const staff = final.messages[2];
    assert.equal(staff.message.text, staffMessage);
    assert.equal(staff.message.support, true);
    assert.equal(staff.message.author, fixture.support.name);
    assert.ok(Number.isFinite(Date.parse(staff.message.created)));
    assert.ok(Date.parse(staff.message.created) >= Date.parse(final.messages[1].message.created));
    assert.deepEqual((await client.request(api + "/anexos/" + staff.files[0].id)).bytes, pdf);
    const reopened = await client.request(path);
    assert.match(reopened.html, /Resposta do suporte/);
    assert.match(reopened.html, /comprovante\.pdf/);

    const activate = await client.request(path + "?handler=Cancelar", new URLSearchParams({
        __RequestVerificationToken: token(reopened.html), version: final.header.ticket.version, cancelled: "false"
    }));
    assert.equal(activate.status, 302);
    const active = (await client.request(api)).json();
    assert.equal(active.header.ticket.status, "Aberto");
    const cancel = await client.request(path + "?handler=Cancelar", new URLSearchParams({
        __RequestVerificationToken: token(reopened.html), version: active.header.ticket.version, cancelled: "true"
    }));
    assert.equal(cancel.status, 302);
    const draft = { text: "Rascunho após cancelamento", version: active.header.ticket.version };
    problem(await client.request(path + "?handler=Reply", multipart(draft, token(reopened.html)), true), 409, /recebeu uma atualização/i);
    const cancelled = await client.request(path);
    assert.equal(cancelled.status, 200);
    assert.ok(!cancelled.html.includes("data-support-reply"), "Chamado cancelado exibiu um formulário de resposta.");
    const cancelledDetail = (await client.request(api)).json();
    problem(await client.request(path + "?handler=Reply", multipart({
        ...draft, version: cancelledDetail.header.ticket.version
    }, token(cancelled.html)), true), 400, /reabra o chamado/i);
    assert.equal(cancelledDetail.messages.length, final.messages.length);

    await context(client, fixture.company, fixture.other);
    assert.equal((await client.request(path)).status, 404);
    assert.equal((await client.request(imagePath + "&preview=true")).status, 404);
    assert.equal((await client.request(api + "/anexos/" + staff.files[0].id)).status, 404);
    const otherOpening = await client.request(open, multipart({ ...fields, branch: fixture.other }, csrf, image), true);
    assert.equal(otherOpening.status, 200);
    assert.notEqual(otherOpening.json().redirect, path);
    assert.equal((await client.request(search)).json().length, 1);
    console.log(slug + " · reenvio, anexos, versão, fila Tonni e isolamento de filial confirmados");
}

let failed = false;
for (const slug of (selected.length ? selected : products)) {
    try { await verify(slug); }
    catch (error) { failed = true; console.error(slug, error.message); }
}
if (failed) process.exitCode = 1;
