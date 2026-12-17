const orderChecks = document.querySelector("[data-order-checks]");
if (orderChecks?.querySelector("[data-order-check-list]")) {
    const list = orderChecks.querySelector("[data-order-check-list]");
    const template = orderChecks.querySelector("template");
    const add = orderChecks.querySelector("[data-order-check-add]");

    const numberItems = () => {
        const rows = [...list.querySelectorAll("[data-order-check-item]")];
        rows.forEach((row, index) => {
            row.querySelector("legend").textContent = `Item ${index + 1}`;
            row.querySelectorAll("[data-order-check-field]").forEach(input => {
                input.name = `CheckItems[${index}].${input.dataset.orderCheckField}`;
            });
        });
        add.disabled = rows.length >= 20;
    };
    add.addEventListener("click", () => {
        list.append(template.content.cloneNode(true));
        numberItems();
        list.lastElementChild.querySelector("input").focus();
    });
    list.addEventListener("click", event => {
        const remove = event.target.closest("[data-order-check-remove]");
        if (!remove) return;
        remove.closest("[data-order-check-item]").remove();
        numberItems();
        add.focus();
    });
    numberItems();
}
