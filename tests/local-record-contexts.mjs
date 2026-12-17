import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { readForm, Session } from "./local-http-session.mjs";

const fixtureDirectory = process.env.TONNI_LOCAL_RECORD_CONTEXT_FIXTURES;
assert.ok(fixtureDirectory, "Informe a pasta dos cenários fictícios em TONNI_LOCAL_RECORD_CONTEXT_FIXTURES.");
const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const guid = /[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}/i;
const due = new Date(Date.now() + 3 * 86400000).toISOString().slice(0, 10);

function cases(fixture) {
    const stamp = "CTX-" + randomUUID().slice(0, 8);
    const { clientUnit } = fixture.scenario;
    switch (fixture.slug) {
        case "extintores":
            return [{ path: "/cadastros", name: "detail", values: {
                code: stamp, detail: stamp, AssetClient: clientUnit, Agent: "Pó ABC", Capacity: "6 kg"
            } }];
        case "locacao":
            return [{ path: "/cadastros", name: "name", values: {
                code: stamp, name: stamp, AssetCategory: "Categoria fictícia", Quantity: "1"
            } }];
        case "agua-e-gas":
            return [
                { path: "/cadastros", name: "name", values: {
                    code: stamp, name: stamp, ProductCategory: "Água", Packaging: "Galão retornável",
                    balance: "0", price: "18,00"
                } },
                { path: "/vasilhames/tipos", name: "Input.Name", values: { "Input.Name": stamp } }
            ];
        case "sst":
            return [{ path: "/empregadores", name: "Input.Name", values: {
                "Input.Parent": clientUnit, "Input.Name": stamp, "Input.Responsible": "Responsável fictício"
            } }];
        case "climatizacao":
            return [
                { path: "/financeiro/centros-custo", name: "Name", values: { Name: stamp } },
                { path: "/financeiro/fornecedores", name: "Name", values: { Name: stamp } },
                { path: "/financeiro/categorias", entry: "/nova", name: "Name", values: { Name: stamp, Kind: "Despesa" } },
                { path: "/financeiro/contas", entry: "/nova", name: "Name", values: { Name: stamp, Kind: "Caixa físico" } },
                { path: "/recebimentos", name: "Input.Description", values: {
                    "Input.ClientId": clientUnit, "Input.Kind": "Despesa", "Input.Description": stamp, "Input.DueOn": due,
                    "Input.Amount": "21,50", "Input.Installments": "1"
                } }
            ];
        case "seguranca":
            return [{ path: "/servicos", name: "Input.Name", values: { "Input.Name": stamp } }];
        case "dedetizacao":
            return [{ path: "/veiculos", name: "Input.Identification", values: {
                "Input.Identification": stamp, "Input.Kind": "Veículo",
                "Input.Responsible": fixture.accounts[1], "Input.Available": "true"
            } }];
        case "energia-solar":
            return [{ path: "/unidades", name: "Input.Name", values: {
                "Input.Client": clientUnit, "Input.Code": stamp, "Input.Name": stamp, "Input.Distributor": "Distribuidora fictícia",
                "Input.Site": "Rua fictícia, 31", "Input.City": "Belo Horizonte", "Input.State": "MG"
            } }];
        default:
            throw new Error(`Segmento fora do teste: ${fixture.slug}`);
    }
}

const selected = process.argv.slice(2);
const products = selected.length ? selected : Object.keys(origins);
assert.ok(products.length && products.every(product => origins[product]));
for (const slug of products) {
    const file = join(fixtureDirectory, slug + "-fixture.json");
    const fixture = JSON.parse((await readFile(file, "utf8")).replace(/^\uFEFF/, ""));
    assert.equal(fixture.slug, slug);
    assert.match(fixture.companyName, /^QA-ROT-[0-9A-F]{8}$/);
    const { owner, head, otherBranch } = fixture.scenario;
    assert.match(owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
    assert.notEqual(head, otherBranch);

    const session = new Session(origins[slug], slug);
    const context = session.base + "/contexto";
    await session.signIn(owner.user, owner.password);
    try {
        const resources = cases(fixture);
        for (const resource of resources) await verify(session, fixture, context, resource);
        console.log(`${slug} · ${resources.length} formulário(s) verificado(s) nos dois modos, após troca de filial e com edição concorrente.`);
    } finally {
        await session.signOut(await session.request(session.base));
    }
}

async function choose(session, fixture, route, branch) {
    const page = await session.request(route);
    assert.equal(page.status, 200);
    const response = await session.request(route + "?handler=Selecionar", {
        __RequestVerificationToken: session.token(page.html, route), empresa: fixture.company, filial: branch
    });
    assert.equal(response.status, 302);
    const state = JSON.parse((await session.request(session.base + "/api/v1/contexto")).html);
    assert.equal(state.current.branchId, branch);
}

async function verify(session, fixture, context, { path, entry = "/novo", name, values }) {
    const route = session.base + path;
    const { head, otherBranch } = fixture.scenario;
    const begin = route + entry;
    const original = values[name];
    const revised = original + " revisado";
    const misplaced = original + " recusado";

    async function open(formPath) {
        const page = await session.request(formPath);
        assert.equal(page.status, 200, formPath);
        const form = readForm(page.html);
        assert.equal(form.hidden.formCompany, fixture.company, formPath);
        assert.equal(form.hidden.formBranch, head, formPath);
        assert.match(form.markup, /class="form-grid"/);
        assert.match(form.markup, /Salvar/);
        assert.match(form.markup, /Cancelar/);
        return form;
    }

    function recordId(response, source) {
        assert.equal(response.status, 302, source + " · " + (response.html.match(/role="alert"[^>]*>([^<]+)/)?.[1] ?? ""));
        const location = new URL(response.location, session.origin);
        assert.equal(location.origin, session.origin);
        const id = location.searchParams.get("id") ?? location.pathname.match(guid)?.[0];
        assert.match(id ?? "", guid, source);
        return id;
    }

    await choose(session, fixture, context, head);
    const create = await open(begin);
    const invalid = await session.request(begin, { ...create.hidden, ...values, [name]: "" });
    assert.equal(invalid.status, 400, begin);
    const id = recordId(await session.request(begin, { ...create.hidden, ...values }), begin);
    const editPath = route + "/" + id + "/editar";
    const edit = await open(editPath);
    const newCommon = create.names.filter(field => field && edit.names.includes(field));
    const editCommon = edit.names.filter(field => field && create.names.includes(field));
    assert.deepEqual(newCommon, editCommon, route);
    const invalidEdit = await session.request(editPath, { ...edit.hidden, ...values, [name]: "" });
    assert.equal(invalidEdit.status, 400, editPath);

    const staleCreate = await open(begin);
    await choose(session, fixture, context, otherBranch);
    for (const [target, staleForm] of [[begin, staleCreate], [editPath, edit]]) {
        const denied = await session.request(target, { ...staleForm.hidden, ...values, [name]: misplaced });
        assert.equal(denied.status, 409, target);
        assert.match(denied.html, /empresa ou a filial mudou/i);
    }
    const destination = await session.request(route);
    assert.equal(destination.status, 200, route);
    assert.ok(!destination.html.includes(misplaced), "Gravação indevida na filial de destino.");

    await choose(session, fixture, context, head);
    const intact = await open(editPath);
    assert.ok(intact.markup.includes(original));
    const saved = await session.request(editPath, { ...intact.hidden, ...values, [name]: revised });
    assert.equal(recordId(saved, editPath), id, editPath);
    const concurrent = await session.request(editPath, { ...intact.hidden, ...values, [name]: original + " concorrente" });
    assert.equal(concurrent.status, 409, "Uma edição com versão anterior alterou o registro em " + editPath);
    assert.ok((await open(editPath)).markup.includes(revised), "A revisão não persistiu no mesmo registro.");
}
