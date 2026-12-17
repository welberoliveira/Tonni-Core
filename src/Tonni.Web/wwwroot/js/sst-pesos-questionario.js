for (const question of document.querySelectorAll('[data-weight-question]')) {
    const kind = question.querySelector('[data-question-kind]');
    if (!kind) continue;
    const groups = question.querySelectorAll('[data-weight-kind]');
    function showOptions() {
        for (const group of groups) {
            const visible = kind.value === group.dataset.weightKind;
            group.hidden = !visible;
            group.disabled = !visible;
        }
    }
    kind.addEventListener('change', showOptions);
    showOptions();
}
