const form = document.querySelector("[data-monitoring-offer]");
const plan = form?.querySelector("#Input_Plan");

if (plan) {
    const points = [...form.querySelectorAll('input[name="Input.Points"]')];
    const options = [...plan.options].filter(option => option.dataset.limit);
    const message = form.querySelector("#monitoring-plan-status");
    const submit = form.querySelector('button[type="submit"]');
    const legacy = form.dataset.legacy === "true";

    function update() {
        const count = points.filter(point => point.checked).length;
        const eligible = options.filter(option => count > 0 && Number(option.dataset.limit) >= count);
        for (const option of options) option.disabled = !eligible.includes(option);

        if (plan.selectedOptions[0]?.disabled || (!plan.value && !legacy)) plan.value = eligible[0]?.value ?? "";
        submit.disabled = count === 0 || (!legacy && eligible.length === 0);

        if (count === 0) message.textContent = "Marque os pontos para ver os planos disponíveis.";
        else if (eligible.length === 0) message.textContent = legacy
            ? "Os planos disponíveis não comportam a seleção. A tarifa por ponto continua disponível."
            : "Os planos disponíveis não comportam todos os pontos selecionados.";
        else message.textContent = `Sugestão para ${count} ponto(s): ${eligible[0].textContent}.`;
    }

    for (const point of points) point.addEventListener("change", update);
    update();
}
