import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { join } from "node:path";

export async function verifyFiscalJournal(browser, context) {
    const {js,screenshot}=browser;
    const {root,code,asset,debt,q,size,fits,click,set,id,navigate,inspect,create,send,action,post,anonymous}=context;
    const file=await readFile(join(process.env.TONNI_TEST_WORK,"diario-nfe.xml"));
    const text=file.toString("utf8");
    const cnpj=text.match(/<dest><CNPJ>(\d{14})<\/CNPJ>/)?.[1];
    const key=text.match(/Id="NFe(\d{44})"/)?.[1];
    const date=text.match(/<dhEmi>(\d{4}-\d\d-\d\d)T/)?.[1];
    assert.ok(cnpj && key && date,"NF-e de teste do Diário");
    const month=date.slice(0,7);
    const name="Livros "+code;
    await size(1440,980);
    const firm=id(await create("empresas",{nome:name,cnpj,regime:"Lucro Real",municipal:"101",
        cep:"13000-001",logradouro:"Rua de teste",numero:"12",bairro:"Centro",cidade:"Campinas",uf:"SP",
        certificadoA1:"Ativo",validadeA1:"2099-01-01"}));
    const manual=await create("fiscal",{nome:"Entrada "+code,empresa:firm,tipo:"Entrada",data:date,documento:"Manual "+code,valor:"12.50"});
    const selector='[data-firm="'+firm+'"]';
    const card=()=>js("document.querySelector("+q(selector)+").innerText");
    await navigate(root+"/prontidao-fiscal?q="+code+"&situacao=Conferido");
    assert.ok((await card()).includes("100%"));
    await screenshot("diario-prontidao");
    const portfolio=root+"/saude-fiscal?mes="+month+"&q="+code;
    await navigate(portfolio);
    assert.ok((await card()).includes("1 nota(s) para lançar"));
    await screenshot("diario-carteira");
    await post(selector+" [data-portfolio-notes]","!!document.querySelector('[data-notes-upload]')");
    assert.equal(await js("document.querySelector('[data-notes-filter] [name=empresa]').value"),firm);
    const upload=async()=>{
        await js("document.querySelector('[data-xml-box]').open=true");
        await js("(()=>{const data=new DataTransfer();data.items.add(new File([Uint8Array.from(atob("+q(file.toString("base64"))+
            "),c=>c.charCodeAt(0))],'nota-ficticia.xml',{type:'application/xml'}));document.querySelector('[name=xml]').files=data.files;return true;})()");
    };
    await upload();
    await post("[data-notes-upload] button","!!document.querySelector('.expansion-notice')");
    assert.ok(await js("document.body.innerText.includes("+q(key)+")"));
    const source=await js("document.querySelector('[data-note]').dataset.note");
    await upload();
    await post("[data-notes-upload] button","document.querySelector('.fj-alert')?.innerText.includes('já está cadastrada')");
    assert.equal(await js("document.querySelectorAll('[data-note]').length"),2);
    await navigate(root+"/diario?empresa="+firm+"&inicio="+month+"-01");
    await post("[data-notes-link]","!!document.querySelector('[data-fiscal-batch]')");
    assert.equal(await js("document.querySelectorAll('[data-note]').length"),2);
    await click("[data-notes-all]");
    assert.match(await js("document.querySelector('[data-notes-total]').innerText"),/52,50/);
    await set("[name=debito]",asset);
    await set("[name=credito]",debt);
    await screenshot("diario-lote");
    await post("[value=revisar]","!!document.querySelector('[data-fiscal-review]')");
    assert.ok(!(await inspect(manual)).fields.lancamentoFiscal);
    assert.match(await js("document.querySelector('[data-fiscal-review]').innerText"),/52,50/);
    await size(390,950);
    assert.ok(await fits(),"Prévia do Diário a 390 px");
    await screenshot("diario-previa-celular");
    await post("[value=voltar]","document.querySelectorAll('[name=nota]:checked').length===2");
    assert.equal(await js("document.querySelector('[name=debito]').value"),asset);
    assert.equal(await js("document.querySelector('[name=credito]').value"),debt);
    await post("[value=revisar]","!!document.querySelector('[data-fiscal-review]')");
    await post("[data-fiscal-confirm] button","document.querySelectorAll('[data-journal-id]').length===2");
    assert.ok(await fits(),"Notas contabilizadas a 390 px");
    await screenshot("diario-resultado-celular");
    const posted=(await inspect(root+"/fiscal/"+source)).fields.lancamentoFiscal;
    const original=await inspect(root+"/lancamentos/"+posted);
    assert.equal(original.fields.notaFiscal,source);
    assert.equal(Number(original.fields.valorCredito),40);
    assert.equal(Number(original.fields.valorDebito),40);
    await navigate(portfolio);
    assert.ok((await card()).includes("Em dia"));
    await size(1460,990);
    await navigate(root+"/lancamentos/"+posted);
    await action("estornar",{data:date,motivo:"Revisar conta do XML"},"Estornado");
    assert.ok(!(await inspect(root+"/fiscal/"+source)).fields.lancamentoFiscal);
    assert.ok((await inspect(manual)).fields.lancamentoFiscal);
    await navigate(portfolio);
    assert.ok((await card()).includes("1 nota(s) para lançar"));
    console.log("Diário fiscal no Chrome · dados da empresa, filtro por mês, XML assinado, duplicidade recusada, duas notas de 52,50 no total, prévia no celular e estorno individual.");
    const mail="contador-"+code+"@tonni.test";
    await navigate(root+"/convites-contabeis/novo?empresa="+firm+"&destino=Contador");
    if(!await js("document.querySelector('[name=\"f.consulta\"]').checked"))await click("[name='f.consulta']");
    assert.ok(!await js("document.querySelector('[name=\"f.xmls\"]').checked"));
    await click("[name='f.xmls']");
    const link=await send("[data-expansion-form]",{nome:"XML "+code,email:mail,validade:"2099-01-01"},"Rascunho");
    await action("emitir-convite",{},"Aguardando aceite");
    const ticket=await js("document.querySelector('[data-dp-link]').value.split('#').at(-1)");
    await anonymous(ticket,async()=>{
        assert.ok(!await js("!!document.querySelector('[data-portal-xml]')"));
        await set("[name=nome]","Escritório autorizado");
        await post("[value=aceitar]","!!document.querySelector('[data-portal-xml]')");
        await set("[data-portal-xml] [name=email]","outro@tonni.test");
        await set("[data-portal-xml] [name=mes]",month);
        await post("[data-portal-xml] button","document.body.innerText.includes('Verifique o e-mail autorizado')");
        await set("[data-portal-xml] [name=email]",mail);
        await set("[data-portal-xml] [name=mes]",month);
        await size(390,925);
        assert.ok(await fits(),"Área de arquivos a 390 px");
        await js("document.querySelector('[data-portal-xml]').scrollIntoView({block:'center',behavior:'instant'})");
        await screenshot("diario-portal-celular");
        const response=await js("(async()=>{const form=document.querySelector('[data-portal-xml] form');"+
            "const data=new FormData(form);data.set('acao','baixar-xml');"+
            "const r=await fetch(form.action,{method:'POST',body:data});const b=new Uint8Array(await r.arrayBuffer());"+
            "return [r.status,r.headers.get('content-type'),b[0],b[1],new TextDecoder().decode(b).includes("+q(key+".xml")+")];})()");
        assert.deepEqual(response,[200,"application/zip",80,75,true]);
    });
    await size(1440,980);
    await navigate(link);
    await action("revogar-convite",{motivo:"Teste encerrado"},"Revogado");
    await anonymous(ticket,async()=>assert.ok(!await js("!!document.querySelector('[data-portal-xml]')")));
    console.log("XML do contador no Chrome · permissão específica, e-mail divergente recusado, ZIP do mês com chave original e revogação do convite.");
}
