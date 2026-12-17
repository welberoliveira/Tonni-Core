import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { Session } from "./local-http-session.mjs";

export async function verifyFieldPagination({ origin, socket, call, js, until, go }) {
    const slug = "seguranca";
    const root = "/" + slug;
    const initial = root + "/campo";
    const config = process.env.TONNI_LOCAL_FIELD_PAGE_SCENARIOS;
    assert.ok(config, "Informe o arquivo do cenário fictício.");
    const fixture = JSON.parse((await readFile(config, "utf8")).replace(/^\uFEFF/, ""))[slug];
    assert.match(fixture.owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
    assert.match(fixture.technician.user, /^qa-rot-[0-9a-f]{8}-tecnico$/);
    const target = fixture.browserOrder;

    const admin = new Session(origin, slug);
    await admin.signIn(fixture.owner.user, fixture.owner.password);
    async function readOrder() {
        const reply = await admin.request(root + "/api/v1/ordens/" + target.id, undefined, {
            headers: { "X-Tonni-Empresa": fixture.company, "X-Tonni-Filial": fixture.head }
        });
        assert.equal(reply.status, 200);
        return JSON.parse(reply.html);
    }
    const original = await readOrder();

    await call("Emulation.setDeviceMetricsOverride", { width: 390, height: 844, deviceScaleFactor: 1, mobile: true });
    await go(root + "/login?voltar=" + encodeURIComponent(initial));
    await js(`(() => {
        const form = document.querySelector(".identity-card form");
        form.elements.usuario.value = ${JSON.stringify(fixture.technician.user)};
        form.elements.senha.value = ${JSON.stringify(fixture.technician.password)};
        form.requestSubmit();
    })()`);
    const pageStatus = 'document.querySelector("[data-field-status]")?.innerText';
    const renderedPage = 'document.querySelector("[data-field-page]")?.innerText';
    await until(`location.pathname === ${JSON.stringify(initial)} && ${pageStatus} === "Conectado" && ${renderedPage} === "Página 1 de 3"`,
        "Fila com três páginas pronta no celular");

    const reads = [];
    const next = `[...document.querySelectorAll("[data-field-orders] nav button")].find(button => button.innerText === "Próxima")`;
    for (const page of [1, 2, 3]) {
        await until(`${renderedPage} === "Página ${page} de 3"`, "Página " + page + " disponível");
        const headings = await js(`[...document.querySelectorAll("[data-field-orders] form h3")].map(heading => heading.innerText)`);
        assert.equal(headings.length, page === 3 ? 15 : 20);
        reads.push(...headings);
        if (page < 3) await js(next + ".click()");
    }
    assert.deepEqual(reads, fixture.byDue.map(order => order.number + " · " + order.title));
    assert.equal(await js(next + ".disabled"), true);
    assert.equal(await js("document.documentElement.scrollWidth === document.documentElement.clientWidth"), true);

    const key = await js('document.querySelector("[data-field-root]").dataset.context');
    const readStorage = () => js(`new Promise((resolve, reject) => {
        const opening = indexedDB.open("tonni-campo-seguranca", 1);
        opening.onerror = () => reject(opening.error);
        opening.onsuccess = () => {
            const db = opening.result;
            const transaction = db.transaction("campo");
            const request = transaction.objectStore("campo").get(${JSON.stringify(key)});
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
            transaction.oncomplete = () => db.close();
        };
    })`);
    assert.equal((await readStorage()).orders.length, 55);

    await until("!!navigator.serviceWorker.controller", "Service worker ativo");
    const worker = (await call("Target.getTargets")).targetInfos.find(item =>
        item.type === "service_worker" && item.url === origin + root + "/service-worker.js");
    assert.ok(worker);
    const { sessionId } = await call("Target.attachToTarget", { targetId: worker.targetId, flatten: true });
    await call("Network.enable", {}, sessionId);
    await call("Network.setBlockedURLs", { urls: [origin + root + "/*"] }, sessionId);
    await call("Network.enable");
    await call("Network.emulateNetworkConditions", { offline: true, latency: 0, downloadThroughput: 0, uploadThroughput: 0 });
    await until("!navigator.onLine", "Conexão desligada");

    const toOrder = screen => initial + "/" + screen + "?ordem=" + target.id;
    await js(`[...document.querySelectorAll("[data-field-orders] a")].find(link => link.getAttribute("href") === ${JSON.stringify(toOrder("checklist"))}).click()`);
    await until(`document.querySelector("[data-offline-shell] form h3")?.innerText.includes(${JSON.stringify(target.title)})`,
        "Checklist da última tarefa disponível sem conexão");
    const form = 'document.querySelector("[data-field-orders] form")';
    await js(`(() => {
        const draft = ${form};
        draft.elements.resultado.value = "Inspeção fictícia fora das 50 primeiras";
        draft.elements.identified.checked = true;
        draft.requestSubmit();
    })()`);
    await until('document.querySelector(".field-message")?.innerText.includes("Rascunho salvo")', "Rascunho preservado");
    await go(toOrder("andamento"));
    const note = "Andamento fictício " + randomUUID().slice(0, 8);
    await until(`!!${form}?.elements.fieldStatus`, "Formulário de andamento disponível offline");
    await js(`(() => {
        const draft = ${form};
        draft.elements.fieldStatus.value = "Em execução";
        draft.elements.note.value = ${JSON.stringify(note)};
        draft.requestSubmit();
    })()`);
    await go(toOrder("sincronizacao"));
    const indicator = 'document.querySelector("[data-field-pending] .pill")?.innerText';
    await until(`${indicator} === "Pendente"`, "Andamento guardado para envio");
    const draftKey = target.id + "/" + fixture.stage;
    const before = await readStorage();
    assert.equal(before.drafts[draftKey].values.resultado, "Inspeção fictícia fora das 50 primeiras");
    const pending = before.pending.find(item => item.id === target.id);
    assert.ok(pending);

    let interrupted = false;
    let interceptionError;
    await call("Fetch.enable", { patterns: [{ urlPattern: origin + root + "/api/v1/campo/fila?depois=*", requestStage: "Request" }] });
    socket.addEventListener("message", async event => {
        const message = JSON.parse(event.data);
        if (message.method !== "Fetch.requestPaused") return;
        const { requestId, request } = message.params;
        try {
            if (!interrupted && new URL(request.url).searchParams.get("depois") !== "0") {
                interrupted = true;
                await call("Fetch.fulfillRequest", { requestId, responseCode: 503 });
            } else {
                await call("Fetch.continueRequest", { requestId });
            }
        } catch (error) {
            interceptionError = error;
        }
    });
    await call("Network.setBlockedURLs", { urls: [] }, sessionId);
    await call("Network.emulateNetworkConditions", { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
    await until(`${pageStatus}.includes("O envio continua pendente")`, "Página intermediária indisponível");
    const afterFailure = await readStorage();
    assert.equal(afterFailure.orders.length, 55);
    assert.equal(afterFailure.pending[0].action.operationId, pending.action.operationId);
    assert.deepEqual(afterFailure.drafts[draftKey], before.drafts[draftKey]);

    await until(`${indicator} === "Sincronizada"`, "Andamento sincronizado ao recuperar a lista completa");
    if (interceptionError) throw interceptionError;
    assert.equal(interrupted, true);
    const synced = await readOrder();
    assert.equal(synced.order.version, original.order.version + 1);
    assert.equal(synced.history.length, original.history.length + 1);
    assert.equal(JSON.parse(synced.history.at(-1).evidence).field.note, note);
    assert.equal((await readStorage()).orders.length, 55);
    console.log("Segurança Eletrônica · 55 ordens em três páginas no celular, checklist offline e retomada após falha na segunda página.");
}
