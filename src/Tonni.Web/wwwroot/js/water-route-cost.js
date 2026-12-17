(() => {
    const form = document.querySelector("[data-water-route-cost]");
    const prepare = form?.querySelector("[data-route-share]");
    if (!prepare) return;

    const exportButton = form.querySelector("[data-route-pdf]");
    const panel = document.getElementById(prepare.getAttribute("aria-controls"));
    const notice = panel.querySelector("[data-route-share-status]");
    const share = panel.querySelector("[data-route-share-open]");
    const download = panel.querySelector("[data-route-share-download]");
    let request;
    let file;

    function clearFile() {
        if (download.hasAttribute("href")) URL.revokeObjectURL(download.href);
        download.removeAttribute("href");
        download.hidden = true;
        share.hidden = true;
        file = undefined;
    }

    prepare.hidden = false;
    prepare.addEventListener("click", async () => {
        clearFile();
        panel.hidden = false;
        prepare.setAttribute("aria-expanded", "true");
        prepare.disabled = true;
        notice.textContent = "Preparando o PDF do cenário calculado…";
        const controller = new AbortController();
        request = controller;
        try {
            const response = await fetch(exportButton.formAction, {
                method: "POST", body: new FormData(form), cache: "no-store", signal: controller.signal
            });
            if (response.status === 400 || response.status === 409) {
                notice.textContent = "A prévia precisa ser atualizada. Calcule o comparativo novamente.";
                return;
            }
            const type = response.headers.get("content-type")?.split(";")[0];
            if (!response.ok || response.redirected || type !== "application/pdf") throw new Error();
            const content = await response.blob();
            if (controller.signal.aborted) return;
            file = new File([content], download.download, { type });
            download.href = URL.createObjectURL(file);
            download.hidden = false;
            share.hidden = !navigator.share || !navigator.canShare?.({ files: [file] });
            notice.textContent = share.hidden ? "Baixe o PDF e anexe-o no aplicativo que você usa."
                : "O PDF está pronto. Escolha o aplicativo e o destinatário no seu dispositivo.";
        } catch {
            if (!controller.signal.aborted) notice.textContent = "Não foi possível preparar o PDF. Confira a sessão e tente novamente.";
        } finally {
            if (request === controller) {
                request = undefined;
                prepare.disabled = false;
            }
        }
    });

    share.addEventListener("click", async () => {
        if (!file) return;
        const selected = file;
        share.disabled = true;
        try {
            await navigator.share({ title: prepare.dataset.routeShare, files: [selected] });
        } catch (error) {
            if (file === selected && error.name !== "AbortError")
                notice.textContent = "O dispositivo não abriu o compartilhamento. Você pode baixar o PDF para anexar.";
        } finally {
            share.disabled = false;
        }
    });

    form.addEventListener("input", () => {
        request?.abort();
        request = undefined;
        clearFile();
        prepare.disabled = true;
        if (!panel.hidden) notice.textContent = "Os campos mudaram. Calcule o comparativo novamente para compartilhar.";
    });

    window.addEventListener("pagehide", () => {
        if (request) prepare.disabled = false;
        request?.abort();
        request = undefined;
        clearFile();
        panel.hidden = true;
        prepare.setAttribute("aria-expanded", "false");
    });
})();
