(() => {
    const form = document.querySelector("[data-rental-purchase]");
    if (!form) return;
    const items = form.querySelector("[data-purchase-items]");
    const template = form.querySelector("[data-purchase-template]");
    const add = form.querySelector("[data-add-item]");
    const maximum = Number(form.dataset.maximumItems);

    function refresh() {
        const rows = Array.from(items.querySelectorAll("[data-purchase-item]"));
        rows.forEach((row, index) => {
            row.querySelectorAll("[data-field]").forEach(field => {
                field.name = "Input.Items[" + index + "]." + field.dataset.field;
            });
            row.querySelector("[data-remove-item]").disabled = rows.length === 1;
        });
        add.disabled = rows.length >= maximum;
    }

    add.addEventListener("click", () => {
        items.append(template.content.cloneNode(true));
        refresh();
        items.lastElementChild.querySelector('[data-field="Description"]').focus();
    });
    items.addEventListener("click", event => {
        const remove = event.target.closest("[data-remove-item]");
        if (!remove) return;
        remove.closest("[data-purchase-item]").remove();
        refresh();
        add.focus();
    });
    refresh();
})();
