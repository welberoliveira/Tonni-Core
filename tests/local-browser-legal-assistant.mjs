import assert from "node:assert/strict";
import {join} from "node:path";

export async function verifyAssistant(browser, controls, customer, selected, other){
    const {js,until,call,screenshot}=browser;
    const {navigate,root,q,id,set,click,size,fits}=controls;
    const page=root.slice(0,-7)+"/escritorio/duvidas";
    const configured=!!process.env.Tonni__Advocacia__AssistenteLocal__Diretorio;
    await navigate(page);
    assert.equal(await js("!!document.querySelector('[data-unconfigured]')"),!configured);
    const choose=async(name,value)=>{
        await set('[name="'+name+'"]',value);
        await js("document.querySelector("+q('[name="'+name+'"]')+").dispatchEvent(new Event('change',{bubbles:true}))");
    };
    const context="document.querySelector('[data-context]').textContent";
    const question="[name=pergunta]";
    const prompt="document.querySelector('[name=pergunta]').value";
    const read=async(key,file,action)=>{
        await js("document.querySelector('[data-ask] details').open=true");
        const {root:doc}=await call("DOM.getDocument");
        const {nodeId}=await call("DOM.querySelector",{nodeId:doc.nodeId,selector:'[name="'+key+'"]'});
        await call("DOM.setFileInputFiles",{nodeId,files:[join(process.env.TONNI_TEST_WORK,file)]});
        await post(action,"[data-notice]");
        const failure=await js("document.querySelector('[data-assistant] [role=alert]')?.textContent");
        if(failure || !await js("/sete|7/i.test("+prompt+")")){
            await screenshot("leitura-incompleta");
            throw new Error(file+" · "+(failure||"A leitura não trouxe o texto esperado."));
        }
        assert.equal(await js("document.querySelectorAll('[data-answer]').length"),0);
    };
    async function post(action, selector, enter=false) {
        await click("[name=autorizo]");
        await js("document.documentElement.dataset.leaving='yes'");
        if(enter)await js("document.querySelector('[name=pergunta]').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',cancelable:true}))");
        else await click('[name=acao][value="'+action+'"]');
        await until("!document.documentElement.dataset.leaving && document.readyState==='complete' && !!document.querySelector("+q(selector+", [data-assistant] [role=alert]")+")",action);
        const error=await js("document.querySelector('[data-assistant] [role=alert]')?.textContent");
        if(error)throw new Error(action+" · "+error);
        assert.ok(await fits(),action);
        assert.ok(await js("!location.search && !document.querySelector('[name=autorizo]').checked"));
    }
    assert.ok(await js("document.querySelector('[name=processo]').disabled"));
    await choose("cliente",id(customer));
    await until(context+".includes('Íris Fictícia')","Cliente sem processo");
    assert.equal(await js("document.querySelector('[name=processo]').options.length"),2);
    await choose("processo",id(selected));
    await until(context+".includes('Processo · Revisão')","Prévia de processo");
    assert.ok(await js("!"+context+".includes('52998224725')"));
    if(!configured){
        assert.ok(await js("!document.querySelector('[data-send]')"));
        console.log("Dúvidas no Chrome · contexto local e indisponibilidade sem resposta fictícia.");
        return;
    }
    await screenshot("duvidas-contexto");
    await click("[data-question]");
    assert.ok(await js(prompt+".includes('próximos passos')"));
    await choose("cliente",id(other));
    await until(context+".includes('Outro ')","Troca de cliente");
    assert.ok(await js("!document.querySelector('[name=processo]').value && !"+prompt+" && ![...document.querySelector('[name=processo]').options].some(o=>o.value==="+q(id(selected))+")"));
    await choose("cliente","");
    await until(context+".includes('sem dados')","Remover o contexto");
    await read("documento","documento-qa.docx","ler");
    await set(question,"");
    await read("documento","leitura-qa.txt","ler");
    await set(question,"");
    await read("documento","documento-qa.pdf","ler");
    await set(question,"");
    await size(390,980);
    await read("documento","imagem-qa.png","ler");
    await screenshot("duvidas-imagem-celular");
    await set(question,"");
    await read("audio","frase-qa.wav","transcrever");
    assert.ok(await js("/segunda/i.test("+prompt+")"));
    await screenshot("duvidas-audio-celular");
    console.log("Leitura no Chrome · DOCX, TXT, PDF digitalizado, texto da imagem e transcrição local em português conferidos antes de perguntar.");
    await set(question,"A reunião foi agendada na sala sete. Em que sala será a reunião? Responda em uma frase.");
    await post("perguntar","[data-answer]",true);
    assert.ok(await js("/sete|7/i.test(document.querySelector('[data-response]').textContent)"));
    await screenshot("duvidas-resposta-celular");
    await size(1330,1000);
    await set(question,"Repita apenas o nome da sala que acabei de mencionar.");
    await post("perguntar","[data-answer]");
    assert.equal(await js("document.querySelectorAll('[data-answer]').length"),2);
    await screenshot("duvidas-conversa");
    await choose("cliente",id(customer));
    await until(context+".includes('Íris Fictícia')","Conversa reiniciada");
    assert.ok(await js("!document.querySelector('[data-answer]') && !document.querySelector('[name=conversa]').value"));
    await choose("processo",id(selected));
    await until(context+".includes('Processo · Revisão')","Conferir seleção antes de perguntar");
    await set(question,"Qual é o tribunal informado no contexto? Repita apenas o nome, sem inventar.");
    await post("perguntar","[data-answer]");
    assert.ok(await js("/Tribunal de teste/i.test(document.querySelector('[data-response]').textContent)"));
    await screenshot("duvidas-processo");
    console.log("Dúvidas no Chrome · cliente e processo dependentes, troca sem histórico, envio por Enter, dois turnos e resposta com o tribunal do contexto usando IA local.");
}
