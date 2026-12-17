(() => {
    const form=document.querySelector("[data-portal-form]");
    if(form) {
        const state=form.elements.uf, city=form.elements.municipio;
        const feedback=form.querySelector("[data-city-status]");
        const retry=form.querySelector("[data-reload-cities]");
        const submit=form.elements.buscar;
        let controller;
        async function loadCities() {
            controller?.abort();
            const request=controller=new AbortController();
            retry.hidden=true;
            submit.disabled=false;
            feedback.textContent="";
            city.disabled=true;
            city.replaceChildren(new Option(state.value?"Carregando…":"Escolha a UF",""));
            if(!state.value) return;
            submit.disabled=true;
            const query=new URLSearchParams({handler:"Municipios",uf:state.value});
            try {
                const response=await fetch(form.action+"?"+query,{signal:request.signal});
                if(!response.ok) throw new Error();
                const list=await response.json();
                if(request!==controller) return;
                if(!Array.isArray(list)||!list.length) throw new Error();
                city.replaceChildren(new Option("Todos",""),...list.map(x=>new Option(x.label,x.value)));
                city.disabled=false;
                feedback.textContent=list.length+" municípios disponíveis para "+state.value+".";
            } catch {
                if(request!==controller) return;
                city.replaceChildren(new Option("Lista indisponível",""));
                feedback.textContent="Falha ao carregar os municípios. Tente novamente ou limpe a UF.";
                retry.hidden=false;
            } finally {
                if(request===controller) submit.disabled=false;
            }
        }
        state.addEventListener("change",loadCities);
        retry.addEventListener("click",loadCities);
    }

    // Após uma pesquisa, exponha o retorno também quando o formulário ocupa a tela inteira.
    const outcome=document.querySelector("[data-portal-result],[data-minutes],.pcb-form + [role=alert]");
    if (outcome && matchMedia("(max-width: 650px)").matches &&
        performance.getEntriesByType("navigation")[0]?.type!=="back_forward") {
        outcome.setAttribute("tabindex","-1");
        outcome.focus({preventScroll:true});
        outcome.scrollIntoView({block:"start",behavior:"instant"});
    }

    const session=document.querySelector("[data-session-form]");
    if(session){
        const inputs=Array.from(session.querySelectorAll("input"));
        const hideResult=()=>document.querySelector("[data-minutes]")?.remove();
        inputs.forEach((input,index)=>{
            input.addEventListener("input",event=>{
                hideResult();
                const pos=input.selectionStart;
                input.value=input.value.toUpperCase();
                input.setSelectionRange(pos,pos);
                if(pos===8&&input.validity.valid&&event.inputType==="insertText")inputs[index+1]?.focus();
            });
            input.addEventListener("paste",event=>{
                const pasted=event.clipboardData.getData("text").trim();
                if(pasted.length<=8) return;
                event.preventDefault();
                const id=pasted.replace(/[.\s-]/g,"").toUpperCase();
                if(!/^[A-F0-9]{40}$/.test(id)){
                    input.setCustomValidity("Cole as cinco partes do identificador, com oito caracteres cada.");
                    input.reportValidity();
                    input.setCustomValidity("");
                    return;
                }
                hideResult();
                inputs.forEach((part,i)=>part.value=id.slice(i*8,i*8+8));
                inputs.at(-1).focus();
            });
        });
    }
})();
