const address = document.querySelector("[data-water-public-address]");
const notice = document.querySelector("[data-water-public-status]");

async function copyAddress() {
    if (!address || !notice) return;
    try {
        await navigator.clipboard.writeText(address.value);
        notice.textContent = "Link copiado.";
    } catch {
        address.focus();
        address.select();
        notice.textContent = "Use o comando de copiar do seu navegador.";
    }
}

document.querySelector("[data-water-public-copy]")?.addEventListener("click", copyAddress);
document.querySelector("[data-water-public-print]")?.addEventListener("click", () => window.print());
document.querySelector("[data-water-public-share]")?.addEventListener("click", async () => {
    if (!address || !notice) return;
    if (!navigator.share) {
        await copyAddress();
        return;
    }
    try { await navigator.share({ title:"Pedir água ou gás", url:address.value }); }
    catch (error) { if (error.name !== "AbortError") await copyAddress(); }
});
