(() => {
    const root = document.querySelector("[data-research]");
    if (!root) return;
    const parties = root.querySelector("[data-party]");
    if (parties) {
        const {tipo,termo,uf} = parties.elements;
        function typeChanged() {
            const byLawyer = tipo.value === "oab";
            parties.querySelector("[data-uf]").hidden = !byLawyer;
            uf.required = byLawyer;
            uf.disabled = !byLawyer;
            termo.placeholder = byLawyer ? "Número da inscrição" :
                tipo.value === "nome" ? "Nome ou parte do nome" : "CPF ou CNPJ";
        }
        tipo.addEventListener("change",typeChanged);
        typeChanged();
    }

    const form = root.querySelector("[data-vehicle]");
    if (form) {
        const {modo,processo,documento,confirmar} = form.elements;
        function fill() {
            documento.value = processo.selectedOptions[0]?.dataset.document ?? "";
            confirmar.checked = false;
        }
        function modeChanged() {
            const manual = modo.value === "registro";
            const local = modo.value === "historico";
            const fields = form.querySelector("[data-manual]");
            fields.hidden = !manual;
            for (const field of fields.querySelectorAll("input,textarea")) {
                field.disabled = !manual;
                field.required = manual && ["origem","protocolo","data"].includes(field.name);
            }
            form.querySelector("[data-confirm]").hidden = local;
            confirmar.checked = false;
            confirmar.disabled = local;
            confirmar.required = !local;
            form.querySelector("[data-consent]").textContent = manual ?
                "Confirmo que o escritório obteve este retorno com autorização para o processo selecionado." :
                "Autorizo o envio do CPF ou CNPJ à fonte selecionada para a finalidade deste processo.";
            form.querySelector("button").textContent = manual ? "Registrar retorno" :
                local ? "Consultar histórico" : "Consultar na fonte";
        }
        processo.addEventListener("change",fill);
        modo.addEventListener("change",modeChanged);
        modeChanged();
    }
    const target = root.querySelector("[data-focus]:not([data-history]), [data-history][data-focus=yes]");
    if (target) {
        target.focus({preventScroll:true});
        target.scrollIntoView({block:"start"});
    }
})();
