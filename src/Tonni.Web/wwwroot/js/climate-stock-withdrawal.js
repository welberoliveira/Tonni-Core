for (const form of document.querySelectorAll("[data-climate-withdrawal]")) {
    const product = form.querySelector("[data-stock-product]");
    const location = form.querySelector("[data-stock-location]");
    const balance = form.querySelector("[data-stock-balance]");
    const cost = form.querySelector("[data-stock-unit-cost]");

    function update() {
        for (const option of product.options) {
            const different = option.value && location.value && option.dataset.location !== location.value;
            option.hidden = option.disabled = Boolean(different);
        }
        const selection = product.selectedOptions[0];
        if (selection?.disabled) product.value = "";
        const item = product.selectedOptions[0]?.dataset;
        balance.textContent = item?.unit ? "Saldo disponível de " + item.balance + " " + item.unit : "";
        if (cost) cost.placeholder = item?.unitCost ?? "";
    }

    product.addEventListener("change", () => {
        const selected = product.selectedOptions[0]?.dataset.location;
        if (selected) location.value = selected;
        update();
    });
    location.addEventListener("change", update);
    update();
}