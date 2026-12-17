const inspectionReport = document.querySelector("[data-inspection-report]");
if (inspectionReport) {
    const site = inspectionReport.querySelector("[data-report-site]");
    const sector = inspectionReport.querySelector("[data-report-sector]");

    function updateSectors() {
        for (const group of sector.querySelectorAll("optgroup")) {
            group.hidden = group.disabled = group.dataset.site !== site.value;
        }
        if (sector.selectedOptions[0]?.parentElement.disabled) sector.selectedIndex = 0;
    }

    site.addEventListener("change", updateSectors);
    updateSectors();
}
