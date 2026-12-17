import assert from "node:assert/strict";
import { verifyWorkOrders } from "./local-browser-work-orders.mjs";
import { verifyLogisticsTeam } from "./local-browser-team.mjs";

export async function verifyTransport(browser, controls, code, veiculo, condutor) {
    const {js,until,screenshot}=browser;
    const {session,root,navigate,size,fits,click,set,create,send,id,inspect,action,q}=controls;
    const form="[data-expansion-form]";
    const record=async(path)=> (await inspect(path)).fields;
    const date=new Date();
    const today=new Date(date.getFullYear(),date.getMonth(),date.getDate(),12).toISOString().slice(0,10);
    const month=today.slice(0,7);
    const fill=async data=>{
        for (const [key,val] of Object.entries(data)) await set('[name="f.'+key+'"]',val);
    };
    const center=selector=>js("document.querySelector("+q(selector)+").scrollIntoView({block:'center',behavior:'instant'})");
    const preview=async expected=>{
        assert.ok(await js("document.querySelector('[data-expansion-form]').checkValidity()"));
        await click("[data-price-preview]");
        await until("document.querySelector('[data-preview-result] p:last-child strong')?.innerText.includes("+q(expected)+")","Prévia "+expected);
        await center("[data-preview-result]");
        assert.ok(await fits());
    };
    const customerName="Distribuidora "+code;
    const depositante=id(await create("depositantes",{nome:customerName}));
    await navigate(root+"/modelos-rota/novo");
    await click("details[data-expansion-grid] summary");
    await click("[data-add-row]");
    await set('[name="g.paradas.0.local"]',"Unidade Betim "+code);
    const template=await send(form,{nome:"Rota "+code,origem:"Contagem",destino:"Uberaba",hora:"22:30",estimativa:"430",
        duracao:"330",status:"Ativo",carga:"40"},"Ativo");
    const data="2027-01-15";
    await action("programar-rota",{data,veiculo,condutor},"Ativo");
    const trip=await js("document.querySelector('[data-route-trip]').pathname");
    const programmed=await record(trip);
    assert.equal(programmed.modeloRota,id(template));
    assert.equal(programmed.fim,"2027-01-16");
    assert.equal(programmed.ate,"04:00");
    assert.equal(JSON.parse(programmed.paradas)[0].local,"Unidade Betim "+code);
    await action("programar-rota",{data,veiculo,condutor},null,"já possui uma programação");
    await navigate(template);
    assert.equal(await js("document.querySelectorAll('[data-route-trip]').length"),1);
    await click("[data-route-trip]");
    await until("document.querySelector('.tr-stops')?.innerText.includes("+q("Betim "+code)+") && location.pathname==="+q(trip),"Parada gerada pela rota");
    await center(".tr-stops");
    await screenshot("transporte-rota");
    console.log("Rota no Chrome · modelo com parada, término no dia seguinte e segunda viagem em conflito recusada.");

    const tabela=await create("tabelas-frete",{nome:"Sudeste "+code,depositante,inicio:"2026-01-01",origem:"Contagem",destino:"Uberaba",
        uf:"MG",ibge:"3170107",regiao:"Sudeste",tarifa:"2",porKg:"0.5",fator:"300",base:"10",seguro:"1",status:"Ativo"});
    await click('a[href*="/cotacoes/novo?tabela="]');
    await until("document.querySelector('[name=\"f.tabela\"]')?.value==="+q(id(tabela))+" && document.readyState==='complete'","Tabela aplicada");
    assert.equal(await js("document.querySelector('[name=\"f.tarifa\"]').disabled"),true);
    const chooseTable=async value=>{
        await set('[name="f.tabela"]',value);
        await js("document.querySelector('[name=\"f.tabela\"]').dispatchEvent(new Event('change',{bubbles:true}))");
        return js("document.querySelector('[name=\"f.tarifa\"]').disabled");
    };
    assert.equal(await chooseTable(""),false);
    assert.equal(await chooseTable(id(tabela)),true);
    await fill({nome:"Frete "+code,distancia:"100",peso:"10",cubagem:"0.2",mercadoria:"1000",data:today});
    await preview("250,00");
    await screenshot("transporte-cotacao");
    const quote=await send(form,{},"Rascunho");
    assert.equal(Number((await record(quote)).pesoCobravel),60);
    await action("aprovar-servico",{},"Aprovado");
    const rule=await create("regras-armazenagem",{nome:"Diárias "+code,depositante,inicio:"2026-01-01",custo:"12.5",modo:"Diária",
        franquia:"2",minimo:"10",status:"Ativo"});
    await click('a[href*="/faturamento/novo?regra="]');
    await until("document.querySelector('[name=\"f.regra\"]')?.value==="+q(id(rule))+" && document.readyState==='complete'","Tarifa de armazenagem");
    await fill({nome:"Estadia "+code,quantidade:"6",competencia:month,data:today});
    await preview("50,00");
    const charge=await send(form,{},"Rascunho");
    await action("aprovar-servico",{},"Aprovado");
    const statement=root+"/conciliacao-armazenagem?mes="+month+"&situacao=Aprovado&q="+encodeURIComponent("Frete "+code);
    await navigate(statement);
    const summary=await inspect(root+"/conciliacao-armazenagem/transporte"+statement.slice(statement.indexOf("?")));
    assert.equal(summary.sections[0].rows.length,1);
    assert.ok(summary.sections[0].rows[0].cells[5].includes("250,00"));
    assert.equal(summary.sections[1].rows[0].cells[1],"2");
    assert.ok(summary.sections[1].rows[0].cells[2].includes("300,00"));
    const csv=await session.request(statement+"&csv=1&secao=0");
    assert.equal(csv.status,200);
    assert.ok(csv.html.includes(customerName) && csv.html.includes("250,00") && !csv.html.includes("Estadia "+code));
    await screenshot("transporte-conciliacao");
    await click('a[href*="/faturas-transporte/novo?depositante="]');
    await until("document.querySelector('[name=\"f.depositante\"]')?.value==="+q(depositante)+" && document.readyState==='complete'","Montar fatura");
    await fill({vencimento:today});
    await preview("300,00");
    const invoice=await send(form,{},"Rascunho");
    assert.equal(await js("document.querySelectorAll('[data-invoice-lines] tbody tr').length"),2);
    await action("emitir-fatura",{},"Em aberto");
    for (const source of [quote,charge]) assert.equal((await record(source)).fatura,id(invoice));
    await size(390,844);
    await action("receber-fatura",{valor:"120",data:today,referencia:"Pix "+code},"Parcial");
    assert.equal(Number((await record(invoice)).saldo),180);
    await center("[data-invoice-lines]");
    assert.ok(await fits());
    await screenshot("transporte-fatura-celular");
    await size(1450,1020);
    await create("recebimento",{nome:"Produto "+code,lote:code,depositante,quantidade:"5",custo:"40",data:today,local:"A-01"},"Alocado");
    await navigate(root+"/painel-transporte?mes="+month);
    assert.ok(await fits());
    const result=await inspect(root+"/painel-transporte/transporte?mes="+month);
    const client=result.sections.find(s=>s.title==="Faturamento por cliente").rows.find(r=>r.cells[0]===customerName);
    assert.ok(client.cells[1].includes("300,00") && client.cells[2].includes("120,00") && client.cells[3].includes("180,00"));
    const stock=result.sections.find(s=>s.title==="Estoque por depositante").rows.find(r=>r.cells[0]===customerName);
    assert.ok(stock.cells[5].includes("200,00"));
    await click("[data-warehouse-tasks] summary");
    assert.ok(await js("document.querySelector('[data-warehouse-tasks] a[href$=\"/ondas\"]').getClientRects().length>0"));
    await screenshot("transporte-painel");
    await size(390,844);
    assert.ok(await fits(),"Painel em 390 px");
    await screenshot("transporte-painel-celular");
    await size(1450,1020);
    await verifyLogisticsTeam(browser,controls,code,today,invoice,preview,fill);
    await navigate(invoice);
    await action("receber-fatura",{valor:"180",data:today,referencia:"Saldo "+code},"Quitada");
    await action("estornar-recebimento",{motivo:"Baixa incorreta"},"Parcial");
    await action("estornar-recebimento",{motivo:"Pedido de revisão"},"Em aberto");
    await action("cancelar-fatura",{motivo:"Rever o percurso"},"Cancelada");
    for(const source of [quote,charge]) {
        const item=await inspect(source);
        assert.equal(item.record.state,"Aprovado");
        assert.equal(item.fields.fatura,undefined);
    }
    console.log("Fretes no Chrome · peso cobrável de 60 kg, cotação de 250,00 e armazenagem de 50,00. CSV, fatura de 300,00, baixa parcial a 390 px, quitação, estornos e cancelamento conferidos.");
    await verifyWorkOrders(browser,controls,code,today,veiculo,trip,preview,fill);
}
