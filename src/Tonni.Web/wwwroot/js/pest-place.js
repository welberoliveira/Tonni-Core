const address = document.querySelector("[data-pest-address]");
if (address) {
    const form = address.form;
    const customer = form.elements.namedItem("Input.Client");
    const site = form.querySelector("[data-pest-site]");
    const siteLabel = form.querySelector("[data-pest-site-label]");
    const options = address.querySelectorAll("option[data-client]");
    const update = () => {
        for (const option of options) {
            const available = option.dataset.client === customer.value;
            option.hidden = option.disabled = !available;
            if (!available) option.selected = false;
        }
        if (address.selectedIndex < 0) address.selectedIndex = 0;
        const selected = Boolean(address.selectedOptions[0]?.dataset.client);
        siteLabel.hidden = selected;
        site.disabled = selected;
        site.required = !selected;
    };
    address.addEventListener("change", update);
    customer.addEventListener("change", update);
    update();
}
