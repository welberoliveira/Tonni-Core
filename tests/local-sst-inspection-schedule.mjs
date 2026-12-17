import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { Session } from "./local-http-session.mjs";

const folder = process.env.TONNI_LOCAL_SST_INSPECTION_FIXTURE;
assert.ok(folder, "Informe a pasta temporária do cenário em TONNI_LOCAL_SST_INSPECTION_FIXTURE.");
const fixture = JSON.parse((await readFile(join(folder, "sst-fixture.json"), "utf8")).replace(/^\uFEFF/, ""));
assert.equal(fixture.slug, "sst");
assert.match(fixture.companyName, /^QA-ROT-[0-9A-F]{8}$/);
const { owner, technician, head, otherBranch, site, group, sector, operatorId, technicianId, today } = fixture.scenario;
assert.match(owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
assert.match(technician.user, /^qa-rot-[0-9a-f]{8}-tecnico$/);
const origin = process.env.TONNI_LOCAL_SST_INSPECTION_ORIGIN;
const admin = new Session(origin, "sst");
const tech = new Session(origin, "sst");
const api = "/sst/api/v1/inspecoes";
const path = "/sst/inspecoes";
const marker = "Teste programadas " + randomUUID().slice(0, 8);
const day = new Date(today + "T00:00:00Z");
const tomorrow = new Date(day.valueOf() + 86400000).toISOString().slice(0, 10);
const soon = new Date(day.valueOf() + 2 * 86400000).toISOString().slice(0, 10);

const home = await admin.signIn(owner.user, owner.password);
await tech.signIn(technician.user, technician.password);
const json = { json: true, headers: { "X-Tonni-CSRF": admin.token(home.html, admin.base) } };

const withQuery = (route, fields) => route + "?" + new URLSearchParams(fields);
async function data(result, expected = 200) {
    const response = await result;
    assert.equal(response.status, expected, response.type?.includes("json") ? response.html : "Resposta HTTP inesperada.");
    return JSON.parse(response.html);
}
async function context(branch) {
    const contextPath = "/sst/contexto";
    const page = await admin.request(contextPath);
    assert.equal(page.status, 200);
    const changed = await admin.request(contextPath + "?handler=Selecionar", {
        __RequestVerificationToken: admin.token(page.html, contextPath), empresa: fixture.company, filial: branch
    });
    assert.equal(changed.status, 302);
}
function link(html, nativePath, fields) {
    const candidate = [...html.matchAll(/href="([^"]+)"/g)].map(match => new URL(match[1].replaceAll("&amp;", "&"), origin))
        .find(url => url.origin === origin && url.pathname === nativePath
            && Object.entries(fields).every(([key, value]) => url.searchParams.get(key) === value));
    assert.ok(candidate, "Atalho não preservou os filtros para " + nativePath);
    return candidate.pathname + candidate.search;
}

try {
    await context(head);
    const period = { pai: site, de: today, ate: tomorrow };
    const panel = withQuery(api + "/painel", period);
    const baseline = (await data(admin.request(panel))).find(row => row.kind === "Visual");

    const draft = { establishment: site, group, kind: "Visual", responsible: operatorId, day: tomorrow };
    const create = (label, values = {}) => data(admin.request(api, { ...draft, location: marker + " " + label, ...values }, json), 201);
    const { id: first } = await create("futura matriz");
    const { id: assigned } = await create("futura atribuida", { responsible: technicianId });
    const { id: current } = await create("hoje", { day: today });
    const { id: noDate } = await create("sem data", { day: null });
    const { id: outside } = await create("fora do periodo", { day: soon });
    const { id: archived } = await create("arquivada");
    assert.equal((await admin.request(api + "/" + archived + "/situacao", { active: false, version: 1 }, json)).status, 204);

    const template = await data(admin.request("/sst/api/v1/checklists", {
        name: marker, kind: "Inspeção de campo", questions: "Pergunta de teste", evidenceRequired: false
    }, json), 201);
    const { id: otherType } = await create("outro tipo", { kind: "Checklist", checklist: template.id });

    const listFilters = { ...period, tipo: "Visual", situacao: "programadas" };
    const listQuery = withQuery(api, { ...listFilters, q: marker });
    const rows = await data(admin.request(listQuery));
    assert.deepEqual(rows.map(row => row.record.id).sort(), [first, assigned].sort());
    assert.ok(rows.every(row => row.situation === "Programada"));
    assert.equal((await data(admin.request(api + "/" + current))).situation, "Em andamento");
    assert.equal((await data(admin.request(api + "/" + noDate))).situation, "Em andamento");
    assert.equal((await data(admin.request(api + "/" + outside))).situation, "Programada");
    assert.equal((await data(admin.request(api + "/" + archived))).situation, "Arquivada");
    assert.equal((await data(admin.request(api + "/" + otherType))).situation, "Programada");
    assert.equal((await data(tech.request(listQuery)))[0].record.id, assigned);
    assert.equal((await tech.request(panel)).status, 403);

    const counts = (await data(admin.request(panel))).find(row => row.kind === "Visual");
    assert.equal(counts.scheduled, baseline.scheduled + 2);
    assert.equal(counts.open, baseline.open + 3);
    const dashboard = await admin.request(withQuery(path + "/painel", period));
    assert.equal(dashboard.status, 200);
    const listed = await admin.request(link(dashboard.html, path, listFilters));
    assert.equal(listed.status, 200);
    assert.ok(listed.html.includes(marker + " futura matriz"));
    const reportPath = link(listed.html, path + "/relatorio", listFilters);
    const reportFields = { ...listFilters, setor: sector, acoes: "false" };
    const report = await admin.request(reportPath + "&" + new URLSearchParams({ setor: sector, acao: "consultar", acoes: "false" }));
    assert.equal(report.status, 200);
    assert.ok(report.html.includes(marker + " futura matriz") && report.html.includes(marker + " futura atribuida"));
    assert.ok(!report.html.includes(marker + " hoje") && !report.html.includes(marker + " outro tipo"));
    link(report.html, path, listFilters);
    const pdf = await admin.request(withQuery(api + "/relatorio", { ...reportFields, formato: "pdf" }));
    assert.equal(pdf.status, 200);
    assert.equal(pdf.type, "application/pdf");
    assert.ok(pdf.html.includes(marker + " futura matriz") && !pdf.html.includes(marker + " outro tipo"));

    const attempted = await admin.request(api + "/" + first, {
        ...draft, location: marker + " futura matriz", version: 1, complete: true
    }, { ...json, method: "PUT" });
    assert.equal(attempted.status, 400);
    const rescheduled = await admin.request(api + "/" + first, {
        ...draft, day: today, location: marker + " futura matriz", version: 1
    }, { ...json, method: "PUT" });
    assert.equal(rescheduled.status, 204);
    assert.deepEqual((await data(admin.request(listQuery))).map(row => row.record.id), [assigned]);
    await context(otherBranch);
    assert.equal((await admin.request(api + "/" + assigned)).status, 404);
    console.log("SST · lista, painel, relatório, PDF e retorno conservam o recorte. " + marker);
} finally {
    await admin.signOut(await admin.request(admin.base));
    await tech.signOut(await tech.request(tech.base));
}
