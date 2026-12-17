import assert from "node:assert/strict";

// Uma janela inválida permite testar o formulário completo sem depender de uma fonte de rede.
export async function verifyTenderFilters({call,go,js,until,screenshot}) {
    const size=(width,height)=>call("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:1,mobile:width<600});
    const fits=()=>js("document.documentElement.scrollWidth<=document.documentElement.clientWidth");
    await size(1380,1050);
    const path="/editais/consulta";
    await go(path);
    const advanced="form.expansion-panel details";
    await js("document.querySelector('"+advanced+" summary').click()");
    assert.ok(await js("document.querySelector('"+advanced+"').open"));
    const data={inicio:"2026-06-01",fim:"2026-06-02",uf:"MG",esfera:"M",objeto:"Manutenção",
        processo:"17/26",orgao:"Prefeitura",municipio:"São José",situacao:"Divulgada",prazo:"encerrado",ordem:"recente"};
    const control=k=>"document.querySelector('form.expansion-panel [name="+k+"]')";
    for (const [key,value] of Object.entries(data)) await js(control(key)+".value="+JSON.stringify(value));
    assert.ok(await fits());
    await screenshot("editais-avancado");
    await js(control("fim")+".value='2026-08-02'");
    await js(control("buscar")+".click()");
    await until("!!document.querySelector('[role=alert]') && document.body.innerText.includes('31 dias')","Limite do período de publicação");
    assert.ok(await js("document.querySelector('"+advanced+"').open"));
    for (const [key,value] of Object.entries({...data,fim:"2026-08-02"})) assert.equal(await js(control(key)+".value"),value,key);
    await size(390,980);
    assert.ok(await fits(),"Filtros de Editais em tela estreita");
    await js("document.querySelector('"+advanced+"').scrollIntoView({block:'start',behavior:'instant'})");
    assert.ok(await js("document.querySelector('"+advanced+" summary').getBoundingClientRect().top >= 58"),"Título da busca visível abaixo do cabeçalho");
    await screenshot("editais-celular");
    await js("document.querySelector('a[href$=\"?tipo=atas\"]').click()");
    await until("location.search==='?tipo=atas' && !!document.querySelector('input[name=cnpj]')","Exibir filtros de atas");
    assert.equal(await js("!!document.querySelector('input[name=processo]')"),false);
    console.log("Editais no Chrome · filtros combinados, intervalo inválido com critérios preservados, largura de 390 px e navegação para atas verificados.");
    if(process.env.TONNI_TEST_PUBLIC_PROCUREMENT==="1"){
        const {verifyProcurement}=await import("./local-browser-procurement.mjs");
        await verifyProcurement({call,go,js,until,screenshot});
    }
}
