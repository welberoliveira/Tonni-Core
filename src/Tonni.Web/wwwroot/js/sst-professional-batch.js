const professionalBatch = document.querySelector('#professional-batch');

if (professionalBatch) {
    const selectAll = professionalBatch.querySelector('[data-professional-select-all]');
    const choices = [...professionalBatch.elements].filter(field => field.name === 'selecionados');
    const submit = professionalBatch.querySelector('button[type="submit"]');
    const countLabel = professionalBatch.querySelector('[data-professional-count]');

    function refreshProfessionalSelection() {
        const count = choices.filter(choice => choice.checked).length;
        selectAll.checked = count === choices.length;
        selectAll.indeterminate = count > 0 && count < choices.length;
        submit.disabled = count === 0;
        countLabel.textContent = count === 1 ? '1 profissional selecionado' : count + ' profissionais selecionados';
    }

    for (const choice of choices) choice.addEventListener('change', refreshProfessionalSelection);
    selectAll.addEventListener('change', () => {
        for (const choice of choices) choice.checked = selectAll.checked;
        refreshProfessionalSelection();
    });
    refreshProfessionalSelection();
}
