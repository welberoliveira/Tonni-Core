"use strict";
document.querySelectorAll("[data-invite-entry]").forEach(form=>{
    const input=form.querySelector("input");
    form.querySelector("button").disabled=false;
    form.addEventListener("submit",event=>{
        event.preventDefault();
        let value=input.value.trim();
        try {
            const url=new URL(value);
            if(url.origin===location.origin && url.pathname.startsWith(form.dataset.inviteEntry))
                value=url.pathname.slice(form.dataset.inviteEntry.length);
        } catch { /* código sem link */ }
        if(/^[0-9a-f]{48}$/i.test(value)) location.assign(form.dataset.inviteEntry+value.toUpperCase());
        else form.querySelector("[role=alert]").hidden=false;
    });
});

document.querySelectorAll("[data-devices]").forEach(async panel=>{
    const find=key=>panel.querySelector(key);
    const fields=Object.fromEntries([...panel.querySelectorAll("[data-device]")].map(el=>[el.dataset.device,el]));
    const key="tonni.meeting.devices";
    const test=find("[data-check-devices]"),status=find("[data-device-status]"),preview=find("[data-preview]");
    const camera=find("video"),meter=find("meter");
    const defaults={resolution:"720",noise:true,mirror:true,speaker:true,sounds:false};
    let saved=defaults,stream,audio,frame,request=0;
    try {saved={...defaults,...JSON.parse(localStorage.getItem(key))};} catch {}
    function values(){
        return Object.fromEntries(Object.entries(fields).map(([k,el])=>[k,el.type==="checkbox"?el.checked:el.value]));
    }
    for(const [name,el] of Object.entries(fields)){
        if(el.type==="checkbox") el.checked=saved[name];
        else if(name==="resolution") el.value=saved[name];
    }
    async function devices(){
        if(!navigator.mediaDevices?.enumerateDevices) return;
        const entries=await navigator.mediaDevices.enumerateDevices();
        for(const kind of ["videoinput","audioinput","audiooutput"]){
            const el=fields[kind];
            const choice=el.value||saved[kind];
            el.length=1;
            for(const device of entries.filter(d=>d.kind===kind && d.deviceId)){
                el.add(new Option(device.label || "Dispositivo "+el.length,device.deviceId));
            }
            if([...el.options].some(o=>o.value===choice)) el.value=choice;
        }
    }
    function stop(){
        ++request;
        cancelAnimationFrame(frame);
        audio?.close().catch(()=>{});
        audio=null;
        stream?.getTracks().forEach(t=>t.stop());
        stream=null;
        camera.srcObject=null;
        meter.value=0;
        preview.hidden=true;
        test.textContent="Testar câmera e microfone";
        test.disabled=false;
    }
    window.addEventListener("pagehide",stop);
    document.addEventListener("tonni:stop-preview",stop);
    document.addEventListener("visibilitychange",()=>{if(document.hidden) stop();});
    panel.addEventListener("change",()=>{stop();status.textContent="Salve para usar na próxima conexão.";});
    test.addEventListener("click",async()=>{
        if(stream){stop();status.textContent="Teste encerrado.";return;}
        test.disabled=true;
        const prefs=values(),version=++request;
        const results=await Promise.allSettled([
            navigator.mediaDevices?.getUserMedia({video:{height:{ideal:+prefs.resolution},deviceId:prefs.videoinput||undefined}}),
            navigator.mediaDevices?.getUserMedia({audio:{noiseSuppression:prefs.noise,deviceId:prefs.audioinput||undefined}})
        ]);
        const tracks=results.flatMap(r=>r.value?.getTracks()||[]);
        if(version!==request){tracks.forEach(t=>t.stop());return;}
        test.disabled=false;
        if(!tracks.length){status.textContent="Confira as permissões da câmera e do microfone e a conexão segura.";return;}
        stream=new MediaStream(tracks);
        test.textContent="Encerrar teste";
        preview.hidden=false;
        camera.hidden=!stream.getVideoTracks().length;
        camera.style.transform=prefs.mirror?"scaleX(-1)":"";
        camera.srcObject=stream;
        if(stream.getAudioTracks().length){
            audio=new AudioContext();
            const source=audio.createMediaStreamSource(stream),analyser=audio.createAnalyser();
            source.connect(analyser);
            const bytes=new Uint8Array(analyser.frequencyBinCount);
            const update=()=>{
                analyser.getByteTimeDomainData(bytes);
                meter.value=Math.min(100,Math.max(...bytes.map(n=>Math.abs(n-128)))*2);
                frame=requestAnimationFrame(update);
            };
            update();
        }
        status.textContent=tracks.length===2?"Teste em andamento.":"Um dos dispositivos está indisponível.";
        await devices().catch(()=>{});
    });
    find("[data-speaker-test]").addEventListener("click",async()=>{
        const ctx=new AudioContext();
        try {
            if(fields.audiooutput.value) await ctx.setSinkId(fields.audiooutput.value);
            const tone=ctx.createOscillator(),gain=ctx.createGain();
            gain.gain.value=.07;
            tone.connect(gain).connect(ctx.destination);
            tone.start();tone.stop(ctx.currentTime+.25);
            tone.onended=()=>ctx.close();
            status.textContent="Teste de saída concluído.";
        } catch {await ctx.close();status.textContent="Saída indisponível neste navegador.";}
    });
    find("[data-save-devices]").addEventListener("click",()=>{
        stop();
        try {
            localStorage.setItem(key,JSON.stringify(saved=values()));
            document.dispatchEvent(new CustomEvent("tonni:meeting-preferences",{detail:saved}));
            status.textContent="Preferências salvas. As entradas serão usadas ao ligar a câmera ou o microfone.";
        } catch { status.textContent="A gravação local está indisponível neste navegador."; }
    });
    await devices().catch(()=>{});
});
