const sequence = document.querySelector("[data-water-route-sequence]");
for (const button of document.querySelectorAll("[data-water-route-add]")) {
    button.addEventListener("click", () => {
        if (!sequence) return;
        const code = button.dataset.waterRouteAdd;
        const existingCodes = sequence.value.split("\n").map(line => line.split("|")[0].trim().toUpperCase());
        if (!existingCodes.includes(code)) sequence.value = [sequence.value.trim(), code].filter(Boolean).join("\n");
        sequence.focus();
    });
}
