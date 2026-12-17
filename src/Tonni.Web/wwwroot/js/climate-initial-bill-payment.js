for (const toggle of document.querySelectorAll("[data-initial-bill-toggle]")) {
    const fields = toggle.form.querySelector("[data-initial-bill-fields]");
    function update() {
        fields.hidden = !toggle.checked;
        for (const control of fields.querySelectorAll("input, select")) {
            control.disabled = !toggle.checked;
            control.required = toggle.checked && control.hasAttribute("data-payment-required");
        }
    }
    toggle.addEventListener("change", update);
    update();
}