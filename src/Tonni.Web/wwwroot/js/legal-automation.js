"use strict";
const legalLibrary=document.querySelector("[data-model-tools]");
if(legalLibrary) legalLibrary.addEventListener("click",event=>{
    const chip=event.target.closest("button[data-token],button[data-example]");
    const input=document.querySelector('[data-expansion-form] textarea[name="f.modelo"]');
    if(!chip || !input) return;
    const value=chip.dataset.example ?? "{{"+chip.dataset.token+"}}";
    input.setRangeText(value,input.selectionStart,input.selectionEnd,"end");
    input.dispatchEvent(new Event("input",{bubbles:true}));
    input.focus();
});

for (const link of document.querySelectorAll("[data-open-review]")) {
    link.addEventListener("click",()=>{
        const form=document.getElementById("acao-"+link.dataset.openReview);
        if (form) {
            form.open=true;
            form.querySelector("textarea,input:not([type=hidden]),button")?.focus({preventScroll:true});
        }
    });
}
