(() => {
    const panel = document.querySelector("[data-visit-material]");
    if (!panel) return;
    const form = panel.closest("form");
    const text = panel.querySelector("[data-visit-material-text]");
    const file = panel.querySelector("[data-visit-material-file]") ?? form.querySelector('input[name="Sheet"]');
    const read = panel.querySelector("[data-visit-material-read]");
    const apply = panel.querySelector("[data-visit-material-apply]");
    const status = panel.querySelector("[data-visit-material-status]");
    const result = panel.querySelector("[data-visit-material-result]");
    const entries = panel.querySelector("[data-visit-material-fields]");
    const transcript = panel.querySelector("[data-visit-material-transcript]");
    const fields = [
        ["Day", "day", "Data"], ["Time", "time", "Hora"], ["Service", "service", "Serviço executado"],
        ["Cause", "cause", "Causa"], ["Temperature", "temperature", "Temperatura"],
        ["CleaningProduct", "cleaningProduct", "Produto de limpeza"], ["Note", "note", "Observações"]
    ];
    let suggestions;
    let reading;

    function set(name, value) {
        const field = form.elements.namedItem("Input." + name);
        if (!field || !value) return;
        field.value = value;
        field.dispatchEvent(new Event("change", { bubbles: true }));
    }

    function add(label, value) {
        const item = document.createElement("li");
        item.textContent = label + " · " + value;
        entries.append(item);
    }

    function resetPreview() {
        suggestions = undefined;
        apply.hidden = true;
        result.hidden = true;
        entries.replaceChildren();
        transcript.value = "";
    }

    async function prepare() {
        resetPreview();
        const source = text.value.trim();
        const attachment = file?.files[0];
        if (!source && !attachment) {
            status.textContent = "Selecione um material ou cole o texto.";
            return;
        }
        const body = new FormData();
        body.append("__RequestVerificationToken", form.elements.namedItem("__RequestVerificationToken").value);
        if (source) body.append("textoMaterial", source);
        else body.append("arquivoMaterial", attachment);
        reading = new AbortController();
        read.disabled = true;
        status.textContent = "Lendo o material. Aguarde a conferência.";
        try {
            const response = await fetch(panel.dataset.address, { method: "POST", body, credentials: "same-origin", signal: reading.signal });
            const data = await response.json();
            if (!response.ok) throw new Error(data.error ?? "A leitura está indisponível neste momento.");
            suggestions = data;
            transcript.value = data.text;
            if (data.equipmentCode) add("Equipamento", data.equipment ? data.equipmentCode : data.equipmentCode + " (confira o cadastro)");
            for (const [name, key, label] of fields) {
                if (data[key] && form.elements.namedItem("Input." + name)) {
                    const value = key === "day" ? data[key].split("-").reverse().join("/") : data[key];
                    add(label, value);
                }
            }
            result.hidden = false;
            apply.hidden = !(data.equipment || fields.some(([name, key]) => data[key] && form.elements.namedItem("Input." + name)));
            status.textContent = apply.hidden ? "Confira o texto e preencha os campos da visita." : "Confira as sugestões antes de aplicar.";
        } catch (error) {
            if (reading.signal.aborted) return;
            status.textContent = error instanceof SyntaxError ? "Não foi possível ler o material. Confira a sessão e tente novamente." : error.message;
        } finally {
            reading = undefined;
            read.disabled = false;
        }
    }

    function resetSource() {
        reading?.abort();
        resetPreview();
        status.textContent = "";
    }

    text.addEventListener("input", resetSource);
    file?.addEventListener("change", resetSource);
    read.addEventListener("click", prepare);
    apply.addEventListener("click", () => {
        if (!suggestions) return;
        if (suggestions.equipment) {
            set("Client", suggestions.client);
            set("Place", suggestions.place);
            set("Equipment", suggestions.equipment);
        }
        for (const [name, key] of fields) set(name, suggestions[key]);
        status.textContent = "Sugestões aplicadas. Confira os campos e salve a visita.";
    });
    panel.hidden = false;
})();
