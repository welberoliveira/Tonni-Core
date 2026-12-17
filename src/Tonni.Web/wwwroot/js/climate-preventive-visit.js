(() => {
    const form = document.querySelector("[data-preventive-visit]");
    if (!form) return;
    const list = form.querySelector("[data-preventive-assets]");
    const template = form.querySelector("[data-preventive-template]");
    const add = form.querySelector("[data-preventive-add]");
    const equipmentCount = list.querySelector("select").options.length - 1;
    const limit = Math.min(equipmentCount, Number(form.dataset.limit));

    function update() {
        const rows = [...list.querySelectorAll("[data-preventive-asset]")];
        const selected = new Set(rows.map(row => row.querySelector("select").value).filter(Boolean));
        rows.forEach((row, index) => {
            row.querySelectorAll("[data-preventive-field]").forEach(field => {
                field.name = `Input.Items[${index}].${field.dataset.preventiveField}`;
            });
            const equipment = row.querySelector("select");
            for (const option of equipment.options)
                option.disabled = option.value !== equipment.value && selected.has(option.value);
            row.querySelector("[data-preventive-remove]").hidden = rows.length <= 1;
        });
        add.hidden = limit <= 1;
        add.disabled = rows.length >= limit;
    }

    add.addEventListener("click", () => {
        list.append(template.content.cloneNode(true));
        update();
        list.lastElementChild.querySelector("select").focus();
    });
    list.addEventListener("change", update);
    list.addEventListener("click", event => {
        const button = event.target.closest("[data-preventive-remove]");
        if (!button) return;
        button.closest("[data-preventive-asset]").remove();
        update();
        list.lastElementChild.querySelector("select").focus();
    });
    update();
})();
