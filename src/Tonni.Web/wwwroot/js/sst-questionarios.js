const selection = document.querySelector("[data-survey-selection]");
if (selection) {
    const all = selection.querySelector("[data-survey-select-all]");
    const rows = Array.from(selection.querySelectorAll("input[name=selected]"));
    const update = () => {
        const selected = rows.filter(row => row.checked).length;
        all.checked = selected === rows.length;
        all.indeterminate = selected > 0 && selected < rows.length;
    };
    all.hidden = false;
    all.addEventListener("change", () => {
        rows.forEach(row => { row.checked = all.checked; });
        update();
    });
    rows.forEach(row => row.addEventListener("change", update));
    update();
}
