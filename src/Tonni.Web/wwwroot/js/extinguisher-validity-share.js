(() => {
    const prepare = document.querySelector("[data-validity-prepare]");
    if (!prepare) return;

    const source = document.querySelector("[data-validity-summary]");
    const filters = document.querySelector("[data-validity-filters]");
    const panel = document.getElementById(prepare.getAttribute("aria-controls"));
    const status = panel.querySelector("[data-validity-share-status]");
    const share = panel.querySelector("[data-validity-open-share]");
    const download = panel.querySelector("[data-validity-download]");
    const applyFilters = "Aplique os filtros para preparar um novo resumo.";
    let pendingFilters = false;
    let request;
    let file;

    function reset() {
        request?.abort();
        request = undefined;
        if (download.hasAttribute("href")) URL.revokeObjectURL(download.href);
        download.removeAttribute("href");
        download.hidden = true;
        share.hidden = true;
        prepare.disabled = false;
        file = undefined;
    }

    prepare.hidden = false;
    prepare.addEventListener("click", async () => {
        reset();
        panel.hidden = false;
        prepare.setAttribute("aria-expanded", "true");
        if (pendingFilters) {
            status.textContent = applyFilters;
            return;
        }
        const controller = new AbortController();
        request = controller;
        prepare.disabled = true;
        status.textContent = "Preparando o resumo…";
        try {
            const response = await fetch(source.href, { cache: "no-store", redirect: "error", signal: controller.signal });
            const type = response.headers.get("content-type")?.split(";")[0];
            if (!response.ok || type !== "application/pdf") throw new Error("Resumo indisponível.");
            const content = await response.blob();
            if (request !== controller) return;
            file = new File([content], download.download, { type });
            download.href = URL.createObjectURL(file);
            download.hidden = false;
            share.hidden = !navigator.share || !navigator.canShare?.({ files: [file] });
            status.textContent = share.hidden ? "Salve o PDF para anexar no aplicativo que você usa."
                : "O resumo está pronto. Escolha o aplicativo e o destinatário no seu dispositivo.";
        } catch {
            if (request === controller) status.textContent = "Não foi possível preparar o resumo. Confira a sessão e tente novamente.";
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
            await navigator.share({ title: "Resumo de validades de extintores", files: [selected] });
        } catch (error) {
            if (file === selected && error?.name !== "AbortError")
                status.textContent = "O dispositivo não abriu o compartilhamento. Salve o PDF para anexar.";
        } finally {
            share.disabled = false;
        }
    });

    filters.addEventListener("input", () => {
        pendingFilters = true;
        reset();
        if (!panel.hidden) status.textContent = applyFilters;
    });

    window.addEventListener("pagehide", () => {
        reset();
        panel.hidden = true;
        prepare.setAttribute("aria-expanded", "false");
    });
})();
