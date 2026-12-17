import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { Session } from "./local-http-session.mjs";

const path = process.env.TONNI_LOCAL_FIELD_PAGE_SCENARIOS;
assert.ok(path, "Informe o arquivo dos cenários fictícios.");
const fixtures = JSON.parse((await readFile(path, "utf8")).replace(/^\uFEFF/, ""));
const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const segments = process.argv.length > 2 ? process.argv.slice(2) : Object.keys(fixtures);
assert.ok(segments.length && segments.every(slug => fixtures[slug] && origins[slug]));

async function verify(slug) {
    const fixture = fixtures[slug];
    assert.match(fixture.technician.user, /^qa-rot-[0-9a-f]{8}-tecnico$/);
    const session = new Session(origins[slug], slug);
    await session.signIn(fixture.technician.user, fixture.technician.password);
    const scopePath = session.base + "/contexto";
    const queue = session.base + "/api/v1/campo/fila";

    async function selectBranch(id) {
        const page = await session.request(scopePath);
        assert.equal(page.status, 200);
        const response = await session.request(scopePath + "?handler=Selecionar", {
            __RequestVerificationToken: session.token(page.html, scopePath), empresa: fixture.company, filial: id
        });
        assert.equal(response.status, 302);
    }

    async function list(after, expected = 200) {
        const result = await session.request(queue + (after === undefined ? "" : "?depois=" + after));
        assert.equal(result.status, expected, result.html.slice(0, 250));
        return JSON.parse(result.html);
    }

    await selectBranch(fixture.head);
    const invalid = await list(-1, 400);
    assert.match(invalid.title, /posição válida/);
    await list(65536, 400);

    const first = await list();
    assert.equal(first.branchId, fixture.head);
    assert.equal(first.orders.length, 0, "A primeira página contém apenas etapas que o técnico não pode executar.");
    assert.ok(first.proximo > 0, "Uma página sem ordens executáveis deve levar à seguinte.");
    assert.deepEqual(await list(0), first);
    let cursor = first.proximo;
    let count = 1;
    const rows = [];
    while (cursor !== null) {
        const page = await list(cursor);
        assert.equal(page.key, first.key);
        assert.equal(page.companyId, fixture.company);
        assert.equal(page.branchId, fixture.head);
        assert.ok(page.proximo === null || page.proximo > cursor);
        assert.ok(page.orders.length <= 50);
        rows.push(...page.orders);
        cursor = page.proximo;
        assert.ok(++count <= 3, "Os registros aguardando aprovação não devem ocupar páginas.");
    }
    assert.equal(count, 3);
    assert.deepEqual(rows.map(order => order.id), fixture.ordered.map(order => order.id));
    const excluded = new Set(fixture.excluded.concat(fixture.secondary.id));
    assert.ok(rows.every(order => !excluded.has(order.id) && order.next.key === fixture.stage));
    assert.ok(rows.every(order => order.number && order.title));
    assert.equal(new Set(rows.map(order => order.id)).size, 55);

    await selectBranch(fixture.other);
    const other = await list(0);
    assert.equal(other.branchId, fixture.other);
    assert.notEqual(other.key, first.key);
    assert.deepEqual(other.orders.map(order => order.id), [fixture.secondary.id]);
    assert.equal(other.proximo, null);
    console.log(slug + " · 55 ordens em três páginas, sem repetição, com verificação entre filiais.");
}

const results = await Promise.allSettled(segments.map(verify));
for (const [index, result] of results.entries()) {
    if (result.status !== "rejected") continue;
    console.error(segments[index] + " · " + result.reason.stack);
    process.exitCode = 1;
}
