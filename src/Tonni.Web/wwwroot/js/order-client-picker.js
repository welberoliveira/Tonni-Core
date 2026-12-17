"use strict";

const clientPicker = document.querySelector("[data-order-client-picker]");
const clientSearch = document.querySelector("[data-open-order-client-picker]");
if (clientPicker && clientSearch) {
    const order = clientSearch.form;
    const customer = order.elements.namedItem("client");
    const token = order.elements.namedItem("__RequestVerificationToken");
    const formCompany = order.elements.namedItem("formCompany").value;
    const formBranch = order.elements.namedItem("formBranch").value;
    const search = clientPicker.querySelector("[data-client-search]");
    const results = clientPicker.querySelector("[data-client-results]");
    const body = results.querySelector("tbody");
    const status = clientPicker.querySelector("[data-client-search-status]");
    const indicator = clientPicker.querySelector("[data-client-page]");
    const previous = clientPicker.querySelector("[data-client-previous]");
    const next = clientPicker.querySelector("[data-client-next]");
    const showsDocuments = clientPicker.dataset.clientDocuments === "true";
    const showsCities = clientPicker.dataset.clientCities === "true";
    let request;
    let query = "";
    let page = 1;

    function documentLabel(number) {
        if (!number) return "—";
        if (number.length === 11) return number.replace(/^(\d{3})(\d{3})(\d{3})(\d{2})$/, "$1.$2.$3-$4");
        if (number.length === 14) return number.replace(/^(\d{2})(\d{3})(\d{3})(\d{4})(\d{2})$/, "$1.$2.$3/$4-$5");
        return number;
    }

    function selectClient(client) {
        if (![...customer.options].some(option => option.value === client.localId))
            customer.add(new Option(client.name, client.localId));
        if (customer.value !== client.localId) {
            customer.value = client.localId;
            customer.dispatchEvent(new Event("change", { bubbles: true }));
        }
        clientPicker.close();
    }

    function makeRow(client) {
        const row = document.createElement("tr");
        const name = document.createElement("th");
        name.scope = "row";
        name.textContent = client.name;
        if (client.tradeName && client.tradeName !== client.name) {
            const tradeName = document.createElement("small");
            tradeName.textContent = client.tradeName;
            name.append(tradeName);
        }
        row.append(name);
        if (showsDocuments) row.insertCell().textContent = documentLabel(client.document);
        if (showsCities)
            row.insertCell().textContent = client.cities.map(city => city.state ? `${city.city}/${city.state}` : city.city).join(" · ") || "—";
        const choose = document.createElement("button");
        choose.type = "button";
        choose.className = "button secondary";
        choose.textContent = "Selecionar";
        choose.setAttribute("aria-label", `Selecionar ${client.name}`);
        choose.addEventListener("click", () => selectClient(client));
        row.insertCell().append(choose);
        return row;
    }

    async function loadClients(targetPage) {
        request?.abort();
        const current = new AbortController();
        request = current;
        next.disabled = previous.disabled = true;
        status.textContent = "Buscando clientes…";
        results.hidden = true;
        body.replaceChildren();
        try {
            const response = await fetch(clientPicker.dataset.orderClientPicker, {
                method: "POST",
                headers: { "Content-Type": "application/json", "X-Tonni-CSRF": token.value },
                body: JSON.stringify({ q: query, page: targetPage, formCompany, formBranch }),
                signal: current.signal
            });
            if (response.status === 409) {
                const problem = await response.json();
                if (!current.signal.aborted) status.textContent = problem.title;
                return;
            }
            if (!response.ok) throw new Error("Busca indisponível.");
            const data = await response.json();
            if (current.signal.aborted) return;
            page = data.page;
            indicator.textContent = `Página ${page}`;
            body.replaceChildren(...data.rows.map(makeRow));
            results.hidden = data.rows.length === 0;
            status.textContent = data.rows.length === 0 ? "Nenhum cliente encontrado."
                : data.rows.length === 1 ? "1 cliente nesta página." : `${data.rows.length} clientes nesta página.`;
            previous.disabled = page <= 1;
            next.disabled = !data.hasNext;
        } catch {
            if (!current.signal.aborted) {
                status.textContent = "Não foi possível buscar clientes. Tente novamente.";
                previous.disabled = targetPage <= 1;
                page = targetPage;
                indicator.textContent = `Página ${page}`;
            }
        } finally {
            if (request === current) request = null;
        }
    }

    clientSearch.addEventListener("click", () => {
        clientPicker.showModal();
        query = search.value.trim();
        void loadClients(1);
    });
    clientPicker.querySelector("form").addEventListener("submit", event => {
        event.preventDefault();
        query = search.value.trim();
        void loadClients(1);
    });
    previous.addEventListener("click", () => loadClients(page - 1));
    next.addEventListener("click", () => loadClients(page + 1));
    clientPicker.addEventListener("close", () => {
        request?.abort();
        results.hidden = true;
        body.replaceChildren();
    });
    clientSearch.hidden = false;
}
