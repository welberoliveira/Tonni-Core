"use strict";
// Dois links abertos na mesma guia só mudam o fragmento. Uma nova página
// obtém o formulário e o antiforgery da sessão atual antes da consulta.
if(document.body.classList.contains("ot-public")){
    window.addEventListener("hashchange",()=>{
        if(location.hash.length>1) location.replace(location.pathname+"?consulta=1"+location.hash);
    });
}
const lookup=document.querySelector("[data-lookup]");
if(lookup){
    const field=lookup.elements.pedido;
    lookup.addEventListener("submit",()=>{field.value=field.value.trim().split("#").at(-1);});
    if(location.hash.length>1){
        field.value=location.hash.slice(1);
        history.replaceState(null,"",location.pathname);
        lookup.requestSubmit();
    }
}
document.querySelector("[data-copy-tracking]")?.addEventListener("click",async ()=>{
    const input=document.querySelector("[data-tracking-url]");
    const feedback=document.querySelector("[data-copy-feedback]");
    try {
        await navigator.clipboard.writeText(input.value);
        feedback.textContent="Link copiado.";
    } catch {
        input.focus();
        input.select();
        feedback.textContent="Link selecionado. Use a opção de copiar do seu dispositivo.";
    }
});
document.querySelector("[data-print-tracking]")?.addEventListener("click",()=>{
    const label=document.querySelector(".ot-code").cloneNode(true);
    document.body.append(label);
    document.body.classList.add("ot-print");
    try { window.print(); } finally {
        document.body.classList.remove("ot-print");
        label.remove();
    }
});
