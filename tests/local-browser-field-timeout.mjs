import assert from "node:assert/strict";
import { once } from "node:events";
import { readFile } from "node:fs/promises";
import { createServer, request } from "node:http";
import { Session } from "./local-http-session.mjs";

const consultationLimit = 30_000;
const submissionLimit = 90_000;
const acceleratedLimit = 2500;

async function startProxy(upstream, queuePath, contextPath, submissionPath) {
    const hold = {
        queue: { started: null, cancelled: null },
        context: { started: null, cancelled: null },
        submission: { started: null, cancelled: null }
    };
    const submitted = [];
    const responses = [];
    let armed = false;

    function trackHold(probe, response) {
        probe.started = performance.now();
        response.once("close", () => { probe.cancelled = performance.now(); });
    }

    const server = createServer((incoming, response) => {
        if (armed && incoming.method === "GET") {
            const probe = incoming.url === queuePath ? hold.queue : incoming.url === contextPath ? hold.context : null;
            if (probe && probe.started === null) {
                trackHold(probe, response);
                return;
            }
        }
        const isSubmission = armed && incoming.method === "POST" && incoming.url === submissionPath;
        const payload = [];
        if (isSubmission) {
            hold.submission.requested ??= performance.now();
            incoming.on("data", chunk => payload.push(chunk));
        }
        const forwarded = request(upstream + incoming.url, {
            method: incoming.method, headers: { ...incoming.headers, "accept-encoding": "identity" }
        }, returned => {
            if (!isSubmission) {
                response.writeHead(returned.statusCode, returned.headers);
                returned.pipe(response);
                return;
            }

            const chunks = [];
            returned.on("data", chunk => chunks.push(chunk));
            returned.on("end", () => {
                submitted.push(Buffer.concat(payload).toString("utf8"));
                const body = Buffer.concat(chunks);
                try { responses.push({ status: returned.statusCode, outcome: JSON.parse(body) }); }
                catch { responses.push({ status: returned.statusCode }); }
                response.writeHead(returned.statusCode, {
                    "Content-Type": "application/json", "Content-Length": body.length, "Cache-Control": "no-store"
                });
                if (returned.statusCode === 200 && hold.submission.started === null) {
                    trackHold(hold.submission, response);
                    response.flushHeaders();
                    response.write(body.subarray(0, 8));
                } else {
                    response.end(body);
                }
            });
        });
        forwarded.on("error", () => {
            if (!response.headersSent) response.writeHead(502);
            if (!response.writableEnded) response.end();
        });
        response.on("close", () => forwarded.destroy());
        incoming.pipe(forwarded);
    });
    server.listen(0, "127.0.0.1");
    await once(server, "listening");
    return { server, base: "http://127.0.0.1:" + server.address().port, hold, submitted, responses,
        arm() { armed = true; } };
}

export async function verifyFieldTimeout({ origin, socket, call, js, until, wait }, slug) {
    const config = process.env.TONNI_LOCAL_FIELD_TIMEOUT_SCENARIOS;
    assert.ok(config, "Informe os cenários fictícios.");
    const fixture = JSON.parse((await readFile(config, "utf8")).replace(/^\uFEFF/, ""))[slug];
    assert.ok(fixture && /^qa-rot-[0-9a-f]{8}-tecnico$/.test(fixture.technician.user), "Use uma conta técnica fictícia.");
    assert.match(fixture.owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
    const fullTiming = process.env.TONNI_LOCAL_FIELD_TIMEOUT_FULL === "1";
    const subject = fullTiming ? fixture.fullTiming : fixture.standard;
    const root = "/" + slug;
    const field = root + "/campo";
    const api = root + "/api/v1";
    const syncPath = api + "/campo/" + subject.id + "/sincronizar";
    const owner = new Session(origin, slug);
    await owner.signIn(fixture.owner.user, fixture.owner.password);
    async function readOrder() {
        const reply = await owner.request(api + "/ordens/" + subject.id, undefined, {
            headers: { "X-Tonni-Empresa": fixture.company, "X-Tonni-Filial": fixture.head }
        });
        assert.equal(reply.status, 200);
        return JSON.parse(reply.html);
    }
    const original = await readOrder();

    const proxy = await startProxy(origin, api + "/campo/fila?depois=0", api + "/contexto", syncPath);
    try {
        async function open(path) {
            await call("Page.navigate", { url: proxy.base + path });
            await until(`location.origin === ${JSON.stringify(proxy.base)} && location.pathname + location.search === ${JSON.stringify(path)}
                && !!document.querySelector("h1")`, "Abrir " + path);
        }

        async function verifySoon(check, max, message) {
            const deadline = performance.now() + max;
            while (performance.now() < deadline) {
                if (await check()) return;
                await wait(70);
            }
            assert.fail(message);
        }

        if (!fullTiming) {
            await call("Page.addScriptToEvaluateOnNewDocument", { source: `(() => {
                const timeout = AbortSignal.timeout.bind(AbortSignal);
                window.fieldRequestTimeouts = [];
                AbortSignal.timeout = milliseconds => {
                    window.fieldRequestTimeouts.push(milliseconds);
                    return timeout(${acceleratedLimit});
                };
            })()` });
        }
        const status = 'document.querySelector("[data-field-status]")?.innerText';
        const staged = "Conferência fictícia com resposta travada";
        const controls = 'document.querySelector("[data-field-orders] form")';
        const toOrder = screen => field + "/" + screen + "?ordem=" + subject.id;
        await open(root + "/login?voltar=" + encodeURIComponent(field));
        await js(`(() => {
            const form = document.querySelector(".identity-card form");
            form.elements.usuario.value = ${JSON.stringify(fixture.technician.user)};
            form.elements.senha.value = ${JSON.stringify(fixture.technician.password)};
            form.requestSubmit();
        })()`);
        await until(`location.pathname === ${JSON.stringify(field)} && ${status} === "Conectado" && !!navigator.serviceWorker.controller`,
            "Tarefas preparadas e service worker no controle");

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
            item.type === "service_worker" && item.url === proxy.base + root + "/service-worker.js");
        assert.ok(worker);
        const { sessionId } = await call("Target.attachToTarget", { targetId: worker.targetId, flatten: true });
        await call("Network.enable", {}, sessionId);
        await call("Network.setBlockedURLs", { urls: [proxy.base + root + "/*"] }, sessionId);
        await call("Network.enable");
        const network = offline => ({ offline, latency: 0, downloadThroughput: offline ? 0 : -1, uploadThroughput: offline ? 0 : -1 });
        await call("Network.emulateNetworkConditions", network(true));
        await until("!navigator.onLine", "Navegador sem conexão");

        await open(toOrder("checklist"));
        await until(`!!${controls}?.elements.resultado`, "Checklist offline");
        await js(`(() => {
            const form = ${controls};
            form.elements.resultado.value = ${JSON.stringify(staged)};
            form.elements.identified.checked = true;
            form.elements.evidenceChecked.checked = true;
            form.elements.conclusionChecked.checked = true;
            form.requestSubmit();
        })()`);
        const saved = 'document.querySelector(".field-message")?.innerText.includes("Rascunho salvo")';
        await until(saved, "Checklist salvo no dispositivo");
        await open(toOrder("fotos"));
        const contents = ["Relato fictício da visita.\n", "medida,valor\ncorrente,12\n"];
        const names = ["relato.txt", "medicoes.csv"];
        const fields = fixture.fields;
        await until(`!!${controls}?.elements[${JSON.stringify(fields[0])}]`, "Campos de arquivo offline");
        for (const [index, key] of fields.entries()) {
            await js(`(() => {
                const form = ${controls};
                const transfer = new DataTransfer();
                transfer.items.add(new File([${JSON.stringify(contents[index])}], ${JSON.stringify(names[index])}));
                form.elements[${JSON.stringify(key)}].files = transfer.files;
            })()`);
        }
        await js(controls + ".requestSubmit()");
        await until(saved, "Dois arquivos gravados no dispositivo");
        await open(toOrder("andamento"));
        await until(`!!${controls}?.elements.fieldStatus`, "Formulário de conclusão offline");
        await js(`(() => {
            const form = ${controls};
            form.elements.fieldStatus.value = "Concluído";
            form.elements.note.value = "Conclusão fictícia na fila.";
            form.requestSubmit();
        })()`);
        await until('document.querySelector("[data-field-orders]")?.innerText.includes("pendente de envio")', "Conclusão enfileirada sem rede");
        await open(toOrder("sincronizacao"));
        const indicator = 'document.querySelector("[data-field-pending] .pill")?.innerText';
        await until(`${indicator} === "Pendente"`, "Fila local com uma conclusão");
        const before = await readStorage();
        const pending = before.pending.find(item => item.id === subject.id);
        assert.ok(pending);
        assert.equal(Object.keys(pending.action.files).length, 2);
        const draftKey = subject.id + "/" + pending.action.stage;

        let submissionHeaders = false;
        socket.addEventListener("message", event => {
            const message = JSON.parse(event.data);
            if (message.method === "Network.responseReceived" && message.params.response.url === proxy.base + syncPath) {
                submissionHeaders = message.params.response.status === 200;
            }
        });
        await js(`(() => {
            const status = document.querySelector("[data-field-status]");
            window.fieldWaitLabels = [];
            new MutationObserver(() => window.fieldWaitLabels.push(status.innerText))
                .observe(status, { childList: true, subtree: true, characterData: true });
        })()`);
        proxy.arm();
        await call("Network.setBlockedURLs", { urls: [] }, sessionId);
        await call("Network.emulateNetworkConditions", network(false));
        await until("navigator.onLine", "Conexão ativa com respostas paradas");
        let notices = 0;
        const measured = [];
        for (const [name, label, limit] of [
            ["queue", "consulta da fila", consultationLimit],
            ["context", "consulta de contexto", consultationLimit],
            ["submission", "envio", submissionLimit]
        ]) {
            const probe = proxy.hold[name];
            const duration = fullTiming ? limit : acceleratedLimit;
            await verifySoon(() => probe.started !== null, 20_000, "Aguardar início de " + label);
            if (name === "submission") {
                await verifySoon(() => submissionHeaders, 2500, "O navegador não recebeu os cabeçalhos iniciais do envio.");
                const committed = await readOrder();
                assert.equal(committed.order.version, original.order.version + 1);
                assert.equal(committed.history.length, original.history.length + 1);
                assert.equal(proxy.responses[0].outcome.repeated, false);
            }
            assert.equal(await js("navigator.onLine"), true);
            const snapshot = await readStorage();
            assert.deepEqual(snapshot.pending.find(item => item.id === subject.id).action, pending.action);
            assert.deepEqual(snapshot.drafts[draftKey], before.drafts[draftKey]);
            await verifySoon(() => probe.cancelled !== null, duration + 8000,
                "A fila permaneceu em Sincronizando enquanto esperava por " + label + ".");
            const elapsed = probe.cancelled - (probe.requested ?? probe.started);
            assert.ok(elapsed >= duration - 400, label + " foi interrompido cedo, após " + Math.round(elapsed) + " ms.");
            measured.push(Math.round(elapsed / 1000));
            notices++;
            await until(`window.fieldWaitLabels.filter(value => value.includes("O envio continua pendente")).length >= ${notices}`,
                "A fila deve sair de Sincronizando após " + label);
        }

        await until(`${indicator} === "Sincronizada"`, "Reenvio automático após corpo incompleto");
        assert.deepEqual(proxy.submitted, [JSON.stringify(pending.action), JSON.stringify(pending.action)]);
        assert.equal(proxy.responses.length, 2);
        assert.equal(proxy.responses[1].outcome.repeated, true);
        assert.equal(proxy.responses[1].outcome.version, proxy.responses[0].outcome.version);
        if (!fullTiming) {
            const durations = await js("window.fieldRequestTimeouts");
            assert.ok(durations.includes(consultationLimit) && durations.includes(submissionLimit));
        }

        const completed = await readOrder();
        assert.equal(completed.order.version, original.order.version + 1);
        assert.equal(completed.history.length, original.history.length + 1);
        const event = completed.history.at(-1);
        assert.equal(event.operationId, pending.action.operationId);
        for (const [index, key] of fields.entries()) {
            const file = await owner.request(api + "/ordens/" + subject.id + "/arquivos/" + event.id + "/" + key);
            assert.equal(file.status, 200);
            assert.equal(file.html, contents[index]);
            assert.ok(file.disposition?.includes(names[index]));
        }
        const after = await readStorage();
        assert.equal(after.drafts[draftKey], undefined);
        assert.equal(after.pending.find(item => item.id === subject.id).state, "Sincronizada");
        console.log(slug + " · duas consultas e um envio travados, reenvio dentro do prazo, uma conclusão e dois anexos preservados"
            + (fullTiming ? " com os prazos reais de " + measured.join(", ") + " s." : "."));
    } finally {
        proxy.server.closeAllConnections();
        await new Promise(resolve => proxy.server.close(resolve));
    }
}
