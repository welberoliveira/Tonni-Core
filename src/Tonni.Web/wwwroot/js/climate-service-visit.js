"use strict";

import { signaturePad } from "./field-form.js";

const planner = document.querySelector("[data-group-visit]");
if (planner) {
    const client = planner.querySelector('[name="Input.Client"]');
    const place = planner.querySelector('[name="Input.Place"]');
    const places = Array.from(place.options ?? []).filter(option => option.dataset.client);
    const sections = Array.from(planner.querySelectorAll("[data-visit-choices]"));
    const refresh = () => {
        for (const option of places) {
            option.disabled = option.dataset.client !== client.value;
            option.hidden = option.disabled;
        }
        if (place.selectedOptions?.[0]?.disabled) place.value = "";
        for (const section of sections) {
            let available = false;
            for (const row of section.querySelectorAll("[data-visit-choice]")) {
                const choice = row.querySelector("input");
                const visible = row.dataset.client === client.value && row.dataset.place === place.value;
                row.hidden = !visible;
                choice.disabled = !visible;
                if (!visible) choice.checked = false;
                available ||= visible;
            }
            section.querySelector("[data-visit-empty]").hidden = available;
        }
    };
    client.addEventListener("change", refresh);
    place.addEventListener("change", refresh);
    planner.querySelector("[data-visit-clear]").addEventListener("click", () => {
        for (const choice of planner.querySelectorAll('input[type="checkbox"]')) choice.checked = false;
    });
    refresh();
}

const signing = document.querySelector("[data-group-visit-signature]");
if (signing) {
    const saved = signing.querySelector('[name="Closing.Signature"]');
    const confirm = signing.querySelector("[data-confirm-group-signature]");
    const status = signing.querySelector("[data-group-signature-status]");
    const pad = signaturePad(saved.value || null, drawn => {
        saved.value = "";
        confirm.disabled = !drawn;
        status.textContent = drawn ? "Confirme o desenho antes de concluir." : "Área de assinatura limpa.";
    });
    signing.querySelector("[data-group-signature-pad]").append(pad.canvas);
    signing.querySelector("[data-group-signature-actions]").prepend(pad.clear);
    if (saved.value) status.textContent = "Assinatura confirmada.";
    confirm.addEventListener("click", () => {
        saved.value = pad.data() ?? "";
        confirm.disabled = true;
        status.textContent = "Assinatura confirmada.";
    });
    signing.addEventListener("submit", event => {
        if (saved.value) return;
        event.preventDefault();
        status.textContent = "Desenhe e confirme a assinatura antes de concluir.";
        status.scrollIntoView({ block: "nearest" });
    });
}
