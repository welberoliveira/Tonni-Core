for (const collection of document.querySelectorAll('[data-portal-collection]')) {
    const rows = collection.querySelector('[data-portal-rows]');
    const template = collection.querySelector('template');
    const add = collection.querySelector('[data-portal-add]');

    function updateRows() {
        const count = rows.children.length;
        add.disabled = count >= 20;
        Array.from(rows.children).forEach((row, index) => {
            row.querySelector('[data-portal-position]').textContent = index + 1;
            row.querySelector('[data-portal-remove]').disabled = count <= 1;
            for (const field of row.querySelectorAll('[name]')) {
                const suffix = field.name.slice(field.name.lastIndexOf('.'));
                field.name = 'Input.' + collection.dataset.portalCollection + '[' + index + ']' + suffix;
            }
        });
    }

    add.addEventListener('click', () => {
        if (rows.children.length >= 20) return;
        rows.append(template.content.cloneNode(true));
        updateRows();
        rows.lastElementChild.querySelector('input').focus();
    });
    rows.addEventListener('click', (event) => {
        const remove = event.target.closest('[data-portal-remove]');
        if (!remove || rows.children.length <= 1) return;
        remove.closest('fieldset').remove();
        updateRows();
        add.focus();
    });
    updateRows();
}
