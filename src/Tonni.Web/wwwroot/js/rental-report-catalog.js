const reportCatalog = document.querySelector("[data-rental-report-catalog]");

if (reportCatalog) {
    const tools = reportCatalog.querySelector("[data-report-catalog-filters]");
    const search = tools.querySelector("[data-report-search]");
    const category = tools.querySelector("[data-report-category]");
    const favoriteFilter = tools.querySelector("[data-report-favorite-filter]");
    const clear = tools.querySelector("[data-report-clear]");
    const entries = [...reportCatalog.querySelectorAll("[data-catalog-report]")].map(element => ({
        element, name: element.querySelector("a").textContent, button: element.querySelector("[data-report-favorite]")
    }));
    const empty = reportCatalog.querySelector("[data-report-empty]");
    const status = reportCatalog.querySelector("[data-report-favorite-status]");
    const token = reportCatalog.querySelector('[name="__RequestVerificationToken"]').value;

    function normalizeName(value) {
        return value.trim().normalize("NFD").replace(/\p{Mark}/gu, "").toLocaleLowerCase("pt-BR");
    }

    function filterReports() {
        const term = normalizeName(search.value);
        for (const { element, name, button } of entries) {
            element.hidden = (category.value !== "" && element.dataset.catalogReport !== category.value)
                || !normalizeName(name).includes(term)
                || (favoriteFilter.value === "favoritos" && button.getAttribute("aria-pressed") !== "true");
        }
        empty.hidden = entries.some(entry => !entry.element.hidden);
    }

    async function toggleFavorite(entry) {
        const { name, button } = entry;
        const favorito = button.getAttribute("aria-pressed") !== "true";
        button.disabled = true;
        try {
            const response = await fetch(`${reportCatalog.dataset.favoritesUrl}/${encodeURIComponent(button.dataset.reportFavorite)}`, {
                method: "PUT",
                headers: { "Content-Type": "application/json", "X-Tonni-CSRF": token,
                    "X-Tonni-Empresa": reportCatalog.dataset.company, "X-Tonni-Filial": reportCatalog.dataset.branch },
                body: JSON.stringify({ favorito })
            });
            if (response.status !== 204) throw new Error();
            button.setAttribute("aria-pressed", String(favorito));
            button.firstElementChild.textContent = favorito ? "★" : "☆";
            status.textContent = favorito ? `${name} adicionado aos favoritos.` : `${name} removido dos favoritos.`;
            filterReports();
            if (entry.element.hidden) favoriteFilter.focus();
        } catch {
            status.textContent = "Não foi possível alterar os favoritos. Atualize a página ou tente novamente.";
        } finally {
            button.disabled = false;
            status.hidden = false;
        }
    }

    search.addEventListener("input", filterReports);
    category.addEventListener("change", filterReports);
    favoriteFilter.addEventListener("change", filterReports);
    clear.addEventListener("click", () => {
        search.value = "";
        category.value = "";
        favoriteFilter.value = "";
        filterReports();
        search.focus();
    });
    for (const entry of entries) {
        entry.button.addEventListener("click", () => toggleFavorite(entry));
        entry.button.hidden = false;
    }
    tools.hidden = false;
    filterReports();
}
