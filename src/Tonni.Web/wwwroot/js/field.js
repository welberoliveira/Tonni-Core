"use strict";

import { element, fieldForm, fieldStates, validateCompletion } from "./field-form.js";
import { fieldConflictState, isOldRestrictedReceipt, isRestrictedFieldState, markFieldConflict,
    redactOldFieldReceipts, restrictFieldOrders } from "./field-queue.js";

const views = new Map([
    ["", ["Tarefas", "Ordens atribuídas e evidências de execução."]],
    ["checklist", ["Checklist de campo", "Confira a identificação, responda aos itens da etapa e salve as observações."]],
    ["fotos", ["Fotos e evidências de campo", "Capture a foto, descreva a evidência e anexe os arquivos da ordem."]],
    ["assinatura", ["Assinatura de campo", "Identifique quem assinou e confirme a ciência antes de salvar."]],
    ["andamento", ["Atualização de status", "Registre o andamento ou conclua a etapa com o checklist e as evidências salvos."]],
    ["sincronizacao", ["Fila de sincronização", "Acompanhe o envio das operações do dispositivo para a filial."]]
]);
const root = document.querySelector("[data-field-root]");
if (root) await start(root);

async function start(root) {
    const path = location.pathname.split("/");
    const fieldIndex = path.lastIndexOf("campo");
    const prefix = root.dataset.prefix || path.slice(0, fieldIndex).join("/");
    const slug = prefix.split("/").at(-1);
    const candidate = path[fieldIndex + 1] || "";
    const view = views.has(candidate) ? candidate : "";
    const requestedOrder = new URL(location.href).searchParams.get("ordem");
    const status = root.querySelector("[data-field-status]");
    const orderList = root.querySelector("[data-field-orders]");
    const pendingList = root.querySelector("[data-field-pending]");
    const nav = root.querySelector("[data-field-nav]");
    const api = prefix + "/api/v1";
    const dbName = "tonni-campo-" + slug;
    const completedState = fieldStates[2];
    const lifetime = new AbortController();
    const logoutMarker = "tonni-campo-saida-" + slug;
    const logoutForm = document.querySelector("[data-logout]");
    const initialMarker = readLogoutMarker();
    const generation = initialMarker?.startsWith("v2:") ? initialMarker : null;
    let model, active = false;
    let retryTimer = null, retryDelay = 2000;
    let visibleFormKey = null;
    let selectedOrder = requestedOrder;
    let fieldPage = 0;
    let filter = "";

    function readLogoutMarker() {
        try { return localStorage.getItem(logoutMarker); }
        catch { return null; }
    }

    function endSession() {
        if (lifetime.signal.aborted) return;
        lifetime.abort();
        cancelRetry();
        model = null;
        selectedOrder = null;
        status.textContent = "Sessão encerrada";
        render();
    }

    function sessionActive() {
        if (readLogoutMarker() !== initialMarker || logoutForm?.dataset.logoutPending) endSession();
        return !lifetime.signal.aborted;
    }

    function requireSession() {
        if (!sessionActive()) throw Error("Sessão encerrada.");
    }

    function openDb() {
        return new Promise((resolve, reject) => {
            const request = indexedDB.open(dbName, 1);
            request.onupgradeneeded = () => {
                if (!sessionActive()) {
                    request.transaction.abort();
                    return;
                }
                request.result.createObjectStore("campo");
            };
            request.onerror = () => reject(request.error);
            request.onsuccess = () => {
                const db = request.result;
                db.onversionchange = () => db.close();
                resolve(db);
            };
        });
    }

    async function local(mode, callback) {
        requireSession();
        const db = await openDb();
        try {
            requireSession();
            const result = await new Promise((resolve, reject) => {
                const transaction = db.transaction("campo", mode);
                const store = transaction.objectStore("campo");
                let result, error;
                callback(store, value => { result = value; }, cause => { error = cause; transaction.abort(); });
                transaction.oncomplete = () => resolve(result);
                transaction.onerror = () => reject(error ?? transaction.error);
                transaction.onabort = () => reject(error ?? transaction.error);
            });
            requireSession();
            return result;
        } finally { db.close(); }
    }

    function prepareStorage() {
        return local("readwrite", (store, finish, fail) => {
            const marker = store.get("generation");
            marker.onsuccess = () => {
                try {
                    requireSession();
                    if ((marker.result ?? null) !== generation) {
                        store.clear();
                        store.put(generation, "generation");
                    }
                    finish();
                } catch (error) { fail(error); }
            };
        });
    }

    // Registros anteriores à primeira saída com esta versão ainda pertencem à geração inicial.
    const sameGeneration = record => record && (record.generation ?? null) === generation;

    const read = key => local("readonly", (store, finish) => {
        const request = store.get(key);
        request.onsuccess = () => {
            const record = request.result;
            finish(key === "context" || sameGeneration(record) ? record : undefined);
        };
    });

    const update = (key, mutate, initial) => local("readwrite", (store, finish, fail) => {
        const request = store.get(key);
        request.onsuccess = () => {
            try {
                requireSession();
                const record = sameGeneration(request.result) ? request.result : initial;
                if (!record) throw Error("Abra o modo de campo com conexão para preparar as tarefas.");
                record.generation = generation;
                record.pending ??= [];
                record.drafts ??= {};
                mutate(record, store);
                store.put(record, key);
                finish(record);
            } catch (error) { fail(error); }
        };
    });

    const orderDraftKey = (id, stage) => id + "/" + stage;
    const draftKey = order => orderDraftKey(order.id, order.next.key);
    const dateTime = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short", timeZone: "America/Sao_Paulo" });
    const isProgress = item => fieldStates.slice(0, 2).includes(item.action.fieldReport?.status);
    const address = (target, order) => prefix + "/campo" + (target ? "/" + target : "") +
        (order ? "?ordem=" + encodeURIComponent(order) : "");
    const heading = order => order.number + " · " + order.title;

    function queueItem(record, order, action) {
        return {
            id: order.id, title: order.title, number: order.number, stage: order.next.title,
            branch: record.branch || root.dataset.branch, created: Date.now(), state: "Pendente", action
        };
    }

    function activeOrder(record, order) {
        const current = record.orders.find(row => row.id === order.id && row.next.key === order.next.key);
        if (!current || current.version !== order.version) throw Error("A ordem mudou. Reabra a tela e revise os dados locais.");
        return current;
    }

    async function saveDraft(order, draft) {
        const key = model.key;
        model = await update(key, record => {
            activeOrder(record, order);
            record.drafts[draftKey(order)] = draft;
        });
    }

    async function enqueue(order, draft, nextStatus) {
        const complete = nextStatus === completedState;
        if (complete) validateCompletion(order.next, draft, order.installation);
        model = await update(model.key, record => {
            const current = activeOrder(record, order);
            const existing = record.pending.filter(item => item.id === current.id && item.action.stage === current.next.key && item.state === "Pendente");
            if (existing.some(item => !isProgress(item))) throw Error("Já existe uma conclusão pendente para esta ordem.");
            const version = existing.reduce((number, item) => Math.max(number, item.action.version + 1), current.version);
            const fieldReport = { status: nextStatus, note: draft.note ?? "" };
            if (complete) {
                fieldReport.checklist = draft.checklist;
                fieldReport.photo = draft.photoInfo;
                fieldReport.signer = draft.signatureInfo;
            }
            const action = {
                operationId: crypto.randomUUID(), version, stage: order.next.key,
                values: complete ? draft.values : {}, evidence: complete ? draft.photo : null,
                signature: complete ? draft.signature : null, files: complete ? draft.files : null, fieldReport,
                photoLocation: complete && draft.photo ? draft.photoLocation ?? null : null,
                installationTasks: complete && current.installation ? draft.installationTasks ?? [] : null
            };
            record.drafts[draftKey(order)] = draft;
            record.pending.push(queueItem(record, order, action));
        });
        render();
        await refresh();
    }

    function renderNavigation() {
        const links = Array.from(views, ([target, [label]]) => {
            const link = element("a", label, "button secondary");
            link.href = address(target, selectedOrder);
            if (target === view) link.setAttribute("aria-current", "page");
            return link;
        });
        nav.replaceChildren(...links);
        const [label, description] = views.get(view);
        const title = view ? label : model?.fieldName || document.querySelector("[data-field-heading]").textContent;
        document.querySelector("[data-field-heading]").textContent = title;
        document.querySelector("[data-field-description]").textContent = description;
        if (model?.displayName) document.querySelector("[data-field-product]").textContent = model.displayName;
        if (root.hasAttribute("data-offline-shell")) {
            document.title = title + " | Tonni";
            for (const [property, color] of [["--blue", model?.ink], ["--segment-color", model?.color], ["--orange", model?.accent]])
                if (/^#[a-f\d]{6}$/i.test(color ?? "")) document.body.style.setProperty(property, color);
        }
        root.querySelector("[data-field-subtitle]").textContent = view === "sincronizacao" ? "Operações no dispositivo" : "Ordens da filial";
    }

    function renderForms() {
        const pending = model?.pending ?? [];
        const available = (model?.orders ?? []).filter(order => !pending.some(item =>
            item.id === order.id && item.action.stage === order.next.key && item.state === "Pendente" && !isProgress(item)));
        const order = available.find(row => row.id === selectedOrder) ?? (!selectedOrder ? available[0] : null);
        if (view && view !== "sincronizacao" && order) selectedOrder = order.id;
        renderNavigation();
        const pageSize = 20;
        const totalPages = Math.max(1, Math.ceil(available.length / pageSize));
        fieldPage = Math.min(fieldPage, totalPages - 1);
        const displayed = view ? (order ? [order] : []) : available.slice(fieldPage * pageSize, (fieldPage + 1) * pageSize);
        const formKey = JSON.stringify([model?.key, view, selectedOrder, fieldPage, totalPages,
            ...displayed.map(row => [row.id, row.version, row.fieldStatus])]);
        if (visibleFormKey === formKey) return;
        visibleFormKey = formKey;
        orderList.replaceChildren();
        if (view === "sincronizacao") return;
        if (!model) {
            orderList.append(element("p", "Abra o modo de campo com conexão para preparar as tarefas."));
            return;
        }
        if (view && available.length) {
            const wrapper = element("div", "", "field-order-selector");
            const label = element("label", "Ordem atribuída");
            const choose = element("select");
            const placeholder = element("option", "Selecione uma ordem");
            placeholder.value = "";
            choose.append(placeholder);
            for (const row of available) {
                const option = element("option", heading(row));
                option.value = row.id;
                choose.append(option);
            }
            choose.value = order?.id ?? "";
            choose.onchange = () => { if (choose.value) location.assign(address(view, choose.value)); };
            label.append(choose);
            wrapper.append(label);
            orderList.append(wrapper);
        }
        if (!displayed.length) {
            const text = view && selectedOrder ? "A ordem selecionada está pendente de envio ou indisponível neste contexto."
                : "Nenhuma etapa de campo disponível neste contexto.";
            orderList.append(element("p", text, "empty-state"));
        }
        for (const row of displayed) {
            const draft = model.drafts?.[draftKey(row)] ?? {};
            const form = fieldForm(row, draft, view, { save: data => saveDraft(row, data), send: (data, next) => enqueue(row, data, next) });
            if (!view) {
                const link = element("a", "Abrir checklist da ordem", "button secondary");
                link.href = address("checklist", row.id);
                form.append(link);
            }
            orderList.append(form);
        }
        if (!view && totalPages > 1) renderFieldPages(totalPages);
    }

    function renderFieldPages(totalPages) {
        const pagination = element("nav", "", "pagination");
        pagination.setAttribute("aria-label", "Páginas de ordens de campo");
        const summary = element("span", "Página " + (fieldPage + 1) + " de " + totalPages);
        summary.dataset.fieldPage = "";
        summary.tabIndex = -1;

        function button(label, change, disabled) {
            const control = element("button", label, "button secondary");
            control.type = "button";
            control.disabled = disabled;
            control.onclick = () => {
                fieldPage += change;
                renderForms();
                orderList.querySelector("[data-field-page]")?.focus();
            };
            return control;
        }

        pagination.append(button("Anterior", -1, fieldPage === 0), summary,
            button("Próxima", 1, fieldPage === totalPages - 1));
        orderList.append(pagination);
    }

    function queueControls(parent) {
        const controls = element("div", "", "filters");
        const label = element("label", "Situação");
        const select = element("select");
        const all = element("option", "Todas");
        all.value = "";
        select.append(all, ...[...new Set((model?.pending ?? []).map(item => item.state))].map(state => element("option", state)));
        select.value = filter;
        select.onchange = () => { filter = select.value; renderQueue(); pendingList.querySelector("select")?.focus(); };
        label.append(select);
        const sync = element("button", "Sincronizar agora", "button secondary");
        sync.type = "button";
        sync.disabled = active || lifetime.signal.aborted || !navigator.onLine;
        sync.onclick = refresh;
        controls.append(label, sync);
        parent.append(controls);
    }

    function renderQueue() {
        pendingList.replaceChildren();
        if (view && view !== "sincronizacao") return;
        if (view) queueControls(pendingList);
        const rows = (model?.pending ?? []).filter(item => !view || !filter || filter === item.state);
        if (!rows.length) {
            if (view) pendingList.append(element("p", "Nenhuma operação neste recorte.", "empty-state"));
            return;
        }
        const list = element("ul", "", "status-list");
        for (const item of rows) {
            const line = element("li", "", "field-queue-entry");
            line.append(element("strong", item.number ? item.number + " · " + item.title : item.title), element("span", item.state, "pill"));
            const details = [...(item.id ? [item.stage, item.branch || model.branch || root.dataset.branch] : []),
                item.created ? dateTime.format(item.created) : null].filter(Boolean);
            if (details.length) line.append(element("small", details.join(" · ")));
            if (item.message) line.append(element("p", item.message));
            const actions = element("div", "", "row-actions");
            if (item.state === fieldConflictState && model.orders.some(order => order.id === item.id && order.next.key === item.action.stage)) {
                const review = element("a", "Revisar na ordem", "button secondary");
                review.href = address("checklist", item.id);
                actions.append(review);
            }
            if (item.state !== "Pendente") {
                const dismiss = element("button", "Limpar da fila", "button secondary");
                dismiss.type = "button";
                dismiss.onclick = async () => {
                    const operation = item.action.operationId;
                    model = await update(model.key, record => { record.pending = record.pending.filter(row => row.action.operationId !== operation); });
                    render();
                };
                actions.append(dismiss);
            }
            if (actions.children.length) line.append(actions);
            list.append(line);
        }
        if (!view) pendingList.append(element("h3", "Fila de sincronização"));
        pendingList.append(list);
    }

    function render() { renderForms(); renderQueue(); }

    async function saveOutcome(key, item, state, message, outcome) {
        model = await update(key, record => {
            const current = record.pending.find(row => row.action.operationId === item.action.operationId && row.state === "Pendente");
            if (!current) return;
            if (isRestrictedFieldState(state)) {
                restrictFieldOrders(record, state, item.id);
                return;
            }
            if (state === fieldConflictState) {
                markFieldConflict(record, current, message);
                return;
            }
            current.state = state;
            current.message = message;
            const address = orderDraftKey(item.id, item.action.stage);
            current.action = { operationId: item.action.operationId, stage: item.action.stage, version: item.action.version,
                fieldReport: { status: item.action.fieldReport?.status } };
            if (outcome && !outcome.held) {
                delete record.drafts[address];
                record.orders = record.orders.filter(order => order.id !== item.id || order.next.key !== item.action.stage);
            } else if (outcome && outcome.held) {
                for (const order of record.orders.filter(order => order.id === item.id && order.next.key === item.action.stage)) {
                    order.version = Math.max(order.version, outcome.version);
                    if (isProgress(item)) order.fieldStatus = outcome.fieldStatus || item.action.fieldReport.status;
                    if (record.drafts[address]) record.drafts[address].version = order.version;
                }
            }
        });
    }

    const sameScope = (unit, record) => unit?.companyId === record.companyId && unit?.branchId === record.branchId;
    const sameUser = (session, record) => session.userId === record.key.split("/")[1];
    const canOperateIn = (session, record) => session.units.some(unit =>
        unit.active && sameScope(unit, record) && unit.permissions.includes("operacao"));

    function contextChanged() {
        model = null;
        status.textContent = "O contexto mudou. Reabra o modo de campo na filial atual.";
    }

    async function leavePreviousContext(session) {
        if (model && session && sameUser(session, model) && !canOperateIn(session, model))
            await update(model.key, record => restrictFieldOrders(record, "Acesso revogado"));
        contextChanged();
    }

    function cancelRetry() {
        clearTimeout(retryTimer);
        retryTimer = null;
    }

    function scheduleRetry() {
        if (retryTimer !== null || !sessionActive() || !navigator.onLine) return;
        retryTimer = setTimeout(() => {
            retryTimer = null;
            void refresh();
        }, retryDelay);
        retryDelay = Math.min(retryDelay * 2, 30000);
    }

    const isTemporary = response => response.status === 408 || response.status === 429 || response.status >= 500;

    function requestField(path, options = {}) {
        const timeout = options.method === "POST" ? 90_000 : 30_000;
        const signal = AbortSignal.any([lifetime.signal, AbortSignal.timeout(timeout)]);
        return fetch(api + path, { ...options, signal });
    }

    async function currentSession() {
        const response = await requestField("/contexto", { cache: "no-store" });
        if (isTemporary(response)) throw new Error("Serviço indisponível");
        return response.ok ? response.json() : null;
    }

    async function handleFieldReadError(response) {
        if (isTemporary(response)) throw new Error("Serviço indisponível");
        if (response.status !== 403 || !model) {
            if ([401, 403, 404].includes(response.status)) model = null;
            status.textContent = "Acesse a sessão da filial para sincronizar";
            return;
        }

        const session = await currentSession();
        if (!sessionActive()) return;
        if (!session) {
            model = null;
            status.textContent = "Acesse a sessão da filial para sincronizar";
            return;
        }
        if (!sameUser(session, model) || (!sameScope(session.current, model) && canOperateIn(session, model))) {
            contextChanged();
            return;
        }
        model = await update(model.key, record => restrictFieldOrders(record, "Acesso revogado"));
        status.textContent = "Acesso revogado neste contexto";
    }

    async function loadFieldOrders(expectedKey) {
        let current, after = 0;
        const orders = [];
        do {
            const response = await requestField("/campo/fila?depois=" + after, { cache: "no-store" });
            if (!sessionActive()) return null;
            if (!response.ok) {
                await handleFieldReadError(response);
                return null;
            }

            const page = await response.json();
            const key = expectedKey ?? current?.key;
            if (key && key !== page.key) {
                const session = model ? await currentSession() : null;
                if (sessionActive()) await leavePreviousContext(session);
                return null;
            }
            current ??= page;
            orders.push(...page.orders);
            const next = page.proximo ?? null;
            if (next !== null && (!Number.isInteger(next) || next <= after)) throw new Error("Continuação da fila inválida.");
            after = next;
        } while (after !== null && sessionActive());

        // O servidor percorre códigos estáveis. A tela prioriza o prazo sem perder ordens quando ele muda.
        current.orders = orders.sort((left, right) => new Date(left.due) - new Date(right.due));
        return current;
    }

    async function refreshCore() {
        const current = await loadFieldOrders(root.dataset.context ?? model?.key);
        if (!current || !sessionActive()) return;
        model = await update(current.key, (stored, store) => {
            stored.orders = current.orders;
            stored.fieldName = current.fieldName;
            stored.displayName = current.displayName;
            stored.branch = current.branch;
            stored.ink = current.ink;
            stored.color = current.color;
            stored.accent = current.accent;
            const activeKeys = new Set(current.orders.map(draftKey));
            for (const key of Object.keys(stored.drafts)) {
                if (!activeKeys.has(key) && !stored.pending.some(item => item.state === "Pendente" && orderDraftKey(item.id, item.action.stage) === key))
                    delete stored.drafts[key];
            }
            store.put(current.key, "context");
        }, current);
        const pending = model.pending.filter(entry => entry.state === "Pendente");
        if (pending.length) {
            const context = await currentSession();
            if (!sessionActive()) return;
            if (!context) { status.textContent = "Entre novamente para sincronizar."; return; }
            if (!sameUser(context, model) || !sameScope(context.current, model)) {
                await leavePreviousContext(context);
                return;
            }
            const blockedOrders = new Set();
            let retry = false;
            for (const item of pending) {
                if (!sessionActive()) return;
                if (!navigator.onLine) {
                    status.textContent = "Sem conexão";
                    return;
                }
                if (blockedOrders.has(item.id) ||
                    !model.pending.some(row => row.state === "Pendente" && row.action.operationId === item.action.operationId)) continue;

                let response, outcome;
                try {
                    response = await requestField("/campo/" + item.id + "/sincronizar", {
                        method: "POST", headers: { "Content-Type": "application/json", "X-Tonni-CSRF": context.csrf,
                            "X-Tonni-Empresa": model.companyId, "X-Tonni-Filial": model.branchId }, body: JSON.stringify(item.action)
                    });
                    if (response.ok) outcome = await response.json();
                } catch (error) {
                    if (!sessionActive() || !navigator.onLine) throw error;
                    blockedOrders.add(item.id);
                    retry = true;
                    continue;
                }
                if (!sessionActive()) return;

                if (response.ok) {
                    const state = outcome.awaitingApproval ? "Aguardando aprovação" : outcome.held && !isProgress(item) ? "Permaneceu na etapa" : "Sincronizada";
                    await saveOutcome(current.key, item, state, isProgress(item) ? item.action.fieldReport.status : "", outcome);
                } else if ([400, 403, 404, 409, 422].includes(response.status)) {
                    const problem = await response.json().catch(() => ({}));
                    const state = response.status === 403 ? "Acesso revogado" : response.status === 404 ? "Ordem indisponível" : fieldConflictState;
                    await saveOutcome(current.key, item, state, problem.detail ?? problem.title, null);
                } else if (response.status === 401) {
                    model = null;
                    status.textContent = "Entre novamente para sincronizar.";
                    return;
                } else {
                    blockedOrders.add(item.id);
                    retry ||= isTemporary(response);
                }
            }

            if (blockedOrders.size) {
                status.textContent = "Serviço indisponível. O envio continua pendente.";
                if (retry) scheduleRetry();
                return;
            }
        }
        retryDelay = 2000;
        status.textContent = "Conectado";
    }

    async function refresh() {
        if (active || !sessionActive()) return;
        cancelRetry();
        if (!navigator.onLine) { status.textContent = "Sem conexão"; renderQueue(); return; }
        active = true;
        status.textContent = "Sincronizando";
        try {
            if (navigator.locks) await navigator.locks.request(dbName + "-sincronizacao", { signal: lifetime.signal }, refreshCore);
            else await refreshCore();
        } catch {
            if (sessionActive()) {
                const pending = model?.pending.some(item => item.state === "Pendente");
                status.textContent = navigator.onLine
                    ? (pending ? "Serviço indisponível. O envio continua pendente." : "Serviço indisponível")
                    : "Sem conexão";
                scheduleRetry();
            }
        } finally { active = false; render(); }
    }

    window.addEventListener("tonni-campo-encerrar", event => {
        if (event.detail === slug) endSession();
    });
    window.addEventListener("storage", event => {
        if (event.key === logoutMarker || event.key === null) sessionActive();
    });
    if (!sessionActive()) return;
    if ("serviceWorker" in navigator) navigator.serviceWorker.register(prefix + "/service-worker.js", { scope: prefix + "/" }).catch(() => {});
    try {
        await prepareStorage();
        const current = root.dataset.context ?? (root.hasAttribute("data-offline-shell") ? await read("context") : null);
        model = current ? await read(current) : null;
        if (model?.pending?.some(isOldRestrictedReceipt))
            model = await update(current, redactOldFieldReceipts);
        if (!navigator.onLine) render();
        await refresh();
    } catch {
        if (sessionActive()) status.textContent = "Armazenamento local indisponível";
    }
    window.addEventListener("online", refresh);
    window.addEventListener("offline", () => {
        if (!sessionActive()) return;
        cancelRetry();
        status.textContent = "Sem conexão";
        renderQueue();
    });
    window.addEventListener("pageshow", refresh);
}
