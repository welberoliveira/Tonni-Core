(() => {
    const form=document.querySelector("[data-ask]");
    if(!form)return;
    const {cliente,processo,pergunta,prova,conversa,autorizo}=form.elements;
    const preview=form.querySelector("[data-context]");
    const submitters=form.querySelectorAll("button[name=acao]");
    let pending;
    function busy(value){for(const button of submitters)button.disabled=value;}
    async function refresh(){
        pending?.abort();
        pending=new AbortController();
        const {signal}=pending;
        conversa.value="";
        prova.value="";
        form.querySelector("[data-conversation]")?.replaceChildren();
        if(pergunta) {
            pergunta.value="";
            autorizo.checked=false;
            form.elements.audio.value="";
            form.elements.documento.value="";
        }
        document.querySelector("[data-notice]")?.remove();
        busy(true);
        preview.textContent="Conferindo a seleção…";
        const body=new URLSearchParams();
        for(const name of ["cliente","processo","filial","__RequestVerificationToken"])
            body.set(name,form.elements.namedItem(name).value);
        try{
            const response=await fetch(location.pathname+"?handler=Previa",{method:"POST",body,signal});
            if(!response.ok)throw Error();
            const data=await response.json();
            if(signal.aborted)return;
            prova.value=data.proof;
            preview.textContent=data.summary||"Conversa sem dados de cliente.";
            busy(false);
        }catch{
            if(!signal.aborted)preview.textContent="Não foi possível conferir os dados. Refaça a seleção.";
        }
    }
    cliente.addEventListener("change",()=>{
        processo.replaceChildren(new Option(cliente.value?"Sem processo":"Selecione um cliente primeiro",""));
        processo.disabled=!cliente.value;
        for(const entry of form.querySelector("[data-choices]").content.querySelectorAll("option"))
            if(entry.dataset.owner===cliente.value)processo.add(entry.cloneNode(true));
        refresh();
    });
    processo.addEventListener("change",refresh);
    if(!pergunta)return;
    for(const button of form.querySelectorAll("[data-question]"))
        button.addEventListener("click",()=>{
            pergunta.value=button.dataset.question+(pergunta.value?"\n"+pergunta.value:"");
            pergunta.focus();
        });
    pergunta.addEventListener("keydown",event=>{
        if(event.key==="Enter" && !event.shiftKey && !event.isComposing){
            event.preventDefault();
            const send=form.querySelector("[data-send]");
            if(!send.disabled)form.requestSubmit(send);
        }
    });
    form.addEventListener("submit",event=>{
        if(form.dataset.busy){event.preventDefault();return;}
        form.dataset.busy="yes";
        form.querySelector("[data-wait]").hidden=false;
    });
    const target=document.querySelector("[data-notice]") || [...form.querySelectorAll("[data-answer]")].at(-1);
    if(target){target.focus({preventScroll:true});target.scrollIntoView({block:"start"});}
})();
