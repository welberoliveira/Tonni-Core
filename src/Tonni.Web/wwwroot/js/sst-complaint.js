const complaintForm = document.querySelector("[data-complaint-form]");
if (complaintForm) {
    const category = complaintForm.querySelector("[data-complaint-category]");
    const statement = complaintForm.querySelector("[data-complaint-statement]");
    const preview = complaintForm.querySelector("[data-complaint-preview]");
    const displayCategory = complaintForm.querySelector("[data-complaint-preview-category]");
    const displayText = complaintForm.querySelector("[data-complaint-preview-text]");
    const resetPreview = () => { preview.hidden = true; };
    complaintForm.querySelector("[data-complaint-review]").addEventListener("click", () => {
        if (!category.reportValidity() || !statement.reportValidity()) return;
        displayCategory.textContent = category.options[category.selectedIndex].textContent;
        displayText.textContent = statement.value;
        preview.hidden = false;
        preview.scrollIntoView({ block: "nearest" });
    });
    category.addEventListener("change", resetPreview);
    statement.addEventListener("input", resetPreview);
}
