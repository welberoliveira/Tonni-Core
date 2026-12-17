"use strict";
document.querySelectorAll("[data-livekit-room]").forEach(surface=>{
    const status=surface.querySelector("[data-room-status]");
    const display=surface.querySelector("[data-remote-media]");
    const preview=surface.querySelector("[data-monitor]");
    const controls=[...surface.querySelectorAll("[data-media-control]")];
    const initial=surface.dataset.token;
    delete surface.dataset.token;
    if(!window.LivekitClient){status.textContent="O cliente de mídia não está instalado neste ambiente.";return;}
    const {Room,RoomEvent}=window.LivekitClient;
    let current,permissions={},leaving=false,sequence=0;
    let prefs={resolution:"720",noise:true,mirror:true,speaker:true};
    try{prefs={...prefs,...JSON.parse(localStorage.getItem("tonni.meeting.devices"))};}catch{}
    function refresh(){
        for(const button of controls){
            const key=button.dataset.mediaControl;
            const permitted=key==="leave"||permissions[key];
            button.disabled=!permitted || current?.state!=="connected";
            button.title=permitted?"":"Bloqueado pela organização";
            if(key!=="leave"){
                const attr={microphone:"isMicrophoneEnabled",camera:"isCameraEnabled",screen:"isScreenShareEnabled"}[key];
                button.setAttribute("aria-pressed",String(!!current?.localParticipant[attr]));
            }
        }
    }
    function clear(){
        display.replaceChildren();
        preview.srcObject=null;
        preview.hidden=true;
        refresh();
    }
    function stop(){
        leaving=true;
        ++sequence;
        const old=current;
        current=null;
        old?.disconnect();
        clear();
        status.textContent="Conexão encerrada.";
    }
    async function connect(data){
        if(leaving) return;
        const serial=++sequence;
        const old=current;
        current=null;
        clear();
        surface.dataset.channel=data.channel;
        permissions=data;
        status.textContent="Conectando à sala…";
        await old?.disconnect();
        if(serial!==sequence)return;
        const room=current=new Room();
        room.on(RoomEvent.TrackSubscribed,(track,_,person)=>{
            if(room!==current)return;
            const el=track.attach();
            el.dataset.identity=person.identity;
            el.playsInline=true;
            if(el.tagName==="AUDIO" && prefs.audiooutput && el.setSinkId) el.setSinkId(prefs.audiooutput).catch(()=>{});
            display.append(el);
        });
        room.on(RoomEvent.TrackUnsubscribed,track=>track.detach().forEach(element=>element.remove()));
        room.on(RoomEvent.ActiveSpeakersChanged,speakers=>{
            if(room!==current)return;
            for(const el of display.querySelectorAll("video"))
                el.classList.toggle("vc-active",prefs.speaker && speakers.some(s=>s.identity===el.dataset.identity));
        });
        room.on(RoomEvent.Reconnecting,()=>{if(room===current)status.textContent="Reconectando à sala.";});
        room.on(RoomEvent.Reconnected,()=>{if(room===current){status.textContent="Conectado à sala.";refresh();}});
        room.on(RoomEvent.Disconnected,()=>{
            if(room!==current)return;
            clear();
            status.textContent="Conexão encerrada.";
        });
        try{
            await room.connect(data.endpoint,data.token);
            if(room!==current){await room.disconnect();return;}
            status.textContent="Conectado à sala.";
            refresh();
        }catch{
            if(room!==current)return;
            surface.dataset.channel="";
            status.textContent="Não foi possível conectar ao servidor de mídia.";
        }
    }
    for(const button of controls){
        button.addEventListener("click",async()=>{
            const room=current;
            if(!room)return;
            const key=button.dataset.mediaControl;
            if(key==="leave"){stop();document.dispatchEvent(new Event("tonni:leave-meeting"));return;}
            const publisher=room.localParticipant;
            button.disabled=true;
            try{
                if(key==="camera"){
                    const height=Number(prefs.resolution)||720;
                    const publication=await publisher.setCameraEnabled(!publisher.isCameraEnabled,
                        {deviceId:prefs.videoinput||undefined,resolution:{height,width:Math.round(height*16/9)}});
                    if(room!==current)return;
                    preview.hidden=!publisher.isCameraEnabled;
                    preview.style.transform=prefs.mirror?"scaleX(-1)":"";
                    if(!preview.hidden)publication?.track?.attach(preview);
                    else preview.srcObject=null;
                }else if(key==="microphone"){
                    await publisher.setMicrophoneEnabled(!publisher.isMicrophoneEnabled,
                        {deviceId:prefs.audioinput||undefined,noiseSuppression:prefs.noise});
                }else if(key==="screen")await publisher.setScreenShareEnabled(!publisher.isScreenShareEnabled);
                if(room===current)status.textContent="Conectado à sala.";
            }catch{if(room===current)status.textContent="Confira a permissão do dispositivo ou do compartilhamento.";}
            finally{refresh();}
        });
    }
    document.addEventListener("tonni:media-credentials",e=>connect(e.detail));
    document.addEventListener("tonni:meeting-preferences",e=>{
        prefs=e.detail;
        preview.style.transform=prefs.mirror?"scaleX(-1)":"";
        for(const el of display.querySelectorAll("audio"))el.setSinkId?.(prefs.audiooutput||"").catch(()=>{});
    });
    document.addEventListener("tonni:access-ended",stop);
    window.addEventListener("pagehide",stop);
    const allowed=key=>surface.dataset[key]?.toLowerCase()==="true";
    connect({token:initial,endpoint:surface.dataset.endpoint,channel:surface.dataset.channel,
        camera:allowed("camera"),microphone:allowed("microphone"),screen:allowed("screen")});
});
