import assert from "node:assert/strict";

export async function verifyWarehouseTrace({root,admin,stamp,lines,create,switchUser,delivery,js,call,click,set,until,fits,screenshot}) {
    const labels=root+"/ler-etiquetas";
    const track=root+"/rastreio-documentos";
    const pallet="PL-"+stamp;
    const path=root+"/paletes/"+lines[0].paleteRecebido;
    const resize=width=>call("Emulation.setDeviceMetricsOverride",{width,height:width<600?844:1020,deviceScaleFactor:1,mobile:width<600});
    async function submit(condition) {
        await js("document.documentElement.dataset.submitting='1'");
        await click("[data-trace-go]");
        await until("!document.documentElement.dataset.submitting && document.readyState==='complete' && ("+condition+")","Filtrar rastreio");
    }
    const result="document.querySelectorAll('[data-trace-item]').length===1";
    await switchUser(admin,labels);
    await set("q",pallet);
    await submit(result);
    assert.equal(await js("document.querySelector('[data-trace-item] a').pathname"),path);
    await resize(390);
    assert.ok(await fits(),"Abrir palete por etiqueta no celular");
    await screenshot("etiqueta-palete-celular");
    // O dispositivo é inteiramente sintético. Nenhum acesso à câmera física.
    await js(`(()=>{
        const surface=document.createElement("canvas");
        surface.width=320; surface.height=240;
        const ctx=surface.getContext("2d");
        ctx.fillStyle="#255576";ctx.fillRect(0,0,320,240);
        let started=0;
        Object.defineProperty(navigator,'mediaDevices',{configurable:true,value:{
            async getUserMedia(){
                started++;
                const stream=surface.captureStream(8);
                window.syntheticTrack=stream.getVideoTracks()[0];
                setTimeout(()=>{ctx.fillRect(0,0,5,5);},100);
                return stream;
            }
        }});
        window.BarcodeDetector=class {
            async detect(){return started===1?[]:[{rawValue:${JSON.stringify(pallet)}}];}
        };
        return true;
    })()`);
    await set("q","");
    await click("[data-camera-on]");
    await until("document.querySelector('[data-camera-message]').textContent.includes('Aponte')","Abrir câmera simulada");
    await click("[data-camera-off]");
    assert.ok(await js("window.syntheticTrack.readyState==='ended' && document.querySelector('[data-trace-video]').srcObject===null"));
    await js("document.documentElement.dataset.scanning='1'");
    await click("[data-camera-on]");
    await until("!document.documentElement.dataset.scanning && document.readyState==='complete' && "+result,"Reconhecer etiqueta simulada");
    assert.equal(await js("document.querySelector('[data-trace-item] a').pathname"),path);
    await js("Object.defineProperty(window,'BarcodeDetector',{value:undefined,configurable:true});true");
    await click("[data-camera-on]");
    assert.match(await js("document.querySelector('[data-camera-message]').textContent"),/indisponível/);
    console.log("Etiqueta no Chrome · código manual e detector simulado localizaram o mesmo palete a 390 px, câmera sintética encerrada e digitação disponível sem detector.");

    await resize(1360);
    for(const type of ["CT-e","NF-e"])await create("transporte",{"f.nome":type+"-"+stamp,"f.tipo":type,
        "f.serie":"1","f.entrega":delivery,"f.data":"2026-12-14"});
    await switchUser(admin,track);
    await click("[data-trace-pause]");
    assert.equal(await js("document.getElementsByName('pausa')[0].value"),"1");
    await set("q",stamp);
    await set("tipo","CT-e");
    await set("situacao","Entregue");
    await submit(result);
    assert.equal(await js("document.querySelector('[data-trace-item] a').pathname"),root+"/entregas/"+delivery);
    const text=await js("document.querySelector('[data-trace-item]').innerText");
    assert.ok(text.includes("CT-e-"+stamp) && text.includes("Devolvido 2"),"Documento ligado à devolução");
    const csv=await js("(async()=>await (await fetch(document.querySelector('[data-trace-export]').href)).text())()");
    assert.ok(csv.includes("CT-e-"+stamp) && !csv.includes("NF-e-"+stamp),"CSV do filtro");
    await screenshot("rastreio-documento");
    await set("exibir","grade");
    await submit(result);
    assert.equal(await js("document.querySelector('[data-layout]').dataset.layout"),"grade");
    await set("exibir","cards");
    await submit(result);
    assert.equal(await js("document.querySelector('[data-layout]').dataset.layout"),"cards");
    await click("[data-trace-pause]");
    assert.equal(await js("document.getElementsByName('pausa')[0].value"),"0");
    await resize(390);
    assert.ok(await fits(),"Cartões de rastreio no celular");
    await js("document.querySelector('[data-trace-item]').scrollIntoView({block:'center'})");
    await screenshot("rastreio-cartoes-celular");
    await resize(1360);
    console.log("Rastreio no Chrome · CT-e e NF-e do romaneio, filtro de entrega, devolução, CSV, tabela, grade, cartões a 390 px, pausa e retomada.");
}
