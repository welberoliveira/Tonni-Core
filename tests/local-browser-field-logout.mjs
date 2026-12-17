import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { Session } from "./local-http-session.mjs";

export async function verifyFieldLogout({ origin, socket, call, js, until, go, wait }, slug) {
    const config = process.env.TONNI_LOCAL_FIELD_LOGOUT_SCENARIOS;
    assert.ok(config, "Informe os cenários fictícios.");
    const fixtures = JSON.parse((await readFile(config, "utf8")).replace(/^\uFEFF/, ""));
    const fixture = fixtures[slug];
    const trace = message => {
        if (process.env.TONNI_LOCAL_FIELD_LOGOUT_TRACE) console.log(slug + " · " + message);
    };
    assert.ok(fixture && /^qa-rot-[0-9a-f]{8}-tecnico$/.test(fixture.technician.user), "Use uma conta técnica fictícia.");
    assert.match(fixture.owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
    const root = "/" + slug;
    const field = root + "/campo";
    const api = root + "/api/v1";
    const dbName = "tonni-campo-" + slug;
    const logoutForm = 'document.querySelector("form[data-logout]")';
    const status = 'document.querySelector("[data-field-status]")?.innerText';
    const dbExists = `indexedDB.databases().then(rows => rows.some(row => row.name === ${JSON.stringify(dbName)}))`;
    const subject = fixture.technicianOrder;
    const start = field + "/andamento?ordem=" + subject.id;

    async function signIn(account, destination) {
        await go(root + "/login?voltar=" + encodeURIComponent(destination));
        await js(`(() => {
            const form = document.querySelector(".identity-card form");
            form.elements.usuario.value = ${JSON.stringify(account.user)};
            form.elements.senha.value = ${JSON.stringify(account.password)};
            form.requestSubmit();
        })()`);
        await until(`location.pathname + location.search === ${JSON.stringify(destination)} && ${status} === "Conectado"`,
            "Modo de campo da conta fictícia preparado");
    }

    async function observerTab() {
        const { targetId } = await call("Target.createTarget", { url: "about:blank" });
        const { sessionId } = await call("Target.attachToTarget", { targetId, flatten: true });
        await call("Page.enable", {}, sessionId);
        await call("Runtime.enable", {}, sessionId);
        const evaluate = async expression => {
            const reply = await call("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true }, sessionId);
            if (reply.exceptionDetails) throw Error(reply.exceptionDetails.exception?.description ?? reply.exceptionDetails.text);
            return reply.result.value;
        };
        return { sessionId, evaluate, navigate: path => call("Page.navigate", { url: origin + path }, sessionId) };
    }

    async function verifySoon(check, message) {
        for (let i = 0; i < 220; i++) {
            if (await check()) return;
            await wait(60);
        }
        assert.fail(message);
    }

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

    await signIn(fixture.technician, start);
    const contextKey = await js('document.querySelector("[data-field-root]").dataset.context');
    const observer = await observerTab();
    await observer.navigate(field);
    await verifySoon(() => observer.evaluate(`${status} === "Conectado"`), "A segunda aba não carregou a mesma conta.");
    const storageRead = `new Promise((resolve, reject) => {
        const opening = indexedDB.open(${JSON.stringify(dbName)}, 1);
        opening.onerror = () => reject(opening.error);
        opening.onsuccess = () => {
            const db = opening.result;
            const transaction = db.transaction("campo");
            const entry = transaction.objectStore("campo").get(${JSON.stringify(contextKey)});
            entry.onsuccess = () => resolve(entry.result);
            entry.onerror = () => reject(entry.error);
            transaction.oncomplete = () => db.close();
        };
    })`;

    const sentinel = "tonni-campo-controle";
    await observer.evaluate(`new Promise((resolve, reject) => {
        const request = indexedDB.open(${JSON.stringify(sentinel)}, 1);
        request.onupgradeneeded = () => request.result.createObjectStore("controle");
        request.onerror = () => reject(request.error);
        request.onsuccess = () => {
            request.result.close();
            resolve(true);
        };
    })`);
    await call("Network.enable");
    const limits = offline => ({ offline, latency: 0, downloadThroughput: offline ? 0 : -1, uploadThroughput: offline ? 0 : -1 });
    await call("Network.emulateNetworkConditions", limits(true));
    await until("!navigator.onLine", "Modo offline da primeira aba ativo");
    await js(`(() => {
        const form = document.querySelector("[data-field-orders] form");
        form.elements.fieldStatus.value = "Em execução";
        form.elements.note.value = "Rascunho fictício que deve ser removido";
        form.requestSubmit();
    })()`);
    await until(`document.querySelector(".field-message")?.innerText.includes("Registro salvo na fila do dispositivo")`, "Andamento guardado no dispositivo");
    const before = await observer.evaluate(storageRead);
    trace("Rascunho e envio locais preparados.");
    assert.ok(before.orders.some(order => order.id === subject.id));
    assert.equal(before.pending.length, 1);
    assert.ok(Object.keys(before.drafts).length);

    const queueUrl = origin + api + "/campo/fila?depois=0";
    let inFlight, interceptError;
    await call("Fetch.enable", { patterns: [{ urlPattern: queueUrl, requestStage: "Response" }] });
    await js(`(() => {
        window.testHoldLogout = true;
        document.addEventListener("submit", event => {
            if (event.target !== ${logoutForm} || !event.target.dataset.cleaned || !window.testHoldLogout) return;
            event.preventDefault();
            window.testLogoutReady = true;
        });
    })()`);
    socket.addEventListener("message", async event => {
        const message = JSON.parse(event.data);
        if (message.method !== "Fetch.requestPaused" || message.sessionId) return;
        const { requestId, request, responseStatusCode } = message.params;
        try {
            if (request.url === queueUrl && !inFlight) {
                assert.equal(responseStatusCode, 200);
                const body = await call("Fetch.getResponseBody", { requestId });
                const page = JSON.parse(body.base64Encoded ? Buffer.from(body.body, "base64").toString("utf8") : body.body);
                assert.ok(page.orders.some(order => order.id === subject.id));
                inFlight = requestId;
            } else {
                await call("Fetch.continueRequest", { requestId });
            }
        } catch (error) {
            interceptError = error;
        }
    });

    await call("Network.emulateNetworkConditions", limits(false));
    await verifySoon(() => inFlight || interceptError, "A primeira resposta do servidor não foi interceptada.");
    if (interceptError) throw interceptError;
    trace("Resposta preparada no servidor e atrasada no navegador.");
    await js(`${logoutForm}.requestSubmit()`);
    await until("window.testLogoutReady === true", "O navegador não terminou a limpeza antes de enviar o logout.");
    await verifySoon(async () => !await observer.evaluate(dbExists), "A base local anterior continuou aberta.");
    await verifySoon(() => observer.evaluate(`${status} === "Sessão encerrada"`), "A outra aba manteve a sessão em exibição.");
    trace("Banco local removido antes da liberação da resposta atrasada.");

    try {
        await call("Fetch.continueRequest", { requestId: inFlight });
    } catch (error) {
        if (!/invalid.*interception|invalid.*request|cancel|closed/i.test(error.message)) throw error;
    }
    await until(`${status} !== "Sincronizando"`, "Resposta antiga concluída ou cancelada");
    assert.equal(await observer.evaluate(dbExists), false, "A consulta iniciada antes da saída recriou o banco local.");
    assert.equal(await js(status), "Sessão encerrada", "A aba que iniciou a saída manteve a exibição da sessão.");
    assert.equal(await observer.evaluate(`indexedDB.databases().then(rows => rows.some(row => row.name === ${JSON.stringify(sentinel)}))`), true);

    await call("Fetch.disable");
    await js(`window.testHoldLogout = false; ${logoutForm}.requestSubmit()`);
    await until(`location.pathname === ${JSON.stringify(root + "/login")}`, "Sessão encerrada no servidor");
    assert.equal(await js(`fetch(${JSON.stringify(api + "/contexto")}).then(response => response.status)`), 401);
    trace("Sessão do servidor encerrada.");
    assert.equal((await readOrder()).order.version, original.order.version, "O andamento pendente foi gravado durante a saída.");

    // Simula uma cópia anterior que o navegador não conseguiu remover no momento do encerramento.
    await observer.evaluate(`new Promise((resolve, reject) => {
        const request = indexedDB.open(${JSON.stringify(dbName)}, 1);
        request.onupgradeneeded = () => request.result.createObjectStore("campo");
        request.onerror = () => reject(request.error);
        request.onsuccess = () => {
            const db = request.result;
            const tx = db.transaction("campo", "readwrite");
            tx.objectStore("campo").put(${JSON.stringify(contextKey)}, "context");
            tx.objectStore("campo").put(${JSON.stringify(before)}, ${JSON.stringify(contextKey)});
            tx.oncomplete = () => { db.close(); resolve(true); };
            tx.onerror = () => reject(tx.error);
        };
    })`);
    const worker = (await call("Target.getTargets")).targetInfos.find(item =>
        item.type === "service_worker" && item.url === origin + root + "/service-worker.js");
    assert.ok(worker);
    const { sessionId: workerSession } = await call("Target.attachToTarget", { targetId: worker.targetId, flatten: true });
    await call("Network.enable", {}, workerSession);
    await call("Network.setBlockedURLs", { urls: [origin + root + "/*"] }, workerSession);
    await call("Network.enable", {}, observer.sessionId);
    await call("Network.emulateNetworkConditions", limits(true), observer.sessionId);
    await observer.navigate(field);
    await verifySoon(() => observer.evaluate(`!!document.querySelector("[data-offline-shell]") &&
        !navigator.onLine && ${status} === "Sem conexão"`), "O modo offline não abriu após a saída.");
    assert.equal(await observer.evaluate(`document.body.innerText.includes(${JSON.stringify(subject.title)})`), false);
    assert.equal(await observer.evaluate('document.querySelector("[data-field-pending] .field-queue-entry") !== null'), false);
    assert.equal(await observer.evaluate(storageRead) === undefined, true,
        "Uma cópia da sessão anterior permaneceu gravada depois da recuperação local.");

    await call("Network.setBlockedURLs", { urls: [] }, workerSession);
    await call("Network.emulateNetworkConditions", limits(false), observer.sessionId);
    await signIn(fixture.owner, field);
    const visible = await js('document.querySelector("[data-field-orders]").innerText');
    assert.ok(visible.includes(fixture.ownerOrder.title));
    assert.ok(!visible.includes(subject.title));
    assert.notEqual(await js('document.querySelector("[data-field-root]").dataset.context'), contextKey);

    await call("Network.setBlockedURLs", { urls: [origin + root + "/*"] }, workerSession);
    await call("Network.emulateNetworkConditions", limits(true));
    await go(field + "/checklist?ordem=" + fixture.ownerOrder.id);
    await until(`!navigator.onLine &&
        document.querySelector("[data-offline-shell] form h3")?.innerText.includes(${JSON.stringify(fixture.ownerOrder.title)})`,
        "A segunda conta não conseguiu preparar somente as próprias ordens offline.");
    assert.equal(await js(`document.body.innerText.includes(${JSON.stringify(subject.title)})`), false);
    console.log(slug + " · logout em duas abas com resposta em trânsito, limpeza local e troca de conta offline.");
}
