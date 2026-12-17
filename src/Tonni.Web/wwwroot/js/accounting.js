"use strict";

document.querySelector("[data-acc-print]")?.addEventListener("click", () => window.print());

for (const selector of document.querySelectorAll('select[name="f.empresa"],select[name="empresa"]')) {
    const search = document.createElement("input");
    search.type = "search";
    search.placeholder = "Nome ou CNPJ";
    search.setAttribute("aria-label","Localizar empresa");
    const normalize = value => value.normalize("NFD").replace(/[\u0300-\u036f./-]/g,"").toLowerCase().trim();
    search.addEventListener("input", () => {
        const term = normalize(search.value);
        for (const option of selector.options) {
            option.hidden = !!option.value && !normalize(option.text).includes(term);
            if (option.hidden && option.selected) selector.value = "";
        }
    });
    const label = document.createElement("label");
    label.textContent = "Pesquisar empresa";
    label.append(search);
    label.className = selector.parentElement.className;
    selector.parentElement.before(label);
}

const statement = document.querySelector('form[data-expansion-form] input[name="f.arquivo"]');
if (statement && location.pathname.includes("/gestao/importacoes/")) {
    statement.accept = ".csv,.txt";
    if (!statement.required) statement.disabled = true;
}
