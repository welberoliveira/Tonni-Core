import assert from "node:assert/strict";

// As duas fontes são públicas. A execução online é explícita e não usa credenciais de cliente.
export async function verifyProcurement({call, go, js, until, screenshot}) {
    const size=(width,height)=>call("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:1,mobile:width<600});
    const root="/editais/consulta";
    const session=root+"/ata-sessao", opportunities=root+"/oportunidades";
    const id="E51B7ADE.18C3EF87.A2DA32A3.C6C64077.D4663DF9";
    const ready=async (selector,title)=>until("document.readyState==='complete' && !document.documentElement.dataset.waiting && !!document.querySelector("+JSON.stringify(selector)+")",title);
    const click=async selector=>js("document.querySelector("+JSON.stringify(selector)+").click()");
    async function submit(selector,expected,title) {
        await js("document.documentElement.dataset.waiting='1'");
        await click(selector);
        await ready(expected,title);
    }
    const fits=async ()=>assert.ok(await js("document.documentElement.scrollWidth<=document.documentElement.clientWidth"),"Largura da consulta");
    await click('a[href$="/ata-sessao"]');
    await ready("[data-session-form]","Abrir ata de sessão");
    assert.equal(await js("location.pathname"),session);
    assert.equal(await js("document.querySelectorAll('[data-session-form] input[maxlength=\"8\"]').length"),5);
    assert.equal(await js("document.querySelector('[data-session-form]').checkValidity()"),false);
    const paste=async code=>js(`(()=>{const data=new DataTransfer();data.setData("text/plain",${JSON.stringify(code)});
        document.querySelector("[name=parte1]").dispatchEvent(new ClipboardEvent("paste",{clipboardData:data,cancelable:true,bubbles:true}));
        return [...document.querySelectorAll("[data-session-form] input")].map(input=>input.value).join(".");})()`);
    assert.equal(await paste("0".repeat(40)),"00000000.00000000.00000000.00000000.00000000");
    await submit("[data-session-form] button[type=submit]","[role=alert]","Ata ausente");
    assert.ok(await js("document.querySelector('[role=alert]').textContent.includes('não encontrou ata')"));
    await fits();
    await screenshot("ata-ausente-celular");
    await submit("[data-clear]","[data-session-form]","Limpar ata");
    assert.ok(await js("!location.search && [...document.querySelectorAll('[data-session-form] input')].every(input=>!input.value)"));
    assert.equal(await paste(id.toLowerCase()),id);
    await submit("[data-session-form] button[type=submit]","[data-minutes]","Confirmar identificador na fonte");
    assert.equal(await js("document.querySelector('.pcb-code').textContent"),id);
    assert.equal(await js("document.querySelector('[data-minutes] a').href"),"https://www2.comprasnet.gov.br/siasgnet-sp/consultarAta.do?method=visualizarAta&codigoAta=15242");
    await fits();
    await size(1370,1000);
    await screenshot("ata-sessao");
    console.log("Ata no Chrome · colagem de cinco partes, identificação ausente, limpeza, conferência do documento publicado e link oficial.");

    await click('a[href$="/oportunidades"]');
    await ready("[data-portal-form]","Abrir filtros especiais");
    assert.equal(await js("location.pathname"),opportunities);
    assert.ok(await js("document.querySelector('[name=municipio]').disabled"));
    const change=async value=>js("(()=>{const f=document.querySelector('[name=uf]');f.value="+JSON.stringify(value)+";f.dispatchEvent(new Event('change',{bubbles:true}));})()");
    await change("SP");await change("MG");
    await ready('[name=municipio] option[value="100131067"]',"Lista de Minas Gerais");
    assert.ok(await js("[...document.querySelector('[name=municipio]').options].slice(1).every(o=>o.value.startsWith('100131'))"));
    await js("document.querySelector('[name=municipio]').value='100131067';document.querySelector('[name=ordem]').value='antigos'");
    await submit("[data-portal-form] [name=buscar]","[data-portal-item]","Exclusivo ME por município");
    assert.ok(await js("document.querySelector('[name=municipio]').selectedOptions[0].textContent==='Belo Horizonte'"));
    assert.ok(await js("[...document.querySelectorAll('[data-portal-item]')].every(card=>card.innerText.includes('Exclusivo ME') && card.querySelector('a').pathname.startsWith('/processos/mg/'))"));
    await fits();
    await screenshot("oportunidades-me");
    const href=await js("document.querySelector('[data-download]').href");
    assert.ok(href.includes("100131067") && href.includes("ordem=antigos") && href.includes("grupo=me"));
    const csv=await js(`(async()=>{const r=await fetch(document.querySelector("[data-download]").href),data=await r.text();
        const anchors=Array.from(document.querySelectorAll("[data-portal-item] a"),a=>a.href);
        return [r.status, r.headers.get("Content-Type").startsWith("text/csv"), data.includes("Belo Horizonte"),
                anchors.every((href,i)=>data.split("\\n")[i+1]?.includes(href))]})()`);
    assert.deepEqual(csv,[200,true,true,true]);
    await submit("a[rel=next]","[data-portal-result]","Próxima página de ME");
    assert.ok(await js("location.search.includes('p=2') && location.search.includes('100131067') && document.querySelector('a[rel=prev]').search.includes('p=1')"));
    await js("document.querySelector('.pcb-paging').scrollIntoView({block:'end',behavior:'instant'})");
    await screenshot("oportunidades-pagina");
    console.log("Exclusividade no Chrome · troca rápida de UF, municípios de MG, Belo Horizonte, processos marcados pela fonte, ordem, paginação e CSV.");
    await change("");
    await click("[name=grupo][value=baixa]");
    await js("document.querySelector('[name=ordem]').value='recentes'");
    await submit("[data-portal-form] [name=buscar]","[data-portal-item]","Baixa concorrência na fonte");
    assert.ok(await js("document.querySelector('.pcb-result-head a').search.includes('filtroEspecial=4') && document.querySelector('[name=municipio]').disabled"));
    assert.ok(await js("[...document.querySelectorAll('[data-portal-item]')].every(el=>el.innerText.includes('Baixa concorrência'))"));
    await size(390,980);
    await fits();
    await js("document.querySelector('.pcb-result-head').scrollIntoView({block:'center',behavior:'instant'})");
    await screenshot("oportunidades-baixa-celular");
    await js("document.querySelector('[name=objeto]').value='tonniverificacaosemresultadosq'");
    await submit("[data-portal-form] [name=buscar]","[data-portal-result] [role=status]","Sem oportunidades");
    assert.ok(await js("!document.querySelector('[data-portal-item]') && !document.querySelector('[data-download]') && document.querySelector('[name=grupo]:checked').value==='baixa'"));
    await fits();
    assert.ok(await js("document.querySelector('[data-portal-result] [role=status]').getBoundingClientRect().bottom<=innerHeight"),"Busca vazia visível no celular");
    await screenshot("oportunidades-vazio");
    await size(1380,1050);
    console.log("Concorrência no Chrome · classificação de baixa concorrência do portal, ordem recente, celular e busca sem resultado com filtro preservado.");
}
