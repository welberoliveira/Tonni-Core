for (const form of document.querySelectorAll("[data-supplier-batch]")) {
    const all = form.querySelector("[data-supplier-select-all]");
    if (!all) continue;
    const choices = [...form.querySelectorAll('input[name="selected"]')];
    const actions = form.querySelectorAll('button[type="submit"]');

    function update() {
        const count = choices.filter(choice => choice.checked).length;
        all.checked = count === choices.length;
        all.indeterminate = count > 0 && count < choices.length;
        for (const action of actions) action.disabled = count === 0;
    }

    all.addEventListener("change", () => {
        for (const choice of choices) choice.checked = all.checked;
    });
    form.addEventListener("change", update);
    update();
}
