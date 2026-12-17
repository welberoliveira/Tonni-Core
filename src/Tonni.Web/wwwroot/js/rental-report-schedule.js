const reportView = document.querySelector("[data-rental-report-view]");

if (reportView?.form) {
    const filters = reportView.form.querySelectorAll("[data-rental-report-filter]");
    function updateReportFilters() {
        for (const filter of filters) {
            const enabled = filter.dataset.rentalReportFilter.split(" ").includes(reportView.value);
            filter.hidden = !enabled;
            if (filter instanceof HTMLOptionElement) {
                filter.disabled = !enabled;
                if (!enabled && filter.selected) filter.parentElement.value = "";
            } else {
                for (const control of filter.querySelectorAll("input, select")) control.disabled = !enabled;
            }
        }
    }
    reportView.addEventListener("change", updateReportFilters);
    updateReportFilters();
}
