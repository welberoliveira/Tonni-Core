import assert from "node:assert/strict";
import { openExpansionPage } from "./local-browser-expansion.mjs";
import { Session } from "./local-http-session.mjs";

export async function verifyDepositor(browser,{owner,first,code,day}) {
    const {js,until,screenshot,call,origin}=browser;
    const {session,root,q,size,fits,click,set,status,id,navigate,inspect,send,create,action}=await openExpansionPage(browser,"logistica");
    const main="[data-expansion-form]";
    const upload=(selector,content,name,type)=>js("(()=>{const t=new DataTransfer();t.items.add(new File(["+q(content)+"],"+q(name)+",{type:"+q(type)+"}));document.querySelector("+q(selector)+").files=t.files;})()");
    const foreign=id(await create("depositantes",{nome:"Outra loja "+code}));
    await navigate(root+"/recebimento/novo");
    const file="Comprovante "+code;
    await upload(main+" [name='f.arquivo']",file,"entrada-"+code+".txt","text/plain");
    const receipt=await send(main,{depositante:foreign,nome:"Interno "+code,lote:"Outro "+code,
        data:day(0),quantidade:"40",local:"A-01"},"Alocado");
    const access=await create("portal-depositante",{nome:"Consulta "+code,depositante:owner,validade:day(45),status:"Ativo"});
    const ticket=()=>js("document.querySelector('[data-dp-link]').value.split('#').at(-1)");
    const key=await ticket();
    assert.ok(key && !Object.hasOwn((await inspect(access)).fields,"chavePortal"));
    const path=session.base+"/depositante";
    const ready="!document.documentElement.dataset.leaving && document.readyState==='complete' && ";
    async function publicVisit(token,run) {
        await call("Network.clearBrowserCookies");
        try {
            await js("document.documentElement.dataset.leaving='yes'");
            await call("Page.navigate",{url:origin+path+"#"+token});
            await until(ready+"!!document.querySelector('.dp-tabs,[data-dp-enter] [role=alert],.dp-entry [role=alert]')","Consultar portal");
            assert.ok(await js("!location.hash && !location.search"));
            if(run) return await run();
            assert.ok(await js("!!document.querySelector('.dp-entry [role=alert]') && !document.querySelector('.dp-tabs')"));
        } finally {
            for(const [name,raw] of session.cookies) {
                const result=await call("Network.setCookie",{name,value:raw.slice(name.length+1),url:origin+session.base,path:session.base,httpOnly:true});
                assert.ok(result.success);
            }
        }
    }
    async function post(selector,condition) {
        assert.ok(await js("document.querySelector("+q(selector)+").form.checkValidity()"),selector);
        await js("document.documentElement.dataset.leaving='yes'");
        await click(selector);
        await until(ready+"("+condition+")",selector);
    }
    const manual="Loja "+code;
    const imported="Planilha "+code;
    await publicVisit(key,async()=>{
        const rows=()=>js("document.querySelectorAll('[data-dp-lines] tbody tr').length");
        assert.equal(await rows(),2);
        assert.ok(await js("!document.body.innerText.includes("+q("Interno "+code)+") && !document.querySelector('.dp-tabs [value=faturamento]')"));
        assert.ok(await fits());
        await screenshot("depositante-estoque");
        const anonymous=new Session(origin,"logistica",60000);
        const csrf=anonymous.token((await anonymous.request(path)).html,path);
        const csv=await anonymous.request(path,{__RequestVerificationToken:csrf,acesso:key,acao:"csv",secao:"estoque",q:code+"A"});
        assert.ok(csv.status===200 && csv.type.includes("text/csv") && csv.html.includes(code+"A") && !csv.html.includes(code+"B"));
        await size(390,844);
        assert.ok(await fits());
        await post(".dp-tabs button[value=solicitacoes]","!!document.querySelector('[data-dp-new]')");
        await click("[data-dp-new] summary");
        for(const [name,value] of Object.entries({referencia:manual,lote:first,data:day(3),quantidade:"1",destinatario:"Loja Centro"}))
            await set("[data-dp-new] [name="+name+"]",value);
        await js("document.querySelector('[name=lote]').dispatchEvent(new Event('change',{bubbles:true}))");
        const selected=await js("document.querySelector('#dp-stock:not([hidden])').innerText");
        assert.ok(selected.includes(code+"A") && selected.includes("livre 3"));
        await js("document.querySelector('[data-dp-new]').scrollIntoView({block:'start',behavior:'instant'})");
        assert.ok(await fits());
        await screenshot("depositante-pedido-celular");
        await post("button[value=solicitar]","!!document.querySelector('[role=status]')");
        assert.equal(await rows(),1);
        await size(1366,900);
        const sheet="referencia;lote;data;quantidade;destinatario\n"+imported+";"+code+"B;"+day(3)+";1;Loja Sul\n";
        async function importOrders(data,role) {
            await js("document.querySelector('[data-dp-new]').open=true");
            await upload("[name=planilha]",data,"pedidos.csv","text/csv");
            await post("button[value=importar]","!!document.querySelector('[role="+role+"]')");
        }
        await importOrders(sheet+"Indevida;Outro "+code+";"+day(3)+";1;Loja Sul\n","alert");
        assert.equal(await rows(),1);
        await importOrders(sheet,"status");
        await importOrders(sheet,"status");
        assert.equal(await rows(),2);
        assert.ok(await js("document.querySelector('[role=status]').innerText.includes('Nenhuma foi duplicada')"));
    });
    async function review(ref,operation,fields,state) {
        await navigate(root+"/solicitacoes-portal?q="+encodeURIComponent(ref));
        await click("main tbody a");
        await until(status("Pendente"),"Abrir solicitação");
        return action(operation,fields,state);
    }
    await review(manual,"aprovar-solicitacao",{},"Aprovada");
    const order=await js("document.querySelector('[data-dp-order]').pathname");
    const created=await inspect(order);
    assert.equal(created.fields.lote,first);
    await screenshot("depositante-aprovacao");
    await click("[data-dp-order]");
    await until(status("Aguardando separação"),"Abrir pedido gerado");
    await review(imported,"recusar-solicitacao",{motivo:"Conferir o destinatário"},"Recusada");
    console.log("Solicitações no Chrome · formulário móvel, planilha atômica e reenvio sem duplicação, aprovação com pedido e recusa.");
    await navigate(access);
    await action("renovar-portal",{},"Ativo");
    const renewed=await ticket();
    assert.ok(key!==renewed);
    await publicVisit(key);
    await navigate(access);
    await action("revogar-portal",{motivo:"Fim da consulta"},"Inativo");
    await publicVisit(renewed);
    console.log("Portal do depositante no Chrome · estoque isolado, CSV filtrado, financeiro oculto, substituição e revogação do acesso.");

    const mark="Filial "+code;
    const fiscal=await create("cadastro-fiscal",{nome:mark,razao:mark,cnpj:"12345678000195",regime:"Lucro Real",
        municipal:"12300",email:"privado@tonni.test",status:"Inativo"},"Inativo");
    await navigate(fiscal+"/editar");
    await send(main,{municipal:"12345",email:"revisado@tonni.test"},"Inativo");
    const audit=root+"/auditoria-logistica?tipo=cadastro-fiscal&q="+encodeURIComponent(mark);
    await navigate(audit);
    await click("[data-dp-event=Editar] summary");
    const changes=await js("document.querySelector('[data-dp-event=Editar]').innerText");
    assert.ok(changes.includes("12300") && changes.includes("12345") && changes.includes("Protegido") && !changes.includes("@tonni.test"));
    const report=await session.request(audit+"&csv=1");
    assert.ok(report.status===200 && report.html.includes("12345") && !report.html.includes("@tonni.test"));
    assert.ok(await fits());
    await screenshot("logistica-auditoria");
    const files=root+"/arquivos-logistica?q="+code;
    await navigate(files);
    assert.equal(await js("document.querySelector('[data-dp-files] tbody a').pathname"),receipt);
    const url=await js("document.querySelector('[data-dp-files] a[href*=\"/anexos/\"]').pathname");
    const attachment=await session.request(url);
    assert.equal(attachment.status,200);
    assert.equal(attachment.html,file);
    const listing=await session.request(files+"&csv=1");
    assert.ok(listing.status===200 && listing.html.includes("entrada-"+code+".txt"));
    await size(390,844);
    assert.ok(await fits());
    await js("document.querySelector('[data-dp-files]').scrollIntoView({block:'center',behavior:'instant'})");
    await screenshot("logistica-arquivos-celular");
    await size(1366,900);
    const guide=root+"/guia-armazem";
    await navigate(guide);
    assert.equal(await js("document.querySelectorAll('[data-dp-guide] li a').length"),25);
    await navigate(guide+"?q=portal");
    await click("[data-dp-guide] a[href='?capitulo=23']");
    await until("!!document.querySelector('[data-dp-guide] a[href$=\"/portal-depositante\"]')","Portal no guia");
    assert.ok(await fits());
    await screenshot("guia-armazem");
    await click("[data-dp-guide] [rel=next]");
    await until("location.search==='?capitulo=24' && document.readyState==='complete'","Glossário");
    await click("[data-dp-guide] [rel=prev]");
    await until("location.search==='?capitulo=23' && document.readyState==='complete'","Voltar ao capítulo do portal");
    console.log("Administração logística no Chrome · histórico mascarado e CSV, arquivos da filial no celular, download e navegação no guia com 25 capítulos.");
}
