"use strict";

document.querySelectorAll("[data-print-law]").forEach(button => button.addEventListener("click", () => window.print()));

document.querySelectorAll("[data-expansion-form]").forEach(form => {
    function conditionalFields() {
        for (const label of form.querySelectorAll("[data-hide-if]")) {
            if (!label.dataset.hideIf) continue;
            const controlling = form.elements.namedItem("f." + label.dataset.hideIf);
            label.hidden = controlling?.checked === true;
            for (const control of label.querySelectorAll("input,select,textarea")) control.disabled = label.hidden;
        }
    }
    form.addEventListener("change", conditionalFields);
    conditionalFields();

    for (const grid of form.querySelectorAll("[data-expansion-grid]")) {
        const rows = grid.querySelector("[data-grid-rows]");
        const template = grid.querySelector("template");
        const add = grid.querySelector("[data-add-row]");
        function reindex() {
            for (const [index, row] of [...rows.children].entries()) {
                row.querySelector("legend").textContent = "Linha " + (index + 1);
                for (const control of row.querySelectorAll("[name]"))
                    control.name = control.name.replace(/^(g\.[^.]+\.)[^.]+\./, (_, prefix) => prefix + index + ".");
            }
            add.disabled = rows.children.length >= Number(grid.dataset.limit);
        }
        add.addEventListener("click", () => {
            rows.append(template.content.cloneNode(true));
            reindex();
            rows.lastElementChild?.querySelector("input,select,textarea")?.focus();
        });
        rows.addEventListener("click", event => {
            const remove = event.target.closest("[data-remove-row]");
            if (!remove) return;
            remove.closest("[data-grid-row]").remove();
            reindex();
            add.focus();
        });
        reindex();
    }
});
function openLinkedAction() {
    document.querySelector(".expansion-operation:target")?.setAttribute("open", "");
}

window.addEventListener("hashchange", openLinkedAction);
openLinkedAction();
