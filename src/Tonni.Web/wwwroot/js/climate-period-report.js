const climatePeriodSelection = document.querySelector("[data-climate-period-selection]");
if (climatePeriodSelection) {
    const all = climatePeriodSelection.querySelector("[data-select-all]");
    const rows = [...climatePeriodSelection.querySelectorAll("tbody input[type='checkbox']")];
    if (all && rows.length > 0) {
        const update = () => {
            all.checked = rows.every(row => row.checked);
            all.indeterminate = !all.checked && rows.some(row => row.checked);
        };
        all.addEventListener("change", () => {
            for (const row of rows) row.checked = all.checked;
            update();
        });
        for (const row of rows) row.addEventListener("change", update);
        update();
    }
}
