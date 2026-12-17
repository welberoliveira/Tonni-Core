const permitForm = document.querySelector("[data-permit-form]");
if (permitForm) {
    const sites = permitForm.querySelector("[data-permit-site]");
    const risks = permitForm.querySelector("[data-permit-risk]");
    const activities = permitForm.querySelector("[data-permit-activity]");
    const controls = permitForm.querySelector("[data-permit-controls]");
    const copy = permitForm.querySelector("[data-permit-copy]");

    function filterRisks() {
        for (const option of risks.options) {
            option.hidden = Boolean(option.dataset.site && option.dataset.site !== sites.value);
            option.disabled = option.hidden;
        }
        if (risks.selectedOptions[0]?.disabled) risks.value = "";
    }
    function updateCopy() {
        copy.hidden = !activities.selectedOptions[0]?.dataset.controls;
    }
    sites.addEventListener("change", filterRisks);
    activities.addEventListener("change", updateCopy);
    copy.addEventListener("click", () => {
        const value = activities.selectedOptions[0]?.dataset.controls;
        if (value && (!controls.value.trim() || controls.value === value)) controls.value = value;
        else if (value && controls.value.length + value.length + 1 <= controls.maxLength) controls.value += "\n" + value;
        controls.focus();
    });
    filterRisks();
    updateCopy();
}
