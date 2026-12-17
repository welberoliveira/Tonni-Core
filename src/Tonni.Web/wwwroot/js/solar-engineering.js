for (const form of document.querySelectorAll("[data-solar-fields]")) {
    const selector = form.querySelector("[data-solar-selector]");
    const conditional = form.querySelectorAll("[data-solar-options]");
    const refresh = () => {
        for (const group of conditional) {
            const visible = group.dataset.solarOptions.split("|").includes(selector.value);
            group.hidden = !visible;
            for (const field of group.querySelectorAll("input, select, textarea")) {
                field.disabled = !visible;
                field.required = visible && field.hasAttribute("data-solar-required");
            }
        }
    };
    selector.addEventListener("change", refresh);
    refresh();
}
