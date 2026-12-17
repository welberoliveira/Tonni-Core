import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { Session, readForm } from "./local-http-session.mjs";

export async function verifyBlindReceipt({ origin, call, js, until, go, screenshot }) {
    const password = process.env.TONNI_DEMO_ADMIN_PASSWORD;
    assert.ok(password, "Informe a senha fictícia.");
    const admin = new Session(origin, "logistica", 60000);
    const counter = new Session(origin, "logistica", 60000);
    const root = admin.base + "/gestao";
    const route = root + "/conferencia-cega";
    const stamp = randomUUID().slice(0, 8);
    const code = "Descarga " + stamp;
    const quote = JSON.stringify;
    const click = selector => js("document.querySelector(" + quote(selector) + ").click()");
    const set = (name, value) => js("document.getElementsByName(" + quote(name) + ")[0].value=" + quote(value));
    const status = value => "document.querySelector('.page-heading p')?.innerText === " + quote(value);
    const fits = () => js("document.documentElement.scrollWidth <= document.documentElement.clientWidth");
    async function login(session, user, secret, branch) {
        const login = session.base + "/login";
        const token = session.token((await session.request(login)).html, login);
        assert.equal((await session.request(login, { __RequestVerificationToken: token, usuario: user, senha: secret,
            voltar: session.base + "/" })).status, 302, "Login " + user);
        const path = session.base + "/contexto";
        const { hidden } = readForm((await session.request(path)).html, 'name="filial"');
        const { empresa, filial } = branch || hidden;
        assert.equal((await session.request(path + "?handler=Selecionar", { ...hidden, empresa, filial })).status, 302);
        return { empresa, filial };
    }
    async function switchUser(session, path) {
        await call("Network.clearBrowserCookies");
        for (const [name, raw] of session.cookies) {
            assert.ok((await call("Network.setCookie", { name, value: raw.slice(name.length + 1),
                url: origin + session.base, path: session.base, httpOnly: true })).success);
        }
        const mobile = session === counter;
        await call("Emulation.setDeviceMetricsOverride", {
            width: mobile ? 390 : 1360, height: mobile ? 844 : 1020, deviceScaleFactor: 1, mobile
        });
        await js("document.documentElement.dataset.departing='true'");
        await go(path, "!document.documentElement.dataset.departing && location.pathname===" + quote(path) +
            " && !!document.querySelector('main h1') && document.readyState==='complete'");
    }
    async function read(session, path) {
        const result = await session.request(path.replace("/gestao/", "/api/v1/gestao/"));
        assert.equal(result.status, 200, path);
        return JSON.parse(result.html);
    }
    async function action(key, state, reason) {
        const selector = 'form[action*="action=' + key + '"]';
        await js("document.querySelector(" + quote(selector) + ").closest('details').open=true");
        if (reason) await js("document.querySelector(" + quote(selector + " textarea") + ").value=" + quote(reason));
        await js("document.documentElement.dataset.sending='true'");
        await click(selector + " button[type=submit]");
        await until("!document.documentElement.dataset.sending && " + status(state) +
            " && document.querySelector('.expansion-notice')?.innerText==='Operação registrada.'", key);
    }
    async function save() {
        await js("document.documentElement.dataset.sending='true'");
        await click("form[data-expansion-form] button[type=submit]");
        await until("!document.documentElement.dataset.sending && " + status("Rascunho"), "Salvar previsão de entrada");
        return js("location.pathname");
    }
    const branch = await login(counter, "tecnico", process.env.TONNI_DEMO_TEAM_PASSWORD ?? password);
    await login(admin, "admin", password, branch);
    const url = root + "/depositantes/novo";
    const form = readForm((await admin.request(url)).html, 'name="company"');
    const created = await admin.request(url, { ...form.hidden, "f.nome": "Depositante " + stamp });
    assert.equal(created.status, 302);
    assert.equal((await admin.request(created.location)).status, 200);
    await switchUser(admin, root + "/recebimento");
    await click('main a[href="' + route + '"]');
    await until("location.pathname===" + quote(route) + " && !!document.querySelector('main a.primary')", "Fila de conferências");
    await click('main a[href="' + route + '/novo"]');
    await until("!!document.querySelector('[data-add-row]') && document.readyState==='complete'", "Grade da previsão");
    await set("f.nome", code);
    await set("f.depositante", created.location.split("/").at(-1));
    await set("f.data", "2026-12-14");
    await set("f.documento", "Reservado " + stamp);
    const items = [
        { nome: "Rolamento " + stamp, lote: "RL-41", quantidade: "17", custo: "123.45", local: "D-12", palete: "PL-" + stamp },
        { nome: "Correia " + stamp, lote: "CR-21", quantidade: "4" }
    ];
    for (const [i, item] of items.entries()) {
        await click("[data-add-row]");
        for (const [key, value] of Object.entries(item)) await set("g.itensEntrada." + i + "." + key, value);
    }
    const path = await save();
    assert.equal((await counter.request(path)).status, 404);
    await click('.expansion-actions a[href="' + path + '/editar"]');
    await until("document.querySelectorAll('[data-grid-row]').length===2", "Editar previsão preservando os lotes");
    await set("f.nome", code + " revisada");
    assert.equal(await save(), path);
    await action("liberar-contagem", "Aguardando contagem");
    assert.equal(await js("!!document.querySelector('[name*=contado]')"), false);

    async function unload(first, second, previous) {
        await switchUser(counter, path);
        assert.ok(await fits(), "Contagem se ajusta a 390 px");
        const response = await read(counter, path);
        assert.deepEqual(Object.keys(response.fields).sort(), ["data", "itensEntrada", "nome", "totalItens"]);
        for (const row of JSON.parse(response.fields.itensEntrada))
            assert.ok(Object.keys(row).every(key => ["linha","nome","lote","palete"].includes(key)));
        assert.deepEqual(await js("Array.from(document.querySelectorAll('.receipt-count input[type=number]'),e=>e.value)"), ["",""]);
        assert.doesNotMatch(await js("document.querySelector('main').innerHTML"), /Reservado |123\.45|Quantidade prevista|Revisar caixas|aprovar-entrada/);
        assert.equal((await counter.request(path + "/editar")).status, 404);
        if (previous) assert.equal(response.record.state, "Recontagem");
        await set("g.contagens.0.contado", first);
        await set("g.contagens.1.contado", second);
        if (!previous) {
            await js("document.querySelector('.receipt-count').scrollIntoView({block:'center'})");
            await screenshot("contagem-operador");
        }
        await action("contar-entrada", "Em análise", "Itens descarregados");
        assert.deepEqual((await read(counter, path)).history, []);
        assert.equal((await read(admin, root + "/estoque?q=" + stamp)).total, 0);
    }
    await unload("14", "4", false);
    await switchUser(admin, path);
    assert.ok(await js(status("Divergência")));
    assert.match(await js("document.querySelector('.expansion-detail').innerText"), /14\/12\/2026/);
    assert.equal(await js("document.querySelector('.receipt-difference').innerText"), "-3");
    assert.ok(await js("document.querySelector('form[action*=aprovar-entrada] textarea').required"));
    await screenshot("conferencia-divergencia");
    await action("recontar-entrada", "Recontagem", "Revisar caixas");
    await unload("17", "4", true);
    await switchUser(admin, path);
    assert.ok(await js(status("Conferida")));
    assert.match(await js("document.querySelector('main').textContent"), /Revisar caixas/);
    await action("aprovar-entrada", "Recebida");
    assert.ok(await fits());
    const approved = await read(admin, path);
    const lines = JSON.parse(approved.fields.itensEntrada);
    assert.equal(JSON.parse(approved.fields.historicoContagens).length, 2);
    assert.equal((await read(admin, root + "/estoque?q=" + stamp)).total, 2);
    for (const [i, line] of lines.entries()) {
        const stock = await read(admin, root + "/estoque/" + line.loteRecebido);
        assert.equal(stock.fields.saldo, items[i].quantidade);
        assert.equal(stock.record.state, i ? "Aguardando alocação" : "Alocado");
    }
    assert.equal((await read(admin, root + "/paletes/" + lines[0].paleteRecebido)).fields.lote, lines[0].loteRecebido);
    await screenshot("conferencia-recebida");
    await click('main a[href="' + root + '/estoque/' + lines[0].loteRecebido + '"]');
    await until("!!document.querySelector('main a[href=" + quote(path) + "]')", "Vínculo com a conferência de origem");
    console.log("Conferência cega no Chrome com duas contas, rascunho, edição, contagem a 390 px e previsão protegida na tela e na API.");
    console.log("Divergência, recontagem sem dados anteriores, aprovação, dois saldos por lote, alocação posterior e palete verificados.");

    async function create(kind, fields) {
        const location = root + "/" + kind + "/novo";
        const { hidden } = readForm((await admin.request(location)).html, 'name="company"');
        const result = await admin.request(location, { ...hidden, ...fields });
        assert.equal(result.status, 302, "Salvar " + kind);
        assert.equal((await admin.request(result.location)).status, 200);
        return result.location;
    }
    if(process.env.TONNI_TEST_INVOICE_FIXTURES==="1"){
        const {verifyWarehouseInvoice}=await import("./local-browser-invoice.mjs");
        await verifyWarehouseInvoice({admin,counter,root,create,switchUser,read,js,click,until,set,action,fits,call,screenshot});
    }
    const lotId = lines[0].loteRecebido;
    const order = await create("pedidos", {
        "f.lote": lotId, "f.nome": "Remessa " + stamp, "f.quantidade": "5",
        "f.data": "2026-12-14", "f.conferenciaSaida": "true"
    });
    const vehicle = await create("frota", { "f.nome": "Veículo " + stamp, "f.placa": "QA" + stamp,
        "f.km": "30", "f.status": "Disponível" });
    await switchUser(admin, order);
    await action("separar", "Aguardando conferência");
    const queue = root + "/conferencia-saida";
    assert.equal(await js("!!document.querySelector('form[action*=romaneio]')"), false);
    const team = await admin.request(admin.base + "/equipe?unidade=" + branch.filial + "&q=tecnico%40tonni.test");
    const profile = team.html.match(/href="([^" ]+)"[^>]*>Gerenciar acesso<\/a>/)?.[1]?.replaceAll("&amp;","&");
    assert.ok(profile);
    const edit = (await admin.request(profile)).html.match(/href="([^" ]+)"[^>]*>Editar vínculo<\/a>/)?.[1]?.replaceAll("&amp;","&");
    assert.ok(edit);
    const member = async () => readForm((await admin.request(edit)).html, 'name="Input.Version"');
    const permissions = form => [...form.markup.matchAll(/<input\b[^>]*name="Input.Permissions"[^>]*>/g)]
        .filter(([tag]) => tag.includes("checked=")).map(([tag]) => tag.match(/\bvalue="([^"]+)"/)[1]).sort();
    const change = async (form, values) => {
        const fields = new URLSearchParams({ ...form.hidden, "Input.Role": "Técnico", "Input.Active": "true" });
        for (const value of values) fields.append("Input.Permissions", value);
        assert.equal((await admin.request(edit, fields)).status, 302, "Atualização de permissões no vínculo de teste");
    };
    const initial = await member();
    assert.match(initial.markup, /value="conferencia-saida"/);
    const original = permissions(initial);
    assert.ok(original.includes("operacao"));
    const inspect = async (path, lot, amount, capture = false) => {
        const task = queue + "/" + path.split("/").at(-1);
        await switchUser(counter, task);
        const visible = await read(counter, task);
        assert.deepEqual(Object.keys(visible.fields).sort(), ["data", "nome", "produtoSaida"]);
        assert.doesNotMatch(await js("document.querySelector('main').innerHTML"), /RL-41|Quantidade prevista|separadorNome|verificacoesSaida/i);
        assert.ok(await fits());
        await set("f.loteLido", lot);
        await set("f.contado", amount);
        if (capture) {
            await js("document.querySelector('form[action*=conferir-saida]').scrollIntoView({block:'center'})");
            await screenshot("saida-operador");
        }
        await click("form[action*=conferir-saida] button[type=submit]");
        await until("location.pathname===" + quote(queue) +
            " && document.querySelector('.expansion-notice')?.innerText.includes('Conferência enviada')", "Baixa na fila de conferência");
        assert.equal((await counter.request(task)).status, 404);
    };
    try {
        await change(initial, ["conferencia-saida"]);
        for (const restricted of [order, root + "/estoque/" + lotId, root + "/ondas", root + "/relatorio"])
            assert.equal((await counter.request(restricted)).status, 403, restricted + " fora do acesso de conferente");
        await inspect(order, "Outro lote", "5", true);
        await switchUser(admin, order);
        assert.ok(await js(status("Revisar separação")));
        assert.equal(await js("!!document.querySelector('form[action*=romaneio]')"), false);
        assert.match(await js("document.querySelector('main').innerText"), /Outro lote/);
        await action("reenviar-conferencia", "Aguardando conferência", "Corrigir lote físico");
        await inspect(order, "RL-41", "5");

        const waveOrder = await create("pedidos", {
            "f.lote": lotId, "f.nome": "Separação " + stamp, "f.quantidade": "3",
            "f.data": "2026-12-14", "f.conferenciaSaida": "true"
        });
        const wave = await create("ondas", {
            "f.nome": "Onda com conferência " + stamp, "f.data": "2026-12-14",
            "g.pedidosOnda.0.pedido": waveOrder.split("/").at(-1)
        });
        await switchUser(admin, wave);
        await action("liberar-onda", "Liberada");
        assert.equal((await read(admin, root + "/estoque/" + lotId)).fields.reservado, "8");
        await click('main tbody a[href="' + waveOrder + '"]');
        await until(status("Em onda"), "Abrir pedido para conferência independente");
        assert.equal(await js("!!document.querySelector('form[action*=conferir-onda]')"), false);
        await action("enviar-conferencia", "Aguardando conferência");
        await inspect(waveOrder, "RL-41", "2");
        await switchUser(admin, wave);
        assert.match(await js("document.querySelector('main').innerText"), /Revisar separação/);
        const finish = 'form[action*="action=concluir-onda"]';
        await js("document.querySelector(" + quote(finish) + ").closest('details').open=true");
        await click(finish + " button[type=submit]");
        await until("document.body.innerText.includes('Confira todos os pedidos da onda antes de concluir.')", "Bloqueio por divergência da contagem cega");
        assert.equal((await read(admin, wave)).record.state, "Liberada");
        await switchUser(admin, waveOrder);
        await action("reenviar-conferencia", "Aguardando conferência", "Separar a unidade que faltou");
        await inspect(waveOrder, "RL-41", "3");
        await switchUser(admin, wave);
        assert.match(await js("document.querySelector('main').innerText"), /Conferido na onda/);
        assert.deepEqual(await js("Array.from(document.querySelectorAll('.wave-table')[2].rows[1].cells, cell => cell.innerText).slice(1,3)"), ["3", "2"]);
        await screenshot("onda-conferencia-cega");
        await action("cancelar-onda", "Cancelada", "Replanejar a entrega");
        await switchUser(admin, waveOrder);
        assert.ok(await js(status("Aguardando separação")));
        assert.equal((await read(admin, waveOrder)).fields.confirmadoOnda, undefined);
        assert.equal(await js("[...document.querySelectorAll('.expansion-detail dt')].find(item => item.innerText === 'Quantidade conferida').nextElementSibling.innerText"), "—");
        console.log("Onda com conferência cega em duas contas, diferença de uma unidade, bloqueio da conclusão, recontagem e cancelamento verificados.");
    } finally {
        await change(await member(), original);
        assert.deepEqual(permissions(await member()), original);
    }
    assert.equal((await counter.request(queue)).status, 403);
    await switchUser(admin, order);
    assert.ok(await js(status("Separado")));
    const summary = await js("Object.fromEntries([...document.querySelectorAll('.expansion-detail dt')].map(item => [item.innerText, item.nextElementSibling.innerText]))");
    assert.equal(summary["Quantidade conferida"], "5");
    assert.equal(summary["Data do pedido"], "14/12/2026");
    assert.match(await js("document.querySelector('main').innerText"), /Corrigir lote físico/);
    assert.equal((await read(admin, root + "/estoque/" + lotId)).fields.reservado, "5");
    await screenshot("saida-conferida");
    console.log("Conferência de saída isolada, lote incorreto, bloqueio do romaneio, reenvio, conferência e restauração de permissões passaram.");
    await set("f.veiculo", vehicle.split("/").at(-1));
    await set("f.destino", "Destino " + stamp);
    await action("romaneio", "Expedido");
    const deliveries = await read(admin, root + "/entregas?q=" + stamp);
    assert.equal(deliveries.total, 1);
    const delivery = deliveries.items[0].id;
    await switchUser(admin, root + "/entregas/" + delivery);
    await set("f.recebedor", "Destinatário " + stamp);
    await action("entregar", "Entregue");
    assert.equal((await read(admin, root + "/estoque/" + lotId)).fields.saldo, "12");
    await switchUser(admin, root + "/devolucoes/novo");
    assert.equal(await js("document.getElementsByName('f.quantidade').length"), 1);
    for (const [key, value] of Object.entries({
        lote: lotId, nome: "Devolução parcial " + stamp, quantidade: "2", data: "2026-12-14", entrega: delivery
    })) await set("f." + key, value);
    await screenshot("devolucao-parcial");
    await save();
    await action("confirmar-devolucao", "Concluído", "Retorno de duas unidades");
    const balance = (await read(admin, root + "/estoque/" + lotId)).fields;
    assert.deepEqual([balance.saldo, balance.fisico, balance.reservado], ["14", "14", "0"]);
    assert.equal((await read(admin, root + "/entregas/" + delivery)).fields.devolvido, "2");
    console.log("Entrega de cinco unidades e devolução de duas com campo único, saldo físico e livre de 14, sem reserva restante.");
    if(process.env.TONNI_TEST_INVOICE_FIXTURES==="1"){
        const {verifyWarehouseTrace}=await import("./local-browser-trace.mjs");
        await verifyWarehouseTrace({root,admin,stamp,lines,create,switchUser,delivery,js,call,click,set,until,fits,screenshot});
    }
}
