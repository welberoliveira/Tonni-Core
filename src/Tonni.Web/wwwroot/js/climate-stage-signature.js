import { signaturePad } from "./field-form.js";

const group = document.querySelector("[data-climate-signature]");
if (group) {
    const input = group.querySelector('input[type="hidden"]');
    const confirm = group.querySelector("[data-confirm-signature]");
    const status = group.querySelector("[data-signature-status]");
    let drawing = false;
    const pad = signaturePad(null, changed => {
        drawing = changed;
        input.value = "";
        confirm.disabled = !drawing;
        status.textContent = drawing ? "Confirme o desenho antes de registrar a etapa." : "Área de assinatura limpa.";
    });
    group.querySelector("[data-signature-pad]").append(pad.canvas);
    group.querySelector("[data-signature-actions]").prepend(pad.clear);
    confirm.addEventListener("click", () => {
        input.value = pad.data() || "";
        if (!input.value) return;
        confirm.disabled = true;
        status.textContent = "Assinatura confirmada.";
    });
    group.closest("form").addEventListener("submit", event => {
        if (event.submitter?.formNoValidate || input.value || (!drawing && group.dataset.required !== "true")) return;
        event.preventDefault();
        status.textContent = "Desenhe e confirme a assinatura antes de registrar a etapa.";
        group.scrollIntoView({ block: "nearest" });
        (confirm.disabled ? pad.clear : confirm).focus();
    });
}
