for (const form of document.querySelectorAll("[data-solar-proposal]")) {
    const items = form.querySelector("[data-proposal-items]");
    const template = form.querySelector("[data-proposal-template]");
    const add = form.querySelector("[data-proposal-add]");
    const limit = Number(form.dataset.itemLimit);
    const update = () => {
        const rows = [...items.querySelectorAll("[data-proposal-line]")];
        rows.forEach((row, index) => {
            row.querySelector("[data-proposal-legend]").textContent = `Item ${index + 1}`;
            for (const input of row.querySelectorAll("[data-proposal-field]")) {
                input.name = `Input.Items[${index}].${input.dataset.proposalField}`;
                input.id = `Input_Items_${index}__${input.dataset.proposalField}`;
            }
        });
        if (add) add.disabled = rows.length >= limit;
    };
    add?.addEventListener("click", () => {
        if (!template || items.children.length >= limit) return;
        const row = template.content.firstElementChild.cloneNode(true);
        items.append(row);
        update();
        row.querySelector("select").focus();
    });
    items.addEventListener("click", event => {
        const remove = event.target.closest("[data-proposal-remove]");
        if (!remove) return;
        remove.closest("[data-proposal-line]").remove();
        update();
        add?.focus();
    });
    update();
}
