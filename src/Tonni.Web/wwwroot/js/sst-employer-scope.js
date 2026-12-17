for (const form of document.querySelectorAll("[data-sst-employer-scope]")) {
    const group = form.elements.namedItem("grupo");
    const employer = form.elements.namedItem("empregador");
    const site = form.elements.namedItem("pai");

    function narrowOptions(select, matches, resetSelection) {
        for (const option of select.options) {
            const outside = option.value !== "" && !matches(option);
            option.hidden = outside && (resetSelection || !option.selected);
            option.disabled = option.hidden;
        }
        if (select.selectedOptions[0]?.disabled) select.value = "";
    }

    function update(resetSelection) {
        const matchesGroup = option => group.value === ""
            || (option.dataset.group || "").localeCompare(group.value, "pt-BR", { sensitivity: "accent" }) === 0;
        narrowOptions(employer, matchesGroup, resetSelection);
        narrowOptions(site, option => matchesGroup(option)
            && (employer.value === "" || option.dataset.employer === employer.value), resetSelection);
    }

    group.addEventListener("change", () => update(true));
    employer.addEventListener("change", () => update(true));
    update(false);
}
