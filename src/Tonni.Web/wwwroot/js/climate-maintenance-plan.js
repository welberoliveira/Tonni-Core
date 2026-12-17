const form = document.querySelector("[data-maintenance-plan]");
if (form) {
    const list = form.querySelector("[data-maintenance-items]");
    const template = form.querySelector("[data-maintenance-item-template]");
    const add = form.querySelector("[data-add-maintenance-item]");

    function updateSchedule(item) {
        const always = item.querySelector("[data-item-always]");
        const toggle = item.querySelector("[data-item-meter-toggle]");
        const meter = item.querySelector("[data-item-meter]");
        const useMeter = !always.checked && toggle.checked;
        toggle.disabled = always.checked;
        meter.hidden = !useMeter;
        const hours = meter.querySelector("input");
        hours.disabled = !useMeter;
        hours.required = useMeter;
        item.querySelector("[data-item-frequency]").disabled = always.checked || useMeter;
    }

    function updateItems() {
        const items = Array.from(list.querySelectorAll("[data-maintenance-item]"));
        add.disabled = items.length >= 24;
        for (const [index, item] of items.entries()) {
            item.querySelector("[data-maintenance-item-label]").textContent = "Item " + (index + 1);
            item.querySelector("[data-remove-maintenance-item]").disabled = items.length === 1;
            for (const input of item.querySelectorAll("[name]")) {
                input.name = input.name.replace(/Input\.Items\[(?:__index__|\d+)\]/, "Input.Items[" + index + "]");
            }
            updateSchedule(item);
        }
    }

    add.addEventListener("click", () => {
        if (add.disabled) return;
        list.append(template.content.cloneNode(true));
        updateItems();
        list.lastElementChild.querySelector("input").focus();
    });
    list.addEventListener("click", event => {
        const remove = event.target.closest("[data-remove-maintenance-item]");
        if (!remove || remove.disabled) return;
        remove.closest("[data-maintenance-item]").remove();
        updateItems();
        add.focus();
    });
    list.addEventListener("change", event => {
        if (event.target.matches("[data-item-always], [data-item-meter-toggle]")) updateSchedule(event.target.closest("[data-maintenance-item]"));
    });
    updateItems();
}
