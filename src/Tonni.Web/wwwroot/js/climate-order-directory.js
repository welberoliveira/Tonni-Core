const form = document.querySelector('[data-order-closing-selection]');
const master = document.querySelector('[data-select-order-page]');
if (form && master) {
    const orders = [...form.elements].filter(field => field.name === 'selecionada');
    const submit = form.querySelector('button[type="submit"]');
    const update = () => {
        const selected = orders.filter(order => order.checked).length;
        master.checked = selected === orders.length;
        master.indeterminate = selected > 0 && selected < orders.length;
        submit.disabled = selected === 0;
    };
    master.addEventListener('change', () => {
        for (const order of orders) order.checked = master.checked;
        update();
    });
    for (const order of orders) order.addEventListener('change', update);
    update();
}
