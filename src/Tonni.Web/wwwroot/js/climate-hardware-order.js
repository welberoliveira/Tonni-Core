const form = document.querySelector("[data-climate-hardware-order]");

if (form) {
    const quantities = [...form.querySelectorAll("[data-price-cents]")];
    const total = form.querySelector("[data-order-total]");
    const money = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
    const showTotal = () => {
        const cents = quantities.reduce((sum, field) => {
            const quantity = field.valueAsNumber;
            return Number.isInteger(quantity) && field.validity.valid ? sum + quantity * Number(field.dataset.priceCents) : sum;
        }, 0);
        total.textContent = money.format(cents / 100);
    };
    form.addEventListener("input", showTotal);
    showTotal();
    total.closest("p").hidden = false;
}
