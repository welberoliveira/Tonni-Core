import { readForm } from "./local-http-session.mjs";
import assert from "node:assert/strict";
import { openExpansionPage } from "./local-browser-expansion.mjs";

export async function verifyAccountingOffice(browser,{empresa,asset,income,debt,code}) {
    const {js,call,origin,screenshot,until}=browser;
    const {session,root,q,size,fits,click,set,id,navigate,inspect,send,create,action,status}=await openExpansionPage(browser,"contabilidade");
    const main="[data-expansion-form]";
    const day="2027-03-10";
    const doc=String(Date.now())+"1";
    const another=id(await create("empresas",{nome:"Segunda "+code,cnpj:doc,regime:"Lucro Real"}));
    await navigate(root+"/central-escritorio");
    await set("[data-office-center] [name=empresa]",another);
    await click("[data-office-center] button[type=submit]");
    await until("document.readyState==='complete' && location.search.includes("+q(another)+")","Trocar empresa");
    const linkTo=()=>js("document.querySelector('.ao-cards a[href*=catalogo-contabil]').search");
    assert.equal(await linkTo(),"?empresa="+another);
    await navigate(root+"/central-escritorio?empresa="+empresa);
    assert.equal(await linkTo(),"?empresa="+empresa);
    await size(1400,1030);
    assert.ok(await fits());
    await screenshot("contabil-central");
    await navigate(root+"/guia-contabil?q=conciliação");
    assert.ok(await js("!!document.querySelector('[data-office-guide] a[href$=\"/conciliacao\"]')"));
    const item=await create("catalogo-contabil",{nome:"Consultoria "+code,empresa,tipo:"Serviço",categoria:"Consultoria",
        perfil:"Prestação de serviços",servico:"14.01",codigo:code,preco:"65.25",debito:asset,credito:income,status:"Validado"},"Validado");
    await action("copiar-item",{empresa:another},"Validado");
    await action("lancar-item",{data:day,documento:"F-"+code,quantidade:"2"},"Validado");
    const entry=await js("document.querySelector('[data-office-journal]').pathname");
    assert.equal(Number((await inspect(entry)).fields.valorDebito),130.5);
    assert.equal((await inspect(item)).record.state,"Validado");
    await navigate(root+"/catalogo-contabil?empresa="+another+"&situacao=Aguardando%20revisão&q="+code);
    assert.equal(await js("document.querySelectorAll('main tbody tr').length"),1);
    await screenshot("contabil-catalogo");
    console.log("Catálogo contábil no Chrome · troca de empresa e guia, cópia em revisão e original preservado, lançamento de 130,50.");
    const title=async (firm,tipo,valor)=>create("financeiro",{empresa:firm,nome:tipo+" "+code,tipo,data:day,emissao:day,valor,origem:"Adiantamento"},"Em aberto");
    const receivable=await title(empresa,"A receber","170");
    const payable=await title(empresa,"A pagar","80");
    const other=await title(another,"A pagar","20");
    await navigate(root+"/encontros/novo?empresa="+empresa);
    const selector=path=>"[data-title='"+id(path)+"']";
    assert.ok(await js("!document.querySelector("+q(selector(other))+")"));
    await set("[data-filter=q]",code);
    await js("document.querySelector('[data-filter=q]').dispatchEvent(new Event('input'))");
    assert.equal(await js("document.querySelectorAll('[data-title]').length"),2);
    await click(selector(receivable));
    await click(selector(payable));
    await set("[name='g.titulos.0.valor']","80");
    await js("document.querySelector('[name=\"g.titulos.0.valor\"]').dispatchEvent(new Event('input',{bubbles:true}))");
    assert.ok(await js("document.querySelector('[data-totals]').innerText.replace(/\\s/g,'').endsWith('R$0,00')"));
    await size(390,844);
    assert.ok(await fits(),"Seleção de títulos a 390 px");
    await js("document.querySelector('[data-totals]').scrollIntoView({block:'center',behavior:'instant'})");
    await screenshot("contabil-encontro-celular");
    const meet=await send(main,{nome:"Encontro "+code,data:day,debito:debt,credito:asset},"Rascunho");
    await size(1450,1000);
    await action("compensar",{},"Compensado");
    assert.equal(Number((await inspect(receivable)).fields.saldo),90);
    assert.equal(Number((await inspect(payable)).fields.saldo),0);
    const posted=(await inspect(meet)).fields.lancamento;
    assert.equal((await inspect(root+"/lancamentos/"+posted)).record.state,"Contabilizado");
    await screenshot("contabil-compensado");
    await action("desfazer-encontro",{data:day,motivo:"Revisão da compensação"},"Estornado");
    assert.equal(Number((await inspect(receivable)).fields.saldo),170);
    assert.equal(Number((await inspect(payable)).fields.saldo),80);
    assert.equal((await inspect(root+"/lancamentos/"+posted)).record.state,"Estornado");
    console.log("Encontro no Chrome · filtro da empresa, saldo parcial de 90,00 a 390 px, compensação, estorno e recomposição dos dois títulos.");
    const portal=session.base+"/portal-contabil";
    const ready="!document.documentElement.dataset.leaving && document.readyState==='complete' && ";
    async function post(selector,condition) {
        await js("document.documentElement.dataset.leaving='yes'");
        await click(selector);
        await until(ready+"("+condition+")",selector);
    }
    async function anonymous(token,run){
        await call("Network.clearBrowserCookies");
        try{
            await js("document.documentElement.dataset.leaving='yes'");
            await call("Page.navigate",{url:origin+portal+"#"+token});
            await until(ready+"!!document.querySelector('[data-office-consent],[data-office-inbox],.dp-entry [role=alert]')","Acessar convite");
            assert.ok(await js("!location.hash && !location.search"));
            await run();
        }finally{
            for(const [name,raw] of session.cookies){
                const restore=await call("Network.setCookie",{name,value:raw.slice(name.length+1),url:origin+session.base,path:session.base,httpOnly:true});
                assert.ok(restore.success);
            }
        }
    }
    await create("fiscal",{empresa,nome:"Nota "+code,documento:"F1",tipo:"Entrada",valor:"27",data:day});
    await create("fiscal",{empresa:another,nome:"Outra nota "+code,documento:"F2",tipo:"Entrada",valor:"44",data:day});
    await navigate(root+"/convites-contabeis/novo?empresa="+empresa+"&destino=Contador");
    assert.ok(await js("document.querySelector('[name=\"f.consulta\"]').checked && !document.querySelector('[name=\"f.editar\"]').checked"));
    await click("[name='f.cancelar']");
    const access=await send(main,{nome:"Vínculo "+code,email:"portal@tonni.test",validade:"2099-01-01"},"Rascunho");
    await action("emitir-convite",{},"Aguardando aceite");
    const ticket=await js("document.querySelector('[data-dp-link]').value.split('#').at(-1)");
    assert.ok(ticket && !Object.hasOwn((await inspect(access)).fields,"chavePortal"));
    const subject="Comprovantes "+code;
    await anonymous(ticket,async()=>{
        assert.ok(await js("!!document.querySelector('[data-office-consent]') && !document.querySelector('[data-office-report]')"));
        await screenshot("contabil-convite");
        await set("[name=nome]","Responsável de teste");
        await post("[value=aceitar]","!!document.querySelector('[data-office-inbox]')");
        assert.ok(await js("!!document.querySelector('[data-office-report]') && !document.querySelector('[name=tipo] option[value=cancelar]')"));
        const visible=await js("document.querySelector('[data-office-report]').innerText");
        assert.ok(visible.includes("Nota "+code)&&!visible.includes("Outra nota "+code));
        await set("[name=assunto]",subject);
        await set("[name=texto]","Poderia confirmar o recebimento da documentação?");
        await size(390,844);
        assert.ok(await fits());
        await screenshot("contabil-portal-celular");
        await post("button[value=enviar]","!!document.querySelector('[data-office-letter]')");
    });
    await size(1450,1000);
    await navigate(root+"/mensagens-contabeis?empresa="+empresa+"&situacao="+encodeURIComponent("Não lida")+"&q="+encodeURIComponent(code));
    await click("main tbody a");
    await until(status("Não lida"),"Abrir mensagem recebida");
    await action("ler-mensagem",{},"Lida");
    await action("responder-mensagem",{resposta:"Recebemos os documentos."},"Respondida");
    await anonymous(ticket,async()=>{
        await click("[data-office-letter] summary");
        assert.ok(await js("document.querySelector('[data-office-letter]').innerText.includes('Recebemos os documentos.')"));
        await screenshot("contabil-resposta");
    });
    await navigate(access);
    await action("revogar-convite",{motivo:"Encerramento do teste"},"Revogado");
    await anonymous(ticket,async()=>assert.ok(await js("!!document.querySelector('.dp-entry [role=alert]')")));
    console.log("Convite contábil no Chrome · aceitação, autorização por empresa, mensagem no celular, resposta pelo escritório e revogação.");
    const batch=String(Date.now())+"3";
    const csv="nome;cnpj;email;regime\nCarteira "+code+";"+batch+";qa@tonni.test;Lucro Presumido";
    await navigate(root+"/importar-carteira/novo");
    await js("(()=>{const t=new DataTransfer();t.items.add(new File(["+q(csv)+"],'carteira.csv',{type:'text/csv'}));document.querySelector('[name=\"f.arquivo\"]').files=t.files;})()");
    const label="Importação "+code;
    await send(main,{nome:label,validade:"2099-01-01"},"Rascunho");
    assert.equal((await inspect(root+"/empresas?q="+code)).items.filter(x=>x.name==="Carteira "+code).length,0);
    await action("gerar-convites",{},"Importada");
    const links=(await inspect(root+"/convites-contabeis?q="+encodeURIComponent(label))).items;
    assert.equal(links.length,1);
    await navigate(root+"/convites-contabeis/"+links[0].id);
    await action("revogar-convite",{motivo:"Encerramento do lote"},"Cancelado");
    console.log("Carteira no Chrome · revisão do CSV, importação de cliente, convite pendente e cancelamento.");
    const source=await create("empresas",{nome:"Recuperação "+code,cnpj:String(Date.now())+"5",regime:"Lucro Real"});
    const copies=root+"/copias-contabeis";
    await navigate(copies);
    const downloaded=await js(`(async()=>{
        const button=document.querySelector("button[value=gerar]");
        const res=await fetch(button.form.action,{method:"POST",body:new FormData(button.form,button)});
        if(!res.ok || !res.headers.get("Content-Type").includes("octet-stream"))return false;
        const data=new DataTransfer();
        data.items.add(new File([await res.blob()],"filial.tonni",{type:"application/octet-stream"}));
        document.querySelector("input[name=arquivo]").files=data.files;
        return true;
    })()`);
    assert.ok(downloaded,"Download da cópia protegida da filial");
    const {hidden,markup}=readForm((await session.request(source)).html,">Confirmar exclusão</button>");
    const endpoint=markup.match(/<form\b[^>]*\baction="([^"]+)"/i)?.[1]?.replaceAll("&amp;","&");
    assert.ok(endpoint?.startsWith(source+"?") && endpoint.includes("arquivar"));
    assert.equal((await session.request(endpoint,hidden)).status,302);
    assert.ok((await inspect(source)).record.archived);
    await post("button[value=verificar]","!!document.querySelector('[data-office-backup] button[value=recuperar]')");
    assert.ok(await js("document.querySelector('[data-office-backup]').innerText.includes("+q("Recuperação "+code)+")"));
    assert.equal(await js("document.querySelectorAll('[data-office-backup] button[value=recuperar]').length"),1);
    await screenshot("contabil-recuperacao");
    await post("button[value=recuperar]","!!document.querySelector('.expansion-notice')");
    assert.ok(!(await inspect(source)).record.archived);
    console.log("Cópia contábil no Chrome · arquivo protegido, prévia após arquivamento e recuperação do mesmo cadastro na filial.");
    if(process.env.TONNI_TEST_INVOICE_FIXTURES==="1"){
        const {verifyFiscalJournal}=await import("./local-browser-fiscal-journal.mjs");
        await verifyFiscalJournal(browser,{root,code,asset,debt,q,size,fits,click,set,id,navigate,inspect,create,send,action,post,anonymous});
    }
    const {verifyOfficeInvoices}=await import("./local-browser-office-invoices.mjs");
    await verifyOfficeInvoices(browser);
    await size(1366,900);
}
