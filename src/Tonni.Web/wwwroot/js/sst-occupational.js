const occupationalForm = document.querySelector("[data-occupational-filter]");
if (occupationalForm) {
    const controls = ["grupo", "empregador", "estabelecimento", "ambienteExterno"];
    const refresh = occupationalForm.querySelector('button[name="opcoes"]');
    controls.slice(0, -1).forEach((name, index) => {
        occupationalForm.elements[name].addEventListener("change", () => {
            controls.slice(index + 1).forEach(dependent => { occupationalForm.elements[dependent].value = ""; });
            occupationalForm.requestSubmit(refresh);
        });
    });
}

const externalSelectAll = document.querySelector("[data-external-select-all]");
if (externalSelectAll) {
    const selections = [...document.querySelectorAll('input[form="external-export"][name="selecionados"]')];
    const refresh = () => {
        const count = selections.filter(item => item.checked).length;
        externalSelectAll.checked = count === selections.length;
        externalSelectAll.indeterminate = count > 0 && !externalSelectAll.checked;
    };
    externalSelectAll.hidden = false;
    externalSelectAll.addEventListener("change", () => {
        selections.forEach(item => { item.checked = externalSelectAll.checked; });
        refresh();
    });
    selections.forEach(item => item.addEventListener("change", refresh));
    refresh();
}

const jsonPanel = document.querySelector("[data-occupational-json]");
if (jsonPanel) {
    const selector = jsonPanel.querySelector("[data-occupational-record]");
    const output = jsonPanel.querySelector("[data-occupational-data]");
    const status = jsonPanel.querySelector("[data-occupational-status]");
    const copy = jsonPanel.querySelector("[data-occupational-copy]");
    const download = jsonPanel.querySelector("[data-occupational-download]");
    const entries = [];
    let loading = false;
    const display = () => {
        output.textContent = JSON.stringify(entries[Number(selector.value)], null, 2);
        status.textContent = "";
    };
    const option = (title, item) => {
        selector.add(new Option(title, String(entries.length)));
        entries.push(item);
    };
    const addRole = (prefix, role) => {
        option(`${prefix} · ${role.sector} · ${role.name}`, role);
        role.workers.forEach(worker => option(`${prefix} · ${worker.registration} · ${worker.name}`, worker));
    };
    jsonPanel.addEventListener("toggle", async () => {
        if (!jsonPanel.open || loading || entries.length) return;
        loading = true;
        status.textContent = "Carregando dados da estrutura.";
        try {
            const response = await fetch(download.href, { cache: "no-store" });
            if (!response.ok) throw new Error();
            const data = await response.json();
            selector.replaceChildren();
            option("Estrutura inteira", data);
            option(`Empregador · ${data.employer.label}`, data.employer);
            option(`Estabelecimento · ${data.site.label}`, data.site);
            if (data.externalEnvironment) option(`Ambiente externo · ${data.externalEnvironment.label}`, data.externalEnvironment);
            data.groups.forEach(group => {
                option(`${group.code} · ${group.name}`, group);
                if (group.externalEnvironment) option(`${group.code} · ${group.externalEnvironment.label}`, group.externalEnvironment);
                group.roles.forEach(role => addRole(group.code, role));
                group.risks.forEach(risk => option(`${risk.code} · ${risk.name}`, risk));
            });
            data.unassignedRoles.forEach(role => addRole("Sem GHE ativo", role));
            selector.disabled = copy.disabled = false;
            display();
        } catch {
            entries.length = 0;
            selector.disabled = copy.disabled = true;
            status.textContent = "Não foi possível carregar o JSON. Feche o painel e tente novamente.";
        } finally {
            loading = false;
        }
    });
    selector.addEventListener("change", display);
    copy.addEventListener("click", async () => {
        try {
            await navigator.clipboard.writeText(output.textContent);
            status.textContent = "JSON copiado.";
        } catch {
            output.focus();
            status.textContent = "Selecione o texto do painel para copiar o JSON.";
        }
    });
}
