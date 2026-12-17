import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { Session, readForm as form } from "./local-http-session.mjs";

const scenarioFile = process.env.TONNI_LOCAL_FORM_SCENARIOS;
assert.ok(scenarioFile, "Informe os dois contextos fictícios por segmento em TONNI_LOCAL_FORM_SCENARIOS.");
const scenarios = JSON.parse((await readFile(scenarioFile, "utf8")).replace(/^\uFEFF/, ""));
const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const products = process.argv.slice(2);
const guid = /[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}/i;
const resources = ["clientes", "filiais", "contatos", "enderecos"];

function savedId(reply, origin, resource) {
    assert.equal(reply.status, 302, resource + " · " + (reply.html.match(/role="alert"[^>]*>([\s\S]*?)<\//)?.[1] ?? ""));
    assert.ok(reply.location, resource + " não voltou à ficha.");
    const url = new URL(reply.location, origin);
    const id = url.searchParams.get("id") ?? url.pathname.match(guid)?.[0];
    assert.match(id ?? "", guid);
    return id;
}

async function verify(product) {
    const scenario = scenarios[product];
    assert.match(scenario?.owner?.user ?? "", /^qa-rot-[0-9a-f]{8}-responsavel$/);
    const session = new Session(origins[product], product);
    const root = session.base;
    const api = root + "/api/v1";
    const stamp = "CTX-" + randomUUID().slice(0, 8);
    await session.signIn(scenario.owner.user, scenario.owner.password);

    async function choose(company, branch) {
        const path = root + "/contexto";
        const page = await session.request(path);
        assert.equal(page.status, 200);
        const reply = await session.request(path + "?handler=Selecionar", {
            __RequestVerificationToken: session.token(page.html, path), empresa: company, filial: branch
        });
        assert.equal(reply.status, 302);
        const current = JSON.parse((await session.request(api + "/contexto")).html).current;
        assert.equal(current.companyId, company);
        assert.equal(current.branchId, branch);
    }
    const home = () => choose(scenario.company, scenario.head);
    async function open(path, company = scenario.company, branch = scenario.head) {
        const page = await session.request(path);
        assert.equal(page.status, 200, path);
        const snapshot = form(page.html);
        assert.match(snapshot.markup, /Cancelar/);
        assert.equal(snapshot.hidden.formCompany, company);
        assert.equal(snapshot.hidden.formBranch, branch);
        assert.ok(snapshot.markup.includes('class="form-grid"'), path);
        return snapshot;
    }
    async function save(path, snapshot, values, review = false) {
        const fields = { ...snapshot.hidden, ...values };
        if (!review) return savedId(await session.request(path, fields), session.origin, path);
        const page = await session.request(path, { ...fields, climateAction: "revisar" });
        assert.equal(page.status, 200, path + " · " + (page.html.match(/role="alert"[^>]*>([\s\S]*?)<\//)?.[1] ?? ""));
        const confirmation = form(page.html).hidden;
        assert.ok(confirmation.ClimateConfirmation, "Prévia sem confirmação do cadastro de Climatização.");
        return savedId(await session.request(path, { ...fields, ...confirmation, climateAction: "salvar" }), session.origin, path);
    }
    async function consult(resource, id) {
        const page = await session.request(api + "/" + resource + (resource === "filiais" ? "" : "/" + id));
        assert.equal(page.status, 200);
        const result = JSON.parse(page.html);
        return resource === "filiais" ? result.find(row => row.id === id) : result.entry ?? result;
    }

    await home();
    const name = {
        clientes: ["name", ["name", "document", "address", "contact", "email"]],
        filiais: ["name", ["name", "city"]],
        contatos: ["Input.Name", ["Input.ClientId", "Input.Name", "Input.JobTitle", "Input.Email", "Input.Phone", "Input.PreferredChannel"]],
        enderecos: ["Input.Name", ["Input.ClientId", "Input.Name", "Input.PostalCode", "Input.Street", "Input.Number", "Input.District", "Input.City", "Input.State"]]
    };
    const records = new Map();
    for (const resource of resources) {
        const [nameField, orderedFields] = name[resource];
        const createdName = stamp + " " + resource;
        const client = records.get("clientes")?.id;
        const values = {
            clientes: { name: createdName, address: "Rua ficticia, 14", contact: "Pessoa ficticia", email: "contexto@example.invalid",
                ...(product === "climatizacao" ? { "climateProfile.PersonType": "juridica" } : {}) },
            filiais: { name: createdName, city: "Belo Horizonte" },
            contatos: { "Input.ClientId": client, "Input.Name": createdName, "Input.Email": "contato@example.invalid" },
            enderecos: { "Input.ClientId": client, "Input.Name": createdName, "Input.Street": "Rua ficticia", "Input.Number": "14",
                "Input.District": "Centro", "Input.City": "Contagem", "Input.State": "MG" }
        }[resource];
        const newPath = root + "/" + resource + "/novo";
        const first = await open(newPath);
        assert.deepEqual(first.names.filter(field => orderedFields.includes(field)), orderedFields, newPath);
        const invalidCreate = await session.request(newPath, { ...first.hidden, ...values, [nameField]: "" });
        assert.equal(invalidCreate.status, 400, newPath + " valida nome obrigatório.");
        assert.match(form(invalidCreate.html).markup, /role="alert"/);
        const id = await save(newPath, first, values, product === "climatizacao" && resource === "clientes");
        assert.equal((await consult(resource, id))?.name, createdName);
        const editPath = root + "/" + resource + "/" + id + "/editar";
        const edit = await open(editPath);
        assert.deepEqual(edit.names.filter(field => orderedFields.includes(field)), orderedFields, editPath);
        const invalidEdit = await session.request(editPath, { ...edit.hidden, ...values, [nameField]: "" });
        assert.equal(invalidEdit.status, 400, editPath + " valida nome obrigatório.");
        assert.match(form(invalidEdit.html).markup, /role="alert"/);
        const revisedName = createdName + " revisado";
        assert.equal(await save(editPath, edit, { ...values, [nameField]: revisedName }), id);
        const revised = await consult(resource, id);
        assert.equal(revised?.name, revisedName);
        if (resource === "contatos" || resource === "enderecos") assert.equal(revised.clientUnitId, client);
        records.set(resource, { id, newPath, editPath, values, nameField, revisedName, version: revised.version,
            create: await open(newPath), edit: await open(editPath) });
    }

    for (const [company, branch] of [[scenario.company, scenario.other], [scenario.otherCompany, scenario.otherHead]]) {
        await choose(company, branch);
        for (const [resource, row] of records) {
            const label = stamp + " recusado " + resource;
            const values = { ...row.values, [row.nameField]: label };
            for (const [path, snapshot] of [[row.newPath, row.create], [row.editPath, row.edit]]) {
                const reply = await session.request(path, { ...snapshot.hidden, ...values });
                assert.equal(reply.status, 409, product + " · " + path);
                assert.match(reply.html, /empresa ou a filial mudou/i, path);
            }
            const collection = await session.request(api + "/" + resource + "?q=" + encodeURIComponent(stamp));
            assert.equal(collection.status, 200);
            if (resource === "filiais") assert.ok(JSON.parse(collection.html).every(unit => unit.name !== label));
            else assert.deepEqual(JSON.parse(collection.html), [], "Registros de outra filial ou gravação indevida em " + resource);
        }
    }

    await home();
    for (const [resource, row] of records) {
        const current = await consult(resource, row.id);
        assert.equal(current?.name, row.revisedName, resource);
        assert.equal(current?.version, row.version, resource);
        const reply = await session.request(row.newPath, { ...row.create.hidden, ...row.values, formCompany: "", formBranch: "" });
        assert.equal(reply.status, 409, resource + " exige o contexto que abriu o formulário.");
    }
    console.log(product + " · criação, edição e isolamento após troca de filial e de empresa em quatro cadastros.");
}

const selected = products.length ? products : Object.keys(scenarios);
assert.ok(selected.length && selected.every(product => scenarios[product] && origins[product]));
const results = await Promise.allSettled(selected.map(verify));
const failures = results.flatMap((result, i) => result.status === "rejected" ? [selected[i] + ": " + result.reason.stack] : []);
if (failures.length) {
    for (const failure of failures) console.error(failure);
    process.exitCode = 1;
}
