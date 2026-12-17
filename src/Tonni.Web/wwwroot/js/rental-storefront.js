const address = document.querySelector("[data-rental-site-address]");
const status = document.querySelector("[data-rental-site-copy-status]");

document.querySelector("[data-rental-site-copy]")?.addEventListener("click", async () => {
    if (!address || !status) return;
    try {
        await navigator.clipboard.writeText(address.value);
        status.textContent = "Link copiado.";
    } catch {
        address.focus();
        address.select();
        status.textContent = "Use o comando de copiar do navegador.";
    }
});
