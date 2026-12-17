const form = document.querySelector("[data-commission-rule]");
if (form) {
    const mode = form.querySelector("#Input_Mode");
    const label = form.querySelector("[data-rate-label]");
    function updateLabel() {
        label.textContent = mode.value === form.dataset.fixedMode ? "Valor fixo (R$)" : "Percentual (%)";
    }
    mode.addEventListener("change", updateLabel);
    updateLabel();
}
