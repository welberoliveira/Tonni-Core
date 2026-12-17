const orderAssets = document.querySelector("[data-order-assets]");
if (orderAssets) {
    const form = orderAssets.closest("form");
    const client = form.elements.namedItem("client");
    const principal = form.querySelector("[data-order-equipment]");
    const site = form.querySelector("select[data-site]");
    const update = () => {
        const selectedSite = site?.value || orderAssets.dataset.fixedSite;
        for (const label of orderAssets.querySelectorAll("[data-client]")) {
            const selected = label.querySelector("input");
            const available = client?.value === label.dataset.client && selected.value !== principal?.value
                && (!selectedSite || selectedSite === label.dataset.site);
            label.hidden = selected.disabled = !available;
            if (!available) selected.checked = false;
        }
    };
    client?.addEventListener("change", update);
    principal?.addEventListener("change", update);
    site?.addEventListener("change", update);
    update();
}
