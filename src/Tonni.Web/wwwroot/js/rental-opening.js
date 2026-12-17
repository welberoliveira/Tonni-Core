const form = document.querySelector("[data-rental-opening]");
if (form) {
    const mode = form.querySelector("[data-rental-opening-mode]");
    const delivery = form.querySelector("[data-rental-opening-delivery]");
    const receiver = form.querySelector("[data-rental-opening-receiver]");
    const update = () => {
        const scheduled = mode.value !== "nao-agendada";
        delivery.hidden = !scheduled;
        for (const field of delivery.querySelectorAll("input, select")) field.disabled = !scheduled;
        receiver.hidden = mode.value !== "entregue";
        receiver.querySelector("input").disabled = receiver.hidden;
    };
    mode.addEventListener("change", update);
    update();
}
