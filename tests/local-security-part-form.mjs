import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { readForm, Session } from "./local-http-session.mjs";

const fixturePath = process.env.TONNI_LOCAL_SECURITY_PART_FIXTURE;
assert.ok(fixturePath, "Informe o cenário fictício em TONNI_LOCAL_SECURITY_PART_FIXTURE.");
const fixture = JSON.parse((await readFile(fixturePath, "utf8")).replace(/^\uFEFF/, ""));
assert.equal(fixture.slug, "seguranca");
assert.match(fixture.companyName, /^QA-ROT-[0-9A-F]{8}$/);
const { owner, head, otherBranch } = fixture.scenario;
assert.match(owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
assert.notEqual(head, otherBranch);

const session = new Session(process.env.TONNI_LOCAL_SECURITY_ORIGIN, "seguranca");
const parts = session.base + "/pecas";
const api = session.base + "/api/v1/pecas";
const context = session.base + "/contexto";
const mark = "PEC-" + randomUUID().slice(0, 8);
const input = { "Input.Name": mark, "Input.Location": "Depósito fictício" };
await session.signIn(owner.user, owner.password);

async function selectBranch(branch) {
    const page = await session.request(context);
    assert.equal(page.status, 200);
    const result = await session.request(context + "?handler=Selecionar", {
        __RequestVerificationToken: session.token(page.html, context), empresa: fixture.company, filial: branch
    });
    assert.equal(result.status, 302);
    const state = JSON.parse((await session.request(session.base + "/api/v1/contexto")).html);
    assert.equal(state.current.branchId, branch);
}

async function open(path) {
    const page = await session.request(path);
    assert.equal(page.status, 200);
    const form = readForm(page.html);
    assert.equal(form.hidden.formCompany, fixture.company);
    assert.equal(form.hidden.formBranch, head);
    return form;
}

async function search() {
    const response = await session.request(api + "?q=" + encodeURIComponent(mark));
    assert.equal(response.status, 200);
    return JSON.parse(response.html);
}

try {
    await selectBranch(head);
    const createPath = parts + "/novo";
    const create = await open(createPath);
    const saved = await session.request(createPath, { ...create.hidden, ...input });
    assert.equal(saved.status, 302);
    const id = new URL(saved.location, session.origin).searchParams.get("id");
    assert.match(id ?? "", /^[0-9a-f-]{36}$/);
    const editPath = parts + "/" + id + "/editar";
    const edit = await open(editPath);
    for (const name of ["Input.Name", "Input.Location", "Input.SystemId", "Input.Supplier"]) {
        assert.ok(create.names.includes(name) && edit.names.includes(name), name);
    }

    await selectBranch(otherBranch);
    for (const [path, form] of [[createPath, create], [editPath, edit]]) {
        const result = await session.request(path, { ...form.hidden, ...input, "Input.Name": mark + " recusado" });
        assert.equal(result.status, 409, path);
        assert.match(result.html, /empresa ou a filial mudou/i);
    }
    assert.deepEqual(await search(), []);

    await selectBranch(head);
    const current = await search();
    assert.equal(current.length, 1);
    assert.equal(current[0].part.name, mark);
    const refreshed = await open(editPath);
    const edited = await session.request(editPath, { ...refreshed.hidden, ...input, "Input.Name": mark + " revisado" });
    assert.equal(edited.status, 302);
    const rows = await search();
    assert.equal(rows.length, 1);
    assert.equal(rows[0].part.id, id);
    assert.equal(rows[0].part.name, mark + " revisado");
    assert.equal(rows[0].part.version, current[0].part.version + 1);
    console.log("Peças · criação e edição na matriz, recusa após troca de filial e ausência de gravação indevida.");
} finally {
    await session.signOut(await session.request(session.base));
}
