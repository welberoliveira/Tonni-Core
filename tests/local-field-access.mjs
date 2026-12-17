import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { Session } from "./local-http-session.mjs";

const path = process.env.TONNI_LOCAL_FIELD_SCENARIOS;
assert.ok(path, "Informe o JSON de cenários fictícios em TONNI_LOCAL_FIELD_SCENARIOS.");
const fixtures = JSON.parse((await readFile(path, "utf8")).replace(/^\uFEFF/, ""));
const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const selected = process.argv.length > 2 ? process.argv.slice(2) : Object.keys(fixtures);
assert.ok(selected.length && selected.every(slug => fixtures[slug] && origins[slug]));

async function verify(slug) {
    const fixture = fixtures[slug];
    assert.match(fixture.owner?.user ?? "", /^qa-rot-[0-9a-f]{8}-responsavel$/);
    assert.match(fixture.technician?.user ?? "", /^qa-rot-[0-9a-f]{8}-tecnico$/);
    const owner = new Session(origins[slug], slug);
    const technician = new Session(origins[slug], slug);
    const root = owner.base;
    const api = root + "/api/v1";
    const order = mode => {
        const record = fixture.orders.find(item => item.mode === mode);
        assert.ok(record?.id && record.stage);
        return record;
    };
    const action = (target, version) => ({ operationId: randomUUID(), stage: target.stage, version,
        values: {}, fieldReport: { status: "Em execução", note: "Acompanhamento fictício da fila de campo." } });

    async function json(session, endpoint, status = 200, fields, options) {
        const response = await session.request(api + endpoint, fields, options);
        assert.equal(response.status, status, endpoint + " · " + (response.status >= 400 ? response.html.slice(0, 230) : ""));
        return response.html ? JSON.parse(response.html) : null;
    }
    async function scope(session, branch) {
        const context = root + "/contexto";
        const page = await session.request(context);
        assert.equal(page.status, 200);
        const changed = await session.request(context + "?handler=Selecionar", {
            __RequestVerificationToken: session.token(page.html, context), empresa: fixture.company, filial: branch
        });
        assert.equal(changed.status, 302);
        assert.equal((await json(session, "/contexto")).current.branchId, branch);
    }
    async function setPermissions(permissions) {
        const endpoint = "/equipe/" + fixture.member;
        const member = await json(owner, endpoint);
        const { csrf } = await json(owner, "/contexto");
        await json(owner, endpoint, 204, {
            role: member.role, permissions, active: true, version: member.version, note: "Revisão fictícia de trabalho de campo"
        }, { method: "PUT", json: true, headers: { "X-Tonni-CSRF": csrf } });
    }
    const readOrder = record => json(owner, "/ordens/" + record.id);
    async function edit(record, changes) {
        const view = await readOrder(record);
        const { csrf } = await json(owner, "/contexto");
        const previous = view.order;
        await json(owner, "/ordens/" + record.id, 204, {
            title: previous.title, clientUnit: fixture.client, assigned: previous.assignedId, due: fixture.due,
            version: previous.version, ...changes
        }, { method: "PUT", json: true, headers: { "X-Tonni-CSRF": csrf } });
    }
    async function sync(target, payload, status) {
        const { csrf } = await json(technician, "/contexto");
        return json(technician, "/campo/" + target.id + "/sincronizar", status, payload, {
            method: "POST", json: true, headers: { "X-Tonni-CSRF": csrf, "X-Tonni-Empresa": fixture.company, "X-Tonni-Filial": fixture.head }
        });
    }
    async function unchanged(target, version, history) {
        const current = await readOrder(target);
        assert.equal(current.order.version, version, "Uma operação recusada alterou a ordem.");
        assert.deepEqual(current.history, history, "Uma operação recusada alterou o histórico.");
    }

    await owner.signIn(fixture.owner.user, fixture.owner.password);
    await technician.signIn(fixture.technician.user, fixture.technician.password);
    await scope(owner, fixture.head);
    await scope(technician, fixture.head);
    const original = (await json(owner, "/equipe/" + fixture.member)).permissions;
    const queue = () => json(technician, "/campo/fila");
    const access = order("acesso");
    const assigned = order("reatribuicao");
    const conflict = order("conflito");
    const sameBranch = order("filial");
    const before = await queue();
    for (const target of [access, assigned, conflict, sameBranch])
        assert.equal(before.orders.find(row => row.id === target.id)?.next.key, target.stage);
    await scope(technician, fixture.other);
    await json(technician, "/campo/fila", 403);
    await scope(technician, fixture.head);

    const denied = await readOrder(access);
    try {
        await setPermissions(original.filter(permission => permission !== "operacao"));
        await json(technician, "/campo/fila", 403);
        await sync(access, action(access, denied.order.version), 403);
        await unchanged(access, denied.order.version, denied.history);
    } finally {
        await setPermissions(original);
    }

    const previous = await readOrder(assigned);
    const stale = action(assigned, previous.order.version);
    try {
        await edit(assigned, { assigned: fixture.ownerId });
        assert.ok((await queue()).orders.every(row => row.id !== assigned.id));
        await sync(assigned, stale, 404);
        await unchanged(assigned, previous.order.version + 1, previous.history);
    } finally {
        await edit(assigned, { assigned: fixture.assignee });
    }

    const competing = await readOrder(conflict);
    const old = action(conflict, competing.order.version);
    await edit(conflict, { title: conflict.title + " revisada" });
    await sync(conflict, old, 409);
    await unchanged(conflict, competing.order.version + 1, competing.history);

    const current = await readOrder(sameBranch);
    const valid = action(sameBranch, current.order.version);
    const registered = await sync(sameBranch, valid, 200);
    assert.equal(registered.repeated, false);
    const repeated = await sync(sameBranch, valid, 200);
    assert.equal(repeated.repeated, true);
    assert.equal(repeated.version, registered.version);
    assert.equal((await readOrder(sameBranch)).history.filter(item => item.operationId === valid.operationId).length, 1);
    console.log(slug + " · bloqueio da sincronização por permissão, reatribuição e versão, com reenvio idempotente.");
}

const results = await Promise.allSettled(selected.map(verify));
const failures = results.flatMap((result, index) => result.status === "rejected" ? [selected[index] + ": " + result.reason.stack] : []);
for (const failure of failures) console.error(failure);
if (failures.length) process.exitCode = 1;
