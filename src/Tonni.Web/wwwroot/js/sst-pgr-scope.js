const preventionScope = document.querySelector("[data-pgr-scope], [data-inventory-scope]");
if (preventionScope) {
    const inventory = preventionScope.hasAttribute("data-inventory-scope");
    const prefix = inventory ? "inventory" : "pgr";
    const category = preventionScope.querySelector(`[data-${prefix}-employer-group]`);
    const employer = preventionScope.querySelector(`[data-${prefix}-employer]`);
    const site = preventionScope.querySelector(`[data-${prefix}-site]`);
    const external = preventionScope.querySelector("[data-pgr-external]");
    const ghe = preventionScope.querySelector(`[data-${prefix}-ghe]`);

    function filterOptions(control, matches, preserveSelection) {
        for (const option of control.options) {
            const preserve = preserveSelection && option.selected;
            option.hidden = option.disabled = Boolean(option.value) && !preserve && !matches(option);
            if (option.hidden && option.selected) control.value = "";
        }
    }

    function matchesCategory(option) {
        if (!category.value) return true;
        return inventory
            ? option.dataset.employerGroup?.localeCompare(category.value, "pt-BR", { sensitivity: "base" }) === 0
            : option.dataset.employerGroup === category.value;
    }

    function matchesSite(option) {
        return matchesCategory(option) && (!employer.value || option.dataset.employer === employer.value);
    }

    function update(preserveSelection = false) {
        filterOptions(employer, matchesCategory, preserveSelection);
        filterOptions(site, matchesSite, preserveSelection);
        if (inventory) {
            const allowedSites = new Set(Array.from(site.options).filter(matchesSite).map(option => option.value));
            filterOptions(ghe, option => allowedSites.has(option.dataset.site) && (!site.value || option.dataset.site === site.value), preserveSelection);
        } else {
            filterOptions(external, option => option.dataset.site === site.value, false);
            filterOptions(ghe, option => option.dataset.site === site.value, false);
        }
    }

    [category, employer, site].forEach(control => control.addEventListener("change", () => update()));
    if (external) {
        external.addEventListener("change", () => { if (external.value) ghe.value = ""; });
        ghe.addEventListener("change", () => { if (ghe.value) external.value = ""; });
    }
    update(inventory);
}
