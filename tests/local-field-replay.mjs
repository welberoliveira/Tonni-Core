import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { Session } from "./local-http-session.mjs";

assert.ok(process.env.TONNI_LOCAL_FIELD_REPLAY_SCENARIOS, "Informe o arquivo de cenários fictícios.");
const fixtures = JSON.parse((await readFile(process.env.TONNI_LOCAL_FIELD_REPLAY_SCENARIOS, "utf8")).replace(/^\uFEFF/, ""));
const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const selected = process.argv.length > 2 ? process.argv.slice(2) : Object.keys(fixtures);
assert.ok(selected.length && selected.every(slug => fixtures[slug] && origins[slug]));

async function verify(slug) {
    const fixture = fixtures[slug];
    assert.match(fixture.owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
    assert.match(fixture.technician.user, /^qa-rot-[0-9a-f]{8}-tecnico$/);
    assert.equal(fixture.fields.length, 2);
    const admin = new Session(origins[slug], slug);
    const field = new Session(origins[slug], slug);
    const prefix = admin.base + "/api/v1";
    const accounts = [[admin, fixture.owner], [field, fixture.technician]];
    for (const [session, account] of accounts) {
        await session.signIn(account.user, account.password);
        const path = session.base + "/contexto";
        const page = await session.request(path);
        const changed = await session.request(path + "?handler=Selecionar", {
            __RequestVerificationToken: session.token(page.html, path), empresa: fixture.company, filial: fixture.head
        });
        assert.equal(changed.status, 302);
    }
    const scope = session => session.request(prefix + "/contexto").then(response => {
        assert.equal(response.status, 200);
        const context = JSON.parse(response.html);
        assert.equal(context.current?.branchId, fixture.head);
        return { "X-Tonni-CSRF": context.csrf, "X-Tonni-Empresa": fixture.company, "X-Tonni-Filial": fixture.head };
    });
    const adminHeaders = await scope(admin);
    const fieldHeaders = await scope(field);
    const orderId = mode => {
        const order = fixture.orders.find(item => item.mode === mode);
        assert.ok(order?.id);
        return order.id;
    };
    const contents = ["Relato fictício da visita.\n", "medida,valor\ncorrente,12\n"];
    const files = Object.fromEntries(fixture.fields.map((key, i) => [key, { name: i ? "medicoes.csv" : "relato.txt",
        content: Buffer.from(contents[i]).toString("base64") }]));
    async function json(session, path, expected, data, headers) {
        const reply = await session.request(prefix + path, data, data === undefined ? {} : { json: true, headers });
        assert.equal(reply.status, expected, path + " · " + reply.html.slice(0, 150));
        return reply.html ? JSON.parse(reply.html) : null;
    }
    const readOrder = id => json(admin, "/ordens/" + id, 200);
    const send = (id, payload, expected = 200) => json(field, "/campo/" + id + "/sincronizar", expected, payload, fieldHeaders);
    async function draft(id) {
        const { order, next } = await readOrder(id);
        assert.equal(next?.key, fixture.stage);
        return { operationId: randomUUID(), version: order.version, stage: fixture.stage,
            values: { resultado: "Conferência concluída", observacoes: "Relato fictício de campo" }, files,
            fieldReport: { status: "Concluído", note: "Envio fictício.", checklist: {
                identified: true, evidenceChecked: true, conclusionChecked: true, note: "Equipamento conferido."
            } } };
    }
    const changedFile = payload => ({ ...payload, files: { ...payload.files,
        [fixture.fields[1]]: { ...files[fixture.fields[1]], content: Buffer.from("medida,valor\ncorrente,13\n").toString("base64") } } });
    async function downloads(id, entry) {
        for (const [i,key] of fixture.fields.entries()) {
            const path = prefix + "/ordens/" + id + "/arquivos/" + entry + "/" + key;
            const reply = await field.request(path);
            assert.equal(reply.status, 200);
            assert.equal(reply.html, contents[i]);
            assert.ok(reply.disposition?.includes(files[key].name));
        }
    }
    async function direct() {
        const id = orderId("direct");
        const payload = await draft(id);
        const responses = await Promise.all([send(id, payload), send(id, payload)]);
        assert.equal(responses.filter(item => !item.repeated).length, 1);
        const first = responses.find(item => !item.repeated);
        assert.ok(responses.every(item => item.version === first.version && item.step === first.step));
        const replay = await send(id, { ...payload, values: Object.fromEntries(Object.entries(payload.values).reverse()),
            files: Object.fromEntries(Object.entries(payload.files).reverse()) });
        assert.deepEqual(replay, { ...first, repeated: true }, "O mesmo envio deve recuperar o resultado original.");
        await send(id, changedFile(payload), 409);
        await send(id, { ...payload, values: { ...payload.values, resultado: "Inspeção reagendada" } }, 409);
        const view = await readOrder(id);
        const events = view.history.filter(item => item.stage === fixture.stage);
        assert.equal(events.length, 1);
        assert.equal(events[0].operationId, payload.operationId);
        const evidence = JSON.parse(events[0].evidence);
        assert.ok(!Object.hasOwn(evidence, "files"));
        assert.ok(!Object.hasOwn(evidence, "fieldSubmission"));
        assert.equal(view.order.version, first.version);
        await downloads(id, events[0].id);
    }
    async function approval() {
        const id = orderId("approval");
        const payload = await draft(id);
        const submitted = await send(id, payload);
        assert.equal(submitted.awaitingApproval, true);
        assert.deepEqual(await send(id, payload), { ...submitted, repeated: true });
        await send(id, changedFile(payload), 409);
        const pending = await readOrder(id);
        const [request] = pending.approvals;
        assert.ok(request.pending);
        const evidence = JSON.parse(request.evidence);
        assert.ok(!Object.hasOwn(evidence, "files"));
        assert.ok(!Object.hasOwn(evidence, "fieldSubmission"));
        assert.equal(pending.history.length, 0);
        await downloads(id, request.id);
        const decision = await json(admin, "/ordens/" + id + "/aprovacoes/" + request.id + "/decisao", 200,
            { version: pending.order.version, approve: true, note: "Conferência fictícia" }, adminHeaders);
        const replayed = await send(id, payload);
        assert.equal(replayed.version, decision.version);
        assert.equal(replayed.step, decision.step);
        assert.equal(replayed.repeated, true);
        assert.equal(replayed.awaitingApproval, false);
        await send(id, changedFile(payload), 409);
        const applied = await readOrder(id);
        assert.equal(applied.history.length, 1);
        assert.equal(applied.approvals.length, 1);
        assert.equal(applied.approvals[0].approved, true);
        await downloads(id, applied.history[0].id);
        assert.equal((await field.request(prefix + "/ordens/" + id + "/arquivos/" + request.id + "/" + fixture.fields[0])).status, 404);
    }
    async function rejection() {
        const id = orderId("reject");
        const payload = await draft(id);
        await send(id, payload);
        const pending = await readOrder(id);
        const [request] = pending.approvals;
        await json(admin, "/ordens/" + id + "/aprovacoes/" + request.id + "/decisao", 200,
            { version: pending.order.version, approve: false, note: "Confira novamente o relato fictício" }, adminHeaders);
        const confirmation = await send(id, payload, 409);
        assert.match(confirmation.title, /devolvida/i);
        const rejected = await readOrder(id);
        assert.equal(rejected.history.length, 0);
        assert.equal(rejected.approvals[0].approved, false);
        const revised = await send(id, { ...changedFile(payload), version: rejected.order.version, operationId: randomUUID() });
        assert.equal(revised.awaitingApproval, true);
        const updated = await readOrder(id);
        assert.equal(updated.history.length, 0);
        assert.equal(updated.approvals.filter(item => item.pending).length, 1);
    }

    await direct();
    await approval();
    await rejection();
    console.log(slug + " · reenvio e concorrência com dois anexos, recusa de alterações e recuperação da decisão.");
}

const results = await Promise.allSettled(selected.map(verify));
const failures = results.flatMap((result, index) => result.status === "rejected" ? [selected[index] + ": " + result.reason.stack] : []);
for (const failure of failures) console.error(failure);
if (failures.length) process.exitCode = 1;
