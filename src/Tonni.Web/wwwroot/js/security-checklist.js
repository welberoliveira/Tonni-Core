const editor = document.querySelector("[data-checklist-editor]");
if (editor) {
    const items = editor.querySelector("[data-checklist-items]");
    const template = editor.querySelector("template");
    const add = editor.querySelector("[data-checklist-add]");

    const showOptions = item => {
        const useOptions = item.querySelector('[data-checklist-field="Kind"]').value === "select";
        const options = item.querySelector('[data-checklist-field="Options"]');
        item.querySelector("[data-checklist-options]").hidden = !useOptions;
        options.disabled = !useOptions;
        options.required = useOptions;
    };

    const numberItems = () => {
        const rows = [...items.querySelectorAll("[data-checklist-item]")];
        rows.forEach((item, index) => {
            item.querySelector("legend").textContent = `Pergunta ${index + 1}`;
            item.querySelector("[data-checklist-remove]").disabled = rows.length === 1;
            item.querySelectorAll("[data-checklist-field]").forEach(field => {
                field.name = `Input.Items[${index}].${field.dataset.checklistField}`;
            });
            showOptions(item);
        });
        add.disabled = rows.length >= 20;
    };

    add.addEventListener("click", () => {
        items.append(template.content.cloneNode(true));
        numberItems();
        items.lastElementChild.querySelector("input").focus();
    });
    items.addEventListener("click", event => {
        const remove = event.target.closest("[data-checklist-remove]");
        if (!remove) return;
        remove.closest("[data-checklist-item]").remove();
        numberItems();
        add.focus();
    });
    items.addEventListener("change", event => {
        if (event.target.dataset.checklistField === "Kind") showOptions(event.target.closest("[data-checklist-item]"));
    });
    numberItems();
}
