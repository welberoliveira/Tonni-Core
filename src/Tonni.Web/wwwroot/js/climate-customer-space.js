(function () {
    const invitation = document.querySelector("[data-client-space-copy]");
    if (invitation) {
        const address = invitation.querySelector("[data-copy-address]");
        const feedback = invitation.querySelector("[data-copy-result]");
        invitation.querySelector("[data-copy-button]").addEventListener("click", async () => {
            try {
                await navigator.clipboard.writeText(new URL(address.value, window.location.origin).href);
                feedback.textContent = "Endereço copiado.";
            } catch {
                address.focus();
                address.select();
                feedback.textContent = "Copie o endereço selecionado.";
            }
        });
    }

    const access = document.querySelector("[data-space-code]");
    if (!access || !window.location.hash.startsWith("#acesso=")) return;
    const code = new URLSearchParams(window.location.hash.slice(1)).get("acesso");
    window.history.replaceState(null, "", window.location.pathname + window.location.search);
    if (!/^[0-9a-f]{64}$/.test(code ?? "")) return;

    access.open = true;
    const field = access.querySelector('input[name="codigo"]');
    field.value = code;
    access.querySelector("button").focus();
})();
