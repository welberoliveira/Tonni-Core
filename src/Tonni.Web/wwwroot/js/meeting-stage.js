"use strict";
document.querySelectorAll("[data-stage]").forEach(root=>{
    const host=root.dataset.host==="true";
    const media=document.querySelector("[data-livekit-room]");
    const one=selector=>root.querySelector(selector);
    const many=selector=>[...root.querySelectorAll(selector)];
    const text=(selector,value)=>{const el=one(selector);if(el.textContent!==value)el.textContent=value;};
    const form=name=>one('[data-task="'+name+'"]');
    const input=(name,field)=>form(name).elements.namedItem(field);
    const csrf=one("[name=__RequestVerificationToken]").value;
    const news=message=>text("[data-news]",message);
    function warn(message){
        one("[data-warning]").hidden=!message;
        text("[data-warning]",message);
    }
    function element(tag,label,css){
        const el=document.createElement(tag);
        if(label!=null)el.textContent=label;
        if(css)el.className=css;
        return el;
    }
    function button(label,callback){
        const el=element("button",label,"button secondary");
        el.type="button";el.onclick=callback;
        return el;
    }
    const emit=(name,detail)=>document.dispatchEvent(new CustomEvent("tonni:"+name,{detail}));
    let state=null,stopped=false,mediaLeft=false,reconnecting=false,reading=false,updating=0;
    let pendingTimer,peopleSignature="",pollSignature="",noteVersion=0,dirty=false,ruleDirty=false,oldHands=[];
    const groups=one("[data-groups]"),canvas=one("canvas"),ctx=canvas.getContext("2d");
    const player=one("[data-player] video");
    function stop(){
        if(stopped)return;
        stopped=true;
        clearTimeout(pendingTimer);
        unloadVideo();
        emit("stop-preview");
        emit("access-ended");
        root.replaceChildren(element("p","Acesso à sala encerrado."));
    }
    document.addEventListener("tonni:access-ended",stop);
    document.addEventListener("tonni:leave-meeting",()=>{mediaLeft=true;if(!host)stop();});
    function url(handler){
        const value=new URL(root.dataset.url,location.origin);
        value.searchParams.set("handler",handler);
        return value;
    }
    async function request(handler,body){
        const options={cache:"no-store",signal:AbortSignal.timeout(18000)};
        if(body){
            options.method="POST";
            options.headers={"X-Tonni-CSRF":csrf};
            if(body instanceof FormData)options.body=body;
            else{
                options.headers["Content-Type"]="application/json";
                options.body=JSON.stringify(body);
            }
        }
        const result=await fetch(url(handler),options);
        if(result.redirected || result.status===401 || (!body && [403,404,410].includes(result.status)))stop();
        const value=await result.json().catch(()=>null);
        if(!result.ok||!value)throw Error(value?.error||"Ação indisponível. Confira as permissões e a situação da sala.");
        return value;
    }
    async function change(command,fields={},file=null){
        if(!state||stopped)return false;
        ++updating;
        warn("");
        try{
            const value=await request(file?"Clip":"Stage",file||{command,space:state.space,...fields});
            if(stopped)return false;
            render(value);
            return true;
        }catch(error){
            if(!stopped)warn(error.message);
            return false;
        }finally{updating--;}
    }
    async function refresh(){
        if(stopped||reading)return;
        clearTimeout(pendingTimer);
        reading=true;
        try{if(!updating) render(await request("Stage"));}
        catch{if(!stopped)news("Reconectando às ferramentas da sala…");}
        finally{
            reading=false;
            if(!stopped)pendingTimer=setTimeout(refresh,document.hidden?4500:2400);
        }
    }
    document.addEventListener("visibilitychange",()=>{if(!document.hidden)refresh();});
    function open(key){
        if(key!=="settings")emit("stop-preview");
        many("[data-open]").forEach(b=>b.setAttribute("aria-expanded",String(b.dataset.open===key)));
        many("[data-pane]").forEach(p=>p.hidden=p.id!==key);
    }
    many("[data-open]").forEach(b=>b.onclick=()=>open(b.getAttribute("aria-expanded")==="true"?null:b.dataset.open));
    open(many("[data-pane]").find(p=>"#"+p.id===location.hash)?.id||"people");
    const normalize=v=>v.normalize("NFD").replace(/\p{M}/gu,"").toLocaleLowerCase("pt-BR");
    function listPeople(force=false){
        const query=normalize(one("[data-find]").value.trim());
        const signature=JSON.stringify([state.people,state.groups,query]);
        if(!force && signature===peopleSignature)return;
        peopleSignature=signature;
        const list=one("[data-people]");
        list.replaceChildren();
        for(const person of state.people){
            if(!normalize(person.name).includes(query))continue;
            const row=element("div",null,"vc-row vc-split"), info=element("div");
            row.dataset.person=person.id;
            const role=person.role;
            const group=state.groups.find(g=>g.id===person.space)?.name;
            info.append(element("strong",(person.hand?"✋ ":"")+person.name+(person.id===state.me?" · você":"")));
            info.append(element("small",[role,person.state==="Admitido"?group:person.state].filter(Boolean).join(" · ")));
            row.append(info);
            list.append(row);
            if(!host)continue;
            const controls=element("div",null,"vc-row");
            const act=(label,cmd,ask=false)=>{
                const b=button(label,()=>{if(!ask||confirm(label+" "+person.name+"?"))change(cmd,{person:person.id});});
                b.dataset.manage=cmd;
                controls.append(b);
            };
            if(person.hand)act("Baixar mão","lower");
            if(role!=="Organizador" && person.state==="Aguardando"){
                act("Admitir","admit");act("Recusar","deny",true);
            }
            if(role!=="Organizador" && person.state==="Admitido"){
                if(state.groups.length>1){
                    const select=element("select");
                    select.setAttribute("aria-label","Mover "+person.name);
                    for(const g of state.groups)select.add(new Option(g.name,g.id,false,g.id===person.space));
                    select.onchange=async()=>{if(!await change("move",{person:person.id,target:select.value}))select.value=person.space;};
                    controls.append(select);
                }
                act("Remover","remove",true);
            }
            row.append(controls);
        }
        if(!list.childElementCount)list.append(element("p","Nenhum participante encontrado."));
    }
    one("[data-find]").oninput=()=>{if(state)listPeople(true);};
    one("[data-random]").onclick=()=>{
        const names=state?.people.filter(p=>p.role!=="Organizador"&&p.state==="Admitido"&&p.space===state.space)||[];
        text("[data-picked]",names.length?"Sorteio · "+names[Math.floor(Math.random()*names.length)].name:"Nenhum convidado admitido nesta sala.");
    };
    one("[data-hand]").onclick=()=>change(one("[data-hand]").getAttribute("aria-pressed")==="true"?"lower":"raise");
    many("[data-react]").forEach(b=>b.onclick=()=>change("react",{text:b.dataset.react}));
    function renderPoll(){
        const poll=state.poll;
        const signature=JSON.stringify(poll);
        if(signature===pollSignature)return;
        pollSignature=signature;
        const box=one("[data-ballot]");
        box.replaceChildren();
        if(host)form("poll").hidden=!!poll&&!poll.closed;
        if(!poll){box.append(element("p","Sem enquete nesta sala."));return;}
        box.append(element("p",poll.question));
        poll.choices.forEach((name,i)=>{
            const b=button((poll.choice===i?"✓ ":"")+name,()=>change("vote",{target:poll.id,text:String(i)}));
            b.dataset.vote=i;b.append(element("span",poll.counts[i]+(poll.counts[i]===1?" voto":" votos"),"vc-badge"));
            b.disabled=poll.choice!=null||poll.closed;
            box.append(b);
        });
        if(poll.closed)box.append(element("p","Enquete encerrada."));
        else if(host)box.append(button("Encerrar enquete",()=>change("close-poll",{target:poll.id})));
    }
    function renderGroups(){
        groups.replaceChildren();
        for(const group of state.groups){
            if(group.id===state.space){groups.append(element("span",group.name,"vc-badge"));continue;}
            const b=button("Entrar · "+group.name,()=>change("move",{target:group.id}));
            b.dataset.enter=group.id;
            groups.append(b);
        }
        if(host){
            form("groups").hidden=!!state.ends;
            one("[data-finish]").hidden=!state.ends;
        }
    }
    function save(name,href){
        const link=element("a");link.href=href;link.download=name;link.click();
    }
    function useNotes(){
        dirty=false;
        noteVersion=state.noteVersion;
        input("notes","text").value=state.notes;
        text("[data-note-version]","Versão "+noteVersion);
    }
    input("notes","text").oninput=()=>{dirty=true;};
    one("[data-reload-note]").onclick=()=>{if(state&&(!dirty||confirm("Descartar seu rascunho e usar as notas da sala?")))useNotes();};
    one("[data-save-note]").onclick=()=>save("notas.txt","data:text/plain;charset=utf-8,"+encodeURIComponent(input("notes","text").value));
    form("rules").onchange=()=>{ruleDirty=true;};
    for(const f of many("[data-task]")){
        f.addEventListener("submit",async event=>{
            event.preventDefault();
            if(!state||f.dataset.busy)return;
            const command=f.dataset.task;
            const data=new FormData(f);
            const fields={};
            for(const [name,value] of data){
                if(name==="choices")fields.choices=value.split(/\r?\n/).map(v=>v.trim()).filter(Boolean);
                else if(name==="minutes")fields.minutes=Number(value);
                else if(name!=="file")fields[name]=f.elements.namedItem(name).type==="checkbox"?true:value;
            }
            if(command==="rules")fields.rules=Object.fromEntries([...f.querySelectorAll("input")].map(el=>[el.name,el.checked]));
            if(command==="notes")fields.version=noteVersion;
            if(command==="upload")data.set("space",state.space);
            f.dataset.busy="yes";
            const ok=await change(command,fields,command==="upload"?data:null);
            delete f.dataset.busy;
            if(!ok)return;
            if(command==="notes" && input("notes","text").value===fields.text)useNotes();
            if(command==="rules")ruleDirty=false;
            if(command==="poll")f.reset();
            if(command==="upload"||command==="video"){f.reset();loadVideo();}
            news("Atualização compartilhada na sala.");
        });
    }
    if(host){
        one("[data-finish]").onclick=()=>{if(confirm("Encerrar todos os grupos e voltar à sala principal?"))change("finish");};
        one("[data-stop-time]").onclick=()=>change("timer",{minutes:0});
        const invite=document.querySelector('form[action*="handler=Invite"]');
        if(invite) invite.onsubmit=async event=>{
            event.preventDefault();
            const submit=invite.querySelector("button");
            submit.disabled=true;
            try{
                const result=await fetch(invite.action,{method:"POST",body:new FormData(invite)});
                if(!result.ok)throw Error();
                const page=new DOMParser().parseFromString(await result.text(),"text/html");
                const url=page.querySelector('input[aria-label="Link do convidado"]')?.value;
                if(!url)throw Error();
                let box=document.querySelector('input[aria-label="Link do convidado"]');
                if(!box){
                    box=element("input");box.type="url";box.readOnly=true;
                    box.setAttribute("aria-label","Link do convidado");
                    const label=element("label","Copie o link individual");
                    label.append(box);invite.before(label);
                }
                box.value=url;box.select();invite.reset();refresh();
            }catch{warn("Não foi possível gerar o convite. Confira a reunião e tente novamente.");}
            finally{submit.disabled=false;}
        };
    }
    let stroke,boardVersion=-1,previousVideo,clockDelta=0;
    function paint(mark){
        ctx.lineJoin="round";ctx.lineCap="round";
        ctx.lineWidth=mark.width;ctx.strokeStyle=mark.color;
        ctx.beginPath();ctx.moveTo(mark.points[0],mark.points[1]);
        for(let i=2;i<mark.points.length;i+=2)ctx.lineTo(mark.points[i],mark.points[i+1]);
        ctx.stroke();
    }
    function redraw(){
        ctx.fillStyle="white";ctx.fillRect(0,0,canvas.width,canvas.height);
        state.board.forEach(paint);
        if(stroke)paint(stroke);
        boardVersion=state.boardVersion;
    }
    function point(e){
        const b=canvas.getBoundingClientRect();
        return [Math.min(1000,Math.max(0,Math.round((e.clientX-b.left)*1000/b.width))),
            Math.min(560,Math.max(0,Math.round((e.clientY-b.top)*560/b.height)))];
    }
    canvas.onpointerdown=e=>{
        if(!state||stroke||!e.isPrimary||e.button!==0||canvas.getAttribute("aria-disabled")==="true")return;
        canvas.setPointerCapture(e.pointerId);
        stroke={space:state.space,target:crypto.randomUUID(),color:one("[data-color]").value,
            width:Number(one("[data-width]").value),points:point(e)};
    };
    canvas.onpointermove=e=>{
        if(!stroke||!e.isPrimary||stroke.points.length>=598)return;
        stroke.points.push(...point(e));
        paint({...stroke,points:stroke.points.slice(-4)});
    };
    canvas.onpointercancel=()=>{stroke=null;if(state)redraw();};
    canvas.onpointerup=async e=>{
        if(!stroke||!e.isPrimary)return;
        stroke.points.push(...point(e));
        const draft=stroke;stroke=null;
        if(state.space===draft.space) await change("draw",{text:draft.color,width:draft.width,points:draft.points,target:draft.target});
        if(!stopped)redraw();
    };
    one("[data-undo]").onclick=()=>change("undo");
    one("[data-download]").onclick=()=>save("quadro.png",canvas.toDataURL());
    if(host)one("[data-erase]").onclick=()=>{if(state&&confirm("Limpar o quadro desta sala para todos?"))change("clear",{version:state.boardVersion});};
    function countdown(){
        if(!state||stopped)return;
        for(const [key,value,title] of [["time",state.timer,"Tempo"],["ends",state.ends,"Grupos"]]){
            const label=one("[data-"+key+"]");
            label.hidden=!value;
            if(value){
                const secs=Math.max(0,Math.ceil((value-clockDelta-Date.now())/1000));
                label.textContent=title+" · "+Math.floor(secs/60)+":"+String(secs%60).padStart(2,"0");
            }
        }
    }
    const interval=setInterval(countdown,1000);
    window.addEventListener("pagehide",()=>{clearInterval(interval);clearTimeout(pendingTimer);stopped=true;});
    function unloadVideo(){
        player.pause();player.removeAttribute("src");player.load();player.hidden=true;
        previousVideo=null;
    }
    function loadVideo(){
        const clip=state.clip;
        if(!clip)return;
        const fileUrl=url("Clip");
        fileUrl.searchParams.set("file",clip.file);
        player.hidden=false;
        player.preload="auto";
        player.src=clip.file?fileUrl.href:clip.url;
        one("[data-load]").hidden=true;
        player.controls=host;
    }
    function syncVideo(force=false){
        const clip=state.clip;
        if(!clip||player.hidden||player.readyState<1)return;
        if(host && !force)return;
        const aim=clip.offset+(clip.playing?Math.max(0,(Date.now()+clockDelta-clip.changed)/1000):0);
        if(Number.isFinite(player.duration) && aim>=player.duration){player.pause();return;}
        if(Math.abs(aim-player.currentTime)>.85)player.currentTime=aim;
        if(clip.playing && player.paused)player.play().catch(()=>{
            if(!stopped){one("[data-load]").hidden=false;news("Clique em carregar vídeo para autorizar a reprodução.");}
        });
        if(!clip.playing&&!player.paused)player.pause();
    }
    one("[data-load]").onclick=loadVideo;
    player.onloadedmetadata=()=>syncVideo(true);
    player.onerror=()=>{if(!stopped&&player.hasAttribute("src")){one("[data-load]").hidden=false;warn("Vídeo indisponível. Confira o formato e o link direto.");}};
    if(host){
        const control=async action=>{
            if(!state?.clip)return;
            if(action==="play"&&player.hidden)loadVideo();
            if(await change(action,{target:state.clip.id,position:player.currentTime||0}))syncVideo(true);
        };
        for(const action of ["play","pause","stop"])one("[data-"+action+"]").onclick=()=>control(action);
        player.onplay=()=>{if(state?.clip&&!state.clip.playing)control("play");};
        player.onpause=()=>{if(state?.clip?.playing&&!player.hidden)control("pause");};
        player.onseeked=()=>{if(state?.clip&&!player.hidden && Math.abs(state.clip.offset-player.currentTime)>.85)control(player.paused?"pause":"play");};
    }
    function renderSharing(){
        const link=one("[data-link]");
        link.hidden=!state.link;
        if(state.link){link.href=state.link;link.textContent="Abrir "+new URL(state.link).hostname;}
        else link.removeAttribute("href");
        one("[data-player]").hidden=!state.clip;
        if(previousVideo!==state.clip?.id){
            unloadVideo();
            previousVideo=state.clip?.id;
            if(state.clip){
                text("[data-origin]",state.clip.file?"Vídeo enviado pela organização.":"Ao carregar, seu navegador se conectará a "+new URL(state.clip.url).hostname+".");
                one("[data-load]").hidden=false;
            }
        }
        syncVideo();
    }
    function sound(){
        try{
            if(!JSON.parse(localStorage.getItem("tonni.meeting.devices"))?.sounds)return;
            const ctx=new AudioContext(),tone=ctx.createOscillator(),gain=ctx.createGain();
            gain.gain.value=.04;tone.connect(gain).connect(ctx.destination);tone.start();tone.stop(ctx.currentTime+.15);
            tone.onended=()=>ctx.close();
        }catch{}
    }
    async function renew(){
        if(!media||mediaLeft||reconnecting||media.dataset.channel===state.channel)return;
        reconnecting=true;
        try{
            const token=await request("Media",{});
            if(!stopped&&token.channel===state.channel)emit("media-credentials",token);
        }catch{if(!stopped)warn("Não foi possível conectar a mídia à nova sala.");}
        finally{reconnecting=false;}
    }
    function render(value){
        if(stopped||state&&(state.revision>value.revision||state.revision===value.revision&&state.now>value.now))return;
        const changed=state?.space!==value.space;
        const alerts=[];
        if(!changed){
            if(!state.poll&&value.poll || state.poll?.id!==value.poll?.id&&value.poll)alerts.push("Enquete aberta");
            if(value.clip&&state.clip?.id!==value.clip.id)alerts.push("Vídeo disponível em Apresentar");
            if(value.link&&state.link!==value.link)alerts.push("Link disponível em Apresentar");
            if(!state.ends&&value.ends)alerts.push("Grupos abertos");
        }
        state=value;
        clockDelta=state.now-Date.now();
        if(changed){
            stroke=null;dirty=false;boardVersion=-1;peopleSignature="";oldHands=[];
            text("[data-picked]","");
            many("[data-task]").forEach(f=>f.reset());
            ruleDirty=false;
            news("Você está em "+state.title+".");
            emit("space",state.space);
            root.dataset.space=state.space;
        }
        if(alerts.length)news(alerts.join(" · "));
        document.querySelector("[data-static-guest-list]")?.setAttribute("hidden","");
        text("[data-current]",state.title);
        text("[data-welcome]",state.welcome);
        one("[data-welcome]").hidden=!state.welcome;
        const people=state.people.filter(person=>person.space===state.space);
        const hand=people.some(p=>p.id===state.me&&p.hand);
        one("[data-hand]").setAttribute("aria-pressed",String(hand));
        text("[data-hand]",hand?"Baixar mão":"Levantar mão");
        const hands=people.filter(p=>p.hand).map(p=>p.id);
        if(hands.some(id=>id!==state.me&&!oldHands.includes(id)))sound();
        oldHands=hands;
        one("[data-reactions]").replaceChildren(...people.filter(p=>p.emoji||p.hand).map(p=>
            element("span",p.name+" "+(p.emoji||"")+(p.hand?" ✋":""),"vc-badge")));
        many("[data-react]").forEach(b=>b.disabled=!host&&state.rules.reactions);
        if(host&&changed)input("lobby","text").value=state.lobby;
        if(!ruleDirty)for(const [name,locked] of Object.entries(state.rules)){
            input("rules",name).checked=locked;
            input("rules",name).disabled=!host;
        }
        canvas.setAttribute("aria-disabled",String(!host&&state.rules.drawing));
        one("[data-undo]").disabled=!host&&state.rules.drawing;
        if(boardVersion!==state.boardVersion)redraw();
        if(!dirty)useNotes();
        else if(noteVersion!==state.noteVersion)text("[data-note-version]","Outra pessoa alterou as notas. Baixe seu rascunho antes de usar a versão da sala.");
        input("notes","text").readOnly=!host&&state.rules.writing;
        form("notes").querySelector("button").disabled=!host&&state.rules.writing;
        listPeople();renderPoll();renderGroups();renderSharing();countdown();renew();
        root.dataset.ready="true";
    }
    refresh();
});
