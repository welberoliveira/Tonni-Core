const certificateForm = document.querySelector('[data-certificate-form]');

if (certificateForm) {
    const sections = [...certificateForm.querySelectorAll('[data-certificate-step]')];
    const steps = certificateForm.querySelector('[data-certificate-steps]');
    const previous = certificateForm.querySelector('[data-certificate-back]');
    const next = certificateForm.querySelector('[data-certificate-next]');
    const review = certificateForm.querySelector('[data-certificate-review]');
    const worker = certificateForm.querySelector('select[name="Input.Worker"]');
    const kind = certificateForm.querySelector('[name="Input.Kind"]');
    const from = certificateForm.querySelector('[name="Input.StartsOn"]');
    const to = certificateForm.querySelector('[name="Input.EndsOn"]');
    const counted = certificateForm.querySelector('input[type=checkbox][name="Input.CountsAsAbsence"]');
    const classification = certificateForm.querySelector('[name="Input.Classification"]');
    const group = certificateForm.querySelector('[name="Input.ClassificationGroup"]');
    const file = certificateForm.querySelector('[name="Document"]');
    let position = 0;
    let absenceChosen = false;

    function reportErrors(section) {
        to.setCustomValidity(from.value && to.value && to.value < from.value
            ? 'O fim do período deve ser igual ou posterior ao início.' : '');
        classification.setCustomValidity(group.value.trim() && !classification.value.trim()
            ? 'Informe o CID referente ao grupo.' : '');
        const invalid = [...section.querySelectorAll('input, select, textarea')].find(control => !control.checkValidity());
        if (!invalid) return false;
        showStep(sections.indexOf(section), false);
        invalid.reportValidity();
        return true;
    }

    function displayDate(value) {
        return value ? value.split('-').reverse().join('/') : 'Não informada';
    }

    function fillReview() {
        const issued = certificateForm.querySelector('[name="Input.IssuedOn"]');
        const issuer = certificateForm.querySelector('[name="Input.Issuer"]');
        const days = (Date.parse(to.value) - Date.parse(from.value)) / 86400000 + 1;
        review.querySelector('[data-review-worker]').textContent = worker.selectedOptions[0]?.text ?? 'Selecione o trabalhador';
        review.querySelector('[data-review-kind]').textContent = kind.value;
        review.querySelector('[data-review-issued]').textContent = displayDate(issued.value);
        review.querySelector('[data-review-issuer]').textContent = issuer.value.trim() || 'Não informado';
        review.querySelector('[data-review-classification]').textContent = [classification.value.trim(), group.value.trim()].filter(Boolean).join(' · ') || 'Não informada';
        review.querySelector('[data-review-period]').textContent = displayDate(from.value) + ' a ' + displayDate(to.value);
        review.querySelector('[data-review-days]').textContent = counted.checked && days > 0 ? String(days) : '0';
        const attachment = review.querySelector('[data-review-file]');
        attachment.textContent = [attachment.dataset.existing, file.files[0]?.name].filter(Boolean).join(', ') || 'Nenhum';
    }

    function showStep(index, focus = true) {
        position = index;
        sections.forEach((section, offset) => { section.hidden = offset !== index; });
        [...steps.children].forEach((step, offset) => {
            if (offset === index) step.setAttribute('aria-current', 'step');
            else step.removeAttribute('aria-current');
        });
        previous.hidden = index === 0;
        next.hidden = index === sections.length - 1;
        if (next.hidden) fillReview();
        if (focus) sections[index].querySelector('legend').focus();
    }

    function advance() {
        if (position < sections.length - 1 && !reportErrors(sections[position])) showStep(position + 1);
    }

    certificateForm.noValidate = true;
    steps.hidden = review.hidden = false;
    previous.addEventListener('click', () => {
        if (position > 0) showStep(position - 1);
    });
    next.addEventListener('click', advance);
    certificateForm.addEventListener('submit', event => {
        if (position < sections.length - 1) {
            event.preventDefault();
            advance();
        } else if (sections.some(reportErrors)) {
            event.preventDefault();
        }
    });
    counted.addEventListener('change', () => { absenceChosen = true; });
    kind.addEventListener('change', () => {
        if (!absenceChosen && certificateForm.dataset.certificateNew === 'true') counted.checked = kind.selectedIndex === 0;
    });
    showStep(0, false);

    const lookup = certificateForm.querySelector('[data-certificate-worker-lookup]');
    if (lookup) {
        const mode = lookup.querySelector('[data-certificate-worker-mode]');
        const query = lookup.querySelector('[data-certificate-worker-query]');
        const search = lookup.querySelector('[data-certificate-worker-submit]');
        const reset = lookup.querySelector('[data-certificate-worker-reset]');
        const feedback = lookup.querySelector('[data-certificate-worker-feedback]');
        const initial = [...worker.options].filter(option => option.value).map(option => ({ id: option.value, label: option.text }));
        let pending;

        function replaceChoices(items) {
            const current = worker.value;
            worker.replaceChildren(new Option('Selecione', ''), ...items.map(item => new Option(item.label, item.id)));
            if (items.some(item => item.id === current)) worker.value = current;
        }

        async function findWorker() {
            pending?.abort();
            const text = query.value.trim();
            const byCpf = mode.value === 'cpf';
            if (!text || (!byCpf && text.length < 2)) {
                feedback.textContent = byCpf ? 'Informe o CPF completo.' : 'Digite ao menos dois caracteres do nome ou da matrícula.';
                query.focus();
                return;
            }
            const request = new AbortController();
            pending = request;
            search.disabled = true;
            feedback.textContent = 'Consultando trabalhadores…';
            try {
                const response = await fetch(certificateForm.dataset.workerSearch, {
                    method: 'POST', cache: 'no-store', signal: request.signal,
                    headers: {
                        'Content-Type': 'application/json',
                        'X-Tonni-CSRF': certificateForm.querySelector('[name="__RequestVerificationToken"]').value
                    },
                    body: JSON.stringify({ query: text, byCpf })
                });
                const data = await response.json();
                if (!response.ok) {
                    feedback.textContent = data.title || 'A consulta ficou indisponível.';
                    return;
                }
                replaceChoices(data);
                feedback.textContent = data.length === 0 ? 'Nenhum trabalhador encontrado.' : data.length === 1
                    ? '1 trabalhador encontrado. Selecione na lista.' : data.length === 50
                        ? '50 trabalhadores encontrados. Refine a busca se necessário.' : `${data.length} trabalhadores encontrados. Selecione na lista.`;
                if (data.length > 0) worker.focus();
            } catch (error) {
                if (error.name !== 'AbortError') feedback.textContent = 'A consulta ficou indisponível. Tente novamente.';
            } finally {
                if (pending === request) {
                    if (byCpf) query.value = '';
                    search.disabled = false;
                }
            }
        }

        function clearLookup() {
            pending?.abort();
            pending = null;
            query.value = '';
            search.disabled = false;
            replaceChoices(initial);
            feedback.textContent = 'Selecione um trabalhador ou refine a lista pela busca.';
        }

        function updateMode() {
            clearLookup();
            query.type = mode.value === 'cpf' ? 'password' : 'search';
            query.inputMode = mode.value === 'cpf' ? 'numeric' : 'search';
            query.maxLength = mode.value === 'cpf' ? 20 : 150;
        }

        lookup.hidden = false;
        mode.addEventListener('change', updateMode);
        reset.addEventListener('click', clearLookup);
        search.addEventListener('click', findWorker);
        query.addEventListener('keydown', event => {
            if (event.key !== 'Enter') return;
            event.preventDefault();
            findWorker();
        });
    }
}
