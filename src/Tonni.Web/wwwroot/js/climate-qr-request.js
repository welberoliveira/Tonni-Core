const form = document.querySelector("[data-climate-qr-request]");
const input = form?.elements.namedItem("Key");
if (input instanceof HTMLInputElement) {
    const fragment = new URLSearchParams(window.location.hash.slice(1));
    const code = fragment.get("etiqueta");
    if (code !== null) {
        window.history.replaceState(null, "", window.location.pathname + window.location.search);
        if (/^[0-9a-f]{64}$/.test(code)) input.value = code;
    }
    if (/^[0-9a-f]{64}$/.test(input.value)) {
        input.type = "hidden";
        form.querySelector("[data-climate-qr-key]").hidden = true;
    }
}
