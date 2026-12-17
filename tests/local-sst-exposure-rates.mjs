import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { readForm, Session } from "./local-http-session.mjs";

const origin = process.env.TONNI_LOCAL_SST_EXPOSURE_ORIGIN;
const fixturePath = process.env.TONNI_LOCAL_SST_EXPOSURE_FIXTURE;
assert.ok(origin && fixturePath, "Informe o ambiente local e o cenário fictício de exposição.");
const data = JSON.parse((await readFile(fixturePath, "utf8")).replace(/^\uFEFF/, ""));
assert.match(data.companyName, /^QA-EXP-[A-F0-9]{8}$/);
assert.match(data.admin, /^qa-exp-[a-f0-9]{8}-clinica$/);
assert.match(data.ordinary, /^qa-exp-[a-f0-9]{8}-operacao$/);
const admin = new Session(origin, "sst");
const ordinary = new Session(origin, "sst");
const path = "/sst/horas-exposicao";
const api = "/sst/api/v1/horas-exposicao";
const filters = new URLSearchParams({ pai: data.site, periodo: "datas", de: data.from, ate: data.through });
const dashboard = "/sst/painel-empregador?" + filters;
const report = "/sst/api/v1/painel-empregador?" + filters;

function ok(response, status, action) {
    assert.equal(response.status, status, action + " " + (response.status !== status ? response.html.slice(0, 1200) : ""));
    return response;
}

await admin.signIn(data.admin, data.password);
const ordinaryHome = await ordinary.signIn(data.ordinary, data.password);
const first = JSON.parse(ok(await admin.request(report), 200, "Painel sem apuração").html).accidentRates;
assert.equal(first.occupationalCases, 1);
assert.equal(first.frequency, null);
const html = ok(await admin.request(dashboard), 200, "Painel HTML").html;
const start = html.match(/href="(\/sst\/horas-exposicao\/novo[^"]+)"/)?.[1]?.replaceAll("&amp;", "&");
assert.ok(start, "Atalho de cadastro ausente.");
const creation = ok(await admin.request(start), 200, "Formulário de cadastro").html;
const form = readForm(creation, 'name="Input.Operation"');
assert.match(form.markup, new RegExp('selected="selected" value="' + data.site + '"|value="' + data.site + '" selected="selected"'));
const submitted = {
    ...form.hidden,
    "Input.Establishment": data.site,
    "Input.From": data.from,
    "Input.Through": data.through,
    "Input.Hours": "8000,00",
    "Input.Reference": "Apuracao ficticia QA",
    "Input.LostDays": "4",
    "Input.DebitedDays": "3"
};
const created = ok(await admin.request(start, submitted), 302, "Cadastrar pela página");
assert.match(created.location, /^\/sst\/horas-exposicao\/[0-9a-f-]{36}\?/);
const id = created.location.split("?")[0].split("/").at(-1);
const panel = ok(await admin.request(dashboard), 200, "Taxas exibidas no painel").html;
assert.match(panel, /data-sst-frequency>125,00</);
assert.match(panel, /data-sst-severity>875</);
const protectedReport = JSON.parse(ok(await admin.request(report), 200, "Relatório clínico").html).accidentRates;
assert.equal(protectedReport.severity.rate, 875);
const limited = JSON.parse(ok(await ordinary.request(report), 200, "Relatório operacional").html).accidentRates;
assert.equal(limited.frequency, 125);
assert.ok(!("severity" in limited));
assert.ok(!("lostDays" in limited.selected.records[0]));
const blocked = { operation: randomUUID(), company: data.company, branch: data.branch, establishment: data.site,
    from: data.from, through: data.through, hours: "100", reference: "Apuracao ficticia QA", lostDays: 0, debitedDays: 0 };
const ordinaryCsrf = ordinary.token(ordinaryHome.html, "/sst/");
ok(await ordinary.request(api, blocked, { json: true, headers: { "X-Tonni-CSRF": ordinaryCsrf } }), 403,
    "Dados clínicos exigem autorização");

const detail = ok(await admin.request(created.location), 200, "Ficha salva").html;
const edit = detail.match(/href="(\/sst\/horas-exposicao\/[0-9a-f-]{36}\/editar[^"]+)"/)?.[1]?.replaceAll("&amp;", "&");
assert.ok(edit, "Link de edição ausente.");
const editing = readForm(ok(await admin.request(edit), 200, "Formulário de edição").html, 'name="Input.Operation"');
for (const field of ["Input.From", "Input.Through", "Input.Hours", "Input.Reference", "Input.LostDays", "Input.DebitedDays"])
    assert.ok(form.names.includes(field) && editing.names.includes(field));
const edited = ok(await admin.request(edit, {
    ...editing.hidden, "Input.From": data.from, "Input.Through": data.through,
    "Input.Hours": "10000", "Input.Reference": "Apuracao ficticia revisada",
    "Input.LostDays": "4", "Input.DebitedDays": "3", "Input.Archived": "false", "voltar": dashboard
}), 302, "Editar apuração na mesma página");
assert.match(ok(await admin.request(edited.location), 200, "Revisões e retorno").html, /Hist[^<]*rico de revis/);
const revised = JSON.parse(ok(await admin.request(report), 200, "Taxas recalculadas após a edição").html).accidentRates;
assert.deepEqual([revised.hours, revised.frequency, revised.severity.rate], [10000, 100, 700]);
const history = JSON.parse(ok(await admin.request(api + "/" + id), 200, "Histórico da API").html);
assert.deepEqual(history.history.map(row => row.version), [2, 1]);

const context = "/sst/contexto";
const selection = ok(await admin.request(context), 200, "Seleção de filial");
ok(await admin.request(context + "?handler=Selecionar", {
    __RequestVerificationToken: admin.token(selection.html, context), empresa: data.company, filial: data.other
}), 302, "Troca de filial");
ok(await admin.request(api + "/" + id), 404, "Ficha isolada por filial");
const scoped = JSON.parse(ok(await admin.request(report), 200, "Relatório de outra filial").html).accidentRates;
assert.deepEqual([scoped.establishments, scoped.hours, scoped.frequency], [0, null, null]);
console.log("Cadastro, edição, histórico, taxas, autorização clínica e isolamento por filial aprovados por HTTP.");
