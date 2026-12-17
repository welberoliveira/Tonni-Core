const code = document.querySelector("[data-pix-payload]");
const status = document.querySelector("[data-pix-status]");

document.querySelector("[data-copy-pix]")?.addEventListener("click", async () => {
    if (!code || !status) return;
    try {
        await navigator.clipboard.writeText(code.value);
        status.textContent = "Código Pix copiado.";
    } catch {
        code.focus();
        code.select();
        status.textContent = "Use o comando de copiar do seu navegador.";
    }
});
