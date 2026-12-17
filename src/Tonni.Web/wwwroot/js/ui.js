"use strict";
document.querySelectorAll("[data-pest-expense-commission]").forEach(form => {
    const type = form.elements.namedItem("Type");
    const supplier = form.elements.namedItem("Supplier");
    const refresh = () => { supplier.disabled = type.value === form.dataset.pestExpenseCommission; };
    type.addEventListener("change", refresh);
    refresh();
});
document.querySelectorAll("[data-fiscal-service]").forEach(fields => {
    const kind = fields.closest("form")?.querySelector("[data-fiscal-kind]");
    if (!kind) return;
    const refresh = () => { fields.hidden = fields.disabled = kind.value !== fields.dataset.fiscalService; };
    kind.addEventListener("change", refresh);
    refresh();
});
document.addEventListener("click", event => {
    const trigger = event.target.closest("[data-dialog]");
    if (trigger) document.getElementById(trigger.dataset.dialog)?.showModal();
    const close = event.target.closest("[data-close]");
    if (close) close.closest("dialog")?.close();
    const toggle = event.target.closest("[data-menu]");
    if (toggle) {
        const open = document.body.classList.toggle("menu-open");
        toggle.setAttribute("aria-expanded", open);
    }
});
document.querySelectorAll("[data-security-person-type]").forEach(group => {
    const label = group.closest("form")?.querySelector("[data-client-document-label]");
    if (!label) return;
    const refresh = () => {
        const selected = group.querySelector("input:checked");
        if (selected) label.textContent = selected.dataset.documentLabel;
    };
    group.addEventListener("change", refresh);
    refresh();
});
document.querySelectorAll("[data-climate-person-type]").forEach(select => {
    const label = select.closest("form")?.querySelector("[data-client-document-label]");
    if (!label) return;
    const refresh = () => { label.textContent = select.selectedOptions[0].dataset.documentLabel; };
    select.addEventListener("change", refresh);
    refresh();
});
document.querySelectorAll("[data-climate-alarm-order]").forEach(group => {
    const mode = group.querySelector("[data-alarm-order-mode]");
    const responsible = group.querySelector("[data-alarm-order-assignee]");
    if (!mode || !responsible) return;
    const refresh = () => {
        responsible.required = mode.value === "sim";
        responsible.disabled = !responsible.required;
    };
    mode.addEventListener("change", refresh);
    refresh();
});
document.querySelectorAll("[data-alarm-scenario-form]").forEach(form => {
    const scenario = form.querySelector("[data-alarm-scenario]");
    const timing = form.querySelector("[data-alarm-timing]");
    const variation = form.querySelector("[data-alarm-variation-label]");
    const refresh = () => {
        const selected = scenario.selectedOptions[0];
        timing.textContent = selected.dataset.timing;
        variation.textContent = selected.dataset.variation;
        for (const field of form.querySelectorAll("[data-alarm-scenario-field]")) {
            field.hidden = !field.dataset.alarmScenarioField.split(" ").includes(scenario.value);
            const input = field.querySelector("input");
            if (input) { input.disabled = field.hidden; input.required = !field.hidden; }
        }
    };
    scenario.addEventListener("change", refresh);
    refresh();
});
document.querySelectorAll("[data-security-sites]").forEach(form => {
    const site = form.querySelector("[data-site]");
    const system = form.querySelector("[data-system]");
    const asset = form.querySelector("[data-asset]");
    const customer = form.querySelector("[data-client-filter]");
    const address = form.querySelector("[data-security-site-address]");
    const directory = form.hasAttribute("data-security-directory");
    if (!site) return;
    function filterAssets() {
        if (!asset) return;
        for (const option of asset.options) {
            const matchesSite = !site.value || option.dataset.unit === site.value;
            const matchesSystem = system?.value ? option.dataset.system === system.value : asset.hasAttribute("data-assets-all");
            option.hidden = option.disabled = Boolean(option.value && !(matchesSite && matchesSystem));
        }
        if (asset.selectedOptions[0]?.disabled) asset.value = "";
    }
    function filterSystems() {
        if (address) address.textContent = site.selectedOptions[0]?.dataset.address || "Selecione uma unidade";
        if (system instanceof HTMLSelectElement) {
            const allowedSites = directory && !site.value
                ? new Set([...site.options].filter(option => !option.disabled).map(option => option.value))
                : new Set([site.value]);
            for (const option of system.options) {
                option.hidden = option.disabled = Boolean(option.value && !allowedSites.has(option.dataset.unit));
                if (system.multiple && option.disabled) option.selected = false;
            }
            if (!system.multiple && system.selectedOptions[0]?.disabled) system.value = "";
        }
        filterAssets();
    }
    function filterSites() {
        if (customer && site instanceof HTMLSelectElement) {
            for (const option of site.options) {
                option.hidden = option.disabled = Boolean(option.value && (!directory || customer.value) && option.dataset.customer !== customer.value);
            }
            if (site.selectedOptions[0]?.disabled) site.value = "";
        }
        filterSystems();
    }
    site.addEventListener("change", filterSystems);
    system?.addEventListener("change", filterAssets);
    customer?.addEventListener("change", filterSites);
    filterSites();
});
document.querySelectorAll("[data-security-charge]").forEach(form => {
    const source = form.querySelector("[data-charge-source]");
    const client = form.querySelector("[data-charge-client]");
    const site = form.querySelector("[data-charge-site]");
    if (!source || !client || !site) return;

    let previous = {};
    function showSource(useSuggestions) {
        const data = source.selectedOptions[0]?.dataset || {};
        client.value = data.client || "";
        for (const option of site.options) {
            option.hidden = option.disabled = Boolean(option.value && (option.dataset.clientId !== data.clientId
                || data.site && option.value !== data.site));
        }
        if (data.site && Array.from(site.options).some(option => option.value === data.site)) site.value = data.site;
        else if (site.selectedOptions[0]?.disabled) site.value = "";
        if (useSuggestions) {
            for (const [field, key] of [["Description", "description"], ["Reference", "code"], ["Amount", "amount"]]) {
                const input = form.elements.namedItem(field);
                if (input && (!input.value || input.value === previous[key])) input.value = data[key] || "";
            }
        }
        previous = data;
    }
    source.addEventListener("change", () => showSource(true));
    showSource(false);
});
document.querySelectorAll("[data-approval-form]").forEach(form => {
    const stage = form.querySelector("[data-approval-stage]");
    const field = form.querySelector("[data-approval-field]");
    function filterFields() {
        const previous = field.value;
        for (const group of field.querySelectorAll("[data-approval-group]")) group.disabled = group.hidden = group.dataset.approvalGroup !== stage.value;
        const option = Array.from(field.options).find(item => item.value === previous && !item.parentElement.disabled);
        if (option) option.selected = true;
        else field.value = "";
    }
    stage.addEventListener("change", filterFields);
    filterFields();
});
document.querySelectorAll("select[data-order-equipment]").forEach(equipment => {
    const client = equipment.form.elements.namedItem("client");
    if (!client) return;
    const options = equipment.querySelectorAll("option[data-client]");
    const update = () => {
        for (const option of options) {
            const available = option.dataset.client === client.value;
            option.hidden = option.disabled = !available;
            if (!available) option.selected = false;
        }
        if (equipment.selectedIndex < 0) equipment.selectedIndex = 0;
    };
    client.addEventListener("change", update);
    update();
});

document.querySelectorAll("select[data-selected-branch]").forEach(field => {
    const branch = field.form.querySelector("[data-branch]");
    if (!branch) return;
    branch.addEventListener("change", () => {
        field.value = "";
        field.disabled = branch.value !== field.dataset.selectedBranch;
    });
});
const menuSearch = document.querySelector("[data-search-menu]");
if (menuSearch) {
    const list = document.querySelector("[data-search-results]");
    function render() {
        const query = menuSearch.value.trim().toLocaleLowerCase("pt-BR");
        list.replaceChildren(...Array.from(document.querySelectorAll(".sidebar nav:not([data-pinned-screens]) a"))
            .filter(item => item.textContent.toLocaleLowerCase("pt-BR").includes(query)).map(item => item.cloneNode(true)));
    }
    render();
    menuSearch.addEventListener("input", render);
    document.addEventListener("keydown", event => {
        if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
            event.preventDefault();
            if (!menuSearch.closest("dialog").open) menuSearch.closest("dialog").showModal();
            menuSearch.focus();
        }
    });
}
document.querySelectorAll("[data-file-picker]").forEach(picker => {
    const input = picker.querySelector("input");
    const output = picker.querySelector("[data-file-list]");
    function draw() {
        output.replaceChildren();
        Array.from(input.files).forEach((file, index) => {
            const row = document.createElement("div");
            const remove = document.createElement("button");
            remove.type = "button";
            remove.className = "text-button";
            remove.textContent = "Remover";
            remove.setAttribute("aria-label", "Remover " + file.name);
            remove.addEventListener("click", () => {
                const transfer = new DataTransfer();
                Array.from(input.files).forEach((value, i) => { if (index !== i) transfer.items.add(value); });
                input.files = transfer.files;
                draw();
            });
            row.append(file.name + " · " + Math.ceil(file.size / 1024) + " KB ", remove);
            output.append(row);
        });
        const tooLarge = Array.from(input.files).reduce((total, file) => total + file.size, 0) > 3 * 1024 * 1024;
        input.setCustomValidity(tooLarge ? "Os arquivos somam mais de 3 MB." : "");
    }
    input.addEventListener("change", draw);
});
const logout = document.querySelector("[data-logout]");
if (logout) {
    logout.addEventListener("submit", event => {
        if (logout.dataset.cleaned) return;
        event.preventDefault();
        if (logout.dataset.logoutPending) return;
        logout.dataset.logoutPending = "yes";
        const slug = logout.dataset.logout;
        window.dispatchEvent(new CustomEvent("tonni-campo-encerrar", { detail: slug }));
        try { localStorage.setItem("tonni-campo-saida-" + slug, "v2:" + crypto.randomUUID()); } catch {}

        function done() {
            if (logout.dataset.cleaned) return;
            logout.dataset.cleaned = "yes";
            logout.requestSubmit();
        }

        try {
            const removal = indexedDB.deleteDatabase("tonni-campo-" + slug);
            removal.onsuccess = done;
            removal.onerror = done;
            setTimeout(done, 1000);
        } catch { done(); }
    });
}
