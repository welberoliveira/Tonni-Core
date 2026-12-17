const contactSelection = document.querySelector("#contact-selection");
if (contactSelection) {
    const all = document.querySelector("[data-contact-select-all]");
    const rows = [...document.querySelectorAll('input[form="contact-selection"][name="selected"]')];
    const submit = contactSelection.querySelector("button");
    function refreshSelection() {
        const count = rows.filter(row => row.checked).length;
        all.checked = count === rows.length;
        all.indeterminate = count > 0 && !all.checked;
        submit.disabled = count === 0;
    }
    all.hidden = false;
    all.addEventListener("change", () => {
        rows.forEach(row => { row.checked = all.checked; });
        refreshSelection();
    });
    rows.forEach(row => row.addEventListener("change", refreshSelection));
    refreshSelection();
}
