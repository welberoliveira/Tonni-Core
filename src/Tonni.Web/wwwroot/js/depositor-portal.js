"use strict";
const stockLine=document.querySelector("#dp-stock");
if(stockLine){
    const lot=stockLine.form.elements.lote;
    const updateStock=()=>{
        stockLine.hidden=!lot.value;
        stockLine.textContent=lot.value?lot.selectedOptions[0].textContent:"";
    };
    lot.addEventListener("change",updateStock);
    updateStock();
}
const enter=document.querySelector("[data-dp-enter]");
if(enter){
    const input=enter.elements.acesso;
    enter.addEventListener("submit",()=>{input.value=input.value.trim().split("#").at(-1);});
    if(location.hash.length>1){
        input.value=location.hash.slice(1);
        history.replaceState(null,"",location.pathname);
        enter.requestSubmit();
    }
}
if(document.body.classList.contains("dp-public")){
    window.addEventListener("hashchange",()=>{ if(location.hash)location.replace(location.pathname+"?abrir=1"+location.hash); });
    window.addEventListener("pageshow",event=>{ if(event.persisted)location.replace(location.pathname); });
}
for(const button of document.querySelectorAll("[data-dp-copy]")){
    button.addEventListener("click",async()=>{
        const field=button.closest("section").querySelector("[data-dp-link]");
        try{
            await navigator.clipboard.writeText(field.value);
            button.textContent="Link copiado";
        }catch{
            field.select();
            button.textContent="Seleção pronta para copiar";
        }
    });
}
