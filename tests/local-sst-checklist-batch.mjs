import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { readForm, Session } from "./local-http-session.mjs";

const folder = process.env.TONNI_LOCAL_SST_CHECKLIST_FIXTURE;
assert.ok(folder, "Informe a pasta dos cenários fictícios em TONNI_LOCAL_SST_CHECKLIST_FIXTURE.");
const fixture = JSON.parse((await readFile(join(folder, "sst-fixture.json"), "utf8")).replace(/^\uFEFF/, ""));
assert.equal(fixture.slug, "sst");
assert.match(fixture.companyName, /^QA-ROT-[0-9A-F]{8}$/);
const { owner, technician, head, otherBranch, site, operatorId } = fixture.scenario;
assert.match(owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
assert.match(technician.user, /^qa-rot-[0-9a-f]{8}-tecnico$/);
const origin = process.env.TONNI_LOCAL_SST_CHECKLIST_ORIGIN;
const admin = new Session(origin, "sst");
const tech = new Session(origin, "sst");
const list = "/sst/checklists";
const templates = "/sst/api/v1/checklists";
const inspections = "/sst/api/v1/inspecoes";
const batchApi = templates + "/situacao-em-lote";
const marker = "Modelos de lote " + randomUUID().slice(0, 8);
const currentQuestion = "Pergunta original do checklist de teste";
const revisedQuestion = "Pergunta revisada do checklist de teste";

const adminHome = await admin.signIn(owner.user, owner.password);
const techHome = await tech.signIn(technician.user, technician.password);
const options = (session, home, method = "POST") => ({
    method, json: true, headers: { "X-Tonni-CSRF": session.token(home.html, session.base) }
});
const json = options(admin, adminHome);
async function data(reply, status) {
    const result = await reply;
    assert.equal(result.status, status, result.type?.includes("json") ? result.html : "Resposta HTTP inesperada.");
    return JSON.parse(result.html);
}
async function setContext(branch) {
    const route = "/sst/contexto";
    const page = await admin.request(route);
    assert.equal(page.status, 200);
    const response = await admin.request(route + "?handler=Selecionar", {
        __RequestVerificationToken: admin.token(page.html, route), empresa: fixture.company, filial: branch
    });
    assert.equal(response.status, 302);
}
async function directory(archived) {
    const path = list + "?" + new URLSearchParams({ q: marker, arquivados: String(archived) });
    const page = await admin.request(path);
    assert.equal(page.status, 200);
    return { path, form: readForm(page.html, 'id="sst-checklist-batch"'), html: page.html };
}
function submit(snapshot, selection) {
    const fields = new URLSearchParams(snapshot.form.hidden);
    for (const item of selection) fields.append("selecionados", item.id + ":" + item.version);
    return admin.request(snapshot.path + "&handler=SituacaoEmLote", fields);
}

try {
    await setContext(head);
    const input = { name: marker + " A", kind: "Inspeção de campo", questions: currentQuestion,
        evidenceRequired: false, operation: randomUUID() };
    const { id: first } = await data(admin.request(templates, input, json), 201);
    const { id: second } = await data(admin.request(templates, { ...input, name: marker + " B", operation: randomUUID() }, json), 201);
    const inspection = { establishment: site, checklist: first, responsible: operatorId, kind: "Checklist",
        location: "Local fictício " + marker, day: new Date(Date.now() - 86400000).toISOString().slice(0, 10) };
    const { id: inspectionId } = await data(admin.request(inspections, inspection, json), 201);

    const snapshot = await directory(false);
    assert.equal(snapshot.form.hidden.formBranch, head);
    assert.match(snapshot.html, /Selecionar todos os checklists desta página/);
    assert.ok(snapshot.html.includes(first + ":1") && snapshot.html.includes(second + ":1"));
    const beforeEdit = [{ id: first, version: 1 }, { id: second, version: 1 }];
    assert.equal((await submit(snapshot, [])).status, 400);
    assert.equal((await tech.request(batchApi, { active: false, selection: beforeEdit }, options(tech, techHome))).status, 403);
    const techList = await tech.request(snapshot.path);
    assert.equal(techList.status, 200);
    assert.ok(!techList.html.includes('id="sst-checklist-batch"'));

    await setContext(otherBranch);
    assert.equal((await submit(snapshot, beforeEdit)).status, 409);
    const { id: foreign } = await data(admin.request(templates, { ...input, name: marker + " Fora", operation: randomUUID() }, json), 201);
    await setContext(head);
    assert.equal((await admin.request(batchApi, { active: false, selection: [{ id: first, version: 1 }, { id: foreign, version: 1 }] }, json)).status, 404);
    assert.equal((await admin.request(batchApi, { selection: beforeEdit }, json)).status, 400);

    const edit = await admin.request(templates + "/" + first, { ...input, questions: revisedQuestion, version: 1 }, { ...json, method: "PUT" });
    assert.equal(edit.status, 204, edit.html);
    const conflict = await submit(snapshot, beforeEdit);
    assert.equal(conflict.status, 409);
    assert.match(conflict.html, /A lista mudou/);
    const fresh = await directory(false);
    assert.ok(fresh.html.includes(first + ":2") && fresh.html.includes(second + ":1"));
    const archived = await submit(fresh, [{ id: first, version: 2 }, { id: second, version: 1 }]);
    assert.equal(archived.status, 302);
    assert.equal(new URL(archived.location, origin).searchParams.get("q"), marker);
    assert.equal((await admin.request(inspections, inspection, json)).status, 400);

    const editInspection = await admin.request("/sst/inspecoes/" + inspectionId + "/editar");
    assert.equal(editInspection.status, 200);
    assert.ok(editInspection.html.includes(currentQuestion));
    assert.ok(!editInspection.html.includes(revisedQuestion));
    assert.equal((await admin.request(inspections + "/" + inspectionId, {
        ...inspection, version: 1, complete: true, answers: { 1: "Sim" }
    }, { ...json, method: "PUT" })).status, 204);
    const completed = await data(admin.request(inspections + "/" + inspectionId), 200);
    assert.equal(completed.record.checklistRevision, 1);
    assert.equal(completed.answers["1"], "Sim");
    const pdf = await admin.request(inspections + "/" + inspectionId + "/relatorio");
    assert.equal(pdf.type, "application/pdf");
    assert.ok(pdf.html.includes(currentQuestion) && !pdf.html.includes(revisedQuestion));

    const archivedList = await directory(true);
    assert.ok(archivedList.html.includes(first + ":3") && archivedList.html.includes(second + ":2"));
    const restore = await submit(archivedList, [{ id: first, version: 3 }, { id: second, version: 2 }]);
    assert.equal(restore.status, 302);
    assert.equal(new URL(restore.location, origin).searchParams.get("arquivados"), "true");
    assert.deepEqual(await data(admin.request(templates + "/" + first + "/revisoes"), 200), [2, 1]);
    await setContext(otherBranch);
    const outside = await data(admin.request(templates + "/" + foreign), 200);
    assert.equal(outside.template.active, true);
    console.log("SST · lote, recorte, conflito, permissões, restauração e conclusão com a revisão original conferidos. " + marker);
} finally {
    await admin.signOut(await admin.request(admin.base));
    await tech.signOut(await tech.request(tech.base));
}
