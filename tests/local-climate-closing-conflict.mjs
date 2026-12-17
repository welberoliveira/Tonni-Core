import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { readForm, Session } from "./local-http-session.mjs";

const fixturePath = process.env.TONNI_LOCAL_CLIMATE_CLOSING_FIXTURE;
assert.ok(fixturePath, "Informe o cenário fictício em TONNI_LOCAL_CLIMATE_CLOSING_FIXTURE.");
const fixture = JSON.parse((await readFile(fixturePath, "utf8")).replace(/^\uFEFF/, ""));
assert.equal(fixture.slug, "climatizacao");
assert.match(fixture.companyName, /^QA-ROT-[0-9A-F]{8}$/);
const { owner, clientUnit, first, second, pending, head, otherBranch } = fixture.scenario;
assert.match(owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
assert.equal(new Set([first, second, pending]).size, 3);

const session = new Session(process.env.TONNI_LOCAL_CLIMATE_CLOSING_ORIGIN, fixture.slug);
const processPath = session.base + "/recebimentos/fechamento";
const api = session.base + "/api/v1/recebimentos";
const today = new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date());
await session.signIn(owner.user, owner.password);

function closingForm(response, expectedStatus = 200) {
    assert.equal(response.status, expectedStatus);
    return readForm(response.html, "data-climate-closing");
}

function hrefFor(ids) {
    const query = new URLSearchParams({ periodo: "qualquer", cliente: clientUnit });
    for (const id of ids) query.append("selecionada", id);
    return processPath + "?" + query;
}

function fields(form, orders, amount, description) {
    const result = new URLSearchParams({
        ...form.hidden,
        "Input.Amount": amount,
        "Input.Due": today,
        "Input.Description": description
    });
    for (const id of orders) result.append("Input.Orders", id);
    return result;
}

function amountIn(form) {
    const tag = [...form.markup.matchAll(/<input\b[^>]*>/gi)].map(row => row[0])
        .find(input => input.includes('name="Input.Amount"'));
    return tag?.match(/\bvalue="([^"]*)"/)?.[1];
}

async function chooseBranch(branch) {
    const path = session.base + "/contexto";
    const page = await session.request(path);
    assert.equal(page.status, 200);
    const result = await session.request(path + "?handler=Selecionar", {
        __RequestVerificationToken: session.token(page.html, path), empresa: fixture.company, filial: branch
    });
    assert.equal(result.status, 302);
}

async function readBill(response) {
    assert.equal(response.status, 302);
    const id = new URL(response.location, session.origin).pathname.split("/").at(-1);
    const view = await session.request(api + "/" + id);
    assert.equal(view.status, 200);
    return JSON.parse(view.html);
}

try {
    const origin = await session.request(session.base + "/api/v1/contexto");
    assert.equal(JSON.parse(origin.html).current.branchId, head);

    const both = closingForm(await session.request(hrefFor([first, second])));
    const firstOnly = closingForm(await session.request(hrefFor([first])));
    const older = closingForm(await session.request(hrefFor([first, second])));
    assert.equal(both.hidden.formCompany, fixture.company);
    assert.equal(both.hidden.formBranch, head);
    assert.equal(amountIn(both), "385,00");
    assert.equal(amountIn(firstOnly), "150,00");
    assert.ok(!both.markup.includes(pending), "A ordem em execução entrou na seleção.");

    const invalidDue = fields(both, [first, second], "360,00", "Valor ajustado");
    invalidDue.delete("Input.Due");
    const invalid = closingForm(await session.request(processPath, invalidDue), 400);
    assert.equal(amountIn(invalid), "360,00", "A validação alterou um valor de uma seleção ainda disponível.");

    await chooseBranch(otherBranch);
    const wrongBranch = await session.request(processPath, fields(both, [first, second], "385,00", "Contexto trocado"));
    assert.equal(wrongBranch.status, 409);
    assert.ok(/empresa ou a filial mudou/i.test(wrongBranch.html), "A mensagem de troca de filial não apareceu.");
    await chooseBranch(head);

    const ineligible = await session.request(processPath, fields(firstOnly, [pending], "70,00", "Ordem em execução"));
    assert.equal(ineligible.status, 409, "Uma ordem em execução foi aceita no fechamento.");
    const result = await session.request(processPath, fields(firstOnly, [first], "150,00", "Primeiro fechamento fictício"));
    const competing = await readBill(result);
    assert.equal(competing.bill.amount, 150);
    assert.deepEqual(competing.closing.orders.map(order => order.id), [first]);

    const stale = await session.request(processPath, fields(both, [first, second], "385,00", "Fechamento em disputa"));
    const remaining = closingForm(stale, 409);
    assert.ok(!remaining.markup.includes(first), "A ordem já faturada ainda aparece no formulário.");
    assert.ok(remaining.markup.includes(second), "A ordem ainda elegível sumiu.");
    assert.equal(amountIn(remaining), "235,00", "O formulário manteve o valor da seleção anterior.");
    assert.ok(/Confira o novo valor sugerido/i.test(stale.html), "O conflito não avisou sobre o valor atualizado.");
    assert.ok(remaining.markup.includes("Fechamento em disputa"), "A descrição deixou de aparecer na revisão.");

    const next = fields(remaining, [second], amountIn(remaining), "Fechamento da ordem restante");
    const saved = await session.request(processPath, next);
    const bill = await readBill(saved);
    assert.equal(bill.bill.amount, 235);
    assert.equal(bill.closing.originalTotal, 235);
    assert.deepEqual(bill.closing.orders.map(order => order.id), [second]);
    assert.equal((await session.request(processPath, next)).location, saved.location);

    const allBilled = await session.request(processPath, fields(older, [first, second], "385,00", "Ordens já faturadas"));
    const empty = closingForm(allBilled, 409);
    assert.equal(amountIn(empty), undefined);
    assert.ok(!empty.markup.includes("Fechar cobrança"), "Ainda é possível confirmar sem ordem disponível.");

    const available = await session.request(api + "/fechamento?cliente=" + clientUnit);
    assert.equal(available.status, 200);
    assert.deepEqual(JSON.parse(available.html).orders, []);
    console.log("Climatização · seleção concorrente recalculada e cobrança da ordem restante registrada uma única vez.");
} finally {
    await session.signOut(await session.request(session.base));
}
