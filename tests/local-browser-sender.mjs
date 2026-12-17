import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readdir, readFile, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { setTimeout as wait } from "node:timers/promises";
import { openExpansionPage } from "./local-browser-expansion.mjs";
import { verifyStoreOffice } from "./local-browser-store-office.mjs";

async function checkPickup(folder, from, to, amount) {
    let matches = [];
    for (let i = 0; i < 80 && !matches.length; i++) {
        await wait(400);
        const names = (await readdir(folder).catch(() => [])).filter(name => name.endsWith(".eml"));
        const messages = await Promise.all(names.map(name => readFile(join(folder, name), "utf8")));
        matches = messages.filter(m => m.split(/\r?\n/).some(line => line.startsWith("To: ") && line.includes(to)));
    }
    assert.equal(matches.length,1,"Uma mensagem para o destinatário previsto");
    const message = matches[0];
    assert.ok(message.split(/\r?\n/).some(line => line.startsWith("From: ") && line.includes(from)),"Domínio confirmado");
    const [headers, ...parts] = message.split(/\r?\n\r?\n/);
    const body = /Content-Transfer-Encoding: base64/i.test(headers)
        ? Buffer.from(parts.join(""),"base64").toString("utf8") : parts.join("\n").replace(/=\r?\n/g,"");
    if (amount) assert.ok(body.includes(amount),"Valor que o operador aprovou");
    assert.doesNotMatch(body,/INTERNO|CLINICO|Multifocal/);
}

export async function verifySender(browser) {
    const {js,until,screenshot,origin} = browser;
    const folder = process.env.TONNI_TEST_SENDER_DIR;
    assert.equal(new URL(origin).hostname,"127.0.0.1");
    assert.ok(folder && process.env.Tonni__Sender__Resolver?.startsWith("http://127.0.0.1:"));
    await browser.go("/oticas/login", "!!document.querySelector('a[href=\"/oticas/esqueci-a-senha\"]')");
    await js("document.querySelector('a[href=\"/oticas/esqueci-a-senha\"]').click()");
    await until("location.pathname==='/oticas/esqueci-a-senha' && document.querySelector('input[name=usuario]') !== null", "Recuperar acesso");
    await js("document.querySelector('input[name=usuario]').value="+JSON.stringify("qa-"+randomUUID()+"@optica.test"));
    await js("document.querySelector('form button.primary').click()");
    await until("document.querySelector('.identity-message')?.innerText.includes('e-mail confirmado')", "Resposta neutra de recuperação");
    await screenshot("oticas-recuperar-acesso");
    await js("document.querySelector('a[href=\"/oticas/login\"]').click()");
    await until("location.pathname==='/oticas/login' && !!document.querySelector('input[name=usuario]')", "Voltar à entrada");
    console.log("Recuperação no Chrome · link de Óticas, identificação fictícia, resposta neutra e retorno ao login.");
    for (const slug of ["advocacia","oticas"]) {
        const optical = slug === "oticas";
        const {root,q,size,fits,click,set,id,navigate,send,create} = await openExpansionPage(browser,slug);
        const ref = randomUUID().slice(0,8);
        const from = "loja@"+slug+"-"+ref+".test";
        const to = "cliente-"+ref+"@cliente.test";
        const here = root + "/email-proprio";
        const pickup = join(folder,"email",slug);
        const field = selector => js("document.querySelector("+q(selector)+").textContent.trim()");
        const status = () => field("[data-sender-status]");
        async function submit(form) {
            assert.ok(await js("document.querySelector("+q(form)+").checkValidity()"),form);
            await js("document.documentElement.dataset.leaving='1'");
            await click(form+" button");
            await until("!document.documentElement.dataset.leaving && document.readyState==='complete' && !!document.querySelector('[data-sender] .sender-status')",form);
        }
        async function processed(type) {
            // O arquivo surge antes de o processamento concluir a transação. Consultar sem reenviar a mensagem.
            for (let attempt=0; attempt<16; attempt++) {
                await navigate(here);
                const latest = await field("[data-sender-history]");
                assert.ok(latest.includes(type),type);
                if(latest.includes("Processado")) return;
                assert.ok(latest.includes("Na fila"),latest);
                await wait(300);
            }
            assert.fail("O processamento da mensagem não terminou.");
        }
        await size(1360,940);
        await navigate(here);
        await set('[name="f.email"]',from);
        await submit("[data-sender-form]");
        const name = await field("[data-sender-host]");
        const value = await field("[data-sender-txt]");
        assert.equal(name,"_tonni."+from.split("@")[1]);
        assert.match(value,/^tonni=[a-f0-9]{48}$/);
        await submit("[data-sender-dns]");
        assert.equal(await status(),"Aguardando DNS");
        assert.ok(!await js("!!document.querySelector('[data-sender-test]')"));
        if (!optical) await screenshot("remetente-dns");
        await writeFile(join(folder,"dns.json"),JSON.stringify({name,value}));
        await submit("[data-sender-dns]");
        assert.equal(await status(),"Verificado");
        await click("[data-sender-test] input[type=checkbox]");
        await submit("[data-sender-test]");
        await checkPickup(pickup,from,from);
        await processed("Teste de envio");
        console.log("Domínio no Chrome · "+slug+" · TXT ausente, confirmação e envio de teste no diretório local da filial.");
        const customer = await create("clientes",optical ? {nome:"Cliente "+ref,tipo:"Física",status:"Ativo",email:to}
            : {nome:"Cliente "+ref,relato:"INTERNO",email:to});
        let source;
        if (optical) {
            await navigate(root+"/orcamentos/novo");
            const grid = '[data-os-group="itensOrcamento"]';
            await js("document.querySelector("+q(grid)+").open=true");
            await click(grid+" [data-add-row]");
            for (const [key,value] of Object.entries({nome:"Produto",quantidade:"2",preco:"100",desconto:"20"}))
                await set(grid+' [data-grid-row] [name$=".'+key+'"]',value);
            source = await send("[data-expansion-form]",{nome:"Orçamento "+ref,tipo:"Multifocal",status:"Rascunho",
                cliente:id(customer),validade:"2031-12-15",obs:"CLINICO",descontoPct:"10"},"Rascunho");
        } else {
            source = await create("honorarios",{nome:"Proposta "+ref,cliente:id(customer),valor:"120.00",parcelas:"2",
                periodicidade:"Mensal",meio:"Pix",obs:"INTERNO",data:"2026-12-15"},"Aberto");
        }
        await click("[data-sender-link]");
        await until("!!document.querySelector('[data-sender-preview]') && document.readyState==='complete'","Abrir prévia da proposta");
        assert.equal(await js("new URL(location.href).searchParams.get('proposta')"),id(source));
        const preview = await field("[data-sender-preview]");
        const amount = optical ? "162,00" : "120,00";
        assert.ok(preview.includes(to) && preview.includes(amount),"E-mail do cadastro e valor na prévia");
        assert.doesNotMatch(preview,/INTERNO|CLINICO|Multifocal/);
        assert.equal(await js("document.querySelector('[data-sender-send]').checkValidity()"),false);
        if (optical) await size(390,900);
        await click("[data-sender-send] input[type=checkbox]");
        assert.ok(await fits(),"Prévia responsiva");
        await screenshot(optical ? "remetente-oticas-celular" : "remetente-honorarios");
        await submit("[data-sender-send]");
        await checkPickup(pickup,from,to,amount);
        await processed("Proposta");
        await click(".sender details summary");
        await submit("[data-sender-disable]");
        assert.equal(await status(),"Desativado");
        assert.equal(await js("!!document.querySelector('[data-sender-test], [data-sender-txt]')"),false);
        assert.ok(await fits(),"Histórico de envios sem rolagem horizontal");
        if(optical) {
            await js("document.querySelector('[data-sender-history]').scrollIntoView({block:'center'})");
            await screenshot("remetente-historico-celular");
        }
        console.log("Proposta no Chrome · "+slug+" · prévia de "+amount+", destinatário, remetente, conteúdo, processamento local e desativação.");
    }
    await verifyStoreOffice(browser);
}
