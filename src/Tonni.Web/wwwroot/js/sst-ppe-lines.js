(() => {
    const form = document.querySelector("[data-ppe-lines]");
    if (!form) return;
    const items = form.querySelector("[data-ppe-items]");
    const template = form.querySelector("[data-ppe-item-template]");
    const add = form.querySelector("[data-add-ppe-item]");

    function updateFields() {
        const rows = [...items.querySelectorAll("[data-ppe-item]")];
        rows.forEach((row, index) => {
            row.querySelectorAll("[data-field]").forEach(field => {
                field.name = `Input.Items[${index}].${field.dataset.field}`;
            });
            row.querySelector("[data-remove-ppe-item]").disabled = rows.length === 1;
        });
        add.disabled = rows.length >= Number(form.dataset.maxItems);
    }

    add.addEventListener("click", () => {
        items.append(template.content.cloneNode(true));
        updateFields();
        items.lastElementChild.querySelector("[data-field]").focus();
    });
    items.addEventListener("click", event => {
        const remove = event.target.closest("[data-remove-ppe-item]");
        if (!remove) return;
        remove.closest("[data-ppe-item]").remove();
        updateFields();
        add.focus();
    });
    updateFields();
})();
