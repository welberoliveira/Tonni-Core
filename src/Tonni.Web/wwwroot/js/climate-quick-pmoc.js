const form = document.querySelector("[data-pmoc-quick]");
const equipmentList = form?.querySelector("[data-pmoc-equipment-list]");

if (equipmentList) {
    const add = form.querySelector("[data-pmoc-add]");
    const template = form.querySelector("[data-pmoc-equipment-template]");

    function configureModel(line) {
        const existing = !!line.querySelector('[data-pmoc-field="ModelId"]').value;
        for (const label of line.querySelectorAll("[data-pmoc-model-field]")) {
            label.hidden = existing;
            label.querySelector("[data-pmoc-field]").disabled = existing;
        }
        line.querySelector('[data-pmoc-field="Type"]').required = !existing;
    }

    function numberLines() {
        const lines = [...equipmentList.querySelectorAll("[data-pmoc-equipment-line]")];
        lines.forEach((line, index) => {
            line.querySelector("legend").textContent = "Equipamento " + (index + 1);
            for (const field of line.querySelectorAll("[data-pmoc-field]"))
                field.name = "Input.NewEquipment[" + index + "]." + field.dataset.pmocField;
            configureModel(line);
        });
        add.disabled = lines.length >= Number(equipmentList.dataset.maxLines);
    }

    add.addEventListener("click", () => {
        equipmentList.append(template.content.cloneNode(true));
        numberLines();
        equipmentList.lastElementChild.querySelector('[data-pmoc-field="ModelId"]').focus();
    });
    equipmentList.addEventListener("click", event => {
        const button = event.target.closest("[data-pmoc-remove]");
        if (!button) return;
        button.closest("[data-pmoc-equipment-line]").remove();
        numberLines();
        add.focus();
    });
    equipmentList.addEventListener("change", event => {
        if (event.target.dataset.pmocField === "ModelId")
            configureModel(event.target.closest("[data-pmoc-equipment-line]"));
    });
    numberLines();
}
