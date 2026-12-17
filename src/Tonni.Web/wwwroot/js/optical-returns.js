"use strict";

for (const form of document.querySelectorAll("[data-refund]")) {
    const rows = Array.from(form.querySelectorAll("[data-return-line]"));
    const mode = form.querySelector("[name='f.destino']");
    const validity = form.querySelector("[data-validity]");
    const help = form.querySelector("[data-refund-help]");
    const total = form.querySelector("[data-refund-total]");
    const money = new Intl.NumberFormat("pt-BR", {style:"currency", currency:"BRL"});
    function update() {
        const voucher = mode.value === "Crédito de troca";
        validity.hidden = !voucher;
        validity.querySelector("input").disabled = !voucher;
        if (help) help.hidden = voucher;
        let selected = 0, sum = 0n;
        for (const row of rows) {
            const check = row.querySelector("input[type=checkbox]");
            const quantity = row.querySelector("input[type=number]");
            quantity.disabled = !check.checked;
            quantity.required = check.checked;
            row.classList.toggle("or-selected", check.checked);
            const output = row.querySelector("[data-return-amount]");
            output.textContent = "—";
            if (!check.checked || !quantity.validity.valid) continue;
            const units = BigInt(row.dataset.units);
            const prior = BigInt(row.dataset.returned);
            const net = BigInt(row.dataset.cents);
            const part = count => (2n * net * count + units) / (2n * units);
            const value = part(prior + BigInt(quantity.valueAsNumber)) - part(prior);
            output.textContent = money.format(Number(value)/100);
            sum += value;
            selected++;
        }
        total.textContent = selected ? money.format(Number(sum)/100) : "Selecione os itens";
        rows[0]?.querySelector("input[type=checkbox]").setCustomValidity(
            rows.some(row => row.querySelector("input[type=checkbox]").checked) ? "" : "Selecione ao menos um item.");
    }
    form.addEventListener("input",update);
    form.addEventListener("change",update);
    update();
}

const opticalReceipt = document.querySelector("[data-receipt]");
if (opticalReceipt) {
    const format = document.querySelector("[data-receipt-size]");
    const preference = "tonni.oticas.comprovante.formato";
    document.body.append(opticalReceipt);
    try {
        if (localStorage.getItem(preference) === "roll") format.value = "roll";
    } catch { /* O navegador pode desabilitar o armazenamento local. */ }
    const layout = () => opticalReceipt.classList.toggle("or-roll", format.value === "roll");
    layout();
    format.addEventListener("change", () => {
        layout();
        try { localStorage.setItem(preference, format.value); } catch { /* Mantém o formato nesta página. */ }
    });
    document.querySelector("[data-print-receipt]").addEventListener("click", () => window.print());
}
