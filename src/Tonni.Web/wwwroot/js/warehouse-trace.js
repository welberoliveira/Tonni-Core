"use strict";
document.querySelectorAll("[data-trace]").forEach(section=>{
    const form=section.querySelector("[data-trace-form]");
    const print=section.querySelector("[data-trace-print]");
    print?.addEventListener("click",()=>window.print());
    const pause=section.querySelector("[data-trace-pause]");
    if(pause) {
        const message=section.querySelector("[data-trace-status]");
        const value=form.elements.namedItem("pausa");
        let dirty=false;
        const refresh=()=>form.requestSubmit();
        section.querySelector("[data-trace-update]").addEventListener("click",refresh);
        pause.addEventListener("click",()=>{
            const paused=value.value!=="1";
            value.value=paused?"1":"0";
            const url=new URL(location.href);
            url.searchParams.set("pausa",value.value);
            history.replaceState(null,"",url);
            pause.textContent=paused?"Retomar atualização":"Pausar atualização";
            message.textContent=paused?"Atualização pausada":dirty?"Aplique os filtros para atualizar.":"Atualização a cada 30 segundos";
        });
        form.addEventListener("input",()=>{
            dirty=true;
            message.textContent="Aplique os filtros para atualizar.";
        });
        setInterval(()=>{
            if(value.value==="1" || dirty || document.hidden || form.contains(document.activeElement) ||
                section.querySelector("[role=alert]") || window.getSelection()?.toString())return;
            location.reload();
        },30000);
        return;
    }
    const start=section.querySelector("[data-camera-on]");
    const stop=section.querySelector("[data-camera-off]");
    const message=section.querySelector("[data-camera-message]");
    const video=section.querySelector("video");
    const search=form.elements.namedItem("q");
    let generation=0;
    let timer;
    const fallback="Digite o código da etiqueta ou use um leitor USB.";
    function close(text) {
        generation++;
        clearTimeout(timer);
        video.srcObject?.getTracks().forEach(track=>track.stop());
        video.srcObject=null;
        video.hidden=stop.hidden=true;
        start.disabled=false;
        message.textContent=text;
    }
    const finish=()=>close("Câmera desligada. "+fallback);
    stop.addEventListener("click",finish);
    form.addEventListener("submit",finish);
    window.addEventListener("pagehide",finish);
    document.addEventListener("visibilitychange",()=>{if(document.hidden)finish();});
    start.addEventListener("click",async()=>{
        if(!window.BarcodeDetector || !navigator.mediaDevices?.getUserMedia) {
            close("Leitura por câmera indisponível neste navegador. "+fallback);
            return;
        }
        const current=++generation;
        start.disabled=true;
        stop.hidden=false;
        message.textContent="Aguardando permissão para a câmera…";
        try {
            const detector=new BarcodeDetector();
            const stream=await navigator.mediaDevices.getUserMedia({video:{facingMode:{ideal:"environment"}},audio:false});
            if(current!==generation){stream.getTracks().forEach(track=>track.stop());return;}
            video.srcObject=stream;
            video.hidden=false;
            await video.play();
            if(current!==generation)return;
            message.textContent="Aponte a câmera para uma etiqueta.";
            async function scan() {
                if(current!==generation)return;
                try {
                    const results=await detector.detect(video);
                    if(current!==generation)return;
                    const value=results[0]?.rawValue?.trim();
                    if(value) {
                        if(value.length>80){close("Etiqueta com mais de 80 caracteres. "+fallback);return;}
                        search.value=value;
                        close("Etiqueta lida.");
                        form.requestSubmit();
                        return;
                    }
                    timer=setTimeout(scan,250);
                }catch{if(current===generation)close("Não foi possível ler a etiqueta. "+fallback);}
            }
            await scan();
        }catch{if(current===generation)close("Não foi possível abrir a câmera. "+fallback);}
    });
});
