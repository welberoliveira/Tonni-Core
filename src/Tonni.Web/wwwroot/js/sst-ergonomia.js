const ergonomicForm = document.querySelector('[data-ergonomic-form]');

if (ergonomicForm) {
    const rows = ergonomicForm.querySelector('[data-ergonomic-findings]');
    const template = ergonomicForm.querySelector('[data-finding-template]');
    const addButton = ergonomicForm.querySelector('[data-add-finding]');
    const group = ergonomicForm.querySelector('[data-ergonomic-group]');
    const kind = ergonomicForm.querySelector('[data-ergonomic-kind]');
    const professional = ergonomicForm.querySelector('[data-ergonomic-professional]');
    const preliminaryLabel = ergonomicForm.querySelector('[data-ergonomic-preliminary]');
    const preliminary = preliminaryLabel.querySelector('select');
    const presentation = ergonomicForm.querySelector('[data-ergonomic-presentation]');
    let nextIndex = rows.children.length;

    function restrict(select, isAllowed) {
        for (const option of select.options) {
            option.disabled = option.value !== '' && !isAllowed(option);
            option.hidden = option.disabled;
        }
        if (select.selectedOptions[0]?.disabled) select.value = '';
    }

    function refresh() {
        const employer = group.selectedOptions[0]?.dataset.employer;
        restrict(professional, option => !employer || !option.dataset.employer || option.dataset.employer === employer);
        preliminaryLabel.hidden = !kind.value.includes('(AET)');
        if (preliminaryLabel.hidden) preliminary.value = '';
        restrict(preliminary, option => !group.value || option.dataset.group === group.value);
        presentation.hidden = presentation.disabled = kind.value !== presentation.dataset.ergonomicPresentation;
        for (const category of rows.querySelectorAll('[data-finding-category]')) {
            restrict(category, option => kind.value !== 'Avaliação psicossocial' || option.value === 'Psicossocial');
        }
        addButton.disabled = rows.children.length >= Number(ergonomicForm.dataset.max);
    }

    addButton.addEventListener('click', () => {
        const row = template.content.cloneNode(true);
        const index = `extra${nextIndex++}`;
        for (const element of row.querySelectorAll('[name]')) {
            element.name = element.name.replace('__indice__', index);
            if (element.name === 'Input.Findings.index') element.value = index;
        }
        rows.append(row);
        refresh();
        rows.lastElementChild.querySelector('input:not([type="hidden"])').focus();
    });
    rows.addEventListener('click', event => {
        const button = event.target.closest('[data-remove-finding]');
        if (!button) return;
        button.closest('[data-ergonomic-finding]').remove();
        refresh();
        addButton.focus();
    });
    group.addEventListener('change', refresh);
    kind.addEventListener('change', refresh);
    refresh();
}
