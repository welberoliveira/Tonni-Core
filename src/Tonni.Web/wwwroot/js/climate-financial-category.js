for (const categories of document.querySelectorAll("[data-climate-financial-category]")) {
    const kind = categories.closest("form")?.querySelector('select[name="Input.Kind"]');
    if (!kind) continue;

    function update() {
        for (const group of categories.querySelectorAll("optgroup[data-kind]")) {
            const unavailable = group.dataset.kind !== kind.value;
            group.hidden = unavailable;
            group.disabled = unavailable;
        }
        if (categories.selectedOptions[0]?.parentElement.disabled)
            categories.value = "sem";
    }

    kind.addEventListener("change", update);
    update();
}
