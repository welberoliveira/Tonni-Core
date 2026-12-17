const registration = document.querySelector("[data-client-equipment]");
if (registration) {
    const list = registration.querySelector("[data-equipment-list]");
    const template = registration.querySelector("[data-equipment-template]");
    const add = registration.querySelector("[data-add-equipment]");
    const maximum = Number(registration.dataset.max);

    const updateAddress = row => {
        const copy = row.querySelector("[data-installation-mode]").value === "true";
        const address = row.querySelector("[data-installation-address]");
        address.hidden = copy;
        address.disabled = copy;
    };

    const numberEquipment = () => {
        const rows = [...list.querySelectorAll("[data-equipment-row]")];
        rows.forEach((row, index) => {
            row.querySelector("legend").textContent = "Equipamento " + (index + 1);
            row.querySelectorAll("[name], [id], [for], [list]").forEach(element => {
                for (const attribute of ["name", "id", "for", "list"]) {
                    const value = element.getAttribute(attribute);
                    if (value !== null) element.setAttribute(attribute, value
                        .replace(/InitialEquipment\[\d+\]/g, "InitialEquipment[" + index + "]")
                        .replace(/InitialEquipment_\d+__/g, "InitialEquipment_" + index + "__"));
                }
            });
            updateAddress(row);
        });
        add.disabled = rows.length >= maximum;
    };

    add.addEventListener("click", () => {
        if (list.children.length >= maximum) return;
        list.append(template.content.cloneNode(true));
        numberEquipment();
        list.lastElementChild.querySelector("select").focus();
    });

    list.addEventListener("change", event => {
        const row = event.target.closest("[data-equipment-row]");
        if (row && event.target.matches("[data-installation-mode]")) updateAddress(row);
    });

    list.addEventListener("click", event => {
        const remove = event.target.closest("[data-remove-equipment]");
        if (!remove) return;
        remove.closest("[data-equipment-row]").remove();
        numberEquipment();
        add.focus();
    });

    numberEquipment();
}
