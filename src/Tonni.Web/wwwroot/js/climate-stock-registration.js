const form = document.querySelector("[data-stock-registration]");
if (form) {
    const product = form.querySelector("#Input_Product");
    const name = form.querySelector("#Input_Name");
    const help = form.querySelector("#stock-product-help");
    const manualFields = form.querySelectorAll("[data-stock-manual]");
    const manualHelp = help.textContent;

    function updateProduct() {
        const unit = product.selectedOptions[0]?.dataset.unit;
        for (const field of manualFields) field.disabled = Boolean(unit);
        name.required = !unit;
        help.textContent = unit
            ? `Unidade de medida: ${unit}. Informe o local e a quantidade de entrada.`
            : manualHelp;
    }

    product.addEventListener("change", updateProduct);
    updateProduct();
}
