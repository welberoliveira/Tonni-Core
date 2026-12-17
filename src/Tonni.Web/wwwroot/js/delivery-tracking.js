"use strict";

(() => {
    const el=(root,selector)=>root.querySelector(selector);
    const text=(tag,value,style)=>{
        const item=document.createElement(tag);
        item.textContent=value;
        if(style)item.className=style;
        return item;
    };
    const day=value=>value?.split("-").reverse().join("/");
    async function post(url,token,payload) {
        const headers={"X-Rastreio-Token":token,"Accept":"application/json"};
        if(payload)headers["Content-Type"]="application/json";
        const result=await fetch(url,{method:"POST",credentials:"omit",redirect:"error",cache:"no-store",
            referrerPolicy:"no-referrer",headers,body:payload?JSON.stringify(payload):undefined});
        if(!result.ok){
            const problem=await result.json().catch(()=>({}));
            const err=new Error(problem.erro || (result.status===429?"Aguarde um minuto antes de atualizar.":"Não foi possível concluir a consulta."));
            err.expired=[401,403,404].includes(result.status);
            throw err;
        }
        return result.json();
    }

    const access=el(document,"[data-access]");
    if(access) {
        const ticket=el(access,"[data-ticket]"),msg=el(access,"[data-result]");
        const show=el(access,"[data-show]");
        show.onclick=()=>{
            ticket.type=ticket.type==="password"?"text":"password";
            show.textContent=ticket.type==="password"?"Mostrar":"Ocultar";
        };
        for(const copy of access.querySelectorAll("[data-copy]"))copy.onclick=async()=>{
            const input=copy.dataset.copy==="url"?el(access,"[data-endpoint]"):ticket;
            try {
                await navigator.clipboard.writeText(input.value);
                msg.textContent="Copiado para a área de transferência.";
            } catch {
                input.focus();
                input.select();
                msg.textContent="Use o comando de copiar do dispositivo.";
            }
        };
        const ping=el(access,"[data-ping]");
        if(ping)ping.onclick=async()=>{
            ping.disabled=true;
            try {
                const reply=await post(ping.dataset.path,ticket.value,{teste:true,frota_veiculo_id:ping.dataset.ping});
                msg.textContent=reply.teste?"Conexão confirmada. A posição foi preservada.":"Confira o rastreador.";
            } catch {msg.textContent="Falha no teste. Confira a conexão e a validade do token.";}
            finally {ping.disabled=false;}
        };
    }

    const portal=el(document,"[data-delivery-portal]");
    if(portal) {
        const driver=portal.dataset.deliveryPortal==="motorista";
        const login=el(portal,"[data-login]"),controls=el(portal,"[data-controls]"),result=el(portal,"[data-result]");
        const input=el(portal,"#ticket"),feed=el(portal,"[data-feed]"),identity=el(portal,"[data-identification]");
        const notify=el(portal,"[data-notify]"),rating=el(portal,"[data-rating]"),refresh=el(portal,"[data-refresh]");
        const original=notify.textContent;
        let token="",active=0,busy=false,notifications=false,known=null;
        const section=(title,items,empty)=>{
            const card=text("section","","dt-card");
            card.append(text("h2",title));
            if(!items.length)card.append(text("p",empty,"dt-note"));
            for(const row of items) {
                const block=text("article","","dt-entry");
                if(driver)block.append(text("span",row.state,"dt-badge"),text("h3",row.name),text("p",row.destination),
                    text("small",day(row.day)+" · "+row.plate));
                else block.append(text("h3",row.title),text("p",row.text),text("small",row.date));
                card.append(block);
            }
            feed.append(card);
        };
        function leave(message="Sessão encerrada.") {
            active++;
            token="";
            known=null;
            busy=notifications=false;
            controls.hidden=true;
            notify.textContent=original;
            feed.replaceChildren();
            if(rating){rating.reset();rating.hidden=true;}
            result.textContent=message;
            identity.textContent="";
            login.reset();
            login.hidden=false;
            input.disabled=false;
            refresh.disabled=false;
        }
        async function load(payload) {
            if(busy || !token)return;
            const call=++active;
            busy=refresh.disabled=input.disabled=true;
            if(rating)el(rating,"button").disabled=true;
            try {
                const route=driver?"/motorista/entregas":payload?"/entrega/avaliar":"/entrega/avisos";
                const data=await post(portal.dataset.api+route,token,payload);
                if(call!==active)return;
                login.hidden=true;
                controls.hidden=false;
                feed.replaceChildren();
                if(driver) {
                    identity.textContent=data.name+" · "+day(data.today);
                    section("Entregas de hoje",data.stops.filter(r=>r.day===data.today),"Nenhuma entrega para hoje.");
                    section("Outras entregas",data.stops.filter(r=>r.day!==data.today),
                        "Nenhuma outra rota em aberto ou encerrada nos últimos 30 dias.");
                } else {
                    identity.textContent=data.stars?"Avaliação registrada · "+data.stars+" de 5":"Avisos da transportadora";
                    section("Atualizações da entrega",data.messages,"Ainda não foram publicados avisos para esta entrega.");
                    rating.hidden=!data.mayReview;
                }
                const keys=driver?data.stops.map(row=>row.id):data.messages.map(row=>row.date+row.title+row.text);
                const added=known && keys.filter(key=>!known.has(key)).length;
                known=new Set(keys);
                result.textContent="Atualizado às "+new Date().toLocaleTimeString("pt-BR")+".";
                if(added) {
                    const message=driver?"Nova entrega disponível.":"Novo aviso da transportadora.";
                    result.textContent=message;
                    if(notifications && "Notification" in window && Notification.permission==="granted")
                        try{new Notification("Tonni Logística",{body:message});}catch{notifications=false;notify.textContent=original;}
                }
            } catch(error) {
                if(call!==active)return;
                if(error.expired){leave("Este acesso está indisponível ou expirou. Solicite um novo link.");return;}
                result.textContent=error.message?.startsWith("A avaliação")?error.message:
                    "Falha ao atualizar. Confira a conexão e tente de novo. Os dados anteriores podem estar desatualizados.";
            } finally {
                if(call===active){
                    busy=refresh.disabled=input.disabled=false;
                    if(rating)el(rating,"button").disabled=false;
                }
            }
        }
        login.onsubmit=event=>{
            event.preventDefault();
            token=input.value.trim().split("#").at(-1);
            input.value="";
            load();
        };
        if(rating)rating.onsubmit=event=>{
            event.preventDefault();
            load({nota:Number(el(rating,"#stars").value),comentario:el(rating,"#feedback").value});
        };
        notify.onclick=async()=>{
            if(notifications){notifications=false;notify.textContent=original;return;}
            if(!("Notification" in window)){result.textContent="Este navegador mostra avisos somente nesta página.";return;}
            const requested=token;
            let allowed=false;
            try {allowed=await Notification.requestPermission()==="granted";}
            catch { /* O navegador pode desabilitar a API. */ }
            if(!requested || requested!==token)return;
            notifications=allowed;
            if(notifications)notify.textContent="Desativar avisos";
            else result.textContent="Permita as notificações no navegador para receber avisos.";
        };
        el(portal,"[data-leave]").onclick=()=>leave();
        refresh.onclick=()=>load();
        window.addEventListener("pagehide",()=>leave());
        window.setInterval(()=>{if(!document.hidden && !controls.hidden)load();},30000);
        function openLink(){
            const value=location.hash.slice(1);
            if(!value)return;
            history.replaceState(null,"",location.pathname);
            // Um segundo link no mesmo endereço muda só o fragmento. Descarte a sessão
            // e invalide a resposta anterior antes de consultar a nova credencial.
            leave("Consultando acesso…");
            token=value;
            load();
        }
        window.addEventListener("hashchange",openLink);
        openLink();
    }

    const board=el(document,"[data-live-board]");
    if(board){
        const result=el(board,"[data-result]"),metrics=el(board,"[data-metrics]"),cards=el(board,"[data-cards]");
        const map=el(board,"[data-map]"),filter=el(board,"[data-filter]"),refresh=el(board,"[data-refresh]"),pause=el(board,"[data-pause]");
        const fold=s=>s.normalize("NFD").replace(/[\u0300-\u036f]/g,"").toLowerCase();
        const space="http://www.w3.org/2000/svg";
        let view=JSON.parse(board.dataset.initial);
        let paused=false,loading=false,failed=false,zoom=1,x=0,y=0,drag=null;
        const svg=(tag,attributes,label)=>{
            const item=document.createElementNS(space,tag);
            for(const [key,value] of Object.entries(attributes))item.setAttribute(key,String(value));
            if(label!==undefined)item.textContent=label;
            map.append(item);
        };
        function project(){
            x=Math.min(760-760/zoom,Math.max(0,x));
            y=Math.min(352-352/zoom,Math.max(0,y));
            map.setAttribute("viewBox",[x,y,760/zoom,352/zoom].join(" "));
        }
        for(const button of board.querySelectorAll("[data-zoom]"))button.onclick=()=>{
            const old=zoom;
            zoom=button.dataset.zoom==="reset"?1:Math.max(1,Math.min(8,zoom*(button.dataset.zoom==="in"?2:.5)));
            x+=380/old-380/zoom;y+=176/old-176/zoom;
            project();
        };
        map.onpointerdown=e=>{
            if(zoom===1)return;
            map.setPointerCapture(e.pointerId);
            drag={x,y,left:e.clientX,top:e.clientY};
        };
        map.onpointermove=e=>{
            if(!drag)return;
            const unit=760/(map.clientWidth*zoom);
            x=drag.x+(drag.left-e.clientX)*unit;y=drag.y+(drag.top-e.clientY)*unit;
            project();
        };
        map.onlostpointercapture=()=>{drag=null;};
        function renderMap(rows) {
            map.replaceChildren();
            const points=rows.filter(r=>r.latitude!==null);
            el(board,"[data-map-section]").hidden=!points.length;
            if(!points.length)return;
            const lats=[],lngs=[];
            for(const point of points){
                lats.push(point.latitude);lngs.push(point.longitude);
                if(point.targetLatitude!==null){lats.push(point.targetLatitude);lngs.push(point.targetLongitude);}
            }
            const maxLat=Math.max(...lats),minLat=Math.min(...lats),maxLng=Math.max(...lngs),minLng=Math.min(...lngs);
            const cos=Math.max(.001,Math.cos((maxLat+minLat)*Math.PI/360));
            const scale=Math.min(680/Math.max(.001,(maxLng-minLng)*cos),283/Math.max(.001,maxLat-minLat));
            const X=v=>380+(v-(minLng+maxLng)/2)*scale*cos;
            const Y=v=>176-(v-(minLat+maxLat)/2)*scale;
            for(const [index,row] of rows.entries()){
                if(row.latitude===null)continue;
                const cx=X(row.longitude),cy=Y(row.latitude);
                const color=row.stale?"#a15e08":"#174b93";
                if(row.targetLatitude!==null){
                    const tx=X(row.targetLongitude),ty=Y(row.targetLatitude);
                    svg("line",{x1:cx,y1:cy,x2:tx,y2:ty,stroke:color,"stroke-width":2,"stroke-dasharray":"6 5"});
                    svg("rect",{x:tx-7,y:ty-7,width:14,height:14,rx:3,fill:"#05866b"});
                }
                svg("circle",{cx,cy,r:17,fill:color,stroke:"white","stroke-width":3});
                svg("text",{x:cx,y:cy+6,"text-anchor":"middle",fill:"white","font-size":17,"font-weight":700},index+1);
            }
            project();
        }
        function render(){
            const query=fold(filter.value.trim());
            const rows=view.items.filter(row=>fold([row.name,row.vehicle,row.plate,row.driver,row.destination].join(" ")).includes(query));
            result.textContent=failed?"Falha de atualização. A última leitura é de "+view.asOf+".":
                (paused?"Atualização pausada · ":"Atualizado em ")+view.asOf+".";
            metrics.replaceChildren();
            const fresh=rows.filter(r=>r.latitude!==null && !r.stale).length;
            const late=rows.filter(r=>r.stale).length;
            for(const [label,value] of [["Rotas abertas",rows.length],["Com sinal",fresh],["Sinal antigo",late],["Sem leitura",rows.length-fresh-late]]){
                const block=text("div","");
                block.append(text("span",label),text("strong",value));
                metrics.append(block);
            }
            renderMap(rows);
            const active=document.activeElement?.dataset.routeKey;
            cards.replaceChildren();
            if(!rows.length)cards.append(text("p",query?"Nenhuma rota para esta pesquisa.":"Nenhum veículo em rota.","dt-card"));
            for(const [index,row] of rows.entries()){
                const item=text("article","","dt-card");
                item.dataset.vehicleId=row.id;
                const link=text("a","#"+(index+1)+" · "+row.plate+" · "+row.vehicle);
                link.href=board.dataset.route+row.id;
                link.dataset.routeKey=row.id;
                const line=text("h3","");
                line.append(link);
                const state=row.latitude===null?"Sem posição":row.stale?"Posição antiga":"Com sinal";
                item.append(text("small",state+" · "+row.state,"dt-badge"+(row.stale?" dt-late":"")),line,
                    text("p",row.driver+" · "+row.destination));
                if(row.latitude!==null)item.append(text("small",[row.asOf,row.latitude.toFixed(5)+", "+row.longitude.toFixed(5),
                    row.speed===null?"":row.speed.toLocaleString("pt-BR")+" km/h"].filter(Boolean).join(" · ")));
                if(row.arrival)item.append(text("p","Chegada estimada em "+row.arrival));
                cards.append(item);
                if(active===row.id)link.focus({preventScroll:true});
            }
        }
        async function reload(){
            if(loading)return;
            loading=refresh.disabled=true;
            try{
                const res=await fetch(board.dataset.url,{cache:"no-store",redirect:"error",headers:{Accept:"application/json"}});
                if(!res.ok){
                    if([401,403,404].includes(res.status))view={items:[],asOf:view.asOf};
                    throw new Error();
                }
                view=await res.json();
                failed=false;
            }catch{failed=true;}
            finally{loading=refresh.disabled=false;render();}
        }
        filter.oninput=()=>{zoom=1;render();};
        refresh.onclick=reload;
        pause.onclick=()=>{
            paused=!paused;
            pause.textContent=paused?"Retomar":"Pausar";
            if(paused)render();else reload();
        };
        window.setInterval(()=>{if(!paused && !document.hidden && !drag)reload();},20000);
        render();
    }
})();
