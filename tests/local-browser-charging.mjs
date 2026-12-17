import assert from "node:assert/strict";
import { verifyChargingOffice } from "./local-browser-charging-office.mjs";
import { execFile } from "node:child_process";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { promisify } from "node:util";
import { openExpansionPage } from "./local-browser-expansion.mjs";

export async function verifyCharging(browser) {
    const {js, until, screenshot, call, origin} = browser;
    const controls=await openExpansionPage(browser,"recarga");
    const {session,root,size,fits,click,id,navigate,inspect,send,create,action,link} = controls;
    const device = JSON.parse(await readFile(join(process.env.TONNI_TEST_WORK,"recarga-dispositivo.json"),"utf8"));
    const code = randomUUID().slice(0,8);
    const email = code + "@tonni.test";
    await size(1480,1050);
    const group = await create("grupos-motoristas",{nome:"Convênio " + code,status:"Ativo"});
    const driver = await create("motoristas",{nome:"Ana " + code,email,grupoRede:id(group),status:"Ativo"});
    const card = await create("cartoes-recarga",{nome:"Rede " + code,motorista:id(driver),status:"Ativo"});
    const credit = await create("carteira",{nome:"Depósito " + code,motorista:id(driver),cartaoRede:id(card),
        valor:"30",tipo:"Crédito de teste"},"Rascunho");
    await action("creditar",{},"Confirmado");
    const refund = await create("saques",{nome:"Solicitação " + code,motorista:id(driver),valor:"25",destinoSaque:"Ana"},"Rascunho");
    await action("reservar",{},"Em análise");
    const wallet = root + "/movimentos-carteira?motorista=" + id(driver);
    async function balance(amount, rows) {
        await navigate(wallet);
        assert.equal((await js("document.querySelector('[data-ev-balance]').innerText")).replace(/\s/g,""),"R$"+amount);
        assert.equal(await js("document.querySelectorAll('[data-ev-lines] tbody tr').length"),rows);
        assert.ok(await fits(),"Largura do extrato");
    }
    await balance("5,00",2);
    await navigate(credit);
    await action("reverter-credito",{motivo:"Crédito reservado"},null,"Saldo insuficiente");
    const coupon = await create("cupons",{nome:"Bônus " + code,valor:"1.5",limite:"1",validade:"2099-12-31"});
    await action("emitir",{motorista:id(driver)},"Esgotado");
    const issue = await link("emissoes");
    assert.equal((await inspect(issue)).record.state,"Disponível");
    const map = root + "/mapa-rede?estacao=" + device.station + "&tipo=CCS2";
    await navigate(map);
    assert.equal(await js("document.querySelectorAll('[data-ev-map] a').length"),1);
    assert.equal(await js("document.querySelector('.ev-state').innerText"),"Disponível");
    // Somente coordenadas sintéticas no perfil descartável do Chrome, sem consultar o local real.
    await call("Emulation.setGeolocationOverride",{latitude:-19.95,longitude:-44.05,accuracy:2});
    await call("Browser.grantPermissions",{origin,permissions:["geolocation"]});
    try {
        await click("[data-ev-locate]");
        await until("document.querySelector('[data-distance]').innerText.includes('km')","Distância da estação simulada");
        assert.match(await js("document.querySelector('[data-distance]').innerText"),/1,1 km/);
    } finally {
        await call("Browser.resetPermissions");
        await call("Emulation.clearGeolocationOverride");
    }
    console.log("Mapa de recarga · distância de 1,1 km calculada em linha reta com coordenadas simuladas.");
    await screenshot("recarga-mapa");
    await click(".ev-card .button");
    await until("!!document.querySelector('[data-expansion-form]')","Solicitar pela estação");
    for (const [field,expected] of [["estacao",device.station],["conector",device.connector]])
        assert.equal(await js("document.querySelector('[name=\"f." + field + "\"]').value"),expected);
    const order = await send("[data-expansion-form]",{nome:"Recarga " + code,pagamento:"Carteira de teste",
        motorista:id(driver),cartaoRede:id(card)},"Solicitada");
    const request = await inspect(order);
    await navigate(root + "/operacao?q=" + device.code);
    assert.equal(await js("document.querySelector('.ev-state').innerText"),"Reservado");
    const script = fileURLToPath(new URL("./local-charging-device.ps1",import.meta.url));
    async function charge(tag) {
        const {stdout} = await promisify(execFile)("pwsh",["-NoProfile","-NonInteractive","-File",script],{
            windowsHide:true,timeout:60000,env:{...process.env,TONNI_TEST_CHARGING_TAG:tag}
        });
        assert.ok(stdout.includes("OCPP 1.6"));
        console.log(stdout.trim());
    }
    await charge(request.fields.identificadorRecarga);
    await navigate(order);
    const closed = await inspect(order);
    assert.equal(closed.record.state,"Encerrada");
    assert.equal(Number(closed.fields.consumo),5);
    assert.equal(Number(closed.fields.valor),11);
    assert.equal(Number(closed.fields.duracao),10);
    assert.equal(await js("document.querySelectorAll('[data-related=transacoes]').length"),1);
    await screenshot("recarga-sessao");
    const payment = await link("transacoes");
    const pay = {meio:"Carteira",emissao:id(issue)};
    await action("baixar",pay,null,"Saldo insuficiente");
    assert.equal((await inspect(issue)).record.state,"Disponível");
    await navigate(refund);
    await action("rejeitar",{motivo:"Pedido retirado"},"Rejeitado");
    await balance("30,00",3);
    await navigate(payment);
    await action("baixar",pay,"Paga");
    assert.equal((await inspect(issue)).record.state,"Utilizada");
    assert.equal(Number((await inspect(payment)).fields.liquido),9.5);
    await screenshot("recarga-cobranca");
    const report = root + "/relatorio?estacao=" + device.station + "&conector=" + device.connector + "&q=" + encodeURIComponent(email);
    await navigate(report);
    await click("[name=periodo][value=hoje]");
    await until("location.search.includes('periodo=hoje') && document.querySelectorAll('[data-ev-lines] tbody tr').length===1","Filtrar hoje");
    const totals = await js("document.querySelector('[data-ev-summary]').innerText");
    for (const expected of ["5 kWh","11,00","1,50","9,50","0,00"]) assert.ok(totals.includes(expected),totals);
    assert.equal(await js("document.querySelectorAll('[data-ev-stations] tbody tr').length"),1);
    assert.ok(await fits(),"Painel de receitas");
    await screenshot("recarga-painel");
    const csv = await session.request(report + "&csv=1");
    assert.equal(csv.status,200);
    assert.ok(csv.type.startsWith("text/csv"));
    assert.ok(csv.html.includes("Recarga " + code) && csv.html.includes("1,50;9,50"));
    assert.equal(csv.html.trim().split("\n").length,2);
    await size(390,844);
    await balance("20,50",4);
    assert.ok(await js("Array.from(document.querySelectorAll('.table-scroll')).every(x=>x.scrollWidth<=x.clientWidth)"),"Extrato sem rolagem lateral");
    await js("document.querySelector('[data-ev-summary]').scrollIntoView({block:'start'})");
    await screenshot("recarga-extrato-celular");
    await size(1480,1050);
    await navigate(payment);
    await action("estornar",{motivo:"Reverter lançamento de teste"},"Estornada");
    assert.equal((await inspect(issue)).record.state,"Disponível");
    await balance("30,00",5);
    await screenshot("recarga-extrato");
    await navigate(root + "/baixas-recarga?motorista=" + id(driver));
    assert.equal(await js("document.querySelectorAll('[data-ev-lines] tbody tr').length"),2);
    await navigate(report);
    assert.match(await js("document.querySelector('[data-ev-lines]').innerText"),/Estornada/);
    await navigate(map);
    assert.equal(await js("document.querySelector('.ev-state').innerText"),"Disponível");
    console.log("Recarga no Chrome · mapa, reserva, cinco kWh, encerramento repetido com cobrança única e retorno do conector verificados.");
    console.log("Carteira · cartão vinculado, reserva de saque, saldo insuficiente, recusa, cupom, baixa de 9,50 e estorno para 30,00 conferidos.");
    console.log("Painel de recarga · período, estação, conector, e-mail, consumo, CSV filtrado, baixa, contrapartida e extrato a 390 px conferidos.");
    await verifyChargingOffice(browser,controls,{driver,email,device,code,charge});
}
