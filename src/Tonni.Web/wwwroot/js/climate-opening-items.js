(() => {
    const editor = document.querySelector("[data-opening-items]");
    if (!editor) return;

    const rows = editor.querySelector("[data-opening-rows]");
    const template = editor.querySelector("[data-opening-template]");
    const add = editor.querySelector("[data-opening-add]");
    const search = editor.querySelector("[data-opening-search]");
    const client = editor.closest("form").querySelector('[name="client"]');
    const normalize = value => value.normalize("NFD").replace(/\p{Diacritic}/gu, "").toLocaleLowerCase("pt-BR").trim();

    function update() {
        const items = Array.from(rows.querySelectorAll("[data-opening-row]"));
        const query = normalize(search.value);
        items.forEach((row, index) => {
            for (const field of row.querySelectorAll("[data-opening-field]"))
                field.name = `Opening.Items[${index}].${field.dataset.openingField}`;

            const kind = row.querySelector('[data-opening-field="Kind"]').value;
            const manual = kind === "Manual";
            const reference = row.querySelector('[data-opening-field="Reference"]');
            const description = row.querySelector('[data-opening-field="Description"]');
            row.querySelector("[data-opening-reference-label]").hidden = manual;
            row.querySelector("[data-opening-description-label]").hidden = !manual;
            reference.disabled = manual;
            reference.required = !manual;
            description.disabled = !manual;
            description.required = manual;

            for (const option of reference.options) {
                if (!option.value) continue;
                const belongs = option.dataset.kind === kind && (!option.dataset.client || !client || option.dataset.client === client.value);
                if (option.selected && !belongs) reference.value = "";
                option.disabled = !belongs;
                option.hidden = !belongs || (!option.selected && !normalize(option.textContent).includes(query));
            }
            row.querySelector("legend").textContent = "Item " + (index + 1);
        });
        add.disabled = items.length >= Number(editor.dataset.limit);
    }

    add.addEventListener("click", () => {
        const row = template.content.firstElementChild.cloneNode(true);
        rows.insertBefore(row, template);
        update();
        row.querySelector("select").focus();
    });
    rows.addEventListener("click", event => {
        const remove = event.target.closest("[data-opening-remove]");
        if (!remove) return;
        remove.closest("[data-opening-row]").remove();
        update();
        add.focus();
    });
    rows.addEventListener("change", update);
    search.addEventListener("input", update);
    client?.addEventListener("change", update);
    update();
})();
