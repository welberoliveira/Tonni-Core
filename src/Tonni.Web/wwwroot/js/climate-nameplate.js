for (const reader of document.querySelectorAll('[data-nameplate]')) {
    const form = reader.closest('form');
    const file = reader.querySelector('[data-nameplate-photo]');
    const read = reader.querySelector('[data-nameplate-read]');
    const report = reader.querySelector('[data-nameplate-status]');
    const review = reader.querySelector('[data-nameplate-review]');
    const options = reader.querySelector('[data-nameplate-options]');
    const apply = reader.querySelector('[data-nameplate-apply]');
    if (!form || !file || !read || !report || !review || !options || !apply) continue;

    let suggestions = [];
    const showStatus = message => {
        report.textContent = message;
        report.hidden = !message;
    };
    const clearReview = () => {
        suggestions = [];
        options.replaceChildren();
        review.hidden = true;
        apply.disabled = true;
    };
    const updateApply = () => { apply.disabled = !suggestions.some(item => item.check.checked); };
    const numeric = value => String(value).replace('.', ',');

    function add(label, shown, entries) {
        const changes = entries.map(([name, value]) => ({ field: form.elements.namedItem(name), value: String(value) }));
        if (changes.some(({ field, value }) => !field || field.disabled || field.readOnly ||
            (field instanceof HTMLSelectElement && !Array.from(field.options).some(option => option.value === value)))) return;

        const line = document.createElement('label');
        const check = document.createElement('input');
        const text = document.createElement('span');
        line.className = 'check';
        check.type = 'checkbox';
        check.checked = changes.every(({ field, value }) => !field.value || field.value === value);
        check.addEventListener('change', updateApply);
        text.textContent = label + ' · ' + shown;
        line.append(check, text);
        options.append(line);
        suggestions.push({ check, changes });
    }

    function showSuggestions(result) {
        if (result.model) {
            const label = [result.manufacturer, result.model].filter(Boolean).join(' · ');
            const modelField = form.elements.namedItem('Input.ModelId');
            const inCatalog = result.catalogModelId && modelField instanceof HTMLSelectElement &&
                Array.from(modelField.options).some(option => option.value === result.catalogModelId);
            if (inCatalog) add('Modelo do catálogo', result.catalogModel ?? label, [['Input.ModelId', result.catalogModelId]]);
            else add('Modelo para pesquisar', label, [['ModelPicker.Search', result.model]]);
        }
        if (result.serial) add('Série ou patrimônio', result.serial, [['Input.Serial', result.serial]]);
        if (result.ratedCapacity != null && result.ratedUnit) {
            add('Capacidade da plaqueta', numeric(result.ratedCapacity) + ' ' + result.ratedUnit,
                [['Equipment.RatedCapacity', numeric(result.ratedCapacity)], ['Equipment.RatedUnit', result.ratedUnit]]);
        }
        if (result.capacityBtu != null) add('Capacidade em BTU/h', String(result.capacityBtu), [['Input.Capacity', result.capacityBtu]]);
        if (result.refrigerant) add('Refrigerante', result.refrigerant, [['Input.Refrigerant', result.refrigerant]]);
        if (result.voltage) add('Tensão', result.voltage, [['Equipment.Voltage', result.voltage]]);
        if (result.current != null) add('Corrente elétrica', numeric(result.current) + ' A', [['Equipment.Current', numeric(result.current)]]);
        review.hidden = suggestions.length === 0;
        updateApply();
        showStatus(suggestions.length > 0 ? 'Confira as sugestões da plaqueta.' : 'Use uma foto com os dados técnicos legíveis ou preencha os campos.');
    }

    read.disabled = !file.files.length;
    file.addEventListener('change', () => {
        clearReview();
        showStatus('');
        read.disabled = !file.files.length;
    });
    read.addEventListener('click', async () => {
        const photo = file.files[0];
        if (!photo) return;
        clearReview();
        if (photo.size === 0 || photo.size > Number(reader.dataset.nameplateLimit)) {
            showStatus('Selecione uma imagem de até 8 MB.');
            return;
        }
        const token = form.elements.namedItem('__RequestVerificationToken')?.value;
        if (!token) {
            showStatus('Atualize a página para renovar a sessão do formulário.');
            return;
        }
        file.disabled = read.disabled = true;
        reader.setAttribute('aria-busy', 'true');
        showStatus('Lendo a foto da plaqueta…');
        try {
            const body = new FormData();
            body.append('foto', photo);
            const response = await fetch(reader.dataset.nameplateUrl, { method: 'POST', headers: { 'X-Tonni-CSRF': token }, body });
            const result = await response.json().catch(() => null);
            if (response.ok && result) showSuggestions(result);
            else if (response.status === 413) showStatus('Selecione uma imagem de até 8 MB.');
            else showStatus(result?.title || 'A leitura da foto falhou. Tente novamente ou preencha os campos.');
        } catch {
            showStatus('A leitura da foto falhou. Confira a conexão e tente novamente.');
        } finally {
            reader.removeAttribute('aria-busy');
            file.disabled = false;
            read.disabled = !file.files.length;
        }
    });
    form.addEventListener('input', event => {
        for (const { check, changes } of suggestions)
            if (changes.some(({ field, value }) => field === event.target && field.value && field.value !== value))
                check.checked = false;
        updateApply();
    });
    apply.addEventListener('click', () => {
        for (const { check, changes } of suggestions.filter(item => item.check.checked)) {
            for (const { field, value } of changes) {
                field.value = value;
                field.dispatchEvent(new Event('input', { bubbles: true }));
                field.dispatchEvent(new Event('change', { bubbles: true }));
            }
        }
        clearReview();
        showStatus('Dados aplicados. Revise o formulário antes de salvar.');
    });
}

