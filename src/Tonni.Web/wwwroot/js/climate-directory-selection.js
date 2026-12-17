for (const form of document.querySelectorAll("form[data-climate-selection]")) {
    const controls = [...form.elements];
    const all = controls.find(control => control.matches("[data-climate-select-all]"));
    const rows = controls.filter(control => control.matches('input[name="selected"]'));
    const actions = [...form.querySelectorAll('button[name="active"]')];
    const counter = form.querySelector("[data-selection-count]");

    function update() {
        const checked = rows.filter(row => row.checked);
        all.checked = checked.length === rows.length;
        all.indeterminate = checked.length > 0 && checked.length < rows.length;
        for (const action of actions) {
            action.disabled = !checked.some(row => row.dataset.selectionActive !== action.value);
        }
        counter.textContent = checked.length === 0 ? "" : `${checked.length} ${form.dataset.climateSelection} selecionado(s)`;
    }

    all.addEventListener("change", () => {
        for (const row of rows) row.checked = all.checked;
        update();
    });
    for (const row of rows) row.addEventListener("change", update);
    update();
}
