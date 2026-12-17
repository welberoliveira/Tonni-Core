"use strict";
for (const form of document.querySelectorAll("[data-fiscal-batch]")) {
    const items = [...form.querySelectorAll("[name=nota]")];
    if (!items.length) continue;
    const all = form.querySelector("[data-notes-all]");
    const total = form.querySelector("[data-notes-total]");
    const button = form.querySelector("[value=revisar]");
    const currency = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
    function refresh() {
        const picked = items.filter(input => input.checked);
        all.checked = picked.length === items.length;
        all.indeterminate = picked.length > 0 && !all.checked;
        const cents = picked.reduce((sum, input) => sum + BigInt(input.dataset.cents), 0n);
        const amount = currency.format(cents / 100n).replace(/,00$/, "," + String(cents % 100n).padStart(2,"0"));
        total.textContent = picked.length + " nota(s) selecionada(s) · " + amount;
        button.disabled = picked.length === 0;
    }
    all.addEventListener("change", () => {
        for (const input of items) input.checked = all.checked;
        refresh();
    });
    for (const input of items) input.addEventListener("change", refresh);
    window.addEventListener("pageshow", refresh);
    refresh();
}
