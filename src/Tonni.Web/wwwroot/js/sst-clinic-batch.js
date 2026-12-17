const clinicalBatch = document.querySelector('[data-clinic-batch]');
if (clinicalBatch) {
    const all = clinicalBatch.querySelector('[data-clinic-select-all]');
    const choices = [...clinicalBatch.querySelectorAll('input[name="selecionados"]:enabled')];
    const message = clinicalBatch.querySelector('[data-clinic-selection]');
    const submit = clinicalBatch.querySelector('[type="submit"]');
    const status = clinicalBatch.querySelector('[name="situacaoLote"]');

    function refresh() {
        const count = choices.filter(choice => choice.checked).length;
        all.checked = choices.length > 0 && count === choices.length;
        all.indeterminate = count > 0 && count < choices.length;
        all.disabled = choices.length === 0;
        submit.disabled = count === 0 || !status.value;
        message.textContent = count === 1 ? '1 atendimento selecionado' : count + ' atendimentos selecionados';
    }

    all.addEventListener('change', () => {
        for (const choice of choices) choice.checked = all.checked;
    });
    clinicalBatch.addEventListener('change', refresh);
    refresh();
}
