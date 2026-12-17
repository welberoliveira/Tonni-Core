import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { Session } from "./local-http-session.mjs";

export async function verifyIndependentFieldOrders({ origin, socket, call, js, until, go, wait }, slug) {
    const config = process.env.TONNI_LOCAL_FIELD_INDEPENDENT_SCENARIOS;
    assert.ok(config, "Informe os cenários fictícios do teste.");
    const fixture = JSON.parse((await readFile(config, "utf8")).replace(/^\uFEFF/, ""))[slug];
    assert.ok(fixture && /^qa-rot-[0-9a-f]{8}-tecnico$/.test(fixture.technician.user), "Use uma conta técnica fictícia.");
    assert.match(fixture.owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);

    const root = "/" + slug;
    const field = root + "/campo";
    const api = root + "/api/v1";
    const syncPath = order => api + "/campo/" + order.id + "/sincronizar";
    const subject = fixture.first;
    const independent = fixture.independent;
    const stale = fixture.conflict;
    const owner = new Session(origin, slug);
    await owner.signIn(fixture.owner.user, fixture.owner.password);
    const headers = { "X-Tonni-Empresa": fixture.company, "X-Tonni-Filial": fixture.head };

    async function readOrder(order) {
        const reply = await owner.request(api + "/ordens/" + order.id, undefined, { headers });
        assert.equal(reply.status, 200);
        return JSON.parse(reply.html);
    }

    async function verifySoon(check, message) {
        const deadline = performance.now() + 14_000;
        while (performance.now() < deadline) {
            if (await check()) return;
            await wait(75);
        }
        assert.fail(message);
    }

    const original = await Promise.all([subject, independent, stale].map(readOrder));
    await call("Page.addScriptToEvaluateOnNewDocument", { source: `(() => {
        const timeout = AbortSignal.timeout.bind(AbortSignal);
        AbortSignal.timeout = milliseconds => timeout(milliseconds === 90000 ? 900 : milliseconds);
    })()` });
    await go(root + "/login?voltar=" + encodeURIComponent(field));
    await js(`(() => {
        const form = document.querySelector(".identity-card form");
        form.elements.usuario.value = ${JSON.stringify(fixture.technician.user)};
        form.elements.senha.value = ${JSON.stringify(fixture.technician.password)};
        form.requestSubmit();
    })()`);
    const status = 'document.querySelector("[data-field-status]")?.innerText';
    await until(`location.pathname === ${JSON.stringify(field)} && ${status} === "Conectado" && !!navigator.serviceWorker.controller`,
        "Tarefas disponíveis no dispositivo");
    const contextKey = await js('document.querySelector("[data-field-root]").dataset.context');
    const readStorage = () => js(`new Promise((resolve, reject) => {
        const opening = indexedDB.open(${JSON.stringify("tonni-campo-" + slug)}, 1);
        opening.onerror = () => reject(opening.error);
        opening.onsuccess = () => {
            const db = opening.result;
            const transaction = db.transaction("campo");
            const entry = transaction.objectStore("campo").get(${JSON.stringify(contextKey)});
            entry.onsuccess = () => resolve(entry.result);
            entry.onerror = () => reject(entry.error);
            transaction.oncomplete = () => db.close();
        };
    })`);

    const worker = (await call("Target.getTargets")).targetInfos.find(item =>
        item.type === "service_worker" && item.url === origin + root + "/service-worker.js");
    assert.ok(worker);
    const { sessionId } = await call("Target.attachToTarget", { targetId: worker.targetId, flatten: true });
    await call("Network.enable", {}, sessionId);
    await call("Network.setBlockedURLs", { urls: [origin + root + "/*"] }, sessionId);
    await call("Network.enable");
    const network = offline => ({ offline, latency: 0, downloadThroughput: offline ? 0 : -1, uploadThroughput: offline ? 0 : -1 });
    await call("Network.emulateNetworkConditions", network(true));
    await until("!navigator.onLine", "Conexão desligada");

    const form = 'document.querySelector("[data-field-orders] form")';
    let count = 0;
    async function enqueue(makeStatus, note) {
        await until(`!!${form}?.elements.fieldStatus`, "Andamento disponível offline");
        await js(`(() => {
            const draft = ${form};
            draft.elements.fieldStatus.value = ${JSON.stringify(makeStatus)};
            draft.elements.note.value = ${JSON.stringify(note)};
            draft.requestSubmit();
        })()`);
        count++;
        await verifySoon(async () => (await readStorage()).pending.length === count, "Andamento não foi incluído na fila.");
    }

    const openProgress = order => go(field + "/andamento?ordem=" + order.id);
    await openProgress(subject);
    await enqueue("Em execução", "Primeiro andamento que deve ser reenviado.");
    await enqueue("Aguardando revisão", "Segundo andamento da mesma ordem.");
    await openProgress(stale);
    await enqueue("Em execução", "Primeiro andamento com versão superada.");
    await enqueue("Aguardando revisão", "O andamento dependente precisa de revisão.");
    await openProgress(independent);
    await enqueue("Em execução", "Andamento da ordem independente.");
    await go(field + "/sincronizacao");
    await until('document.querySelectorAll("[data-field-pending] .field-queue-entry").length === 5', "Cinco operações locais");
    const saved = await readStorage();
    const firstItems = saved.pending.filter(item => item.id === subject.id);
    const staleItems = saved.pending.filter(item => item.id === stale.id);
    const independentItem = saved.pending.find(item => item.id === independent.id);
    const operations = items => items.map(item => item.action.operationId);
    assert.equal(firstItems[1].action.version, firstItems[0].action.version + 1);
    assert.equal(staleItems[1].action.version, staleItems[0].action.version + 1);

    // Uma sessão independente do mesmo técnico atualiza a terceira ordem antes da reconexão.
    const outside = new Session(origin, slug);
    await outside.signIn(fixture.technician.user, fixture.technician.password);
    const session = JSON.parse((await outside.request(api + "/contexto", undefined, { headers })).html);
    const outsideId = randomUUID();
    const concurrent = await outside.request(syncPath(stale), {
        operationId: outsideId, version: original[2].order.version, stage: fixture.stage, values: {},
        fieldReport: { status: "Em execução", note: "Andamento fictício gravado noutro dispositivo." }
    }, { json: true, headers: { ...headers, "X-Tonni-CSRF": session.csrf } });
    assert.equal(concurrent.status, 200);
    assert.equal(JSON.parse(concurrent.html).version, staleItems[1].action.version);

    let allowFirst = false;
    let interceptionError;
    let held = false;
    const sent = [];
    const pathMap = new Map([subject, independent, stale].map(order => [origin + syncPath(order), order.id]));
    await call("Fetch.enable", { patterns: [{ urlPattern: origin + api + "/campo/*/sincronizar", requestStage: "Request" }] });
    socket.addEventListener("message", async event => {
        const message = JSON.parse(event.data);
        if (message.method !== "Fetch.requestPaused") return;
        const { requestId, request } = message.params;
        try {
            const orderId = pathMap.get(request.url);
            assert.ok(orderId && request.method === "POST");
            const action = JSON.parse(request.postData);
            sent.push({ orderId, action });
            if (orderId === subject.id && !allowFirst) {
                if (!held) {
                    held = true;
                    return;
                }
                await call("Fetch.fulfillRequest", { requestId, responseCode: 503 });
            } else {
                await call("Fetch.continueRequest", { requestId });
            }
        } catch (error) {
            interceptionError = error;
        }
    });

    await call("Network.setBlockedURLs", { urls: [] }, sessionId);
    await call("Network.emulateNetworkConditions", network(false));
    await verifySoon(async () => {
        if (interceptionError) throw interceptionError;
        return (await readStorage()).pending.find(item => item.id === independent.id)?.state === "Sincronizada";
    }, "A falha na primeira ordem impediu o envio da ordem independente.");
    await verifySoon(() => sent.filter(item => item.orderId === subject.id).length >= 2 || interceptionError,
        "A ordem temporariamente indisponível não foi tentada novamente.");
    if (interceptionError) throw interceptionError;

    const during = await readStorage();
    assert.deepEqual(during.pending.filter(item => item.id === subject.id).map(item => item.state), ["Pendente", "Pendente"]);
    assert.deepEqual(during.pending.filter(item => item.id === subject.id).map(item => item.action), firstItems.map(item => item.action));
    const subjectDraft = subject.id + "/" + fixture.stage;
    assert.deepEqual(during.drafts[subjectDraft], saved.drafts[subjectDraft]);
    assert.ok(sent.filter(item => item.orderId === subject.id).every(item => item.action.operationId === firstItems[0].action.operationId));
    const conflicted = during.pending.filter(item => item.id === stale.id);
    assert.deepEqual(conflicted.map(item => item.state), ["Conflito · exige revisão", "Conflito · exige revisão"]);
    assert.match(conflicted[1].message, /envio anterior da mesma ordem/);
    assert.deepEqual(conflicted.map(item => item.action), staleItems.map(item => item.action));
    assert.deepEqual(sent.filter(item => item.orderId === stale.id).map(item => item.action.operationId), [staleItems[0].action.operationId]);
    assert.deepEqual(sent.filter(item => item.orderId === independent.id).map(item => item.action.operationId), [independentItem.action.operationId]);
    const blockedOrder = await readOrder(subject);
    assert.equal(blockedOrder.order.version, original[0].order.version);
    assert.ok(await js(`[...document.querySelectorAll(".field-queue-entry")].some(row =>
        row.querySelector("strong")?.innerText.includes(${JSON.stringify(independent.title)}) &&
        row.querySelector(".pill")?.innerText === "Sincronizada")`));

    allowFirst = true;
    await verifySoon(async () => {
        if (interceptionError) throw interceptionError;
        const rows = (await readStorage()).pending.filter(item => item.id === subject.id);
        return rows.length === 2 && rows.every(item => item.state === "Sincronizada");
    }, "A ordem recuperada não sincronizou os dois andamentos.");
    const results = await Promise.all([subject, independent, stale].map(readOrder));
    const previousOperations = index => original[index].history.map(row => row.operationId);
    assert.deepEqual(results[0].history.map(row => row.operationId), [...previousOperations(0), ...operations(firstItems)]);
    assert.deepEqual(results[1].history.map(row => row.operationId), [...previousOperations(1), ...operations([independentItem])]);
    assert.deepEqual(results[2].history.map(row => row.operationId), [...previousOperations(2), outsideId]);
    assert.equal(results[0].order.version, original[0].order.version + 2);
    assert.equal(results[1].order.version, original[1].order.version + 1);
    assert.equal(results[2].order.version, original[2].order.version + 1);
    assert.equal((await readStorage()).pending.filter(item => item.state === "Pendente").length, 0);
    await until(`${status} === "Conectado"`, "A fila deve encerrar a rodada após os dois andamentos.");
    await call("Fetch.disable");
    console.log(slug + " · a ordem independente sincronizou durante a falha e os andamentos da mesma ordem respeitaram a sequência.");
}
