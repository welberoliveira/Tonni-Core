import assert from "node:assert/strict";
import { openExpansionPage } from "./local-browser-expansion.mjs";

export async function verifyDriver(browser,{owner,code,day}) {
    const {js,until,screenshot,call,origin}=browser;
    const {session,root,q,size,fits,click,set,id,navigate,inspect,send,create,action}=await openExpansionPage(browser,"logistica");
    const form="[data-expansion-form]";
    const base=session.base;
    async function credential() {
        await until("!!document.querySelector('[data-access] [data-ticket]')?.value","Exibir acesso individual após a gravação");
        return js("document.querySelector('[data-access] [data-ticket]').value.split('#').at(-1)");
    }
    const message=s=>"document.body.innerText.includes("+q(s)+")";
    const mark="Entrega "+code;
    const track=root+"/rotas-ao-vivo";
    const car=id(await create("frota",{nome:"Furgão "+code,placa:code.slice(-7),km:"2500",status:"Disponível"},"Disponível"));
    const driver=id(await create("motoristas",{nome:"Marina "+code,cnh:code,categoria:"C",validade:day(300),status:"Ativo",veiculo:car}));
    const auth=await create("acessos-motorista",{nome:"Turno "+code,condutor:driver,validade:day(14),status:"Ativo"});
    const old=await credential();
    await action("substituir-acesso",{},"Ativo");
    const token=await credential();
    assert.ok(old && token && old!==token);
    assert.ok(!Object.hasOwn((await inspect(auth)).fields,"acessoRota"));
    const device=await create("rastreadores-gps",{nome:"Dispositivo "+code,veiculo:car,validade:day(14),status:"Ativo"});
    const gps=await credential();
    assert.ok(gps && !Object.hasOwn((await inspect(device)).fields,"acessoRota"));
    await click("[data-ping]");
    await until(message("Conexão confirmada"),"Ping do rastreador");
    await js("document.querySelector('[data-access]').scrollIntoView({block:'center'})");
    await screenshot("motorista-gps");
    const receive=async (body,secret=gps)=>js("(async()=>{const res=await fetch("+q(base+"/api/v1/rastreamento/gps")+
        ",{method:'POST',credentials:'omit',headers:{'Content-Type':'application/json','X-Rastreio-Token':"+q(secret)+"},body:JSON.stringify("+
        q(body)+")});return res.status;})()");
    assert.equal(await receive({frota_veiculo_id:car,teste:true},token),404);
    assert.equal(await receive({placa:"OUTRA",lat:-19,lng:-43}),404);
    assert.equal(await receive({frota_veiculo_id:car,lat:-99,lng:2}),400);
    const lot=id(await create("recebimento",{depositante:owner,nome:"Caixas "+code,lote:"TR"+code,data:day(0),
        quantidade:"5",local:"A-04",validade:day(20)},"Alocado"));
    await create("pedidos",{nome:mark,lote:lot,data:day(0),quantidade:"2"},"Aguardando separação");
    await action("separar",{},"Separado");

    async function checkAutomaticUpdate(){
        // Aguarde o ciclo real da página, sem clicar ou forçar o temporizador.
        assert.ok(await js("!document.hidden && !!document.querySelector('.dt-entry')"));
        await js("document.querySelector('.dt-entry').dataset.firstRender='yes'");
        await new Promise(resolve=>setTimeout(resolve,30000));
        await until("!!document.querySelector('.dt-entry') && !document.querySelector('[data-first-render]') && "+
            "document.querySelector('[data-result]').textContent.includes('Atualizado às')","Atualizar o portal automaticamente");
    }

    async function visit(path,ticket,fn){
        await call("Network.clearBrowserCookies");
        try {
            const same=await js("location.pathname==="+q(base+path));
            if(same){
                await js("document.documentElement.dataset.reused='yes';location.hash="+q(ticket));
            }else{
                await js("document.documentElement.dataset.leaving='yes'");
                await call("Page.navigate",{url:origin+base+path+"#"+ticket});
            }
            await until("!document.documentElement.dataset.leaving && document.readyState==='complete' && !location.hash && "+
                (fn?"!!document.querySelector('[data-controls]:not([hidden])')":message("indisponível ou expirou")),"Abrir "+path);
            if(same)assert.ok(await js("document.documentElement.dataset.reused==='yes'"),"Troca de link sem recarregar a página");
            assert.ok(await js("!location.hash && !location.search"));
            assert.ok(await fits());
            if(fn)await fn();
            else assert.ok(await js("!document.querySelector('.dt-entry')"));
        }finally{
            for(const [name,raw] of session.cookies){
                const result=await call("Network.setCookie",{name,value:raw.slice(name.length+1),url:origin+base,path:base,httpOnly:true});
                assert.ok(result.success);
            }
        }
    }

    await navigate(root+"/preferencias-entrega/novo");
    for(const field of ["saida","proximo","avaliar","insucesso","previsaoAvisos"])
        await click(form+' [name="f.'+field+'"][type=checkbox]');
    const settings=await send(form,{nome:"Operação "+code,status:"Ativo",cep:"30110-000",latitude:"-19.92",longitude:"-43.94",
        velocidade:"30",parada:"8",fator:"1.3",raio:"500",textoSaida:"Olá {nome}! Seu pedido saiu para entrega."},"Ativo");
    try {
        const orders=await inspect(root+"/pedidos?q="+encodeURIComponent(mark));
        const order=orders.items.find(x=>x.name===mark);
        assert.ok(order,"Pedido da rota");
        await navigate(root+"/pedidos/"+order.id);
        await click('#acao-romaneio [name="f.avisos"][type=checkbox]');
        await action("romaneio",{veiculo:car,condutor:driver,destino:"Rua Horizonte, 15",latitude:"-19.91",longitude:"-43.92",
            previsao:day(0),destinatario:"Ana"},"Expedido");
        const delivery=(await inspect(root+"/entregas?q="+encodeURIComponent(mark))).items[0];
        const shipment=root+"/entregas/"+delivery.id;
        await navigate(shipment);
        await click("[data-open-delivery]");
        await until("location.pathname.includes('/rotas-entrega/') && !!document.querySelector('[data-ticket]')","Link do destinatário");
        const route=await js("location.pathname");
        const client=await credential();
        await size(390,844);
        await visit("/motorista",old);
        await visit("/motorista",token,async()=>{
            assert.ok(await js(message(mark)+" && "+message("Entregas de hoje")+" && "+message("Rua Horizonte")));
            assert.equal(await js("document.querySelectorAll('.dt-entry').length"),1);
            await checkAutomaticUpdate();
            await click("[data-refresh]");
            await until("!document.querySelector('[data-refresh]').disabled","Atualizar entregas");
            await screenshot("motorista-entregas-celular");
            await click("[data-leave]");
            assert.ok(await js(message("Sessão encerrada")+" && !document.querySelector('.dt-entry')"));
        });
        await visit("/acompanhar-entrega",client,async()=>{
            await checkAutomaticUpdate();
            assert.ok(await js(message("Olá Ana")+" && "+message("Previsão de chegada")+" && document.querySelector('[data-rating]').hidden"));
            assert.ok(await js("!"+message("Rua Horizonte")+" && !"+message("Marina "+code)));
        });
        await size(1366,960);
        await navigate(track);
        await set("[data-filter]",code);
        await js("document.querySelector('[data-filter]').dispatchEvent(new Event('input'))");
        assert.equal(await js("document.querySelectorAll('[data-vehicle-id]').length"),1);
        assert.ok(await js(message("Sem posição")));
        await click("[data-pause]");
        assert.ok(await js(message("Atualização pausada")));
        assert.equal(await receive({placa:code.slice(-7),lat:-19.95,lng:-43.96,velocidade:31}),200);
        await click("[data-refresh]");
        await until("!!document.querySelector('.dt-map circle') && "+message("31 km/h"),"Mapa atualizado com posição autenticada");
        assert.equal(await js("document.querySelector('[data-filter]').value"),code);
        await screenshot("motorista-rotas-ao-vivo");
        await click('[data-zoom="in"]');
        assert.equal(await js("document.querySelector('.dt-map').viewBox.baseVal.width"),380);
        await click('[data-zoom="reset"]');
        assert.equal(await js("document.querySelector('.dt-map').viewBox.baseVal.width"),760);
        assert.equal(await receive({frota_veiculo_id:car,lat:-19.91,lng:-43.92,velocidade:0}),200);
        await click("[data-pause]");
        await until(message("0 km/h")+" && "+message("Atualizado em"),"Retomar atualização");
        await size(390,844);
        assert.ok(await fits());
        await js("document.querySelector('[data-map-section]').scrollIntoView({block:'center'})");
        await screenshot("motorista-mapa-celular");
        await navigate(route);
        await action("falha-entrega",{motivo:"Local fechado"},"Reagendar");
        assert.equal((await inspect(root+"/estoque/"+lot)).fields.reservado,"2");
        await action("retomar-entrega",{data:day(0)},"Em rota");
        await navigate(shipment);
        await action("entregar",{recebedor:"Recepção"},"Entregue");
        assert.equal((await inspect(root+"/frota/"+car)).record.state,"Em rota");
        await navigate(route);
        await action("encerrar-rota",{},"Encerrada");
        assert.equal((await inspect(root+"/frota/"+car)).record.state,"Disponível");
        const stock=(await inspect(root+"/estoque/"+lot)).fields;
        assert.deepEqual([stock.fisico,stock.reservado],["3","0"]);
        await visit("/acompanhar-entrega",client,async()=>{
            assert.ok(await js(message("Estamos chegando")+" && "+message("Tentativa de entrega")));
            await set("#stars","5");
            await set("#feedback","Pedido recebido em boas condições.");
            await click("[data-rating] button");
            await until(message("Avaliação registrada")+" && document.querySelector('[data-rating]').hidden","Avaliar entrega");
            await screenshot("motorista-avaliacao-celular");
        });
        assert.equal((await inspect(route)).fields.avaliacao,"5");
        await navigate(route);
        await action("revogar-avisos",{},"Encerrada");
        await visit("/acompanhar-entrega",client);
        await navigate(device);
        await action("revogar-acesso",{motivo:"Fim do uso"},"Inativo");
        assert.equal(await receive({frota_veiculo_id:car,teste:true}),404);
        await navigate(auth);
        await action("revogar-acesso",{motivo:"Fim do turno"},"Inativo");
        await visit("/motorista",token);
        await size(1366,960);
        await navigate(settings);
        await action("pausar-avisos",{},"Ativo");
        const paused=(await inspect(settings)).fields;
        assert.ok(["saida","proximo","avaliar","insucesso"].every(field=>paused[field]==="false"));
        console.log("Motorista no Chrome · link substituído e revogado, entregas do dia, atualização automática e manual e saída a 390 px.");
        console.log("GPS no Chrome · teste sem posição, placa e identificador, escopo, coordenadas, mapa, pausa, zoom e retomada a 390 px.");
        console.log("Avisos no Chrome · atualização automática, consentimento, aproximação, insucesso, reagendamento, baixa única, liberação do veículo, nota e revogação.");
    }finally{
        await size(1366,960);
        await navigate(settings+"/editar");
        await send(form,{status:"Inativo"},"Inativo");
    }
}
