"use strict";

for (const picker of document.querySelectorAll("[data-wave-picker]")) {
    const limit = 50;
    const selected = new Map(JSON.parse(picker.dataset.selected).map(order => [order.id, order]));
    const visible = new Map();
    const candidates = picker.querySelector("[data-wave-candidates]");
    const selection = picker.querySelector("[data-wave-selected]");
    const values = picker.querySelector("[data-wave-values]");
    const all = picker.querySelector("[data-wave-all]");
    const search = picker.querySelector("[data-wave-search]");
    const more = picker.querySelector("[data-wave-more]");
    const status = picker.querySelector("[data-wave-status]");
    let page = 1;
    let term = "";
    let request = 0;

    function showSelection(message = "") {
        values.replaceChildren();
        selection.replaceChildren();
        for (const [index, order] of [...selected.values()].entries()) {
            const input = document.createElement("input");
            input.type = "hidden";
            input.name = `g.pedidosOnda.${index}.pedido`;
            input.value = order.id;
            values.append(input);

            const item = document.createElement("li");
            const remove = document.createElement("button");
            remove.type = "button";
            remove.className = "button secondary";
            remove.textContent = "Remover";
            remove.setAttribute("aria-label", "Remover " + order.name);
            remove.addEventListener("click", () => {
                selected.delete(order.id);
                showSelection();
                (visible.get(order.id)?.checkbox ?? search).focus();
            });
            item.append(order.name + " ", remove);
            selection.append(item);
        }
        const checked = [...visible.keys()].filter(id => selected.has(id)).length;
        all.checked = visible.size > 0 && checked === visible.size;
        all.indeterminate = checked > 0 && !all.checked;
        all.disabled = visible.size === 0 || (selected.size >= limit && checked === 0);
        for (const { order, checkbox } of visible.values()) {
            checkbox.checked = selected.has(order.id);
            checkbox.disabled = selected.size >= limit && !checkbox.checked;
        }
        const limitNotice = selected.size === limit ? " Remova um pedido para incluir outro." : "";
        status.textContent = message || `${selected.size} de ${limit} pedidos selecionados.` + limitNotice;
    }

    function addCandidate(order) {
        if (visible.has(order.id)) return;
        const row = candidates.insertRow();
        const checkbox = document.createElement("input");
        checkbox.type = "checkbox";
        checkbox.setAttribute("aria-label", "Selecionar " + order.name);
        checkbox.addEventListener("change", () => {
            if (checkbox.checked && selected.size < limit) selected.set(order.id, order);
            if (!checkbox.checked) selected.delete(order.id);
            showSelection();
        });
        row.insertCell().append(checkbox);
        const date = order.date.replace(/^(\d{4})-(\d{2})-(\d{2})$/, "$3/$2/$1");
        for (const value of [order.name, order.depositor, date, `${order.product} · ${order.lot}`, order.location, order.quantity]) {
            row.insertCell().textContent = value;
        }
        visible.set(order.id, { order, checkbox });
    }

    async function load(nextPage) {
        const current = ++request;
        if (nextPage === 1) {
            visible.clear();
            candidates.replaceChildren();
            more.hidden = true;
            all.disabled = true;
        }
        more.disabled = true;
        status.textContent = "Buscando pedidos…";
        const url = new URL(picker.dataset.candidates, location.origin);
        url.search = new URLSearchParams({ handler: "WaveOrders", search: term, page: nextPage });
        try {
            const response = await fetch(url, { headers: { Accept: "application/json" } });
            if (!response.ok) throw new Error("Pedidos indisponíveis");
            const result = await response.json();
            if (current !== request) return;
            result.rows.forEach(addCandidate);
            page = nextPage;
            more.hidden = !result.hasMore;
            showSelection(visible.size === 0 ? "Nenhum pedido disponível para esta busca." : "");
        } catch {
            if (current === request) showSelection("Não foi possível buscar os pedidos. Tente novamente.");
        } finally {
            if (current === request) more.disabled = false;
        }
    }

    function find() {
        term = search.value.trim();
        load(1);
    }

    picker.querySelector("[data-wave-find]").addEventListener("click", find);
    search.addEventListener("keydown", event => {
        if (event.key !== "Enter") return;
        event.preventDefault();
        find();
    });
    more.addEventListener("click", () => load(page + 1));
    all.addEventListener("change", () => {
        const clearVisible = !all.checked || selected.size >= limit;
        for (const { order } of visible.values()) {
            if (clearVisible) selected.delete(order.id);
            else if (selected.size < limit) selected.set(order.id, order);
        }
        showSelection();
    });
    picker.closest("form").addEventListener("submit", event => {
        if (selected.size > 0) return;
        event.preventDefault();
        showSelection("Selecione ao menos um pedido para salvar a onda.");
        search.focus();
    });
    showSelection();
    load(1);
}
