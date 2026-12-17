"use strict";
const roomDemo=document.querySelector("[data-room-form]");
if(roomDemo){
    const out=document.querySelector("[data-room-result]");
    const initial=out.textContent;
    const clear=()=>out.textContent=initial;
    const controls=roomDemo.elements;
    roomDemo.querySelector("[type=submit]").disabled=false;
    roomDemo.addEventListener("input",clear);
    roomDemo.addEventListener("reset",clear);
    roomDemo.querySelector("[data-random]").addEventListener("click",()=>{
        controls.sala.selectedIndex=Math.floor(Math.random()*controls.sala.length);
        const number=Math.floor(Math.random()*9000)+1000;
        controls.nome.value="Convidado "+number;
        controls.identificador.value="usuario-"+number;
        clear();
    });
    roomDemo.addEventListener("submit",event=>{
        event.preventDefault();
        out.textContent=[controls.sala.value,controls.nome.value.trim(),controls.identificador.value,controls.papel.value].join(" · ");
    });
}
const xpReview=document.querySelector("[data-link-review]");
if (xpReview) {
    const ticket=location.hash.slice(1);
    history.replaceState(null,"",location.pathname+location.search);
    if (/^[a-zA-Z0-9_-]{30,5500}$/.test(ticket)) {
        xpReview.elements.codigo.value=ticket;
        xpReview.querySelector("[data-link-status]").textContent="Confirme seu endereço e confira a empresa antes de criar uma senha.";
        xpReview.querySelector("button").disabled=false;
    }
}
document.querySelector("[data-reveal]")?.addEventListener("change",event=>{
    for (const name of ["senha","confirmar"])
        event.target.form.elements[name].type=event.target.checked?"text":"password";
});
const xpTour=document.querySelector("[data-tour]");
if (xpTour) {
    const panels=Array.from(xpTour.querySelectorAll("[data-panel]"));
    const tabs=Array.from(xpTour.querySelectorAll("[data-scene]"));
    const play=xpTour.querySelector("[data-play]");
    const reduced=matchMedia("(prefers-reduced-motion: reduce)");
    let scene=0,english=false;
    let timer=null;
    const show=index=>{
        scene=(index+panels.length)%panels.length;
        panels.forEach((panel,i)=>panel.hidden=i!==scene);
        tabs.forEach((button,i)=>button.setAttribute("aria-pressed",String(i===scene)));
        xpTour.querySelector("[data-progress]").textContent=(scene+1)+" / "+panels.length;
        xpTour.querySelector("[data-next]").textContent=scene===panels.length-1?(english?"Restart":"Reiniciar"):(english?"Next →":"Próximo →");
    };
    function pause(){
        clearInterval(timer);
        timer=null;
        play.textContent=english?"Play":"Reproduzir";
        play.setAttribute("aria-pressed","false");
    }
    function run(){
        if (timer!==null) return;
        if (scene===panels.length-1) show(0);
        play.textContent=english?"Pause":"Pausar";
        play.setAttribute("aria-pressed","true");
        timer=setInterval(()=>{
            show(scene+1);
            if (scene===panels.length-1) pause();
        },6000);
    }
    play.addEventListener("click",()=>timer===null?run():pause());
    tabs.forEach((tab,i)=>tab.addEventListener("click",()=>{pause();show(i);}));
    xpTour.querySelector("[data-next]").addEventListener("click",()=>{pause();show(scene+1);});
    xpTour.querySelector("[data-back]").addEventListener("click",()=>{pause();show(scene-1);});
    document.addEventListener("visibilitychange",()=>{if(document.hidden)pause();});
    reduced.addEventListener("change",()=>{if(reduced.matches)pause();});
    if (xpTour.dataset.auto==="sim" && !reduced.matches) run();

    xpTour.querySelector("[data-close-tip]")?.addEventListener("click",()=>{
        xpTour.querySelector("[data-welcome]").hidden=true;
        xpTour.querySelector("[aria-pressed=true]")?.focus();
    });
    const language=xpTour.querySelector("[data-tour-language]");
    if(language){
        const scenes=[
            ["Counter","Schedule a visit","Book a time and check in when the customer arrives.","Clara Alves","Today at 2:30 pm","Appointment confirmed"],
            ["Work order","From the store to the lab","Track the frame, lenses and pickup date in a single work order.","Order 1087","Blue frame · 1 unit","Lenses in production"],
            ["Inventory","Check availability","Check how many frames are available before closing the sale.","Blue frame 52","8 units in stock","1 unit reserved"],
            ["Payments","Complete the sale","Apply the store credit before taking payment.","Sale of R$ 290.00","R$ 40.00 credit","R$ 250.00 paid"],
            ["Pickup","Track the order","A personal link shows the customer only the details you authorize.","Order 1087","Ready for pickup","Personal link active"]
        ];
        const elements=panels.map((p,i)=>[tabs[i],...p.querySelectorAll("h2,p,li")]);
        const pt=elements.map(row=>row.map(el=>el.textContent));
        language.addEventListener("click",()=>{
            pause();
            english=!english;
            language.textContent=english?"Tour em português":"Tour in English";
            language.setAttribute("aria-pressed",String(english));
            xpTour.lang=english?"en":"pt-BR";
            xpTour.querySelector(".xp-over").textContent=english?"Interactive preview":"Exemplo interativo";
            xpTour.querySelector("[data-back]").textContent=english?"Back":"Anterior";
            elements.forEach((row,i)=>row.forEach((el,j)=>el.textContent=(english?scenes:pt)[i][j]));
            pause();
            show(scene);
        });
    }
    const normalize=s=>s.normalize("NFD").replace(/\p{M}/gu,"").toLowerCase().trim();
    document.querySelector("[data-resource-search]").addEventListener("input",event=>{
        const q=normalize(event.target.value);
        let count=0;
        for (const group of document.querySelectorAll(".xp-group")) {
            const all=normalize(group.querySelector("summary").textContent).includes(q);
            let seen=0;
            for(const row of group.querySelectorAll("li")){
                row.hidden=!all && !normalize(row.textContent).includes(q);
                if (!row.hidden) seen++;
            }
            group.open=!!q && seen>0;
            group.hidden=!seen;
            count+=seen;
        }
        document.querySelector("[data-no-results]").hidden=count>0;
    });
}
