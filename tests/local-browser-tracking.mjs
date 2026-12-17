import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { collectOpticalQr } from "./local-browser-qr.mjs";
import { openExpansionPage } from "./local-browser-expansion.mjs";

// O código público pode conter os mesmos dígitos do custo. Só o título exato da ficha é autorizado.
export function checkTrackingPrivacy(text, key, code, heading) {
    if (code !== null) {
        assert.ok(/^[0-9A-F]{10}$/.test(code), "Código do pedido ausente ou inválido na ficha");
        assert.ok((heading === "Pedido " + code || heading === "PEDIDO " + code) && text.includes(heading), "Código público divergente da ficha");
        text = text.replace(heading, "");
    }
    for (const secret of [key,"Reservado","35,00","188","exemplo@example.test","31999990000","Laboratório interno"])
        assert.ok(!text.includes(secret), "A consulta expôs um dado interno");
}

export async function verifyOpticalTracking(browser) {
    const {js,until,call,origin,screenshot}=browser;
    const {root,session,create,click,inspect,send,navigate,id,size,fits,q,action}=await openExpansionPage(browser,"oticas");
    const key=randomUUID().slice(0,8);
    const date=new Date();
    const day=n=>new Date(date.getFullYear(),date.getMonth(),date.getDate()+n,12).toISOString().slice(0,10);
    await size(1420,1040);
    const client=id(await create("clientes",{nome:"Ana Reservado "+key,tipo:"Física",status:"Ativo",email:"exemplo@example.test",whatsapp:"31999990000"}));
    const lab=id(await create("laboratorios",{nome:"Laboratório interno "+key,status:"Ativo"}));
    const product=id(await create("produtos",{nome:"Armação "+key,sku:"OS-"+key,tipo:"Armação",valor:"180",status:"Ativo"}));
    await create("inventarios",{nome:"Abertura "+key,produto:product,quantidade:"3",data:day(0),motivo:"Contagem inicial"},"Rascunho");
    await action("ajustar",{},"Concluído");
    const order=await create("ordens-servico",{nome:"OS reservada "+key,cliente:client,produto:product,quantidade:"1",
        tipo:"Óculos de grau",origem:"Da loja",prazo:day(4),obs:"Relato privado "+key,custo:"188"},"Rascunho");
    await click("[data-order-tracking]");
    await until("document.querySelector('[name=\"f.os\"]')?.value==="+q(id(order))+" && document.readyState==='complete'","Acompanhamento iniciado pela OS");
    for (const [field,value] of Object.entries({cliente:client,modo:"Pela ordem de serviço",etapa:"Pedido feito",previsao:day(4)}))
        assert.equal(await js("document.getElementsByName("+q("f."+field)+")[0].value"),value,field);
    const title="Óculos azul-marinho";
    const path=await send("[data-expansion-form]",{nome:title,validade:day(20),saldo:"35",obs:"Não publicar "+key,
        recado:"Aguarde nosso aviso antes de vir à loja."},"Ativo");
    const readLink=async ()=>{
        await until("document.readyState==='complete' && !!document.querySelector('[data-tracking-url]')","Ficha com link individual disponível");
        return js("document.querySelector('[data-tracking-url]').value");
    };
    const link=await readLink();
    const target=new URL(link);
    assert.equal(target.pathname,"/oticas/acompanhar");
    assert.equal(target.port,new URL(origin).port);
    assert.ok(["127.0.0.1","localhost"].includes(target.hostname));
    assert.equal(target.search,"");
    assert.equal(target.hash.length,82);
    const initial=await inspect(path);
    assert.equal(initial.fields.acessos,"0");
    assert.equal(initial.fields.mostrarSaldo==="true",false);
    assert.ok(!JSON.stringify(initial).includes(target.hash.slice(-48)));
    assert.equal(await js("document.querySelector('[data-open-tracking]').href"),link);
    for(const selector of ["[data-tracking-email]","[data-tracking-message]"]){
        const href=await js("document.querySelector("+q(selector)+").href");
        assert.ok(decodeURIComponent(href).includes(link));
    }
    await until("document.querySelector('[data-tracking-qr]')?.naturalWidth>0","Imagem QR legível");
    await collectOpticalQr(js, "[data-tracking-qr]", link, "etiqueta");
    await screenshot("oticas-acompanhamento");
    await call("Emulation.setEmulatedMedia",{media:"print"});
    try{
        await js("window.print=()=>{window.labelOnly=document.querySelector('body > .ot-code img')?.naturalWidth>0 && getComputedStyle(document.querySelector('main')).display==='none' || document.querySelector('body > .ot-code img')?.naturalWidth>0 && document.querySelector('main').offsetWidth===0;}");
        await click("[data-print-tracking]");
        assert.ok(await js("window.labelOnly && !document.querySelector('body > .ot-code')"),"Impressão isolada da etiqueta");
    } finally {
        await call("Emulation.setEmulatedMedia",{media:""});
    }
    await navigate(root+"/acompanhamento?q="+initial.fields.codigo);
    assert.equal(await js("document.querySelectorAll('tbody tr').length"),1);
    assert.ok(await js("document.querySelector('tbody').innerText.includes("+q("Ana Reservado "+key)+")"));
    await navigate(order);
    assert.equal(await js("document.querySelector('[data-order-tracking]').pathname"),path);
    await action("laboratorio",{laboratorio:lab,previsao:day(2),resultado:"Sucesso"},"Em laboratório");
    const visit=async (url,stage,code)=>{
        await call("Network.clearBrowserCookies");
        try{
            await js("document.documentElement.dataset.leaving='yes'");
            await call("Page.navigate",{url});
            const expected=stage?"[data-public-order]":"[data-public-unavailable]";
            await until("!document.documentElement.dataset.leaving && document.readyState==='complete' && !!document.querySelector("+q(expected)+")",
                stage?"Consultar andamento sem autenticação":"Link anterior recusado");
            const text=await js("document.body.innerText");
            assert.ok(await fits(),"Área de acompanhamento no celular");
            const heading=await js("document.querySelector('[data-public-order] > .ot-kicker')?.innerText ?? null");
            checkTrackingPrivacy(text,key,stage ? code : null,heading);
            assert.equal(await js("document.querySelector('[data-public-balance]')===null"),true,"Saldo não autorizado");
            assert.equal(await js("location.hash+location.search"),"");
            if(stage){
                assert.equal(await js("document.querySelector('[data-public-stage]').innerText"),stage);
                assert.equal(await js("document.querySelectorAll('li[aria-current=step]').length"),1);
                assert.ok(text.includes(title));
            }else assert.ok(!text.includes(title));
        } finally {
            for(const [name,raw] of session.cookies) {
                const cookie=await call("Network.setCookie",{name,value:raw.slice(name.length+1),url:origin+session.base,path:session.base,httpOnly:true});
                assert.equal(cookie.success,true);
            }
        }
    };
    await size(390,844);
    await visit(link,"Lentes no laboratório",initial.fields.codigo);
    await screenshot("oticas-pedido-celular");
    const one=await inspect(path);
    assert.equal(one.fields.acessos,"1");
    await size(1420,1040);
    await navigate(order);
    await action("receber-lab",{},"Em conferência");
    await action("conferir-par",{resultado:"Aprovado"},"Pronta");
    await navigate(path+"/editar");
    await click('[name="f.mostrarNome"][type=checkbox]');
    await send("[data-expansion-form]",{recado:"Seus óculos já estão disponíveis para retirada."},"Ativo");
    assert.equal(await readLink(),link);
    await action("renovar-link",{validade:day(25)},"Ativo");
    const newLink=await readLink();
    assert.notEqual(newLink,link);
    const renewed=await inspect(path);
    await size(390,844);
    await visit(link,null);
    await screenshot("oticas-link-revogado");
    await visit(newLink,"Pronto para retirar",renewed.fields.codigo);
    assert.ok(await js("document.body.innerText.includes('Olá, Ana!')"));
    await screenshot("oticas-retirada-celular");
    await navigate(path);
    assert.equal((await inspect(path)).fields.acessos,"2");
    await action("desativar-link",{},"Desativado");
    await visit(newLink,null);
    assert.equal((await inspect(path)).fields.acessos,"2");
    await size(1420,1040);
    console.log("Acompanhamento no Chrome · OS e laboratório, duas consultas sem sessão a 390 px, dados privados omitidos, edição, substituição do QR e desativação.");
}
