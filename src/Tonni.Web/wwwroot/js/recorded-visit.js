"use strict";

import { signaturePad } from "./field-form.js";

const recordedVisit = document.querySelector("[data-recorded-visit]");
const visitClient = recordedVisit?.querySelector('select[name="Input.Client"]');
const visitEquipment = recordedVisit?.querySelector('select[name="Input.Equipment"]');
const visitPlace = recordedVisit?.querySelector('select[name="Input.Place"]');

if (visitClient && visitEquipment) {
    const options = Array.from(visitEquipment.options).filter(option => option.dataset.client);
    const places = visitPlace ? Array.from(visitPlace.options).filter(option => option.dataset.client) : [];
    function updateEquipment() {
        for (const option of places) {
            option.disabled = option.dataset.client !== visitClient.value;
            option.hidden = option.disabled;
        }
        if (visitPlace?.selectedOptions[0]?.disabled) visitPlace.value = "";
        const siteRequired = visitPlace?.required || Boolean(visitPlace?.value);
        for (const option of options) {
            option.disabled = option.dataset.client !== visitClient.value || (siteRequired && option.dataset.place !== visitPlace.value);
            option.hidden = option.disabled;
        }
        if (visitEquipment.selectedOptions[0]?.disabled) visitEquipment.value = "";
    }
    visitClient.addEventListener("change", updateEquipment);
    visitPlace?.addEventListener("change", updateEquipment);
    updateEquipment();
}

const parts = recordedVisit?.querySelector("[data-repair-parts]");
if (parts) {
    const list = parts.querySelector("[data-repair-part-list]");
    const template = parts.querySelector("[data-repair-part-template]");
    const add = parts.querySelector("[data-add-repair-part]");
    const limit = Number(parts.dataset.limit);
    function updateParts() {
        const rows = Array.from(list.querySelectorAll("[data-repair-part]"));
        rows.forEach((row, index) => {
            row.querySelectorAll("[data-repair-field]").forEach(field => {
                field.name = `Input.RepairParts[${index}].${field.dataset.repairField}`;
            });
        });
        add.disabled = rows.length >= limit;
    }
    add.addEventListener("click", () => {
        const row = template.content.cloneNode(true);
        const first = row.querySelector("input");
        list.append(row);
        updateParts();
        first.focus();
    });
    list.addEventListener("click", event => {
        const button = event.target.closest("[data-remove-repair-part]");
        if (!button) return;
        button.closest("[data-repair-part]").remove();
        updateParts();
        add.focus();
    });
    updateParts();
}

const signature = recordedVisit?.querySelector("[data-visit-signature]");
if (signature) {
    const saved = signature.querySelector('input[name="SignatureDrawing"]');
    const upload = signature.querySelector('input[name="Signature"]');
    const confirm = signature.querySelector("[data-confirm-signature]");
    const status = signature.querySelector("[data-signature-status]");
    let drawn = saved.value.startsWith("data:image/png;base64,");
    if (drawn) status.textContent = "Assinatura confirmada para esta visita.";

    const pad = signaturePad(drawn ? saved.value : null, hasDrawing => {
        if (drawn === hasDrawing && !saved.value) return;
        drawn = hasDrawing;
        saved.value = "";
        confirm.disabled = !drawn;
        status.textContent = drawn ? "Confirme o desenho antes de salvar." : "Área de assinatura limpa.";
    });
    signature.querySelector("[data-signature-pad]").append(pad.canvas);
    signature.querySelector("[data-signature-actions]").prepend(pad.clear);
    signature.querySelector("[data-signature-interface]").hidden = false;

    confirm.addEventListener("click", () => {
        const drawing = pad.data();
        if (!drawing) return;
        if (upload.files.length > 0) {
            status.textContent = "Remova o arquivo selecionado para confirmar o desenho.";
            return;
        }
        saved.value = drawing;
        confirm.disabled = true;
        status.textContent = "Assinatura confirmada para esta visita.";
    });

    recordedVisit.addEventListener("submit", event => {
        if (drawn && (!saved.value || upload.files.length > 0)) {
            event.preventDefault();
            status.textContent = upload.files.length > 0
                ? "Escolha uma assinatura desenhada ou uma imagem de assinatura." : "Confirme o desenho antes de salvar.";
            signature.scrollIntoView({ block: "nearest" });
        }
    });
}
