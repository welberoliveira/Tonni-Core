import assert from "node:assert/strict";

export async function verifyChargingOffice(browser,controls,{driver,email,device,code,charge}) {
    const {js,until,screenshot}=browser;
    const {root,session,navigate,click,set,q,create,action,inspect,size,fits,send,id}=controls;
    const form="[data-expansion-form]";
    const at=selector=>js("document.querySelector("+q(selector)+").scrollIntoView({block:'center',behavior:'instant'})");
    const field=k=>js("document.querySelector("+q('[name="f.'+k+'"]')+").value");
    const has=selector=>js("!!document.querySelector("+q(selector)+")");
    const follow=async(selector,path)=>{
        await click(selector);
        await until("location.pathname==="+q(path)+" && document.readyState==='complete'",path);
    };
    const grid=async(key,values)=>{
        await js("document.querySelector('[data-expansion-grid]').open=true");
        await click("[data-add-row]");
        for(const [k,v] of Object.entries(values))await set('[name="g.'+key+'.0.'+k+'"]',v);
    };
    const remove=async path=>{
        await navigate(path);
        await click('.expansion-actions a[href="#excluir"]');
        await click('#excluir button[type=submit]');
        await until("location.pathname==="+q(path.slice(0,path.lastIndexOf("/")))+" && !!document.querySelector('.expansion-notice')","Restaurar configuração");
        assert.equal((await inspect(path)).record.archived,true);
    };
    await size(1440,1040);
    for (const [key,recordId] of [["estacoes",device.station],["conectores",device.connector]]) {
        const path=root+"/"+key;
        const item=await inspect(path+"/"+recordId);
        assert.ok(item.record.name);
        const filtered=path+"?q="+encodeURIComponent(item.record.name);
        await navigate(filtered);
        assert.ok(await has('main button[name="csv"]'));
        const exported=await session.request(filtered+"&csv=1");
        assert.equal(exported.status,200);
        assert.ok(exported.html.includes(item.record.name) && exported.html.includes(recordId));
        const absent=await session.request(path+"?csv=1&q=ausente_"+code);
        assert.equal(absent.status,200);
        assert.ok(!absent.html.includes(recordId) && absent.html.includes("Situação"));
    }
    console.log("Equipamentos no Chrome · exportação das estações e dos conectores com e sem resultado para cada filtro.");
    await navigate(root+"/dicionarios-rede/novo");
    await grid("termosRede",{codigo:"P1",rotulo:"Aviso prioritário",ordem:"1",status:"Ativo"});
    const dict=await send(form,{nome:"Prioridades "+code,tipo:code,status:"Ativo"},"Ativo");
    assert.ok(await has("[data-network-entry]"));
    const csv=await session.request(root+"/dicionarios-rede?tipo="+code+"&csv=1");
    assert.equal(csv.status,200);
    assert.ok(csv.html.includes("P1") && csv.html.includes("Aviso prioritário"));
    const news=await create("comunicados",{nome:"Manutenção "+code,tipo:"Manutenção",idioma:"Português",texto:"Conferir o conector da unidade.",
        dicionario:id(dict),assunto:"P1"},"Rascunho");
    await action("publicar-comunicado",{},"Publicado");
    await action("ler-comunicado",{},"Publicado");
    const article=await inspect(news);
    assert.equal(article.fields.leituras,"1");
    assert.equal(article.fields.rotulo,"Aviso prioritário");
    const query=root+"/comunicados?q="+code+"&situacao=Publicado&tipo=Manuten%C3%A7%C3%A3o&idioma=Portugu%C3%AAs";
    await navigate(query);
    assert.equal(await js("document.querySelectorAll('main tbody tr').length"),1);
    await screenshot("rede-comunicados");
    await follow("main table tbody a",news);
    assert.equal(await js("new URL(location.href).searchParams.get('idioma')"),"Português");
    await action("retirar-comunicado",{motivo:"Corrigir aviso"},"Rascunho");
    await navigate(query);
    assert.equal(await js("Array.from(document.querySelectorAll('main tbody a')).some(a=>a.pathname==="+q(news)+")"),false);
    const feedback=await create("retornos-rede",{nome:"Revisão "+code,tipo:"Problema",contato:email,estacao:device.station,
        texto:"Inspecionar tomada"},"Rascunho");
    await action("enviar-retorno",{},"Enviado");
    await action("responder-retorno",{resposta:"Em inspeção"},"Respondido");
    await action("reabrir-retorno",{motivo:"Conferir novamente"},"Reaberto");
    await action("responder-retorno",{resposta:"Tomada liberada"},"Respondido");
    const ticket=(await inspect(feedback)).fields;
    assert.ok(ticket.historicoRetorno.includes("Em inspeção") && ticket.resposta==="Tomada liberada");
    await size(390,844);
    await at(".expansion-detail");
    assert.ok(await fits(),"Atendimento no celular");
    await screenshot("rede-atendimento-celular");
    await size(1440,1040);
    const release=await create("versoes-rede",{nome:"Portal "+code,tipo:"Web",versao:"1.0.1",texto:"Ajuste no atendimento."},"Rascunho");
    await action("publicar-versao",{},"Vigente");
    assert.ok((await inspect(release)).fields.publicadoEm);
    console.log("Rede no Chrome · dicionário, CSV, comunicado, leitura, filtro preservado, atendimento reaberto a 390 px e versão vigente.");

    const menu=await create("menu-rede",{nome:"Suporte "+code,tipo:"Atalho",perfil:"Administração",destino:"guia-ocpp",ordem:"1",status:"Ativo"});
    const selector='nav a[href="'+root+'/guia-ocpp"]';
    try {
        assert.equal(await js("document.querySelector("+q(selector)+").textContent.trim()"),"Suporte "+code);
        await follow(selector,root+"/guia-ocpp");
        assert.ok(await js("document.querySelector('[data-network]').innerText.includes('StopTransaction')"));
        await screenshot("rede-guia-ocpp");
        await navigate(menu+"/editar");
        await send(form,{status:"Inativo"},"Inativo");
        assert.ok(!await has(selector));
        await navigate(root+"/guia-ocpp");
        await follow(".ev-band a",root+"/guia-rede");
        await size(390,844);
        await click(".ev-modules summary");
        assert.ok(await fits(),"Guia de operação no celular");
        await screenshot("rede-guia-celular");
        await size(1440,1040);
    } finally { await remove(menu); }
    assert.ok(await has(selector));
    console.log("Menu de recarga no Chrome · atalho do perfil, guias, ocultação sem revogar acesso e restauração do menu.");

    const consolePath=root+"/configuracoes-rede";
    await navigate(root+"/meios-rede/novo");
    await grid("opcoesRecarga",{valor:"15",status:"Ativo"});
    const channel=await send(form,{nome:"Canal "+code,tipo:"Pix",ordem:"1",status:"Ativo"},"Ativo");
    let policy;
    try {
        await navigate(root+"/parametros-rede/novo");
        await click('[name="f.somarTaxa"]');
        policy=await send(form,{nome:"Unidade "+code,codigo:code,minutos:"20",taxa:"0.10",fator:"0.25",status:"Ativo"},"Ativo");
        await navigate(consolePath);
        await screenshot("rede-parametros");
        await size(390,844);
        await at("[data-prepay]");
        assert.ok(await fits(),"Pré-pagamento no celular");
        await screenshot("rede-pagamento-celular");
        await follow('[data-prepay] a[data-amount][href*="'+id(channel)+'"]',root+"/carteira/novo");
        assert.equal(await field("canalRede"),id(channel));
        assert.equal(Number(await field("valor")),15);
        assert.equal(await field("tipo"),"Pré-pagamento confirmado");
        const credit=await send(form,{nome:"Pré-pago "+code,motorista:id(driver),referenciaExterna:"Teste "+code},"Rascunho");
        await action("creditar",{},"Confirmado");
        assert.equal((await inspect(credit)).record.state,"Confirmado");
        await size(1440,1040);
        await navigate(root+"/operacao?estacao="+device.station);
        assert.ok(await has(".ev-stale"));
        await click("[data-ev-night]");
        await size(390,844);
        await browser.call("Network.enable");
        await browser.call("Network.emulateNetworkConditions",{offline:true,latency:0,downloadThroughput:0,uploadThroughput:0});
        try {
            await click("[data-ev-auto]");
            await until("document.querySelector('[data-ev-status]').innerText.includes('Sem atualização')","Aviso de atualização interrompida");
            assert.ok(await has('.ev-night [data-station="'+device.station+'"] .ev-stale'));
            assert.ok(await fits(),"Painel desconectado no celular");
            await at("[data-ev-status]");
            await screenshot("rede-interrupcao-celular");
            await click("[data-ev-auto]");
        } finally {
            await browser.call("Network.emulateNetworkConditions",{offline:false,latency:0,downloadThroughput:-1,uploadThroughput:-1});
        }
        await size(1440,1040);
        await click("[data-ev-auto]");
        await until("!!document.querySelector('[data-ev-status][data-last-update]')","Atualização no modo escuro");
        assert.ok(await has(".ev-night .ev-stale"));
        assert.ok(await has('.ev-night [data-station="'+device.station+'"]'));
        assert.equal(await has('[data-station]:not([data-station="'+device.station+'"])'),false);
        await screenshot("rede-monitoramento");
        await click("[data-ev-auto]");
        await click("[data-ev-night]");
        assert.ok(await has('[data-ev-auto][aria-pressed="false"]'));
        assert.equal(await has(".ev-night"),false);
        console.log("Monitoramento no Chrome · falha e retomada da consulta, atualização automática, filtro por estação, alerta de estado, modo escuro e pausa conferidos.");
        await navigate(consolePath);
        await follow("[data-network-wallet]",root+"/sessoes/novo");
        assert.equal(await field("pagamento"),"Manual por e-mail");
        const order=await send(form,{nome:"Carga manual "+code,estacao:device.station,conector:device.connector,emailCarga:email},"Solicitada");
        const pending=(await inspect(order)).fields;
        assert.equal(pending.motorista,id(driver));
        assert.equal(Number(pending.tarifaContratada),2.30);
        await charge(pending.identificadorRecarga);
        await navigate(order);
        const closed=await inspect(order);
        assert.equal(closed.record.state,"Encerrada");
        assert.deepEqual(["consumo","adicional","valor","carbono"].map(k=>Number(closed.fields[k])),[5,0.5,11.5,1.25]);
        assert.equal(await js("document.querySelectorAll('[data-related=transacoes]').length"),1);
        await screenshot("rede-carga-manual");
        const bill=await controls.link("transacoes");
        assert.equal((await inspect(bill)).record.state,"Paga");
        const wallet=root+"/movimentos-carteira?motorista="+id(driver);
        await navigate(wallet);
        assert.equal((await js("document.querySelector('[data-ev-balance]').innerText")).replace(/\s/g,""),"R$33,50");
        await screenshot("rede-carteira");
        await navigate(bill);
        await action("estornar",{motivo:"Conferir carteira"},"Estornada");
        await navigate(credit);
        await action("reverter-credito",{motivo:"Desfazer crédito de teste"},"Estornado");
        await navigate(wallet);
        assert.equal((await js("document.querySelector('[data-ev-balance]').innerText")).replace(/\s/g,""),"R$30,00");
        console.log("Carga manual no Chrome · pré-pagamento, alerta de estado, preço de 2,30, 5 kWh, 1,25 kg de referência, um débito de 11,50 e estorno.");
    } finally {
        if(policy)await remove(policy);
        await navigate(channel+"/editar");
        await send(form,{status:"Inativo"},"Inativo");
    }
}
