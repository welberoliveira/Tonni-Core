const workerSheetSelection = document.getElementById("worker-ppe-selection");
if (workerSheetSelection) {
    const limit = Number(workerSheetSelection.dataset.limit);
    const choices = Array.from(workerSheetSelection.elements).filter(element => element.name === "trabalhador");
    const button = workerSheetSelection.querySelector("button");
    const counter = workerSheetSelection.querySelector("output");

    function refreshWorkerSelection() {
        const selected = choices.filter(choice => choice.checked).length;
        button.disabled = selected === 0;
        counter.textContent = selected ? `${selected} de ${limit} selecionados` : "";
        for (const choice of choices) choice.disabled = !choice.checked && selected >= limit;
    }

    choices.forEach(choice => choice.addEventListener("change", refreshWorkerSelection));
    window.addEventListener("pageshow", refreshWorkerSelection);
    refreshWorkerSelection();
}
