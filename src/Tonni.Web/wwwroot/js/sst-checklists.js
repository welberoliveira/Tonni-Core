const checklistBatch = document.getElementById("sst-checklist-batch");
if (checklistBatch) {
    const fields = [...checklistBatch.elements];
    const all = fields.find(field => field.hasAttribute("data-select-all"));
    const choices = fields.filter(field => field.name === "selecionados");
    const submit = checklistBatch.querySelector('button[type="submit"]');

    function updateSelection() {
        const selected = choices.filter(choice => choice.checked).length;
        all.checked = selected === choices.length;
        all.indeterminate = selected > 0 && selected < choices.length;
        submit.disabled = selected === 0;
    }

    all.addEventListener("change", () => {
        for (const choice of choices) choice.checked = all.checked;
        updateSelection();
    });
    for (const choice of choices) choice.addEventListener("change", updateSelection);
    updateSelection();
}
