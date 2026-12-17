const pmocForm = document.querySelector('[data-pmoc-form]');
const pmocFields = pmocForm.querySelector('[data-pmoc-equipment]');
const pmocTemplate = document.querySelector('[data-pmoc-template]');
const pmocAdd = pmocForm.querySelector('[data-pmoc-add]');
const pmocLimit = Number(pmocForm.dataset.limit);

function updateEquipmentRows() {
    const rows = [...pmocFields.querySelectorAll('[data-pmoc-row]')];
    rows.forEach((row, index) => {
        row.querySelector('legend').textContent = 'Equipamento ' + (index + 1);
        for (const input of row.querySelectorAll('[data-field]')) {
            input.name = 'Input.Equipment[' + index + '].' + input.dataset.field;
            input.id = 'Input_Equipment_' + index + '__' + input.dataset.field;
        }
        const remove = row.querySelector('[data-pmoc-remove]');
        remove.hidden = rows.length === 1;
        remove.setAttribute('aria-label', 'Remover equipamento ' + (index + 1));
    });
    pmocAdd.hidden = rows.length >= pmocLimit;
}

pmocAdd.addEventListener('click', () => {
    pmocFields.append(pmocTemplate.content.cloneNode(true));
    updateEquipmentRows();
    pmocFields.lastElementChild.querySelector('input').focus();
});

pmocFields.addEventListener('click', event => {
    const remove = event.target.closest('[data-pmoc-remove]');
    if (!remove || pmocFields.childElementCount <= 1) return;
    remove.closest('[data-pmoc-row]').remove();
    updateEquipmentRows();
    pmocAdd.focus();
});

updateEquipmentRows();
