const reportSettings = document.querySelector("[data-report-settings]");
if (reportSettings) {
    const sections = reportSettings.querySelector("[data-report-sections]");
    const preview = reportSettings.querySelector("[data-report-preview]");
    const footer = reportSettings.querySelector("[data-report-footer]");
    const previewFooter = reportSettings.querySelector("[data-report-preview-footer]");
    const status = reportSettings.querySelector("[data-report-status]");
    let dragged;

    const update = () => {
        const rows = Array.from(sections.children);
        const headings = [];
        for (const [index, section] of rows.entries()) {
            const key = section.querySelector("[data-report-key]");
            const enabled = section.querySelector("[data-report-enabled]");
            key.name = "Input.Sections[" + index + "].Key";
            enabled.name = "Input.Sections[" + index + "].Enabled";
            section.querySelector("[data-report-move='-1']")?.toggleAttribute("disabled", index === 0);
            section.querySelector("[data-report-move='1']")?.toggleAttribute("disabled", index === rows.length - 1);
            if (enabled.checked) {
                const item = document.createElement("li");
                item.textContent = section.dataset.label;
                headings.push(item);
            }
        }
        preview.replaceChildren(...headings);
        previewFooter.textContent = footer.value;
    };
    const move = (item, target, after) => {
        if (!item || !target || item === target) return;
        sections.insertBefore(item, after ? target.nextElementSibling : target);
        update();
        status.textContent = item.dataset.label + " movida para a posição " + (Array.from(sections.children).indexOf(item) + 1) + ".";
    };
    sections.addEventListener("change", update);
    footer.addEventListener("input", update);
    sections.addEventListener("click", event => {
        const button = event.target.closest("[data-report-move]");
        if (!button) return;
        const section = button.closest("[data-report-section]");
        const down = button.dataset.reportMove === "1";
        move(section, down ? section.nextElementSibling : section.previousElementSibling, down);
        const focus = button.disabled ? section.querySelector("[data-report-move]:not(:disabled)") : button;
        focus?.focus();
    });
    sections.addEventListener("dragstart", event => {
        dragged = event.target.closest("[data-report-section]");
        if (dragged && event.dataTransfer) {
            event.dataTransfer.effectAllowed = "move";
            event.dataTransfer.setData("text/plain", dragged.dataset.label);
        }
    });
    sections.addEventListener("dragover", event => {
        if (dragged && event.target.closest("[data-report-section]")) event.preventDefault();
    });
    sections.addEventListener("drop", event => {
        const target = event.target.closest("[data-report-section]");
        if (!dragged || !target) return;
        event.preventDefault();
        const bounds = target.getBoundingClientRect();
        move(dragged, target, event.clientY > bounds.top + bounds.height / 2);
        dragged = undefined;
    });
    sections.addEventListener("dragend", () => { dragged = undefined; });
    update();
}
