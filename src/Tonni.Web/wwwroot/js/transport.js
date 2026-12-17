"use strict";

for (const panel of document.querySelectorAll("[data-preview-kind]")) {
    const form = panel.closest("form");
    const button = panel.querySelector("[data-price-preview]");
    const result = panel.querySelector("[data-preview-result]");
    const money = new Intl.NumberFormat("pt-BR", {style:"currency", currency:"BRL"});
    const weight = new Intl.NumberFormat("pt-BR",{maximumFractionDigits:4});
    const quote = panel.dataset.previewKind === "cotacoes";
    const table = form.elements.namedItem(quote ? "f.tabela" : "f.regra");
    const manual = form.elements.namedItem(quote ? "f.tarifa" : "f.custo");
    let generation = 0;
    function reset() {
        if (table && manual) manual.disabled = !!table.value;
        generation++;
        result.replaceChildren();
        button.disabled = false;
    }
    function entry(label, value) {
        const p = document.createElement("p");
        const amount = document.createElement("strong");
        amount.textContent = value;
        p.append(label,amount);
        result.append(p);
    }
    form.addEventListener("click",event=>{
        if(event.target.closest("[data-add-row],[data-remove-row]")) reset();
    });
    form.addEventListener("input", reset);
    form.addEventListener("change", reset);
    reset();
    button.addEventListener("click", async () => {
        if (!form.reportValidity()) return;
        const version = ++generation;
        const url = new URL(location.href);
        url.searchParams.set("handler", "Frete");
        button.disabled = true;
        result.textContent = "Calculando…";
        try {
            const response = await fetch(url,{method:"POST", body:new FormData(form)});
            const fields = await response.json();
            if (version !== generation) return;
            if (!response.ok) {
                result.textContent = fields.message || "Confira os campos da simulação.";
                return;
            }
            result.replaceChildren();
            if (fields.itensOS) {
                for (const line of JSON.parse(fields.itensOS)) entry(line.Name,money.format(line.Amount));
                entry("Custo total",money.format(fields.custo));
                entry("Comissão prevista",money.format(fields.comissao));
                entry("Resultado previsto",money.format(fields.margem));
            } else if (fields.itensAcerto) {
                for (const item of JSON.parse(fields.itensAcerto))
                    entry(item.Name,money.format(item.Kind==="vales-frota"?-item.Amount:item.Amount));
                entry("Movimento",fields.sentido);
            } else if (panel.dataset.previewKind==="comissoes-frota") {
                entry(fields.tipoNome,fields.calculo);
                entry("Base · "+fields.origem,money.format(fields.base));
            } else if (fields.itensFatura) {
                for (const item of JSON.parse(fields.itensFatura)) entry(item.Name,money.format(item.Amount));
            } else if (quote) {
                entry("Peso cobrável",weight.format(fields.pesoCobravel)+" kg");
                for (const [key,label] of [["fixo","Valor fixo"],["quilometragem","Percurso"],["carga","Peso ou cubagem"],
                    ["adicional","Seguro"],["complemento","Complemento de mínimo"]]) entry(label,money.format(fields[key]));
            } else {
                entry("Preço por unidade",money.format(fields.unitario));
                entry("Unidades isentas",fields.isentas);
            }
            entry("Total",money.format(fields.valor));
        } catch {
            if (version === generation) result.textContent = "Não foi possível calcular. Recarregue a página e tente novamente.";
        } finally {
            if (version === generation) button.disabled = false;
        }
    });
}
