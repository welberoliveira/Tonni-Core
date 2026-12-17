"use strict";
for (const panel of document.querySelectorAll("[data-team-report]")) {
    panel.querySelector("[data-team-print]").addEventListener("click",()=>window.print());
    const period=panel.querySelector('select[name="periodo"]');
    if (!period) continue;
    function dates() {
        const active=period.value==="Intervalo";
        for (const label of panel.querySelectorAll("[data-team-date]")) {
            label.hidden=!active;
            label.querySelector("input").required=active;
            label.querySelector("input").disabled=!active;
        }
    }
    period.addEventListener("change",dates);
    dates();
}
