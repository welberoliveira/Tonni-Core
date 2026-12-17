const inviteBatch = document.querySelector("#team-batch");
if (inviteBatch) {
    const all = document.querySelector("[data-team-select-all]");
    const rows = [...document.querySelectorAll('input[form="team-batch"][name="selected"]')];
    const submit = inviteBatch.querySelector("button");
    const update = () => {
        const selected = rows.filter(row => row.checked).length;
        all.checked = selected === rows.length;
        all.indeterminate = selected > 0 && !all.checked;
        submit.disabled = selected === 0;
    };
    all.hidden = false;
    all.addEventListener("change", () => {
        rows.forEach(row => { row.checked = all.checked; });
        update();
    });
    rows.forEach(row => row.addEventListener("change", update));
    update();
}
