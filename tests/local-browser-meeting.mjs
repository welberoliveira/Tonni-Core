import assert from "node:assert/strict";
import { writeFile } from "node:fs/promises";
import { join } from "node:path";

export async function checkMeetingTools({run,cdp,eventually,work,presenter,listener,connected,sendChat,hasMessage,roomId}){
    const q=JSON.stringify;
    const node=selector=>"document.querySelector("+q(selector)+")";
    const click=async(tab,selector)=>assert.equal(await run(tab,"(()=>{const el="+node(selector)+";if(!el||el.disabled)return false;el.click();return true;})()"),true,selector);
    async function wait(tab,expr,message){
        try{await eventually(()=>run(tab,expr),message);}
        catch{
            const detail=await run(tab,"['[data-room-status]','[data-stage] h2','[data-news]','[data-warning]','[data-chat-status]'].map(s=>document.querySelector(s)?.textContent?.slice(0,110))");
            throw Error(message+" · "+JSON.stringify(detail));
        }
    }
    const visible=(tab,selector,label)=>wait(tab,node(selector)+"?.offsetWidth>0",label||selector);
    const has=(tab,selector,text)=>wait(tab,node(selector)+"?.textContent.includes("+q(text)+")",selector+" · "+text);
    async function panel(tab,key){
        const button='[data-open="'+key+'"]';
        if(await run(tab,node(button)+"?.getAttribute('aria-expanded')")!=="true")await click(tab,button);
        await visible(tab,"#"+key);
    }
    async function submit(tab,task,fields){
        const selector='[data-task="'+task+'"]';
        const valid=await run(tab,"(()=>{const f="+node(selector)+";for(const [name,value] of Object.entries("+q(fields)+")){const field=f.elements.namedItem(name);if(typeof value==='boolean')field.checked=value;else field.value=value;field.dispatchEvent(new Event('input',{bubbles:true}));field.dispatchEvent(new Event('change',{bubbles:true}));}if(!f.checkValidity())return false;f.requestSubmit();return true})()");
        assert.equal(valid,true,"Formulário "+task);
        await wait(tab,"!"+node(selector)+"?.dataset.busy","Conclusão de "+task);
    }
    async function capture(tab,name,selector){
        await run(tab,node(selector)+".scrollIntoView({block:'center',behavior:'instant'})");
        assert.equal(await run(tab,"document.documentElement.scrollWidth<=document.documentElement.clientWidth"),true,name+" · largura");
        const cap=await cdp("Page.captureScreenshot",{format:"png"},tab);
        await writeFile(join(work,name+".png"),Buffer.from(cap.data,"base64"));
    }
    const stage="[data-stage][data-ready]";
    await visible(presenter,stage);
    await visible(listener,stage);
    await cdp("Emulation.setDeviceMetricsOverride",{width:1366,height:940,deviceScaleFactor:1,mobile:false},presenter);
    await panel(listener,"settings");
    await click(listener,"[data-check-devices]");
    await wait(listener,node("[data-preview] video")+"?.videoWidth>0","Prévia local");
    await click(listener,"[data-save-devices]");
    await has(listener,"[data-device-status]","Preferências salvas");
    assert.ok(await run(listener,node("[data-preview] video")+".srcObject===null"));
    await panel(listener,"people");
    await click(listener,"[data-hand]");
    await click(listener,'[data-react="👏"]');
    await has(presenter,"[data-reactions]","👏");
    await has(presenter,"[data-reactions]","✋");
    await click(presenter,'[data-manage="lower"]');
    await has(listener,"[data-hand]","Levantar mão");
    await click(presenter,"[data-random]");
    await has(presenter,"[data-picked]","Convidado de teste");
    console.log("Colaboração · prévia local com dispositivos sintéticos, fim da captura, sorteio, reação e mão levantada em dois navegadores.");
    await panel(presenter,"notes");
    await submit(presenter,"notes",{text:"Prioridades da equipe"});
    await panel(listener,"notes");
    await wait(listener,node('[data-task="notes"] textarea')+".value==='Prioridades da equipe'","Leitura compartilhada das notas");
    await submit(listener,"notes",{text:"Conferir o cronograma e definir responsáveis."});
    await wait(presenter,node('[data-task="notes"] textarea')+".value.includes('cronograma')","Revisão das notas");
    await panel(presenter,"board");
    await panel(listener,"board");
    const stroke=async (tab,color,points)=>{
        const expression="(()=>{const c=document.querySelector('#board canvas'),r=c.getBoundingClientRect();document.querySelector('[data-color]').value="+q(color)+";return "+q(points)+".map(([x,y])=>[r.left+x*r.width,r.top+y*r.height])})()";
        await run(tab,node("#board canvas")+".scrollIntoView({block:'center',behavior:'instant'})");
        const path=await run(tab,expression);
        for(const [i,[x,y]] of path.entries()){
            await cdp("Input.dispatchMouseEvent",{type:i===0?"mousePressed":i===path.length-1?"mouseReleased":"mouseMoved",
                x,y,button:"left",buttons:i===path.length-1?0:1,clickCount:1},tab);
        }
    };
    const painted="(()=>{const c=document.querySelector('#board canvas');return c.getContext('2d').getImageData(0,0,c.width,c.height).data.some(x=>x<140)})()";
    await stroke(presenter,"#027c75",[[.12,.71],[.25,.54],[.38,.58],[.48,.35],[.57,.4],[.77,.18],[.68,.18],[.77,.18],[.77,.32]]);
    await wait(listener,painted,"Traço compartilhado");
    await stroke(listener,"#18365b",[[.08,.15],[.08,.8],[.9,.8]]);
    await wait(presenter,"(()=>{const c=document.querySelector('#board canvas');return c.getContext('2d').getImageData(0,0,c.width,c.height).data.some((x,i)=>i%4===2&&x===91)})()","Eixos do gráfico no quadro");
    await capture(presenter,"sala-quadro","#board");
    await click(listener,"[data-undo]");
    await panel(presenter,"poll");
    await submit(presenter,"poll",{text:"Quando vamos revisar o cronograma?",choices:"Hoje\nAmanhã"});
    await panel(listener,"poll");
    await visible(listener,'[data-vote="1"]');
    await click(listener,'[data-vote="1"]');
    await has(presenter,'[data-vote="1"]',"1 voto");
    await capture(listener,"sala-enquete-celular","#poll");
    await click(presenter,"[data-ballot] button:last-child");
    await has(listener,"[data-ballot]","encerrada");
    console.log("Quadro e notas · traços nos dois sentidos, desfazer, notas em duas versões e voto confirmado no celular.");
    await panel(presenter,"share");
    await submit(presenter,"timer",{minutes:5});
    await submit(presenter,"link",{text:"https://example.test/reuniao"});
    await panel(listener,"share");
    await has(listener,"[data-link]","example.test");
    await visible(listener,"[data-time]");
    const localVideo=await run(presenter,`(async()=>{
        const canvas=document.createElement('canvas');
        canvas.width=320;canvas.height=180;
        const ctx=canvas.getContext('2d'),stream=canvas.captureStream(12);
        const rec=new MediaRecorder(stream,{mimeType:'video/webm'}),parts=[];
        rec.ondataavailable=e=>parts.push(e.data);
        const done=new Promise(resolve=>rec.onstop=resolve);
        rec.start();
        for(let i=0;i<90;i++){
            ctx.fillStyle='#17365b';ctx.fillRect(0,0,320,180);
            ctx.fillStyle='#daf2ef';ctx.fillRect(16,130,3*i,8);
            ctx.font='21px sans-serif';ctx.fillText('Cronograma da equipe',16,90);
            await new Promise(r=>setTimeout(r,100));
        }
        rec.stop();await done;stream.getTracks().forEach(t=>t.stop());
        const file=new File(parts,'cronograma.webm',{type:'video/webm'});
        const input=document.querySelector('[data-task="upload"] input');
        const dt=new DataTransfer();dt.items.add(file);input.files=dt.files;input.form.requestSubmit();
        return file.size;
    })()`);
    assert.ok(localVideo>100);
    await visible(listener,"[data-load]");
    await click(listener,"[data-load]");
    const ready=node("[data-player] video")+".readyState>=2";
    await wait(presenter,ready,"Vídeo do organizador");
    await wait(listener,ready,"Vídeo do convidado");
    await click(presenter,"[data-play]");
    const video=node("[data-player] video");
    const playing="!"+video+".paused && "+video+".currentTime>0";
    await wait(listener,playing,"Reprodução compartilhada");
    await click(presenter,"[data-pause]");
    await wait(listener,video+".paused && !"+video+".ended && "+video+".currentTime>0","Pausa compartilhada antes do fim do vídeo");
    await capture(presenter,"sala-video","[data-player]");
    await click(presenter,"[data-play]");
    await wait(listener,playing,"Retomada pelo organizador");
    await click(presenter,"[data-stop]");
    await wait(listener,node("[data-player]")+".hidden","Retirada do vídeo");
    console.log("Apresentação · temporizador, link HTTPS sem navegação externa e vídeo WebM local enviado, reproduzido, pausado, retomado e retirado.");
    await panel(presenter,"settings");
    await submit(presenter,"rules",{drawing:true,writing:true,microphone:true});
    await wait(listener,node("#board canvas")+".getAttribute('aria-disabled')==='true'","Bloqueio do quadro");
    await wait(listener,node('[data-task="notes"] textarea')+".readOnly","Bloqueio das notas");
    await wait(presenter,connected,"Reconexão da organização");
    await wait(listener,connected,"Reconexão do convidado");
    await capture(presenter,"sala-bloqueios",'[data-task="rules"]');
    await panel(presenter,"groups");
    await submit(presenter,"groups",{minutes:10,choices:"Operações\nProduto",text:"Revisar as prioridades",random:true,return:true,choose:true,copyNotes:true,copyBoard:true});
    await panel(listener,"groups");
    const space=node("[data-stage]")+".dataset.space";
    const channel=node("[data-livekit-room]")+".dataset.channel";
    await wait(listener,space+"!=="+q(roomId)+" && "+node("[data-meeting-chat]")+".dataset.space==="+space,"Convidado no grupo");
    const side=await run(listener,space);
    await wait(listener,connected,"Mídia do grupo");
    await wait(presenter,connected,"Mídia principal");
    assert.notEqual(await run(listener,channel),await run(presenter,channel));
    assert.equal(await run(listener,hasMessage("Conferência concluída.")),false);
    assert.equal(await run(listener,painted),true);
    assert.ok(await run(listener,node('[data-task="notes"] textarea')+".value.includes('cronograma')"));
    await sendChat(listener,"Mensagem exclusiva do grupo");
    assert.equal(await run(presenter,hasMessage("Mensagem exclusiva do grupo")),false);
    await capture(presenter,"sala-grupos","#groups");
    await click(presenter,'[data-enter="'+side+'"]');
    await wait(presenter,hasMessage("Mensagem exclusiva do grupo"),"Conversa do grupo da equipe");
    await wait(presenter,connected+" && "+channel+"==="+q(await run(listener,channel)),"Entrada do organizador no canal do grupo");
    await click(presenter,"[data-finish]");
    for(const tab of [presenter,listener]){
        await wait(tab,space+"==="+q(roomId)+" && "+hasMessage("Conferência concluída."),"Retorno à sala principal");
        assert.equal(await run(tab,hasMessage("Mensagem exclusiva do grupo")),false);
        await wait(tab,connected,"Retorno da mídia");
    }
    assert.equal(await run(listener,channel),await run(presenter,channel));
    console.log("Grupos no Chrome · canais separados, quadro e notas copiadas, chat isolado, visita da organização e retorno dos dois à sala principal.");
}
