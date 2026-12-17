const signalBatch = document.querySelector('[data-signal-batch]');
if (signalBatch) {
    const allSignals = signalBatch.querySelector('[data-signal-all]');
    const signals = Array.from(signalBatch.querySelectorAll('input[name=Selected]'));
    if (allSignals && signals.length > 0) {
        const updateSignals = () => {
            const selected = signals.filter(row => row.checked).length;
            allSignals.checked = selected === signals.length;
            allSignals.indeterminate = selected > 0 && selected < signals.length;
            for (const row of signals) {
                const cpf = row.closest('tr')?.querySelector('[data-signal-cpf]');
                if (cpf) cpf.disabled = !row.checked;
            }
        };
        allSignals.hidden = false;
        allSignals.addEventListener('change', () => {
            for (const row of signals) row.checked = allSignals.checked;
            updateSignals();
        });
        for (const row of signals) row.addEventListener('change', updateSignals);
        updateSignals();
    }
}
