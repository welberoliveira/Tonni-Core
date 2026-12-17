const billingStage = document.querySelector("[data-climate-deferred]");
if (billingStage) {
    const mode = billingStage.querySelector('[name="field_forma_cobranca"]');
    const due = billingStage.querySelector('[name="field_vencimento"]');
    if (mode && due) {
        const requireDue = () => { due.required = mode.value !== billingStage.dataset.climateDeferred; };
        mode.addEventListener("change", requireDue);
        requireDue();
    }
}

const form = document.querySelector("[data-climate-closing]");
const target = form?.querySelector("[data-closing-total]");

if (target) {
    const orders = Array.from(form.querySelectorAll("[data-closing-cents]"));
    const amount = form.querySelector('[name="Input.Amount"]');
    const currency = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
    let lastSuggested = "";
    const refresh = () => {
        const cents = orders.filter(order => order.checked)
            .reduce((total, order) => total + Number(order.dataset.closingCents), 0);
        target.textContent = currency.format(cents / 100);
        const fill = !amount.value.trim() || amount.value === lastSuggested;
        lastSuggested = cents ? (cents / 100).toFixed(2).replace(".", ",") : "";
        if (fill) amount.value = lastSuggested;
    };
    form.addEventListener("change", event => {
        if (event.target.matches("[data-closing-cents]")) refresh();
    });
    refresh();
}
