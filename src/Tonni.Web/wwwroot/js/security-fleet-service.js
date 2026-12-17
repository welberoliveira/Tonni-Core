for (const form of document.querySelectorAll("[data-fleet-service]")) {
    const kind = form.querySelector("[data-fleet-kind]");
    const liters = form.querySelector("[data-fleet-liters]");
    const cost = form.querySelector("[data-fleet-cost]");
    const reading = form.querySelector("[data-fleet-reading]");

    function show(label, visible, required = false) {
        if (!label) return;
        const input = label.querySelector("input");
        label.hidden = !visible;
        input.disabled = !visible;
        input.required = required;
    }

    function update() {
        const fuel = kind.value === "abastecimento";
        const review = kind.value === "revisao";
        show(liters, fuel, fuel);
        show(cost, !review);
        if (reading) reading.required = !review;
    }
    kind.addEventListener("change", update);
    update();
}
