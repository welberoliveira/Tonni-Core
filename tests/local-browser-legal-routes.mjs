import assert from "node:assert/strict";

export async function verifyLegalRoutes(browser,c,code,client) {
    const {js,until,screenshot}=browser;
    const {root,size,navigate,id,inspect,click,set,create,fits}=c;
    const mark="Visita "+code;
    await size(1370,1000);
    const hub=await create("bases-roteiro",{nome:"Escritório central "+code,endereco:"Praça Central, 52",
        latitude:"-19,92",longitude:"-43,94",veiculos:"2",provedor:"Local",otimizador:"Heurístico",status:"Ativo"});
    const order=(name,time,coords={})=>create("ordens-atendimento",{nome:mark+" · "+name,cliente:id(client),
        data:"2026-12-18",hora:time,local:"Agência "+name,responsavel:"Marcos",...coords},"Agendada");
    const south=await order("Sul","08:30",{latitude:"-19,958",longitude:"-43,927"});
    const north=await order("Norte","10:30",{latitude:"-19.89",longitude:"-43.96"});
    const east=await order("Leste","14:00",{latitude:"-19.94",longitude:"-43.89"});
    await order("Oeste","16:30");
    const before=await inspect(south);
    assert.equal(before.fields.latitude,"-19.958");
    await navigate(root+"/mapa-atendimentos?origem="+id(hub)+"&data=2026-12-18&q="+encodeURIComponent(mark));
    assert.equal(await js("document.querySelectorAll('[data-route-stop]').length"),4);
    assert.equal(await js("document.querySelector('[data-no-point]').textContent"),"1");
    assert.equal(await js("document.querySelectorAll('.lr-map circle').length"),3);
    assert.equal(await js("document.querySelectorAll('.lr-map polyline').length"),0);
    await click("[data-route-next]");
    await until("location.pathname.endsWith('/roteiro-atendimentos') && !!document.querySelector('[data-vehicle]')","Traçar percursos");
    const check=async vehicles=>{
        assert.equal(await js("document.querySelectorAll('[data-vehicle]').length"),vehicles);
        assert.equal(await js("document.querySelectorAll('.lr-map polyline').length"),vehicles);
        assert.equal(await js("!!document.querySelector('[data-provider-form]')"),false);
        const stops=await js("[...document.querySelectorAll('[data-vehicle] li a')].map(a=>a.pathname)");
        assert.deepEqual(stops.sort(),[south,north,east].sort());
        assert.ok(await fits(),"Prévia sem rolagem horizontal");
    };
    await check(2);
    await js("document.querySelector('.lr-map').scrollIntoView({block:'center'})");
    await screenshot("juridico-rotas");
    await size(390,844);
    await set("[data-route-filter] [name=veiculos]","1");
    await click("[data-route-filter] button");
    await until("location.search.includes('veiculos=1') && document.querySelectorAll('[data-vehicle]').length===1","Recalcular com um veículo");
    await check(1);
    await js("document.querySelector('.lr-map').scrollIntoView({block:'start'})");
    await screenshot("juridico-rota-celular");
    await set("[data-route-filter] [name=data]","2026-12-19");
    await click("[data-route-filter] button");
    await until("location.search.includes('2026-12-19') && document.querySelector('[data-visits]')?.textContent==='0'","Dia sem atendimentos");
    assert.equal(await js("!!document.querySelector('[data-vehicle]')"),false);
    await navigate(root+"/roteiro-atendimentos?origem="+id(hub)+"&data=2026-12-18");
    const links=()=>js("[...document.querySelectorAll('[data-route-stop]')].map(row=>row.dataset.routeStop)");
    const unfiltered=await links();
    assert.ok(unfiltered.includes(id(south)));
    await click("[data-route-filter] button");
    await until("new URLSearchParams(location.search).get('q')==='' && !!document.querySelector('[data-vehicle]')","Aplicar pesquisa vazia");
    assert.deepEqual(await links(),unfiltered,"A busca vazia deve manter os mesmos atendimentos");
    const after=await inspect(south);
    assert.equal(after.version,before.version);
    assert.deepEqual(after.fields,before.fields);
    await size(1370,990);
    console.log("Rotas jurídicas no Chrome · quatro ordens, três pontos, uma pendência, dois veículos e recálculo com um veículo a 390 px, sem alterar os agendamentos.");
}
