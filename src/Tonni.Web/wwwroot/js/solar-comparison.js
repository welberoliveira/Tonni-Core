for (const form of document.querySelectorAll("[data-solar-comparison]")) {
    const options = [...form.querySelectorAll("[data-comparison-option]")];
    const add = form.querySelector("[data-add-comparison]");
    const refresh = () => {
        add.hidden = options.every(option => !option.hidden);
    };
    for (const option of options) {
        const inputs = [...option.querySelectorAll("input, select")];
        option.hidden = option.dataset.optional === "sim" && inputs.every(input => !input.value);
        option.querySelector("[data-remove-comparison]")?.addEventListener("click", () => {
            for (const input of inputs) input.value = "";
            option.hidden = true;
            refresh();
            add.focus();
        });
    }
    add.addEventListener("click", () => {
        const option = options.find(item => item.hidden);
        if (!option) return;
        option.hidden = false;
        refresh();
        option.querySelector("select").focus();
    });
    refresh();
}
