import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { Session, readForm } from "./local-http-session.mjs";

const scenarioFile = process.env.TONNI_LOCAL_REVOCATION_SCENARIOS;
assert.ok(scenarioFile, "Informe as contas e os registros fictícios em TONNI_LOCAL_REVOCATION_SCENARIOS.");
const cases = JSON.parse((await readFile(scenarioFile, "utf8")).replace(/^\uFEFF/, ""));
const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const products = process.argv.slice(2);
const pattern = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

async function verify(slug) {
    const s = cases[slug];
    assert.match(s.owner.user, /^qa-rot-[0-9a-f]{8}-responsavel$/);
    assert.match(s.editor.user, /^qa-rot-[0-9a-f]{8}-editor$/);
    const owner = new Session(origins[slug], slug);
    const editor = new Session(origins[slug], slug);
    const root = owner.base;
    const api = root + "/api/v1";
    const marker = "REV-" + randomUUID().slice(0, 8);
    const order = root + "/ordens/novo?q=" + marker + "&p=2";
    const grant = root + "/permissoes/" + s.member + "/editar";
    const decode = value => value?.replaceAll("&amp;", "&");
    const link = (html, label) => decode([...html.matchAll(/<a\b[^>]*href="([^"]+)"[^>]*>([\s\S]*?)<\/a>/gi)]
        .find(([, , text]) => text.trim() === label)?.[1]);
    const action = (html, handler) => decode([...html.matchAll(/formaction="([^"]+)"/g)]
        .find(([, href]) => href.includes("handler=" + handler))?.[1]);

    async function request(session, path, status, fields) {
        const reply = await session.request(path, fields);
        const issue = reply.html.match(/role="alert"[^>]*>([^<]+)/i)?.[1] ?? reply.html.match(/<h1>([^<]+)/i)?.[1];
        assert.equal(reply.status, status, path + (issue ? " · " + issue : ""));
        return reply;
    }
    async function context(session, branch) {
        const path = root + "/contexto";
        const page = await request(session, path, 200);
        await request(session, path + "?handler=Selecionar", 302, {
            __RequestVerificationToken: session.token(page.html, path), empresa: s.company, filial: branch
        });
        const { current } = JSON.parse((await request(session, api + "/contexto", 200)).html);
        assert.equal(current.branchId, branch);
        assert.equal(current.companyId, s.company);
    }
    async function readGrant() {
        return JSON.parse((await request(owner, api + "/equipe/" + s.member, 200)).html);
    }
    async function change(permissions, { role = "Administrador", active = true } = {}) {
        const page = await request(owner, grant, 200);
        const values = new URLSearchParams({ ...readForm(page.html, 'name="Input.Version"').hidden,
            "Input.Role": role, "Input.Active": String(active), "Input.Note": marker });
        for (const permission of permissions) values.append("Input.Permissions", permission);
        await request(owner, grant, 302, values);
        const current = await readGrant();
        assert.equal(current.active, active);
        assert.equal(current.role, role);
        assert.deepEqual([...current.permissions].sort(), [...permissions].sort());
    }
    const denied = async (path, fields, status = 403) => request(editor, path, status, fields);
    const getJson = async (path, session = owner) => JSON.parse((await request(session, api + path, 200)).html);

    await owner.signIn(s.owner.user, s.owner.password);
    await editor.signIn(s.editor.user, s.editor.password);
    await context(owner, s.head);
    await context(editor, s.head);
    const before = await readGrant();

    const opening = await request(editor, order, 200);
    const orderForm = readForm(opening.html, 'name="title"');
    const shortcut = action(orderForm.markup, "NovoCliente");
    assert.ok(shortcut?.startsWith(root + "/ordens/novo?"));
    await context(editor, s.other);
    const stale = await editor.request(shortcut, { ...orderForm.hidden, title: marker + " sem cliente" });
    assert.equal(stale.status, 409, "O atalho de uma ordem aberta na matriz deve recusar a nova filial.");
    assert.match(stale.html, /empresa ou a filial mudou/i);
    await denied(order, { ...orderForm.hidden, title: marker + " ordem aberta antes da troca" }, 409);
    if (slug === "climatizacao") {
        for (const handler of ["Rascunho", "NovoItem"]) {
            const destination = action(orderForm.markup, handler);
            assert.ok(destination, "Atalho previsto na abertura da ordem de Climatização: " + handler);
            await denied(destination, { ...orderForm.hidden, title: marker + " rascunho aberto antes da troca" }, 409);
        }
    }
    await context(editor, s.head);

    const currentOrder = readForm((await request(editor, order, 200)).html, 'name="title"');
    const due = new Date(Date.now() + 3 * 86400000).toISOString().slice(0, 10);
    const orderValues = { title: marker + " ordem", client: s.client, assigned: s.assignee, due,
        ...(slug === "climatizacao" ? { "Opening.Category": "Corretiva", "Opening.Priority": "Normal",
            "Opening.Problem": "Atendimento fictício para conferir o cadastro de cliente." } : {}) };
    const createdDraft = await request(editor, shortcut, 302, { ...currentOrder.hidden, ...orderValues });
    const clientFromOrder = createdDraft.location;
    assert.match(clientFromOrder, /\/clientes\/novo\?rascunhoOrdem=[0-9a-f-]{36}$/i);
    const linkedForm = readForm((await request(editor, clientFromOrder, 200)).html);
    const back = link(linkedForm.markup, "Cancelar");
    assert.ok(back?.startsWith(root + "/ordens/novo?"));
    const restored = await request(editor, back, 200);
    assert.ok(restored.html.includes(orderValues.title) && restored.html.includes(due));
    assert.match(restored.html, new RegExp('<option value="' + s.client + '" selected='));

    await context(editor, s.other);
    await denied(clientFromOrder, undefined, 404);
    await denied(back, undefined, 404);
    await context(editor, s.head);
    await denied(root + "/clientes/novo?rascunhoOrdem=" + randomUUID(), undefined, 404);

    const clientValues = { name: marker + " cliente", address: "Rua ficticia, 12", contact: "Contato ficticio", email: "ordem@example.invalid",
        ...(slug === "climatizacao" ? { "climateProfile.PersonType": "juridica", "ClimateInitial.SiteName": marker + " local" } : {}) };
    const contactValues = { "Input.ClientId": s.client, "Input.Name": marker + " contato", "Input.Email": "contato@example.invalid" };
    const addressValues = { "Input.ClientId": s.client, "Input.Name": marker + " endereco", "Input.Street": "Rua ficticia",
        "Input.Number": "12", "Input.District": "Centro", "Input.City": "Contagem", "Input.State": "MG" };
    const initial = [
        ["/clientes", s.client, clientValues],
        ["/contatos", s.contact, contactValues],
        ["/enderecos", s.address, addressValues]
    ];
    const opened = [];
    const priorRecords = new Map();
    for (const [path, id, values] of initial) {
        priorRecords.set(path, await getJson(path + "/" + id));
        for (const suffix of ["/novo", "/" + id + "/editar"]) {
            const destination = root + path + suffix;
            const page = await request(editor, destination, 200);
            opened.push({ destination, fields: { ...readForm(page.html).hidden, ...values } });
        }
    }
    const branch = root + "/filiais/novo";
    const branchEdit = root + "/filiais/" + s.other + "/editar";
    const branchForms = [];
    for (const path of [branch, branchEdit])
        branchForms.push({ path, fields: { ...readForm((await request(editor, path, 200)).html).hidden,
            name: marker + " filial", city: "Betim" } });
    const priorBranches = await getJson("/filiais");

    let water;
    if (s.waterOrder) {
        const path = root + "/operacao/pedidos/" + s.waterOrder;
        const fields = { field_quantidade: "2", field_modalidade: "Com troca", field_canal: "Telefone", field_pagamento_previsto: "Pix" };
        const page = readForm((await request(editor, path, 200)).html, 'name="operation"');
        const add = action(page.markup, "NovoEndereco");
        assert.ok(add);
        const opened = await request(editor, add, 302, { ...page.hidden, ...fields });
        const address = readForm((await request(editor, opened.location, 200)).html);
        assert.equal(address.hidden["Input.ClientId"], s.client);
        water = { path, fields, address: opened.location, input: { ...address.hidden, ...addressValues } };
    }

    const linkedFields = { ...linkedForm.hidden, ...clientValues };
    await change(before.permissions.filter(permission => permission !== "clientes"));
    for (const { destination, fields } of opened) {
        await denied(destination);
        await denied(destination, fields);
    }
    await denied(clientFromOrder, linkedFields);
    if (water) await denied(water.address, water.input);
    const current = await getJson("/contexto", editor);
    assert.equal(current.current.branchId, s.head);
    const other = current.units.find(unit => unit.branchId === s.other);
    assert.ok(other.permissions.includes("clientes"));
    await context(editor, s.other);
    assert.equal(readForm((await request(editor, root + "/clientes/novo", 200)).html).hidden.formBranch, s.other);
    await context(editor, s.head);

    await change(before.permissions.filter(permission => permission !== "operacao"));
    await request(editor, root + "/clientes/novo", 200);
    await denied(clientFromOrder, linkedFields);
    await denied(shortcut, { ...currentOrder.hidden, ...orderValues });
    if (water) {
        await change(before.permissions.filter(permission => permission !== "financeiro"));
        await request(editor, root + "/enderecos/novo", 200);
        await denied(water.address, water.input);
    }
    await change(before.permissions, { role: "Técnico" });
    for (const { path, fields } of branchForms) await denied(path, fields);
    await change(before.permissions, { active: false });
    await denied(clientFromOrder, linkedFields);
    assert.equal((await getJson("/contexto", editor)).units.some(unit => unit.branchId === s.head), false);
    await context(editor, s.other);
    await request(editor, root + "/clientes/novo", 200);

    await change(before.permissions);
    await context(editor, s.head);
    for (const [path, id] of initial) {
        assert.deepEqual(await getJson(path + "/" + id), priorRecords.get(path), path + " preservado durante as recusas.");
        assert.deepEqual(await getJson(path + "?q=" + marker), []);
    }
    assert.deepEqual(await getJson("/filiais"), priorBranches);

    let customerToPost = linkedFields;
    if (slug === "climatizacao") {
        const preview = await request(editor, clientFromOrder, 200, { ...linkedFields, climateAction: "revisar" });
        const reviewed = readForm(preview.html);
        assert.ok(reviewed.hidden.ClimateConfirmation);
        customerToPost = { ...linkedFields, ...reviewed.hidden, climateAction: "salvar" };
    }
    const saved = await request(editor, clientFromOrder, 302, customerToPost);
    const selectedClient = new URL(saved.location, editor.origin).searchParams.get("clienteCriado");
    assert.match(selectedClient ?? "", pattern);
    const returned = await request(editor, saved.location, 200);
    assert.ok(returned.html.includes(orderValues.title) && returned.html.includes(due));
    for (const id of [selectedClient, s.assignee]) assert.match(returned.html, new RegExp('<option value="' + id + '" selected='));
    const location = slug === "climatizacao" ? [...returned.html.matchAll(/<option value="([^"]+)" data-client="([^"]+)">([^<]+)<\/option>/g)]
        .find(([, , client, name]) => client === selectedClient && name === marker + " local")?.[1] : null;
    if (slug === "climatizacao") assert.match(location ?? "", pattern, "O local cadastrado deve aparecer para o cliente selecionado.");
    const orderSaved = await request(editor, saved.location, 302, { ...readForm(returned.html, 'name="title"').hidden,
        ...orderValues, client: selectedClient, ...(location ? { "Opening.Place": location } : {}) });
    const result = new URL(orderSaved.location, editor.origin);
    const orderId = result.searchParams.get("id") ?? result.pathname.split("/").at(-1);
    assert.match(orderId, pattern);
    const work = (await getJson("/ordens/" + orderId)).order;
    assert.equal(work.clientUnitId, selectedClient);
    assert.equal(work.assignedId, s.assignee);
    if (location) assert.equal((await getJson("/ordens/" + orderId)).climateOpening.location.placeId, location);
    assert.match(work.number, /^[A-Z]{2}[0-9]{3}$/);
    const editOrder = root + "/ordens/" + orderId + "/editar";
    const edit = readForm((await request(editor, editOrder, 200)).html, 'name="title"');
    const revised = { ...edit.hidden, ...orderValues, title: marker + " ordem revisada", client: selectedClient };
    await context(editor, s.other);
    await denied(editOrder, revised, 409);
    await context(editor, s.head);
    await request(editor, editOrder, 302, revised);
    const editedOrder = (await getJson("/ordens/" + orderId)).order;
    assert.equal(editedOrder.title, revised.title);
    assert.equal(editedOrder.clientUnitId, selectedClient);
    assert.equal(editedOrder.number, work.number);

    if (water) {
        const savedAddress = await request(editor, water.address, 302, water.input);
        const id = new URL(savedAddress.location, editor.origin).searchParams.get("endereco");
        assert.match(id ?? "", pattern);
        const page = await request(editor, savedAddress.location, 200);
        assert.match(page.html, new RegExp('<option value="' + id + '" selected='));
        assert.equal((await getJson("/enderecos/" + id)).entry.clientUnitId, s.client);
        const current = readForm(page.html, 'name="operation"');
        const review = action(current.markup, "Prever");
        assert.ok(review, "Pedido deve oferecer a prévia de preço.");
        const preview = await request(editor, review, 200, { ...current.hidden, ...water.fields, field_endereco_pedido: id });
        assert.match(preview.html, /41,00/);
    }
    console.log(slug + " · revogação após abrir formulários, isolamento da filial e cadastro de cliente pela ordem conferidos."
        + (water ? " Endereço e preço do pedido conferidos." : ""));
}

const selected = products.length ? products : Object.keys(cases);
assert.ok(selected.length && selected.every(product => cases[product] && origins[product]));
const results = await Promise.allSettled(selected.map(verify));
const failures = results.flatMap((result, index) => result.status === "rejected" ? [selected[index] + ": " + result.reason.stack] : []);
if (failures.length) {
    for (const failure of failures) console.error(failure);
    process.exitCode = 1;
}
