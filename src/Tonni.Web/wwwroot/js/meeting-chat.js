"use strict";

for (const chat of document.querySelectorAll("[data-meeting-chat]")) {
    const host = chat.dataset.host === "true";
    const list = chat.querySelector("[data-chat-list]");
    const form = chat.querySelector("[data-chat-form]");
    const field = form?.elements.namedItem("text");
    const pause = chat.querySelector("[data-chat-pause]");
    const older = chat.querySelector("[data-chat-older]");
    const leave = chat.querySelector("[data-chat-leave]");
    const status = chat.querySelector("[data-chat-status]");
    const error = chat.querySelector("[data-chat-error]");
    const items = new Map();
    const format = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });
    let cursor = 0, first = Infinity, timer, pending, loading = false, requested = false;
    let closed = !form, stopped = false, paused = false, sending = false;
    const tools = addChatTools(chat, list, field);
    let space=null, generation=0;
    function switchSpace(to){
        if(space===to)return;
        generation++;
        space=to;
        cursor=0;
        first=Infinity;
        items.clear();
        list.replaceChildren();
        if(field)field.value="";
        pending=null;
        older.hidden=true;
        chat.dataset.space=to;
    }
    document.addEventListener("tonni:space",event=>{
        if(stopped || space===event.detail)return;
        switchSpace(event.detail);
        refresh();
    });

    function controls() {
        if (form) {
            form.hidden = closed || stopped;
            field.disabled = stopped || closed || (paused && !host);
            form.querySelector("button").disabled = sending || field.disabled;
        }
        if (pause) {
            pause.hidden = closed || stopped;
            pause.disabled = false;
            pause.textContent = paused ? "Retomar chat" : "Pausar chat";
        }
        if (closed || stopped) list.querySelectorAll("button").forEach(button => button.remove());
        if (stopped) return;
        status.textContent = closed ? "Reunião encerrada. Histórico somente para consulta."
            : paused ? "Chat pausado. Apenas a organização pode enviar mensagens."
            : items.size ? "Mensagens visíveis para todos na sala." : "Ainda não há mensagens.";
    }

    function end() {
        stopped = true;
        if(!host)document.dispatchEvent(new Event("tonni:access-ended"));
        clearTimeout(timer);
        if (field) field.value = "";
        if (leave) leave.hidden = true;
        older.hidden = true;
        error.hidden = true;
        items.clear();
        list.replaceChildren();
        tools.end();
        controls();
        status.textContent = "Acesso ao chat encerrado.";
    }

    function fail(message) {
        if (stopped) return;
        error.textContent = message;
        error.hidden = false;
    }

    async function request(params, values) {
        const url = new URL(chat.dataset.url, location.origin);
        for (const [key, value] of Object.entries(params)) url.searchParams.set(key, value);
        const options = { cache: "no-store", signal: AbortSignal.timeout(15000) };
        if (values) {
            options.method = "POST";
            options.body = new URLSearchParams({ ...values, __RequestVerificationToken: form.elements.__RequestVerificationToken.value });
        }
        const response = await fetch(url, options);
        if (response.redirected || [401, 403, 404, 410].includes(response.status)) end();
        if (!response.ok || stopped) throw new Error("Requisição indisponível.");
        return response.status === 204 ? null : response.json();
    }

    function display(message) {
        const existing = items.get(message.id);
        if (existing && existing.revision >= message.revision) return;
        const row = existing?.row ?? document.createElement("li");
        row.dataset.position = message.position;
        const author = document.createElement("strong");
        author.textContent = message.name;
        const date = document.createElement("time");
        date.dateTime = message.sent;
        date.textContent = format.format(new Date(message.sent));
        const content = document.createElement("p");
        content.textContent = message.text ?? "Mensagem removida pela organização.";
        row.classList.toggle("chat-removed", message.text == null);
        row.replaceChildren(author, " · " + message.role + " · ", date, content);
        if (host && !closed && message.text != null) {
            const button = document.createElement("button");
            button.type = "button";
            button.className = "text-button";
            button.textContent = "Remover";
            button.setAttribute("aria-label", "Remover mensagem de " + message.name);
            button.addEventListener("click", async () => {
                if (!confirm("Remover a mensagem para todos na sala?")) return;
                button.disabled = true;
                try {
                    display(await request({}, { command: "remove", message: message.id }));
                    error.hidden = true;
                } catch {
                    button.disabled = false;
                    fail("Não foi possível remover a mensagem.");
                }
                refresh();
            });
            row.append(button);
        }
        if (!existing) {
            const next = [...list.children].find(item => Number(item.dataset.position) > message.position);
            list.insertBefore(row, next ?? null);
        }
        items.set(message.id, { revision: message.revision, row });
        tools.filter(row);
    }

    async function refresh(previous = false) {
        if (stopped) return;
        if (loading) { requested = true; return; }
        clearTimeout(timer);
        loading = true;
        older.disabled = true;
        const initial = cursor === 0;
        const version=generation;
        let failed = false;
        try {
            const page = await request(previous ? { before: first } : { after: cursor });
            if (stopped) return;
            if(generation!==version){requested=true;return;}
            if(space!==page.space){
                const reset=space!=null;
                switchSpace(page.space);
                if(reset){requested=true;return;}
            }
            closed = page.closed;
            paused = page.paused;
            const height = list.scrollHeight, top = list.scrollTop;
            const atBottom = top + list.clientHeight >= height - 30;
            for (const message of page.messages) {
                display(message);
                cursor = Math.max(cursor, message.revision);
                first = Math.min(first, message.revision);
            }
            if (initial || previous) older.hidden = !page.more;
            else if (page.more) requested = true;
            if (previous) list.scrollTop = top + list.scrollHeight - height;
            else if (atBottom) list.scrollTop = list.scrollHeight;
            controls();
        } catch {
            failed = true;
            if (!stopped) status.textContent = "Conexão interrompida. Tentando atualizar o chat…";
        } finally {
            loading = false;
            older.disabled = false;
            if (!stopped && (requested || !closed || failed)) {
                timer = setTimeout(() => refresh(), requested ? 0 : document.hidden ? 15000 : 3000);
                requested = false;
            }
        }
    }

    form?.addEventListener("submit", async event => {
        event.preventDefault();
        const text = field.value.trim();
        if (sending || field.disabled || !space) return;
        if (!text) { fail("Escreva uma mensagem antes de enviar."); return; }
        if (pending?.text !== text) pending = { command: "send", operation: crypto.randomUUID(), text, space };
        sending = true;
        error.hidden = true;
        controls();
        try {
            const version=generation;
            const sent=await request({},pending);
            if(generation!==version)return;
            display(sent);
            if (field.value.trim() === text) field.value = "";
            pending = null;
            list.scrollTop = list.scrollHeight;
        } catch { fail("Mensagem não enviada. Confira a situação da sala e tente novamente."); }
        finally {
            sending = false;
            controls();
            refresh();
        }
    });
    field?.addEventListener("keydown", event => {
        if (event.key !== "Enter" || event.shiftKey || event.isComposing) return;
        event.preventDefault();
        form.requestSubmit();
    });
    pause?.addEventListener("click", async () => {
        pause.disabled = true;
        try {
            paused = (await request({}, { command: paused ? "resume" : "pause" })).paused;
            error.hidden = true;
        } catch { fail("Não foi possível atualizar o chat."); }
        finally { controls(); refresh(); }
    });
    async function disconnect() {
        if (stopped || host) return;
        try { await request({}, { command: "leave" }); }
        catch { if (!stopped) { fail("Não foi possível sair. Tente novamente."); return; } }
        end();
    }
    leave?.addEventListener("click", disconnect);
    document.addEventListener("tonni:leave-meeting", disconnect);
    document.addEventListener("visibilitychange", () => { if (!document.hidden && !closed) refresh(); });
    older.addEventListener("click", () => refresh(true));
    document.addEventListener("tonni:access-ended",()=>{if(!stopped && !host)end();});
    refresh();
}

function addChatTools(chat, list, field) {
    const header = chat.querySelector(".chat-header");
    const actions = document.createElement("div");
    actions.className = "chat-tools";
    header.after(actions);
    function button(container, label, key) {
        const control = document.createElement("button");
        control.type = "button";
        control.className = "button secondary";
        control.textContent = label;
        control.dataset.chatTool = key;
        container.append(control);
        return control;
    }
    const search = document.createElement("input");
    search.type = "search";
    search.maxLength = 254;
    search.placeholder = "Buscar nas mensagens carregadas";
    search.setAttribute("aria-label", search.placeholder);
    actions.append(search);
    const normalize = text => text.normalize("NFD").replace(/\p{M}/gu, "").toLocaleLowerCase("pt-BR");
    function filter(row) {
        const author = row.querySelector("strong").textContent;
        const message = row.querySelector("p").textContent;
        row.hidden = !normalize(author + " " + message).includes(normalize(search.value.trim()));
    }
    search.addEventListener("input", () => Array.from(list.children).forEach(filter));

    const restorePoint = document.createComment("chat");
    const modal = document.createElement("dialog");
    modal.className = "chat-dialog";
    modal.setAttribute("aria-labelledby", "chat-title");
    chat.before(restorePoint);
    document.body.append(modal);
    const enlarge = button(actions, "Ampliar", "enlarge");
    const collapse = button(header, "Recolher", "collapse");
    collapse.setAttribute("aria-expanded", "true");
    function restore() {
        if (!modal.open) return;
        modal.close();
        restorePoint.after(chat);
        enlarge.textContent = "Ampliar";
        enlarge.focus();
    }
    modal.addEventListener("cancel", event => { event.preventDefault(); restore(); });
    enlarge.addEventListener("click", () => {
        if (modal.open) return restore();
        modal.append(chat);
        modal.showModal();
        enlarge.textContent = "Restaurar";
        enlarge.focus();
    });
    collapse.addEventListener("click", () => {
        restore();
        const collapsed = chat.classList.toggle("chat-collapsed");
        collapse.textContent = collapsed ? "Mostrar chat" : "Recolher";
        collapse.setAttribute("aria-expanded", String(!collapsed));
        collapse.focus();
    });

    if (field) {
        const composer = document.createElement("div");
        composer.className = "chat-tools";
        field.closest("form").append(composer);
        const emoji = document.createElement("select");
        emoji.setAttribute("aria-label", "Inserir emoji");
        emoji.add(new Option("Inserir emoji", ""));
        for (const symbol of ["👍", "👏", "🙂", "🙋", "✅", "❤️"]) emoji.add(new Option(symbol, symbol));
        emoji.addEventListener("change", () => {
            if (!field.disabled && field.value.length - (field.selectionEnd - field.selectionStart) + emoji.value.length <= field.maxLength)
                field.setRangeText(emoji.value, field.selectionStart, field.selectionEnd, "end");
            emoji.value = "";
            field.focus();
        });
        composer.append(emoji);
        button(composer, "Limpar texto", "clear").addEventListener("click", () => {
            field.value = "";
            field.focus();
        });
    }
    return { filter, end() {
        restore();
        chat.classList.remove("chat-collapsed");
        actions.remove();
        collapse.remove();
        modal.remove();
        restorePoint.remove();
    } };
}
