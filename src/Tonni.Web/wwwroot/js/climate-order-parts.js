const select = document.querySelector("[data-climate-part-need] [data-part-select]");
if (select) {
    const form = select.form;
    const freeFields = Array.from(form.querySelectorAll("[data-part-free]"));
    const refresh = () => {
        for (const field of freeFields) {
            field.hidden = Boolean(select.value);
            field.querySelector("input, select").disabled = field.hidden;
        }
    };
    select.addEventListener("change", refresh);
    refresh();
}
