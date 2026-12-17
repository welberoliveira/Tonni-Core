import assert from "node:assert/strict";

export async function verifyResearch(browser, controls, tag) {
    const {js, until, screenshot}=browser;
    const {navigate, root, size, q, click, set, id, create, fits, session}=controls;
    const path=root.slice(0,-7)+"/pesquisas/";
    const remote=!!process.env.Tonni__Advocacia__Consultas__Local__Url;
    const name="Íris Fictícia "+tag;
    const customer=await create("clientes",{nome:name,documento:"52998224725"});
    const selected=await create("processos",{nome:"Revisão "+tag,cliente:id(customer),area:"Cível",classe:"Comum",
        fase:"Inicial",tribunal:"Tribunal de teste",responsavel:"Apoio "+tag,partes:name});
    const other=await create("clientes",{nome:"Outro "+tag,documento:"04252011000110"});
    const second=await create("processos",{nome:"Revisão B "+tag,cliente:id(other),area:"Cível",classe:"Comum",
        fase:"Inicial",tribunal:"Tribunal de teste",responsavel:"Apoio "+tag});
    const lawyer=await create("advogados",{nome:"Advogado "+tag,email:tag+"@example.test",oab:"2-"+tag,uf:"MG",status:"Ativo"});
    const input=(key,value)=>set('[name="'+key+'"]',value);
    async function change(key,value){
        await input(key,value);
        await js('document.querySelector('+q('[name="'+key+'"]')+').dispatchEvent(new Event("change",{bubbles:true}))');
    }
    async function submit(action,selector,form=""){
        const button=form+' button[name=acao][value="'+action+'"]';
        assert.ok(await js("document.querySelector("+q(button)+").form.checkValidity()"),action);
        await js("document.documentElement.dataset.leaving='yes'");
        await click(button);
        await until("!document.documentElement.dataset.leaving && document.readyState==='complete' && !!document.querySelector("+q(selector)+")",action+" · "+selector);
        assert.ok(await fits(),action);
        assert.ok(await js("!location.search"),"Pesquisa sem dados na URL");
    }
    await size(1330,950);
    await navigate(root);
    assert.ok(await js('!!document.querySelector('+q('a[href="'+path+'terceiros"]')+')'));
    await navigate(path+"terceiros");
    await input("termo","iris ficticia "+tag);
    await submit("local","[data-party-results]");
    assert.equal(await js("document.querySelectorAll('[data-hit]').length"),2);
    assert.ok(await js("!!document.querySelector("+q('[data-hit=processos] a[href="'+selected+'"]')+")"));
    await screenshot("pesquisa-partes");
    await change("tipo","documento");
    await input("termo","529.982.247-25");
    await submit("local","[data-party-results]");
    assert.ok(await js("!!document.querySelector("+q('[data-hit=clientes] a[href="'+customer+'"]')+")"));
    await change("tipo","oab");
    await input("termo","2."+tag);
    await change("uf","MG");
    await submit("local","[data-hit=advogados]");
    assert.ok(await js("!!document.querySelector("+q('[data-hit=advogados] a[href="'+lawyer+'"]')+")"));
    await size(390,950);
    await screenshot("pesquisa-oab-celular");
    await change("uf","SP");
    await submit("local","[data-party-results]");
    assert.equal(await js("document.querySelectorAll('[data-hit]').length"),0);
    if(remote){
        await change("tipo","nome");
        await input("termo","Fonte fictícia");
        await js("document.querySelector('[data-party] details').open=true");
        await click("[name=confirmar]");
        await submit("fonte","[data-remote-results]");
        assert.equal(await js("document.querySelectorAll('[data-remote-results] article').length"),1);
        assert.ok(await js("document.querySelector('[data-remote-results]').textContent.includes('Fonte simulada')"));
        await screenshot("pesquisa-fonte-celular");
    }
    console.log("Terceiros no Chrome · nome sem acento, parte e cliente sem duplicação, CPF, inscrição por UF, busca vazia e fonte simulada.");
    await navigate(path+"veiculos");
    await change("processo",id(selected));
    assert.equal(await js("document.querySelector('[name=documento]').value"),"529.982.247-25");
    await change("processo",id(second));
    assert.equal(await js("document.querySelector('[name=documento]').value"),"04.252.011/0001-10");
    await input("documento","52998224725");
    await submit("consultar","[role=alert]","[data-vehicle]");
    assert.ok(await js("document.querySelector('[role=alert]').textContent.includes('não corresponde')"));
    await screenshot("veiculos-inconsistente-celular");
    await size(1300,1060);
    await change("processo",id(selected));
    await change("modo","registro");
    await input("origem","Arquivo de teste");
    await input("protocolo","Ref-"+tag);
    await input("data","2026-01-01");
    await input("veiculos","ABC-1234; Modelo de teste\nXYZ1B23; Modelo dois");
    await click("[name=confirmar]");
    await js("document.querySelector('[data-vehicle]').scrollIntoView({block:'center'})");
    await screenshot("veiculos-retorno");
    await submit("consultar","[data-return]","[data-vehicle]");
    assert.equal(await js("document.querySelectorAll('[data-car]').length"),2);
    const saved=await js("document.querySelector('[data-return]').dataset.return");
    await change("cliente",id(other));
    await submit("filtrar","[data-history]");
    assert.equal(await js("document.querySelectorAll('[data-return]').length"),0);
    await change("cliente",id(customer));
    await submit("filtrar","[data-return]");
    assert.equal(await js("document.querySelector('[data-return]').dataset.return"),saved);
    if(remote){
        await size(390,980);
        await change("processo",id(selected));await change("modo","fonte");
        await click("[name=confirmar]");
        await submit("consultar","[data-return]","[data-vehicle]");
        assert.equal(await js("document.querySelectorAll('[data-return]').length"),2);
        assert.ok(await js("document.querySelector('[data-history]').textContent.includes('QAT1C23')"));
        await screenshot("veiculos-historico-celular");
    }
    const row='[data-return="'+saved+'"]';
    await js("document.querySelector("+q(row+" details")+").open=true");
    await click(row+" [name=retirada]");
    await submit("retirar","[role=status]",row);
    assert.ok(await js("!document.querySelector("+q(row)+")"));
    const privatePage=await session.request(path+"veiculos");
    assert.equal(privatePage.status,200);
    assert.ok(!privatePage.html.includes("Ref-"+tag));
    await size(1380,1050);
    console.log("Veículos no Chrome · processo, troca do documento, divergência recusada, retorno informado, fonte simulada, histórico por cliente e retirada.");
    const {verifyAssistant}=await import("./local-browser-legal-assistant.mjs");
    await verifyAssistant(browser,controls,customer,selected,other);
}
