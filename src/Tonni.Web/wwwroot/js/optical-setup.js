"use strict";
document.querySelectorAll("[data-store-setup]").forEach(header=>{
    const form=header.closest("form");
    const field=key=>form.elements.namedItem("f."+key);
    const next=form.querySelector("[data-store-next]");
    const back=form.querySelector("[data-store-back]");
    const skip=form.querySelector("[data-store-skip]");
    const submit=form.querySelector("button[type=submit]");
    const controls=Array.from(form.querySelectorAll('.expansion-grid [name^="f."]'));
    const second=controls.slice(controls.indexOf(field("equipeTipo")));
    function show(preferences) {
        controls.forEach(control=>control.closest("label").hidden=second.includes(control)!==preferences);
        next.hidden=preferences;
        back.hidden=submit.hidden=!preferences;
        skip.hidden=!preferences || header.dataset.creating!=="yes";
        const title=header.querySelector("h2");
        title.textContent=preferences?"2 de 2 · Rotina, menu e indicadores":"1 de 2 · Sua ótica";
        if(preferences)title.focus();
    }
    const advance=()=>{if(form.reportValidity())show(true);};
    next.addEventListener("click",advance);
    back.addEventListener("click",()=>{show(false);field("nome").focus();});
    skip.addEventListener("click",()=>{
        for(const control of second) {
            if(control.type==="checkbox")control.checked=false;
            else control.value="";
        }
        form.requestSubmit(submit);
    });
    form.addEventListener("submit",event=>{
        if(!next.hidden){event.preventDefault();advance();}
    });
    const cep=field("cep");
    cep.inputMode="numeric";
    cep.pattern="[0-9]{5}-?[0-9]{3}";
    cep.title="Informe oito dígitos, com ou sem hífen.";
    field("uf").maxLength=2;
    field("whatsapp").inputMode="tel";
    cep.addEventListener("input",()=>{
        const digits=cep.value.replace(/\D/g,"");
        const location=Array.from(header.querySelectorAll("[data-cep]")).find(item=>item.dataset.cep===digits);
        let suggested=false;
        for(const [key,part] of Object.entries({logradouro:"street",bairro:"district",cidade:"city",uf:"state"})){
            const control=field(key);
            if(control.value && control.dataset.suggestion!==control.value)continue;
            control.value=control.dataset.suggestion=location?.dataset[part]??"";
            if(control.value)suggested=true;
        }
        header.querySelector("[data-address-message]").textContent=suggested?
            "Endereço sugerido pelo cadastro local. Confira antes de continuar.":"";
    });
    show(false);
});
