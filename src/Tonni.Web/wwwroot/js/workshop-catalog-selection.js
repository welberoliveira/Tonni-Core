document.addEventListener("change", (event) => {
    const choice = event.target.closest("[data-workshop-catalog]");
    const material = event.target.closest("[data-counter-item] [data-field='Material']");
    if (!choice && !material) return;
    const row = (choice ?? material).closest("fieldset");
    const description = row.querySelector("[data-workshop-description]");
    const price = row.querySelector("[data-workshop-price]");
    const category = row.querySelector("[data-workshop-kind]");
    const product = row.querySelector("[data-field='Material']");
    if (material) {
        const code = material.value.trim().toUpperCase();
        const option = [...(material.list?.options ?? [])].find((entry) => entry.value.toUpperCase() === code);
        const service = row.querySelector("[data-workshop-catalog]");
        if (option) {
            service.value = "";
            description.value = "";
            description.dataset.suggested = "";
        }
        if (!service.value) suggest(price, option?.dataset.price);
        return;
    }

    const option = choice.selectedOptions[0];
    if (choice.value && product) product.value = "";
    suggest(description, option?.dataset.name);
    suggest(price, option?.dataset.price);
    if (category && option?.dataset.kind) category.value = option.dataset.kind;
    if (description?.tagName === "TEXTAREA") {
        description.required = !choice.value;
        price.required = !choice.value || !option?.dataset.price && Boolean(option?.dataset.name);
    }
});

function suggest(input, value) {
    if (!input) return;
    if (!input.value || input.value === input.dataset.suggested) input.value = value ?? "";
    input.dataset.suggested = value ?? "";
}
