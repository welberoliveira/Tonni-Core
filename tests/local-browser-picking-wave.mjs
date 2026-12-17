import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { Session, readForm } from "./local-http-session.mjs";

import { verifyWarehouseFlow } from "./local-browser-warehouse.mjs";

export async function verifyPickingWave(browser) {
    const {origin,call,js,until,go,screenshot}=browser;
    const password = process.env.TONNI_DEMO_ADMIN_PASSWORD;
    assert.ok(password, "Informe a senha da conta fictícia de homologação.");
    const session = new Session(origin, "logistica", 60_000);
    const root = session.base + "/gestao";
    const stamp = randomUUID().slice(0, 8);
    const date = "2026-12-14";
    const loginPath = session.base + "/login";
    const login = await session.request(loginPath);
    assert.equal((await session.request(loginPath, {
        __RequestVerificationToken: session.token(login.html, loginPath),
        usuario: "admin", senha: password, voltar: session.base + "/"
    })).status, 302);
    const context = readForm((await session.request(session.base + "/contexto")).html, 'name="filial"');
    assert.equal((await session.request(session.base + "/contexto?handler=Selecionar", context.hidden)).status, 302);

    async function create(kind, fields) {
        const path = root + "/" + kind + "/novo";
        const form = readForm((await session.request(path)).html, 'name="company"');
        const created = await session.request(path, { ...form.hidden, ...fields });
        assert.equal(created.status, 302, path);
        assert.ok(created.location.startsWith(root + "/" + kind + "/"));
        return created.location.split("/").at(-1);
    }
    async function detail(path) {
        const result = await session.request(path.replace("/gestao/", "/api/v1/gestao/"));
        assert.equal(result.status, 200, path);
        return JSON.parse(result.html);
    }
    const depositor = await create("depositantes", { "f.nome": "Depositante QA " + stamp });
    const lot = await create("recebimento", {
        "f.nome": "Produto QA " + stamp, "f.lote": stamp, "f.depositante": depositor,
        "f.quantidade": "9", "f.local": "A-01", "f.data": date
    });
    const orders = [];
    for (const name of ["A", "B", "C"]) {
        orders.push(await create("pedidos", {
            "f.nome": name + " " + stamp, "f.lote": lot, "f.quantidade": "2", "f.data": date
        }));
    }
    for (const [name, raw] of session.cookies) {
        const cookie = await call("Network.setCookie", {
            name, value: raw.slice(name.length + 1), url: origin + session.base, path: session.base, httpOnly: true
        });
        assert.equal(cookie.success, true);
    }

    const quote = JSON.stringify;
    const selected = async () => {
        const { ids, fields, count } = await js(`(() => {
            const picker = document.querySelector('[data-wave-picker]');
            const data = new FormData(picker.closest('form'));
            return {
                ids: Array.from(picker.querySelectorAll('[data-wave-values] input'), input => input.value),
                fields: Array.from(data.entries()).filter(([name]) => name.startsWith('g.pedidosOnda.')),
                count: picker.querySelectorAll('[data-wave-selected] li').length
            };
        })()`);
        assert.equal(count, ids.length, "Um item na seleção para cada pedido enviado");
        assert.equal(new Set(ids).size, ids.length, "Cada pedido entra uma única vez na onda");
        assert.deepEqual(fields, ids.map((id, index) => ["g.pedidosOnda." + index + ".pedido", id]),
            "A seleção enviada deve manter a ordem e a numeração contínua após cada troca");
        return ids;
    };
    const click = selector => js("document.querySelector(" + quote(selector) + ").click()");
    const set = (selector, value) => js("document.querySelector(" + quote(selector) + ").value = " + quote(value));
    const pageState = state => "document.querySelector('.page-heading p')?.innerText === " + quote(state);
    const notice = "document.querySelector('.expansion-notice')?.innerText";
    const fits = () => js("document.documentElement.scrollWidth <= document.documentElement.clientWidth");
    const lotFields = async () => (await detail(root + "/estoque/" + lot)).fields;
    const table = title => js("Array.from([...document.querySelectorAll('main section')].find(s => s.querySelector('h2')?.innerText === " +
        quote(title) + ").querySelectorAll('tbody tr'), row => Array.from(row.cells, cell => cell.innerText))");

    async function search(term, count, hasMore = false) {
        await set("[data-wave-search]", term);
        await click("[data-wave-find]");
        await until("!document.querySelector('[data-wave-more]').disabled && document.querySelectorAll('[data-wave-candidates] tr').length === " + count,
            "Resultado da busca por " + term);
        assert.equal(await js("getComputedStyle(document.querySelector('[data-wave-more]')).display !== 'none'"), hasMore);
    }
    async function save(name) {
        await set("[name='f.nome']", name + " " + stamp);
        await set("[name='f.data']", date);
        await click("[data-expansion-form] button[type=submit]");
        await until(String.raw`/^\/logistica\/gestao\/ondas\/[a-f0-9-]{36}$/.test(location.pathname)` +
            " && " + pageState("Rascunho") + " && " + notice + " === 'Registro salvo.'", "Rascunho da onda salvo");
        return js("location.pathname");
    }
    async function act(action, values, state, error) {
        const selector = 'form[action*="action=' + action + '"]';
        await js("document.querySelector(" + quote(selector) + ").closest('details').querySelector('summary').click()");
        for (const [key, value] of Object.entries(values))
            await set(selector + ' [name="f.' + key + '"]', value);
        await js("document.documentElement.dataset.submitting = 'true'");
        await click(selector + " button[type=submit]");
        const expected = error ? "document.body.innerText.includes(" + quote(error) + ")"
            : pageState(state) + " && " + notice + " === 'Operação registrada.'";
        await until("!document.documentElement.dataset.submitting && " + expected, "Resultado de " + action);
    }
    async function openOrder(id) {
        const path = root + "/pedidos/" + id;
        await click('main tbody a[href="' + path + '"]');
        await until("location.pathname === " + quote(path) + " && " + pageState("Em onda"), "Pedido liberado na onda");
    }
    async function backToWave(path) {
        await click('.expansion-actions a[href="' + path + '"]');
        await until("location.pathname === " + quote(path) + " && " + pageState("Liberada"), "Retorno à onda ativa");
    }

    await call("Emulation.setDeviceMetricsOverride", { width: 1280, height: 900, deviceScaleFactor: 1, mobile: false });
    await go(root + "/ondas/novo");
    await until("!!document.querySelector('[data-wave-status]')?.innerText", "Seleção de pedidos disponível");
    await search("A " + stamp, 1);
    await click("[data-wave-all]");
    assert.deepEqual(await selected(), [orders[0]]);
    await search("B " + stamp, 1);
    assert.equal(await js("document.querySelector('[data-wave-all]').checked"), false);
    await click("[data-wave-all]");
    assert.deepEqual(await selected(), orders.slice(0, 2));
    await click("[data-wave-all]");
    assert.deepEqual(await selected(), [orders[0]], "Limpar somente o resultado visível");
    await click("[data-wave-selected] li button");
    assert.deepEqual(await selected(), [], "Retirar um pedido fora do filtro");
    await search(stamp, 3);
    assert.equal(await js("document.querySelectorAll('[data-wave-candidates] input:checked').length"), 0);
    console.log("Onda · seleção em buscas diferentes, limpeza só dos visíveis e remoção fora do filtro.");
    await click("[data-wave-all]");
    assert.deepEqual((await selected()).sort(), [...orders].sort());
    await click("[data-wave-selected] li:last-child button");
    const chosen = await selected();
    assert.equal(chosen.length, 2);
    // Simular a interrupção apenas nesta guia. O rascunho ainda não foi gravado.
    await call("Network.enable");
    await call("Network.emulateNetworkConditions",{offline:true,latency:0,downloadThroughput:0,uploadThroughput:0});
    try {
        await set("[data-wave-search]", "C " + stamp);
        await click("[data-wave-find]");
        await until("document.querySelector('[data-wave-status]').innerText.includes('Não foi possível buscar')",
            "Aviso de falha ao buscar pedidos");
        assert.deepEqual(await selected(), chosen);
        assert.equal(await js("document.querySelectorAll('[data-wave-candidates] tr').length"), 0);
        assert.ok(await js("document.querySelector('[data-wave-all]').disabled && document.querySelector('[data-wave-more]').hidden"));
        await screenshot("onda-busca-interrompida");
    } finally {
        await call("Network.emulateNetworkConditions",{offline:false,latency:0,downloadThroughput:-1,uploadThroughput:-1});
    }
    await js("document.querySelector('[data-wave-search]').focus()");
    for(const type of ["keyDown","keyUp"])
        await call("Input.dispatchKeyEvent",{type,key:"Enter",code:"Enter",windowsVirtualKeyCode:13});
    await until("document.querySelector('[data-wave-candidates]').innerText.includes("+quote("C "+stamp)+")",
        "Retomada da busca com Enter");
    assert.equal(await js("location.pathname"),root+"/ondas/novo");
    assert.deepEqual(await selected(), chosen);
    console.log("Onda · busca interrompida e retomada com Enter sem perder os dois pedidos ou enviar o formulário.");
    // A primeira consulta usa o servidor real. Segure apenas a entrega do JSON à tela
    // para inverter a ordem das duas respostas de forma determinística nesta guia.
    function delayWaveResult() {
        const read = Response.prototype.json;
        const pending = {ready:false};
        const gate = new Promise(resolve => { pending.release = resolve; });
        window.waveResultTest = pending;
        pending.restore = () => { Response.prototype.json = read; };
        Response.prototype.json = async function (...args) {
            if (!this.url || new URL(this.url).searchParams.get("handler") !== "WaveOrders")
                return read.apply(this,args);
            pending.restore();
            const data = await read.apply(this,args);
            pending.ready = true;
            await gate;
            return data;
        };
    }
    await js("(" + delayWaveResult.toString() + ")()");
    try {
        await set("[data-wave-search]", stamp);
        await click("[data-wave-find]");
        await until("window.waveResultTest.ready", "Resposta da consulta de três pedidos");
        await search("B " + stamp, 1);
        await js("window.waveResultTest.release(); new Promise(resolve => setTimeout(resolve, 0))");
        const visibleNames = await js("Array.from(document.querySelectorAll('[data-wave-candidates] tr'), row => row.cells[1].innerText)");
        assert.deepEqual(visibleNames, ["B " + stamp], "O resultado antigo não deve substituir o último filtro");
        assert.deepEqual(await selected(), chosen);
        assert.equal(await js("document.querySelector('[data-wave-all]').checked"), chosen.includes(orders[1]));
        assert.equal(await js("document.querySelector('[data-wave-more]').hidden"), true);
    } finally {
        await js("window.waveResultTest.restore(); window.waveResultTest.release(); delete window.waveResultTest");
    }
    console.log("Onda · resposta antiga descartada após nova busca, filtro e pedidos selecionados preservados.");
    await search("sem-pedido-" + stamp, 0);
    assert.match(await js("document.querySelector('[data-wave-status]').innerText"), /Nenhum pedido/);
    assert.deepEqual(await selected(), chosen);
    await search(stamp, 3);
    assert.equal(await js("document.querySelectorAll('[data-wave-candidates] input:checked').length"), 2);
    await screenshot("onda-selecao");
    const wave = await save("Onda QA");
    await click('.expansion-actions a[href="' + wave + '/editar"]');
    await until("document.querySelectorAll('[data-wave-selected] li').length === 2", "Manutenção da seleção ao editar");
    assert.deepEqual(await selected(), chosen);
    await set("[name='f.obs']", "Separar por endereço");
    assert.equal(await save("Onda revisada"), wave);
    assert.equal((await detail(wave)).fields.obs, "Separar por endereço");
    // Outra seleção pode ter sido salva enquanto os mesmos pedidos ainda estavam livres.
    await go(root + "/ondas/novo");
    await until("!!document.querySelector('[data-wave-status]')?.innerText", "Segundo rascunho");
    await search(stamp, 3);
    await click("[data-wave-all]");
    const duplicate = await save("Disputa de pedidos");
    assert.notEqual(duplicate, wave);
    await go(wave);
    await until(pageState("Rascunho"), "Reabrir primeira onda");
    // Guardar o formulário em memória para reproduzir um reenvio após perda de resposta.
    const capture=action=>js(`(()=>{
        const form=document.querySelector(${quote('form[action*="action='+action+'"]')});
        return {path:form.action,fields:[...new FormData(form)]};
    })()`);
    const release=await capture("liberar-onda");
    await act("liberar-onda", {}, "Liberada");
    const firstRelease=await detail(wave);
    const retry=(submission,operation="")=>js(`(async()=>{
        const form=new FormData();
        for(const [key,value] of ${quote(submission.fields)}) form.append(key,value);
        if(${quote(operation)}) form.set("operation",${quote(operation)});
        const result=await fetch(${quote(submission.path)},{method:"POST",body:form});
        return [result.status,result.redirected,new URL(result.url).pathname];
    })()`);
    assert.deepEqual(await retry(release),[200,true,wave],"Reenvio da mesma liberação");
    assert.deepEqual(await retry(release,randomUUID()),[409,false,wave],"Recusar nova operação com versão antiga");
    const afterRetry=await detail(wave);
    assert.equal(afterRetry.record.version,firstRelease.record.version);
    assert.deepEqual(afterRetry.history,firstRelease.history);
    assert.equal((await lotFields()).saldo,"5");
    assert.equal((await lotFields()).reservado, "4");
    console.log("Onda · reenvio da liberação sem duplicar a reserva e nova operação desatualizada recusada com 409.");
    assert.deepEqual(await table("Separação por endereço"), [
        ["A-01", "Produto QA " + stamp + " · " + stamp, "Depositante QA " + stamp, "2", "4"]
    ]);
    console.log("Seleção em lote, busca, edição, reserva e consolidação por endereço passaram.");

    await go(duplicate);
    await until(pageState("Rascunho"), "Segundo rascunho com pedidos já vinculados");
    await act("liberar-onda", {}, null, "Um pedido já está em separação ou pertence a outra onda.");
    assert.equal((await detail(duplicate)).record.state, "Rascunho");
    assert.equal((await lotFields()).reservado, "4");
    assert.equal((await lotFields()).saldo, "5");
    for (const order of orders) {
        const item=await detail(root + "/pedidos/" + order);
        if (chosen.includes(order)) assert.equal(item.fields.onda,wave.split("/").at(-1));
        else assert.equal(item.record.state,"Aguardando separação");
    }
    await go(duplicate);
    await until(pageState("Rascunho"), "Rascunho recusado preservado");
    await js("document.querySelector('#excluir').open=true");
    await click("#excluir button[type=submit]");
    await until("location.pathname==="+quote(root+"/ondas")+" && document.readyState==='complete'","Excluir segundo rascunho");
    assert.equal((await detail(duplicate)).record.archived,true);
    await go(wave);
    await until(pageState("Liberada"), "A primeira onda segue liberada");
    console.log("Dois rascunhos com pedidos em comum, segunda liberação recusada, estoque e vínculos preservados.");

    await openOrder(chosen[0]);
    await act("conferir-onda", { confirmadoOnda: "1" }, null, "Informe o motivo da divergência.");
    const pending=root + "/pedidos/" + chosen[0];
    assert.equal((await detail(pending)).record.state,"Em onda");
    await go(pending);
    await until(pageState("Em onda"), "Retomar conferência após divergência sem motivo");
    await act("conferir-onda", { confirmadoOnda: "1", motivo: "Divergência fictícia" }, "Em onda");
    await backToWave(wave);
    await act("concluir-onda", {}, null, "Confira todos os pedidos da onda antes de concluir.");
    assert.equal((await detail(wave)).record.state, "Liberada");
    await go(wave);
    for (const id of chosen) {
        await openOrder(id);
        await act("conferir-onda", { confirmadoOnda: "2" }, "Conferido na onda");
        await backToWave(wave);
    }
    await act("concluir-onda", {}, "Concluída");
    const issues = await table("Divergências registradas");
    assert.equal(issues.length, 1);
    assert.deepEqual(issues[0].slice(1, 4), ["2", "1", "Divergência fictícia"]);
    const checked = await table("Pedidos da onda");
    assert.equal(checked.length, 2);
    assert.ok(checked.every(row => row[3] === "14/12/2026" && row[6] === "2" && row[7] === "Conferido na onda"));
    assert.equal(await js("document.querySelector('.expansion-detail').innerText.includes('14/12/2026')"), true);
    assert.equal(await js("[...document.querySelectorAll('.wave-table')].every(table => table.scrollWidth <= table.parentElement.clientWidth + 1)"),
        true, "Todas as colunas devem ficar visíveis na ficha de teste a 1280 px");
    const closed = await detail(wave);
    assert.equal(closed.record.state, "Concluída");
    assert.equal(await js("document.querySelectorAll('main .page-heading button:disabled').length"),2);
    assert.equal(await js("!!document.querySelector('#excluir')"),false);
    assert.ok(!Object.hasOwn(closed.fields, "historicoPedidos"));
    for (const id of chosen) assert.equal((await detail(root + "/pedidos/" + id)).record.state, "Separado");
    await screenshot("onda-concluida");
    await js("[...document.querySelectorAll('main h2')].find(el=>el.innerText==='Divergências registradas').scrollIntoView({block:'center',behavior:'instant'})");
    await screenshot("onda-divergencia");
    console.log("Divergência, bloqueio da conclusão precoce, recontagem e histórico da onda concluída passaram.");

    await call("Emulation.setDeviceMetricsOverride", { width: 390, height: 844, deviceScaleFactor: 1, mobile: true });
    await go(root + "/ondas/novo");
    await until("!!document.querySelector('[data-wave-status]')?.innerText", "Seleção de pedidos no celular");
    await search(stamp, 1);
    assert.equal(await fits(), true, "A seleção deve caber na tela estreita");
    await click("[data-wave-all]");
    const remaining = orders.find(id => !chosen.includes(id));
    assert.deepEqual(await selected(), [remaining]);
    const second = await save("Onda de cancelamento");
    assert.equal(await fits(), true, "A ficha da onda deve caber na tela estreita");
    await act("liberar-onda", {}, "Liberada");
    assert.equal((await lotFields()).reservado, "6");
    await set('form[action*="action=cancelar-onda"] [name="f.motivo"]',"Devolver à fila");
    const cancel=await capture("cancelar-onda");
    await act("cancelar-onda", {}, "Cancelada");
    assert.equal((await detail(second)).fields.motivoCancelamento, "Devolver à fila");
    assert.equal((await detail(root + "/pedidos/" + remaining)).record.state, "Aguardando separação");
    assert.equal((await lotFields()).reservado, "4");
    assert.equal((await lotFields()).saldo, "5");
    assert.ok(await fits(),"Cancelamento em tela estreita");
    await screenshot("onda-cancelada-celular");
    console.log("Cancelamento em tela estreita devolveu o pedido à fila e preservou a reserva dos demais.");

    // Uma resposta atrasada do cancelamento não pode atingir a reserva de uma nova onda.
    const cancelled=await detail(second);
    const atCancellation=await table("Pedidos da onda");
    await go(root+"/ondas/novo");
    await until("!!document.querySelector('[data-wave-status]')?.innerText","Reabrir a fila após cancelar");
    await search(stamp,1);
    await click("[data-wave-all]");
    assert.deepEqual(await selected(),[remaining]);
    const third=await save("Nova separação");
    await act("liberar-onda",{},"Liberada");
    await openOrder(remaining);
    await act("conferir-onda",{confirmadoOnda:"2"},"Conferido na onda");
    await backToWave(third);
    const active=await detail(third);
    const checkedPath=root+"/pedidos/"+remaining;
    const rechecked=await detail(checkedPath);
    assert.equal(rechecked.fields.onda,third.split("/").at(-1));
    assert.equal((await lotFields()).reservado,"6");
    assert.deepEqual(await retry(cancel),[200,true,second],"Reenvio de cancelamento já processado");
    assert.deepEqual(await retry(cancel,randomUUID()),[409,false,second],"Recusar outro cancelamento com versão antiga");
    assert.deepEqual(await detail(second),cancelled);
    assert.deepEqual(await detail(third),active);
    assert.deepEqual(await detail(checkedPath),rechecked);
    assert.equal((await lotFields()).reservado,"6");
    assert.equal((await lotFields()).saldo,"3");
    await go(second);
    await until(pageState("Cancelada"),"Histórico da onda cancelada");
    assert.deepEqual(await table("Pedidos da onda"),atCancellation,"Preservar o retrato anterior à nova conferência");
    await go(third);
    await until(pageState("Liberada"),"A nova onda continua liberada");
    assert.equal((await table("Pedidos da onda"))[0][7],"Conferido na onda");
    assert.ok(await fits());
    await screenshot("onda-reserva-celular");
    await act("cancelar-onda",{motivo:"Finalizar ensaio de reenvio"},"Cancelada");
    const returned=await detail(checkedPath);
    assert.equal(returned.record.state,"Aguardando separação");
    assert.ok(!Object.hasOwn(returned.fields,"onda") && !Object.hasOwn(returned.fields,"confirmadoOnda"));
    assert.equal((await lotFields()).reservado,"4");
    assert.equal((await lotFields()).saldo,"5");
    console.log("Onda · cancelamento antigo reenviado no celular, nova reserva e conferência preservadas, histórico estável e devolução à fila.");

    if (!process.argv.includes("--limites")) return;
    await call("Emulation.setDeviceMetricsOverride", { width: 1280, height: 900, deviceScaleFactor: 1, mobile: false });
    const prefix = "Volume " + stamp;
    const volume = [];
    for (let i = 1; i <= 51; i++) {
        volume.push(await create("pedidos", {
            "f.nome": prefix + " " + i, "f.lote": lot, "f.quantidade": "1", "f.data": date
        }));
    }
    await go(root + "/ondas/novo");
    await until("!!document.querySelector('[data-wave-status]')?.innerText", "Formulário para teste de volume");
    await search(prefix, 25, true);
    await click("[data-wave-all]");
    const firstPage=await selected();
    assert.equal(new Set(firstPage).size,25);
    const visibleOrders=()=>js("Array.from(document.querySelectorAll('[data-wave-candidates] tr'),r=>r.cells[1].textContent)");
    const names=await visibleOrders();
    // A segunda página da busca ampla chega depois de uma busca restrita.
    const exact=names.find(name=>/ \d{2}$/.test(name));
    assert.ok(exact,"Uma linha com sufixo de dois dígitos para a consulta restrita");
    await js("(" + delayWaveResult.toString() + ")()");
    try {
        await click("[data-wave-more]");
        await until("window.waveResultTest.ready","Segunda página recebida antes de restringir a busca");
        await search(exact,1);
        await js("window.waveResultTest.release(); new Promise(resolve => setTimeout(resolve, 0))");
        assert.deepEqual(await visibleOrders(),[exact],"Não anexar resultados da consulta anterior");
        assert.deepEqual(await selected(),firstPage);
        assert.ok(await js("document.querySelector('[data-wave-more]').hidden && document.querySelector('[data-wave-all]').checked"));
    } finally {
        await js("window.waveResultTest.restore(); window.waveResultTest.release(); delete window.waveResultTest");
    }
    await search(prefix,25,true);
    assert.deepEqual(await visibleOrders(),names);
    assert.deepEqual(await selected(),firstPage);
    assert.equal(await js("document.querySelectorAll('[data-wave-candidates] input:checked').length"),25);
    console.log("Onda · segunda página atrasada descartada ao mudar o filtro e 25 marcações restauradas na busca ampla.");
    await call("Network.emulateNetworkConditions",{offline:true,latency:0,downloadThroughput:0,uploadThroughput:0});
    try {
        await click("[data-wave-more]");
        await until("document.querySelector('[data-wave-status]').innerText.includes('Não foi possível buscar')",
            "Falha ao carregar a segunda página de pedidos");
        assert.deepEqual(await selected(),firstPage);
        assert.deepEqual(await visibleOrders(),names);
        assert.equal(await js("document.querySelectorAll('[data-wave-candidates] input:checked').length"),25);
        assert.ok(await js("!document.querySelector('[data-wave-more]').disabled && !document.querySelector('[data-wave-more]').hidden"));
        await js("document.querySelector('[data-wave-status]').scrollIntoView({block:'center',behavior:'instant'})");
        await screenshot("onda-paginacao-interrompida");
    } finally {
        await call("Network.emulateNetworkConditions",{offline:false,latency:0,downloadThroughput:-1,uploadThroughput:-1});
    }
    for (const count of [50, 51]) {
        await click("[data-wave-more]");
        await until("document.querySelectorAll('[data-wave-candidates] tr').length === " + count, "Paginação de " + count + " pedidos");
        assert.deepEqual(await selected(),firstPage);
        const loaded=await visibleOrders();
        assert.equal(new Set(loaded).size,count);
        assert.deepEqual(loaded.slice(0,25),names);
        assert.equal(await js("document.querySelectorAll('[data-wave-candidates] input:checked').length"),25);
    }
    console.log("Onda · paginação retomada após interrupção sem duplicar a lista nem perder os 25 pedidos selecionados.");
    assert.equal(await js("document.querySelector('[data-wave-more]').hidden"), true);
    await click("[data-wave-all]");
    const fifty = await selected();
    assert.equal(new Set(fifty).size, 50);
    assert.ok(fifty.every(id => volume.includes(id)));
    assert.equal(await js("document.querySelectorAll('[data-wave-candidates] input:disabled').length"), 1);
    await js("document.querySelector('[data-wave-status]').scrollIntoView({block:'center',behavior:'instant'})");
    await screenshot("onda-limite");
    const outside = volume.find(id => !fifty.includes(id));
    const disabled = await js("[...document.querySelectorAll('[data-wave-candidates] input')].findIndex(input=>input.disabled)");
    const replacement = "[data-wave-candidates] tr:nth-child(" + (disabled + 1) + ") input";
    const removedIndex = names.indexOf(exact);
    const removed = firstPage[removedIndex];
    await click("[data-wave-selected] li:nth-child(" + (removedIndex+1) + ") button");
    assert.equal(await js("document.querySelector(" + quote(replacement) + ").disabled"), false);
    await click(replacement);
    const swapped = [...fifty.filter(id => id !== removed), outside];
    assert.deepEqual(await selected(), swapped, "Trocar um dos 50 sem perder a seleção anterior");
    assert.equal(await js("document.querySelectorAll('[data-wave-candidates] input:disabled').length"), 1);

    // Somente o pedido substituído está visível. A seleção de 50 permanece fora do filtro.
    await search(exact,1);
    assert.deepEqual(await visibleOrders(),[exact]);
    assert.deepEqual(await selected(),swapped);
    assert.ok(await js("document.querySelector('[data-wave-all]').disabled && document.querySelector('[data-wave-candidates] input').disabled"));
    await click("[data-wave-all]");
    assert.deepEqual(await selected(),swapped,"O filtro não pode liberar a 51ª vaga");
    await js("document.querySelector('[data-wave-status]').scrollIntoView({block:'center',behavior:'instant'})");
    await screenshot("onda-limite-filtro");
    await click("[data-wave-selected] li:first-child button");
    assert.ok(await js("document.activeElement===document.querySelector('[data-wave-search]')"));
    assert.ok(await js("!document.querySelector('[data-wave-all]').disabled && !document.querySelector('[data-wave-candidates] input').disabled"));
    await click("[data-wave-all]");
    const restored = [...swapped.slice(1),removed];
    assert.deepEqual(await selected(),restored,"Preencher só a vaga aberta pela remoção do pedido oculto");
    await search(prefix,25,true);
    for (const count of [50,51]) {
        await click("[data-wave-more]");
        await until("document.querySelectorAll('[data-wave-candidates] tr').length === "+count,"Voltar aos "+count+" pedidos");
    }
    assert.ok(await js("document.querySelector('[data-wave-all]').indeterminate"));
    assert.equal(await js("document.querySelectorAll('[data-wave-candidates] input:checked').length"),50);
    assert.deepEqual(await selected(),restored);
    console.log("Onda · troca de um pedido no limite de 50, preservando os outros 49. Filtro sem vaga, foco e reposição de pedido oculto conferidos. Formulário da onda sem lacunas ou duplicações após substituir pedidos.");
    await click("[data-wave-all]");
    assert.deepEqual(await selected(), []);
    await set("[name='f.nome']", prefix);
    await set("[name='f.data']", date);
    await click("[data-expansion-form] button[type=submit]");
    await until("document.querySelector('[data-wave-status]').innerText.includes('ao menos um pedido')", "Recusa da seleção vazia");
    await click("[data-wave-all]");
    const bulk = await save("Volume");
    assert.equal((await detail(bulk)).fields.totalPedidos, "50");
    await act("liberar-onda", {}, null, "Saldo livre insuficiente no lote");
    assert.equal((await detail(bulk)).record.state, "Rascunho");
    assert.equal((await lotFields()).reservado, "4");
    assert.equal((await lotFields()).saldo, "5");
    for (const path of [bulk, ...volume.map(id => root + "/pedidos/" + id)]) {
        const page = await session.request(path);
        assert.ok(page.html.includes(prefix), "Limpar apenas as fichas do ensaio de volume");
        const form = readForm(page.html, "action=arquivar");
        const url = form.markup.match(/<form\b[^>]*\baction="([^"]+)"/i)?.[1]?.replaceAll("&amp;", "&");
        assert.ok(url?.startsWith(path + "?"));
        assert.equal((await session.request(url, form.hidden)).status, 302, "Arquivar ficha fictícia de volume");
    }
    console.log("Três páginas, seleção vazia, limite de 50 entre 51 pedidos e recusa sem reserva parcial passaram.");
    await verifyWarehouseFlow(browser);
}
