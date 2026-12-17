import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { readForm, Session } from "./local-http-session.mjs";

const fixtureDirectory = process.env.TONNI_LOCAL_ORDER_CLIENT_FIXTURES;
assert.ok(fixtureDirectory, "Informe a pasta dos cenários fictícios em TONNI_LOCAL_ORDER_CLIENT_FIXTURES.");
const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const supported = ["climatizacao", "seguranca"];
const selectedProducts = process.argv.slice(2);
const products = selectedProducts.length ? selectedProducts : supported;
assert.ok(products.every(slug => supported.includes(slug) && origins[slug]));

for (const slug of products) {
    const scenarioFile = join(fixtureDirectory, slug + "-fixture.json");
    const fixture = JSON.parse((await readFile(scenarioFile, "utf8")).replace(/^\uFEFF/, ""));
    assert.equal(fixture.slug, slug);
    assert.match(fixture.companyName, /^QA-ROT-[0-9A-F]{8}$/);
    const { owner, head, otherBranch, client, clientUnit, branchClient, branchClientUnit } = fixture.scenario;
    assert.match(owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
    const session = new Session(origins[slug], slug);
    const order = session.base + "/ordens/novo";
    const scope = session.base + "/contexto";
    const picker = session.base + "/api/v1/ordens/clientes/pesquisar";

    async function choose(branch) {
        const context = await session.request(scope);
        assert.equal(context.status, 200);
        const result = await session.request(scope + "?handler=Selecionar", {
            __RequestVerificationToken: session.token(context.html, scope), empresa: fixture.company, filial: branch
        });
        assert.equal(result.status, 302);
    }

    async function open() {
        const page = await session.request(order);
        assert.equal(page.status, 200);
        assert.ok(page.html.includes('data-order-client-picker="' + picker + '"'));
        return readForm(page.html, 'name="title"');
    }

    const json = form => ({ json: true, headers: { "X-Tonni-CSRF": form.hidden.__RequestVerificationToken } });
    const origin = form => ({ formCompany: form.hidden.formCompany, formBranch: form.hidden.formBranch });
    const search = (form, filters) => session.request(picker, { ...origin(form), ...filters }, json(form));
    async function rows(result) {
        const reply = await result;
        assert.equal(reply.status, 200, reply.html);
        return JSON.parse(reply.html);
    }

    await session.signIn(owner.user, owner.password);
    try {
        await choose(head);
        const opened = await open();
        assert.deepEqual(origin(opened), { formCompany: fixture.company, formBranch: head });
        const first = await rows(search(opened, { page: 1 }));
        assert.equal(first.rows.length, 25);
        assert.equal(first.hasNext, true);
        assert.ok(first.rows.every(row => row.localId !== clientUnit && row.localId !== branchClientUnit));
        const second = await rows(search(opened, { page: 2 }));
        assert.deepEqual(second.rows.map(row => row.localId), [clientUnit]);
        assert.equal(second.hasNext, false);
        assert.deepEqual((await rows(search(opened, { q: client }))).rows.map(row => row.localId), [clientUnit]);

        await choose(otherBranch);
        for (const page of [1, 2]) {
            const stale = await search(opened, { page });
            assert.equal(stale.status, 409, slug + " busca iniciada numa filial e enviada em outra");
            const problem = JSON.parse(stale.html);
            assert.match(problem.title, /empresa ou a filial mudou/i);
            assert.equal(problem.rows, undefined);
        }
        const fresh = await open();
        assert.deepEqual(origin(fresh), { formCompany: fixture.company, formBranch: otherBranch });
        assert.deepEqual((await rows(search(fresh, { q: branchClient }))).rows.map(row => row.localId), [branchClientUnit]);
        const partial = await search(fresh, { formCompany: null });
        assert.equal(partial.status, 409);
        const legacy = await rows(session.request(picker, { q: client }, json(fresh)));
        assert.deepEqual(legacy.rows, []);

        await choose(head);
        const title = "Ordem de teste " + randomUUID().slice(0, 8);
        const due = new Date(Date.now() + 3 * 86400000).toISOString().slice(0, 10);
        const values = slug === "climatizacao"
            ? { "Opening.Performed": "false", "Opening.Category": "Corretiva", "Opening.Priority": "Normal",
                "Opening.Problem": "Ocorrência fictícia para seleção de cliente." }
            : { SecurityKind: "Corretiva", SecurityInitialStatus: "pendente" };
        if (slug === "climatizacao") {
            const place = await session.request(session.base + "/api/v1/ativos/locais", {
                parentId: clientUnit, name: "Local fictício " + title, address: "Rua fictícia, 1"
            }, json(opened));
            assert.equal(place.status, 201, place.html);
            values["Opening.Place"] = JSON.parse(place.html).id;
        }
        const fields = { ...opened.hidden, ...values, title, client: clientUnit };
        const invalid = await session.request(order, { ...fields, due: "inválido" });
        assert.equal(invalid.status, 400);
        const retry = readForm(invalid.html, 'name="title"');
        const selected = retry.markup.match(new RegExp('<option\\b[^>]*value="' + clientUnit + '"[^>]*>'));
        assert.ok(selected);
        assert.match(selected[0], /\bselected\b/);
        assert.ok(retry.markup.includes('value="' + title + '"'));
        const saved = await session.request(order, { ...fields, ...retry.hidden, due });
        assert.equal(saved.status, 302, saved.html.match(/role="alert"[^>]*>\s*([^<]+)/)?.[1] ?? saved.html.slice(0, 300));
        const detail = await session.request(saved.location);
        assert.equal(detail.status, 200);
        assert.ok(detail.html.includes(title));
        const id = saved.location.match(/\/[0-9a-f-]{36}(?=\?|$)/i)?.[0];
        assert.ok(id, saved.location);
        const stored = await rows(session.request(session.base + "/api/v1/ordens" + id));
        assert.equal(stored.order.clientUnitId, clientUnit);
        assert.equal(stored.client, client);
        console.log(slug + " · paginação, troca de filial, preservação após erro e vínculo da ordem verificados.");
    } finally {
        await session.signOut(await session.request(session.base));
    }
}
