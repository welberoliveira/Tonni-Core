for (const field of document.querySelectorAll("[data-climate-expense-supplier]")) {
    const form = field.closest("form");
    const kind = form.querySelector('select[name="Input.Kind"]');
    const supplier = field.querySelector("select");
    const client = form.querySelector("[data-climate-bill-client]");
    const order = form.querySelector('[name="Input.OrderId"]');
    const contract = form.querySelector('select[name="Input.ContractId"]');

    function update() {
        const expense = kind.value === "Despesa";
        field.hidden = !expense;
        supplier.disabled = !expense;
        if (client) client.required = !expense || supplier.selectedIndex < 1 || Boolean(order?.value || contract?.value);
    }
    form.addEventListener("change", update);
    update();
}
