const amendment = document.querySelector("[data-rental-amendment]");
if (amendment) {
    const kind = amendment.querySelector('[name="Input.Kind"]');
    const fields = amendment.querySelectorAll("[data-extension-field]");
    function showExtensionFields() {
        const extending = kind.value === "prorrogacao";
        for (const field of fields) {
            field.hidden = !extending;
            const input = field.querySelector("input");
            if (input) {
                input.disabled = !extending;
                input.required = extending;
            }
        }
    }
    kind.addEventListener("change", showExtensionFields);
    showExtensionFields();
}
