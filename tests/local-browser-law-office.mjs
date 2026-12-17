import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { verifyLegalAutomation } from "./local-browser-legal-automation.mjs";
import { verifyPractice } from "./local-browser-practice.mjs";
import { openExpansionPage } from "./local-browser-expansion.mjs";

export async function verifyLawOffice(browser) {
    const {js,until,screenshot} = browser;
    const controls=await openExpansionPage(browser,"advocacia");
    const {root,q,size,fits,click,set,status,id,navigate,inspect,send,create,action,link} = controls;
    const code = randomUUID().slice(0, 8);
    if(process.env.TONNI_TEST_RESEARCH==="1" && process.env.TONNI_TEST_LAW_ONLY==="1"){
        const {verifyResearch}=await import("./local-browser-legal-research.mjs");
        return verifyResearch(browser,controls,code);
    }
    const owner = "Daniela " + code;
    await size(1380,1020);
    const client = await create("clientes",{nome:"Alameda " + code});
    const supplier = await create("fornecedores",{nome:"Apoio jurídico " + code,segmento:"Correspondente",cidade:"Contagem"});
    const lawCase = await create("processos",{nome:"Revisão contratual " + code,cliente:id(client),area:"Cível",
        classe:"Procedimento comum",fase:"Inicial",tribunal:"Tribunal de demonstração",responsavel:owner});
    const publication = await create("publicacoes",{nome:"Conciliação " + code,processo:id(lawCase),texto:"Publicação fictícia",data:"2026-12-01"});
    await action("prazo",{data:"2026-12-17",tipo:"Audiência",hora:"13:30",local:"Sala 4",responsavel:owner,origem:"DJEN",
        disponibilizacao:"2026-11-30",dias:"10",contagem:"Dias úteis",providencia:"Preparar documentos"},"Prazo registrado");
    const hearing = await link("agenda");
    assert.equal((await inspect(hearing)).fields.publicacao,id(publication));
    await click('.expansion-actions a[href="' + hearing + '/editar"]');
    await until("!!document.querySelector('[data-expansion-form]')", "Editar audiência");
    await send("[data-expansion-form]",{local:"Sala 8",conferente:"Marcos"},"Pendente");
    assert.equal((await inspect(hearing)).fields.publicacao,id(publication));
    const order = await create("ordens-atendimento",{nome:"Reunião de revisão " + code,cliente:id(client),data:"2026-12-18",hora:"09:30",
        local:"Escritório",responsavel:"Marcos",valor:"150"},"Agendada");
    const fee = await create("honorarios",{nome:"Assessoria " + code,processo:id(lawCase),valor:"1000.00",parcelas:"3",
        periodicidade:"Mensal",contrato:code,meio:"Pix",data:"2026-12-15"},"Aberto");
    await action("gerar-parcelas",{},"Parcelado");
    assert.equal(await js("document.querySelectorAll('[data-related=receber]').length"),3);
    const first = await link("receber");
    assert.equal(Number((await inspect(first)).fields.valor),333.34);
    await action("liquidar",{baixa:"200",meio:"Pix",liquidacao:"2026-12-14"},"Parcial");
    assert.equal(Number((await inspect(fee)).fields.saldo),800);
    const received = await link("caixa");
    assert.ok(await js("!!document.querySelector('.law-proof')"));
    await navigate(fee);
    await action("gerar-repasse",{fornecedor:id(supplier),valor:"201",data:"2026-12-17"},null,"não pode exceder o valor recebido");
    await navigate(fee);
    await action("gerar-repasse",{fornecedor:id(supplier),valor:"75",data:"2026-12-17"},"Parcial");
    assert.equal(await js("document.querySelectorAll('[data-related=pagar]').length"),1);
    await screenshot("honorarios-repasse");
    const payable = await link("pagar");
    await action("liquidar",{baixa:"75",meio:"Pix",liquidacao:"2026-12-14"},"Pago");
    const outgoing = await link("caixa");
    const totals = () => js("Array.from(document.querySelectorAll('[data-law-owners] tbody tr'),row=>Array.from(row.cells,cell=>cell.innerText)).find(line=>line[0]===" + q(owner) + ")");
    const finance = root + "/financeiro?mes=2026-12";
    await navigate(finance);
    const paid = await totals();
    assert.match(paid[1],/200,00/);
    assert.match(paid[2],/75,00/);
    assert.match(paid[3],/125,00/);
    const pending = await js("Array.from(document.querySelectorAll('[data-law-pending] tbody tr'),r=>r.innerText).find(text=>text.includes(" + q(code) + "))");
    assert.match(pending,/800,00/);
    assert.ok(await fits());
    await screenshot("financeiro-mensal");
    await navigate(received);
    await action("estornar",{data:"2026-12-14",motivo:"Teste de proteção"},null,"Cancele os repasses comprometidos");
    await navigate(outgoing);
    await action("estornar",{data:"2026-12-14",motivo:"Revisar antes do envio"},"Estornado");
    assert.equal((await inspect(payable)).record.state,"Aberto");
    await navigate(payable);
    await action("cancelar-titulo",{motivo:"Replanejar o pagamento"},"Cancelado");
    assert.equal(Number((await inspect(fee)).fields.repasses),0);
    await navigate(finance);
    assert.match((await totals())[3],/200,00/);
    await click('.law-ledger a[href="?mes=2026-11"]');
    await until("location.search==='?mes=2026-11' && !!document.querySelector('[data-law-owners]')","Histórico mensal");
    assert.equal(await totals(),undefined);
    console.log("Financeiro mensal · recebimento, repasse, contrapartida por responsável e saldo em aberto por cliente verificados.");
    await navigate(root + "/extrato-financeiro");
    const cash = await js("Array.from(document.querySelectorAll('.law-ledger tbody tr'),r=>r.innerText).filter(text=>text.includes(" + q(code) + "))");
    assert.equal(cash.length,3);
    assert.ok(cash.some(line=>line.includes("Contrapartida")));
    await screenshot("extrato-escritorio");
    console.log("Advocacia no Chrome · três parcelas, recebimento parcial, limites do repasse, pagamento, estorno e contrapartida no extrato conferidos.");
    const panel = root + "/painel-prazos?mes=2026-12&q=" + code;
    await navigate(panel);
    assert.equal(await js("document.querySelectorAll('.law-entry').length"),5);
    assert.equal(await js("document.querySelectorAll('[data-category=receber]').length"),3);
    assert.match(await js("document.querySelector('[data-range=todos]').innerText"), /800,00/);
    assert.equal(await js("getComputedStyle(document.querySelector('[data-range=todos] small')).color"), "rgb(255, 255, 255)");
    assert.ok(await fits());
    await screenshot("calendario-juridico");
    await set('[name=processo]',id(lawCase));
    await set('[name=responsavel]',owner);
    await set('[name=tipo]',"Audiência");
    await set('[name=cliente]',id(client));
    await set('[name=categoria]',"agenda");
    await click(".law-filters button");
    await until("document.querySelectorAll('.law-entry').length===1 && location.search.includes('categoria=agenda')","Filtrar audiência");
    assert.match(await js("document.querySelector('.law-entry').innerText"), /Sala 8/);
    await size(390,844);
    await click('[data-day="2026-12-17"]');
    await until("document.querySelector('.law-days .is-selected')?.dataset.day==='2026-12-17'", "Selecionar o dia da audiência");
    assert.ok(await fits(),"Calendário a 390 px");
    await js("document.querySelector('.law-calendar').scrollIntoView({block:'start'})");
    await screenshot("agenda-celular");
    await click(".law-entry");
    await until("location.pathname===" + q(hearing) + " && " + status("Pendente"), "Ver audiência");
    await action("concluir-prazo",{},"Concluído");
    await navigate(order);
    await action("iniciar-atendimento",{},"Em execução");
    await action("concluir-atendimento",{},"Concluída");
    await navigate(panel);
    assert.equal(await js("document.querySelectorAll('.law-entry').length"),3);
    assert.equal((await inspect(publication)).fields.prazoVinculado,id(hearing));
    console.log("Calendário jurídico · publicação, edição com vínculo preservado, filtros combinados, seleção a 390 px e encerramento de audiência e atendimento passaram.");
    await size(1380,1020);
    const scenario = await create("custo-hora", {nome:"Análise interna " + code,advogados:"2",horasDia:"5",dias:"20",
        horasCaso:"8",inad:"10",equipe:"6000",aluguel:"2000",sistemas:"1000",retirada:"1000",
        tabela:"90",imposto:"10",margem:"20"},"Simulado");
    assert.equal(Number((await inspect(scenario)).fields.totalCaso),634.96);
    assert.match(await js("document.querySelector('.expansion-detail').innerText"), /634,96/);
    await screenshot("custo-hora");
    await click('.expansion-actions a[href="' + scenario + '/editar"]');
    await until("!!document.querySelector('[data-expansion-form]')","Editar simulação");
    await send("[data-expansion-form]",{horasCaso:"10"},"Simulado");
    assert.equal(Number((await inspect(scenario)).fields.totalCaso),793.7);
    await click('.expansion-actions a[href="#excluir"]');
    await click('#excluir button[type=submit]');
    await until("location.pathname===" + q(root + "/custo-hora") + " && !!document.querySelector('.expansion-notice')","Excluir simulação");
    assert.equal((await inspect(scenario)).record.archived,true);
    console.log("Custo da hora · cadastro, cálculo do caso, edição, recálculo e exclusão da simulação conferidos.");
    await verifyPractice(browser,controls,code,client,lawCase,publication,owner);
    await verifyLegalAutomation(browser,controls,code,client,lawCase);
    if(process.env.TONNI_TEST_RESEARCH==="1"){
        const {verifyResearch}=await import("./local-browser-legal-research.mjs");
        await verifyResearch(browser,controls,code);
    }
}
