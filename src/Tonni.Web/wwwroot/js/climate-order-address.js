(() => {
    const section = document.querySelector("[data-climate-address]");
    if (!section) return;

    const form = section.closest("form");
    const client = form.elements.namedItem("client");
    const place = form.elements.namedItem("Opening.Place");
    const mode = section.querySelector("[data-address-mode]");
    const refresh = section.querySelector("[data-address-refresh]");
    const registry = section.querySelector("[data-address-register]");
    const choice = section.querySelector("[data-address-choice]");
    const manual = section.querySelector("[data-address-manual]");
    const map = section.querySelector("[data-address-map]");
    const link = section.querySelector("[data-address-link]");
    const frame = section.querySelector("[data-address-frame]");
    const message = section.querySelector("[data-address-message]");
    const useRegistry = section.querySelector("[data-address-use-registry]");
    let preview = 0;

    function show(text) {
        message.textContent = text;
        message.hidden = !text;
    }

    function resetMap() {
        preview++;
        link.hidden = true;
        link.removeAttribute("href");
        if (frame) {
            frame.hidden = true;
            frame.removeAttribute("src");
        }
        show("");
    }

    function render() {
        registry.hidden = mode.value !== "cadastro";
        choice.disabled = registry.hidden;
        manual.hidden = mode.value !== "manual";
        for (const input of manual.querySelectorAll("input, select")) {
            input.disabled = manual.hidden;
            input.required = !manual.hidden && input.hasAttribute("data-address-required");
        }
    }

    async function options() {
        const requestedClient = client?.value;
        const requestedPlace = place?.value ?? "";
        if (!requestedClient) throw new Error("Escolha o cliente para consultar o endereço.");
        const url = new URL(section.dataset.options, location.href);
        url.searchParams.set("cliente", requestedClient);
        if (requestedPlace) url.searchParams.set("local", requestedPlace);
        const response = await fetch(url, { headers: { Accept: "application/json" } });
        if (!response.ok || !response.headers.get("content-type")?.startsWith("application/json"))
            throw new Error("O endereço cadastrado está indisponível nesta filial.");
        const data = await response.json();
        if (client?.value !== requestedClient || (place?.value ?? "") !== requestedPlace) return null;
        return data;
    }

    async function updateChoices() {
        if (mode.value !== "cadastro") return;
        try {
            const data = await options();
            if (!data || mode.value !== "cadastro") return;
            const selected = choice.value;
            choice.replaceChildren(new Option("Endereço principal", ""),
                ...data.addresses.map(address => new Option(address.name + " · " + address.text, address.id)));
            if (selected && !data.addresses.some(address => address.id === selected))
                choice.add(new Option("Endereço registrado nesta ordem", selected));
            choice.value = selected;
        } catch (error) { show(error.message); }
    }

    function selectRegistry() {
        mode.value = "cadastro";
        if (refresh.value.toLowerCase() !== "true") choice.value = "";
        changedMode();
    }

    function changedMode() {
        refresh.value = "true";
        resetMap();
        render();
        updateChoices();
    }

    function manualAddress() {
        if (![...manual.querySelectorAll("[data-address-required]")].every(field => field.value.trim()))
            throw new Error("Informe rua, número, cidade e UF para localizar o endereço.");
        return ["Street", "Number", "District", "City", "State", "PostalCode"]
            .map(field => form.elements.namedItem("Opening.ServiceAddress." + field).value.trim()).filter(Boolean).join(", ");
    }

    async function selectedAddress() {
        if (mode.value === "manual") return manualAddress();
        if (refresh.value.toLowerCase() !== "true" && mode.value === section.dataset.savedSource
            && (!choice.value || choice.value === section.dataset.savedId) && section.dataset.savedAddress)
            return section.dataset.savedAddress;
        const data = await options();
        if (!data) return null;
        if (mode.value === "local") return data.site;
        return choice.value ? data.addresses.find(address => address.id === choice.value)?.text : data.primary;
    }

    map.addEventListener("click", async () => {
        resetMap();
        const request = preview;
        try {
            const address = await selectedAddress();
            if (request !== preview) return;
            if (!address) throw new Error("Preencha ou selecione um endereço para abrir o mapa.");
            const search = new URL("https://www.google.com/maps/search/");
            search.searchParams.set("api", "1");
            search.searchParams.set("query", address);
            link.href = search.href;
            link.hidden = false;
            if (frame && section.dataset.embedKey) {
                const embed = new URL("https://www.google.com/maps/embed/v1/place");
                embed.searchParams.set("key", section.dataset.embedKey);
                embed.searchParams.set("q", address);
                frame.src = embed.href;
                frame.hidden = false;
            }
            show(address);
        } catch (error) {
            if (request === preview) show(error.message);
        }
    });
    useRegistry.addEventListener("click", selectRegistry);
    mode.addEventListener("change", changedMode);
    choice.addEventListener("change", () => { refresh.value = "true"; resetMap(); });
    manual.addEventListener("input", resetMap);
    client?.addEventListener("change", () => { choice.value = ""; changedMode(); });
    place?.addEventListener("change", changedMode);
    render();
    updateChoices();
})();
