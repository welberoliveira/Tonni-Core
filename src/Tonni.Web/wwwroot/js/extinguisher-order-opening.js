(() => {
    const opening = document.querySelector('[data-workshop-order-opening]');
    const client = opening?.closest('form')?.querySelector('[name="client"][data-client-filter]');
    const address = opening?.querySelector('[data-workshop-address]');
    const contact = opening?.querySelector('[data-workshop-contact]');
    const status = opening?.querySelector('[data-workshop-address-status]');
    if (!client || !address || !contact || !status) return;

    const showAddress = () => {
        status.textContent = address.value
            ? address.selectedOptions[0]?.dataset.address ?? ''
            : status.dataset.primaryAddress || 'O cliente não tem endereço principal cadastrado.';
    };
    address.addEventListener('change', showAddress);

    let request;
    client.addEventListener('change', async () => {
        request?.abort();
        address.options.length = 1;
        contact.options.length = 1;
        status.textContent = '';
        status.dataset.primaryAddress = '';
        if (!client.value) return;

        const pending = new AbortController();
        request = pending;
        status.textContent = 'Carregando dados do cliente…';
        const url = new URL(opening.dataset.optionsUrl, window.location.origin);
        url.searchParams.set('cliente', client.value);
        try {
            const response = await fetch(url, { signal: pending.signal, headers: { Accept: 'application/json' } });
            if (!response.ok) throw new Error();
            const choices = await response.json();
            if (request !== pending) return;
            for (const item of choices.addresses) {
                const option = new Option(item.name + ' · ' + item.address, item.id);
                option.dataset.address = item.address;
                address.add(option);
            }
            for (const item of choices.contacts) contact.add(new Option(item.name + ' · ' + item.phone, item.id));
            status.dataset.primaryAddress = choices.address;
            showAddress();
        } catch (error) {
            if (request === pending && error.name !== 'AbortError')
                status.textContent = 'Não foi possível carregar os contatos e endereços do cliente.';
        }
    });
})();
