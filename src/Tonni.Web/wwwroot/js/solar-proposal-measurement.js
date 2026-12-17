const viewMeasurement = document.querySelector("[data-solar-view-measurement]");
const pdfMeasurement = document.querySelector("[data-solar-pdf-measurement]");
const downloadProposal = document.querySelector("[data-solar-proposal-download]");

viewMeasurement?.requestSubmit();
downloadProposal?.addEventListener("submit", () => pdfMeasurement?.requestSubmit(), { once: true });
