const procedureSections = document.querySelector("[data-procedure-sections]");
if (procedureSections) {
    const list = procedureSections.querySelector("[data-section-list]");
    const template = procedureSections.querySelector("[data-section-template]");
    const add = procedureSections.querySelector("[data-add-section]");

    const numberSections = () => {
        const sections = [...list.querySelectorAll("[data-section]")];
        sections.forEach((section, index) => {
            section.querySelector("legend").textContent = `Seção ${index + 1}`;
            section.querySelector("[data-remove-section]").disabled = sections.length === 1;
            section.querySelectorAll("[data-section-field]").forEach(field => {
                field.name = `Input.Sections[${index}].${field.dataset.sectionField}`;
                field.id = `Input_Sections_${index}__${field.dataset.sectionField}`;
            });
        });
        add.disabled = sections.length >= 8;
    };

    add.addEventListener("click", () => {
        list.append(template.content.cloneNode(true));
        numberSections();
        list.lastElementChild.querySelector("input").focus();
    });
    list.addEventListener("click", event => {
        const remove = event.target.closest("[data-remove-section]");
        if (!remove) return;
        remove.closest("[data-section]").remove();
        numberSections();
        add.focus();
    });
    numberSections();
}
