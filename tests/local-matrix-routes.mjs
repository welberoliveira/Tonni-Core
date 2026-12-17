import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile, writeFile } from "node:fs/promises";
import { Session } from "./local-http-session.mjs";

const origins = JSON.parse(process.env.TONNI_LOCAL_ROUTE_ORIGINS ?? "{}");
const password = process.env.TONNI_LOCAL_ROUTE_ADMIN_PASSWORD;
const clinicalPassword = process.env.TONNI_LOCAL_ROUTE_CLINICAL_PASSWORD;
const scenarioFile = process.env.TONNI_LOCAL_ROUTE_SCENARIOS;
const scenarios = scenarioFile ? JSON.parse((await readFile(scenarioFile, "utf8")).replace(/^\uFEFF/, "")) : {};
const products = [
    "extintores", "sst", "climatizacao", "seguranca", "dedetizacao", "agua-e-gas", "energia-solar", "locacao"
];
const testProducts = process.argv.slice(2);
const guid = "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}";
const protectedSst = new Set(["denuncias", "permissoes-clinicas", "clinica", "aso", "atestados", "eventos-esocial", "retornos"]);
const scenarioScreens = {
    sst: { denuncias: 403, "permissoes-clinicas": 403, aso: 403 },
    dedetizacao: { contratos: 404, aplicacoes: 404, certificados: 404 },
    "agua-e-gas": { fechamento: 403 }
};
assert.ok(testProducts.every(product => products.includes(product)), "Segmento de teste inválido.");
assert.ok(password, "Configure a senha da conta administrativa fictícia em TONNI_LOCAL_ROUTE_ADMIN_PASSWORD.");

async function matrix(product) {
    const file = new URL("../docs/rastreabilidade/" + product + ".md", import.meta.url);
    const document = await readFile(file, "utf8");
    const section = document.split("## Referência do protótipo")[1]?.split(/\n## /)[0];
    assert.ok(section, "Seção de protótipo ausente em " + product);
    return section.split(/\r?\n/).filter(line => line.startsWith("| ")).slice(1).map(line => {
        const cells = line.split(/(?<!\\)\|/).slice(1, -1).map(cell => cell.trim());
        const id = cells[0].match(/\(([\w-]+)\)$/)?.[1];
        const paths = cells.at(-1).split(" · ")[0].split(" e ");
        assert.ok(id && paths.every(path => path.startsWith("/" + product + "/")), "Rota ausente em " + cells[0]);
        return { id, paths };
    });
}

function formContext(html) {
    const result = Object.fromEntries([...html.matchAll(/name="(formCompany|formBranch)"[^>]*value="([0-9a-f-]{36})"/gi)]
        .map(([, name, value]) => [name, value]));
    assert.ok(result.formCompany && result.formBranch, "Empresa e filial de origem ausentes no formulário.");
    return result;
}

function recordIds(html, prefix) {
    const result = new Set();
    for (const [, href] of html.matchAll(/href="([^"]+)"/gi)) {
        if (!href.startsWith(prefix + "/")) continue;
        const id = href.slice(prefix.length + 1).match(new RegExp("^" + guid + "(?=/|[?]|$)", "i"))?.[0];
        if (id) result.add(id);
    }
    return [...result];
}

async function openRow(session, path) {
    if (!path.includes("/{id}")) return { response: await session.request(path) };
    const [prefix, suffix] = path.split("/{id}");
    const parent = await session.request(prefix);
    const ids = recordIds(parent.html, prefix);
    if (ids.length === 0 && prefix.startsWith(session.base + "/operacao/")) {
        const orders = await session.request(session.base + "/ordens");
        ids.push(...recordIds(orders.html, session.base + "/ordens"));
    }
    if (ids.length === 0) {
        return { response: await session.request(path.replace("{id}", "00000000-0000-0000-0000-000000000000")),
            fixture: false, parentStatus: parent.status };
    }
    return { response: await session.request(prefix + "/" + ids[0] + suffix), fixture: true, parentStatus: parent.status };
}

function summarize({ response, fixture, parentStatus }) {
    return {
        fixture, parentStatus,
        status: response.status, title: response.html.match(/<h1\b[^>]*>([\s\S]*?)<\/h1>/i)?.[1].replace(/<[^>]+>/g, "").trim(),
        destination: response.location?.split("?")[0],
        layout: /<html lang="pt-BR"/i.test(response.html),
        panel: /<main\b/i.test(response.html)
    };
}

function opened(result) {
    return result.status === 200 && result.layout && result.panel && Boolean(result.title);
}

async function verifyScenario(product, rows, checked) {
    const scenario = scenarios[product];
    if (!scenario) return;
    const required = scenarioScreens[product];
    assert.ok(required && scenario.screens, "Segmento sem cenário de regressão complementar: " + product);
    assert.deepEqual(Object.keys(scenario.screens).sort(), Object.keys(required).sort(), "Informe todos os registros do cenário.");
    assert.ok(scenario.authorized?.user && scenario.restricted?.user
        && scenario.authorized.user !== scenario.restricted.user, "Use duas contas diferentes no cenário.");
    const authorized = new Session(origins[product], product);
    const restricted = new Session(origins[product], product);
    let authorizedHome, restrictedHome;
    try {
        authorizedHome = await authorized.signIn(scenario.authorized.user, scenario.authorized.password);
        restrictedHome = await restricted.signIn(scenario.restricted.user, scenario.restricted.password);
        const agendaFixture = product === "agua-e-gas" && scenario.agenda;
        if (agendaFixture) {
            const base = authorized.base;
            const orderPath = base + "/ordens";
            const filter = "?q=" + encodeURIComponent(agendaFixture.marker) + "&inicio=" + agendaFixture.day + "&fim=" + agendaFixture.day;
            const filtered = await authorized.request(orderPath + filter);
            assert.equal(filtered.status, 200);
            assert.match(filtered.html, /1 ordem encontrada/);
            assert.ok(filtered.html.includes("origem=pedido:" + agendaFixture.record));
            const documentPath = orderPath + "/" + agendaFixture.record + "?handler=FichaOs";
            const pdf = await authorized.request(documentPath);
            assert.equal(pdf.status, 200);
            assert.match(pdf.type, /application\/pdf/);
            assert.match(pdf.cache, /no-store/);
            assert.ok(pdf.html.startsWith("%PDF-"));
            const dispatch = await authorized.request(base + "/documentos/envios/ordem/" + agendaFixture.record);
            assert.equal(dispatch.status, 200);
            assert.match(dispatch.html, /Destinatário por E-mail/);
        }
        if (product === "sst") {
            for (const { id, paths } of rows.filter(row => protectedSst.has(row.id) && !(row.id in required)))
                for (const path of paths) checked.get(path).clinical = summarize(await openRow(authorized, path));
        }
        for (const [key, expectedRestrictedStatus] of Object.entries(required)) {
            const { paths } = rows.find(row => row.id === key);
            const { record, marker, route = paths[0] } = scenario.screens[key];
            assert.ok(paths.includes(route), "Rota fora da matriz para " + key);
            assert.match(marker ?? "", /^[A-Z]{2}\d{3}$/, "Informe o protocolo esperado de " + key);
            if (route.includes("/{id}")) assert.match(record ?? "", new RegExp("^" + guid + "$", "i"), key);
            const path = route.replace("{id}", record);
            const permitted = await authorized.request(path);
            const denied = await restricted.request(path);
            checked.set(route, {
                ...summarize({ response: permitted, fixture: true }),
                scenario: { path, restrictedStatus: denied.status, expectedRestrictedStatus, markerFound: permitted.html.includes(marker) }
            });
        }
    } finally {
        try {
            if (authorizedHome) await authorized.signOut(authorizedHome);
        } finally {
            if (restrictedHome) await restricted.signOut(restrictedHome);
        }
    }
}

async function verify(product) {
    const rows = await matrix(product);
    const session = new Session(origins[product], product);
    const { base } = session;
    assert.equal(new Set(rows.map(({ id }) => id)).size, rows.length);
    const access = await session.request(base + "/clientes");
    assert.equal(access.status, 302);
    assert.ok(access.location?.startsWith(base + "/login"));
    const loginPage = await session.request(base + "/login");
    assert.equal(loginPage.status, 200);
    assert.match(loginPage.html, /name="usuario"/);
    assert.match(loginPage.html, /name="senha"/);
    const secondFactor = await session.request(base + "/login/verificacao");
    assert.equal(secondFactor.status, 302);
    assert.equal(secondFactor.location, base + "/login");
    const home = await session.signIn("admin", password, loginPage);
    assert.match(home.html, /data-dialog="buscar-telas"/);
    assert.match(home.html, /data-dialog="abrir-chamado"/);
    assert.ok(home.html.includes('href="' + base + '/chamados"'));
    if (["agua-e-gas", "extintores"].includes(product)) {
        const guidePath = base + "/chamados/tutorial.pdf";
        const modal = home.html.match(/<dialog id="abrir-chamado"[\s\S]*?<\/dialog>/i)?.[0];
        assert.ok(modal?.includes('href="' + guidePath + '"'), base + " oferece o tutorial no modal");
        const tickets = await session.request(base + "/chamados?q=Sem-resultados-" + randomUUID());
        assert.equal(tickets.status, 200);
        assert.ok(tickets.html.includes('href="' + guidePath + '"'), base + " oferece o tutorial na lista");
        assert.match(tickets.html, /data-support-total="0"/);
        assert.match(tickets.html, /Ajuda desta tela/);
        const guide = await session.request(guidePath);
        assert.equal(guide.status, 200);
        assert.match(guide.type, /application\/pdf/);
        assert.match(guide.cache, /no-store/);
        assert.ok(guide.disposition.includes("tutorial-tonni-" + product + ".pdf"));
        assert.ok(guide.html.startsWith("%PDF-"));
        const anonymous = await new Session(origins[product], product).request(guidePath);
        assert.equal(anonymous.status, 302);
        assert.ok(anonymous.location?.startsWith(base + "/login"));
        assert.ok(home.html.includes('href="' + base + '/anexos"'), base + " exibe a carteira de anexos");
        const attachments = await session.request(base + "/anexos");
        assert.equal(attachments.status, 200, base + " abre a carteira de anexos");
        assert.ok(attachments.html.includes(product === "agua-e-gas" ? 'value="entrega"' : 'value="agenda"'),
            base + " apresenta a origem de anexos do produto");
    }
    if (product === "agua-e-gas") {
        const subscription = base + "/administracao/assinatura";
        const apiSubscription = base + "/api/v1/administracao/assinatura";
        assert.ok(home.html.includes('href="' + subscription + '"'));
        const pageSubscription = await session.request(subscription);
        assert.equal(pageSubscription.status, 200);
        assert.match(pageSubscription.html, /Minha assinatura/);
        assert.match(pageSubscription.html, /Planos publicados/);
        const directorySubscription = await session.request(apiSubscription);
        assert.equal(directorySubscription.status, 200);
        assert.match(directorySubscription.cache, /no-store/);
        assert.ok(Array.isArray(JSON.parse(directorySubscription.html).invoices));
        const publicSubscription = await new Session(origins[product], product).request(subscription);
        assert.equal(publicSubscription.status, 302);
        assert.ok(publicSubscription.location?.startsWith(base + "/login"));
        assert.match(home.html, /data-water-dashboard-finance/);
        assert.match(home.html, /data-water-dashboard-customers/);
        assert.match(home.html, /aria-labelledby="agua-cobrancas"/);
        assert.ok(home.html.includes(base + "/ordens?entregaPendente=true"));
        const dashboard = await session.request(base + "/api/v1/painel");
        assert.equal(dashboard.status, 200);
        assert.match(dashboard.cache, /no-store/);
        const view = JSON.parse(dashboard.html);
        assert.equal(view.finance.months.length, 6);
        const resultPath = base + "/relatorios/resultado-vendas";
        assert.ok(home.html.includes('href="' + resultPath + '"'));
        const resultPage = await session.request(resultPath);
        assert.equal(resultPage.status, 200);
        assert.match(resultPage.html, /data-water-sales-result/);
        const resultApi = await session.request(base + "/api/v1/relatorios/resultado-vendas");
        assert.equal(resultApi.status, 200);
        assert.match(resultApi.cache, /no-store/);
        assert.deepEqual(JSON.parse(resultApi.html).summary, view.finance.salesResult);
        const costFilter = "?q=Sem-custo-" + randomUUID();
        const costPage = await session.request(base + "/estoque/custos" + costFilter);
        assert.equal(costPage.status, 200);
        assert.match(costPage.html, /data-water-cost-total="0"/);
        const costApi = await session.request(base + "/api/v1/estoque/custos" + costFilter);
        assert.equal(costApi.status, 200);
        assert.equal(JSON.parse(costApi.html).total, 0);
        assert.equal(view.customers.total, view.customers.active + view.customers.waiting + view.customers.inactive);
        assert.ok(home.html.includes(base + "/rotas?data=" + view.today));
        const pending = await session.request(base + "/api/v1/ordens/agenda?entregaPendente=true&q=Sem-pedido-" + randomUUID());
        assert.equal(pending.status, 200);
        assert.equal(JSON.parse(pending.html).total, 0);
        const guide = await session.request(base + "/relatorios");
        assert.equal(guide.status, 200);
        assert.match(guide.html, /data-water-report-summary/);
        assert.ok(guide.html.includes('href="' + resultPath + '"'));
        const stockLedger = await session.request(base + "/estoque");
        assert.equal(stockLedger.status, 200);
        assert.ok(stockLedger.html.includes('href="' + base + '/estoque/custos"'));
        assert.match(guide.html, /Ajuda desta tela/);
        const reportPath = base + "/relatorios/distribuicao";
        const reportApi = base + "/api/v1/relatorios/distribuicao";
        const sixReports = ["contas-a-receber", "contas-a-pagar", "recebimentos", "fluxo-de-caixa", "agenda-e-os", "relacao-de-clientes"];
        const catalogue = await session.request(reportApi);
        assert.equal(catalogue.status, 200);
        assert.deepEqual(JSON.parse(catalogue.html).map(report => report.key), sixReports);
        for (const key of sixReports) {
            const path = reportPath + "/" + key;
            assert.ok(guide.html.includes('href="' + path + '"'));
            const open = await session.request(path + "?q=Sem-resultados-" + randomUUID());
            assert.equal(open.status, 200);
            assert.match(open.html, /data-water-report-count="0"/);
            const print = await session.request(path + "?formato=imprimir");
            assert.equal(print.status, 200);
            assert.match(print.html, /data-document-print/);
            const pdf = await session.request(path + "?formato=pdf");
            assert.equal(pdf.status, 200);
            assert.match(pdf.type, /application\/pdf/);
            assert.match(pdf.cache, /no-store/);
            assert.ok(pdf.html.startsWith("%PDF-"));
        }
        const orderPath = base + "/ordens";
        const noMatch = "?q=Sem-ordem-" + randomUUID() + "&situacao=agendada";
        const orderAgenda = await session.request(orderPath + noMatch);
        assert.equal(orderAgenda.status, 200);
        assert.match(orderAgenda.html, /Agenda e ordens de servi(?:ç|&#xE7;)o/i);
        assert.match(orderAgenda.html, /0 ordens encontradas/);
        const agendaApi = await session.request(base + "/api/v1/ordens/agenda" + noMatch);
        assert.equal(agendaApi.status, 200);
        assert.equal(JSON.parse(agendaApi.html).total, 0);
        const orderForm = await session.request(orderPath + "/novo");
        assert.equal(orderForm.status, 200);
        assert.match(orderForm.html, /name="WaterDay"/);
        assert.match(orderForm.html, /name="WaterTime"/);
        const users = base + "/equipe";
        const emptyLogin = "Sem-login-" + randomUUID();
        const userPage = await session.request(users + "?login=" + emptyLogin + "&situacao=Ativo&p=99");
        assert.equal(userPage.status, 200);
        assert.match(userPage.html, /data-water-user-total="0"/);
        assert.match(userPage.html, /Ajuda desta tela/);
        const userApi = await session.request(base + "/api/v1/equipe/usuarios?login=" + emptyLogin + "&ativo=true&page=99");
        assert.equal(userApi.status, 200);
        assert.match(userApi.cache, /no-store/);
        assert.deepEqual(JSON.parse(userApi.html), { rows: [], total: 0, page: 1, size: 25, more: false });
        const staff = base + "/funcionarios";
        assert.ok(home.html.includes('href="' + staff + '"'), base + " exibe a carteira de funcionários");
        const staffList = await session.request(staff + "?q=Sem-funcionario-" + randomUUID());
        assert.equal(staffList.status, 200);
        assert.match(staffList.html, /data-employee-total="0"/);
        assert.match(staffList.html, /Ajuda desta tela/);
        const staffForm = await session.request(staff + "/novo");
        assert.equal(staffForm.status, 200);
        for (const field of ["Name", "Job", "Cpf", "Phone", "Active", "Account"])
            assert.ok(staffForm.html.includes('name="Input.' + field + '"'), "campo de funcionário " + field);
        assert.match(staffForm.html, /name="CommissionValue"/);
        assert.doesNotMatch(staffForm.html, /name="Input\.(?:Seller|Technician|City|Address)"/);
        for (const path of ["/tecnicos", "/vendedores", "/api/v1/vendedores"])
            assert.equal((await session.request(base + path)).status, 404, path + " exclusivo da oficina");
        const suppliers = base + "/compras/fornecedores";
        const directory = await session.request(suppliers + "?q=Sem-fornecedor-" + randomUUID());
        assert.equal(directory.status, 200, base + " abre a carteira de fornecedores");
        assert.match(directory.html, /data-supplier-total="0"/);
        assert.match(directory.html, /Ajuda desta tela/);
        const supplierForm = await session.request(suppliers + "/novo");
        assert.equal(supplierForm.status, 200, base + " abre o formulário de fornecedor");
        for (const field of ["Name", "Phone", "TaxId", "WhatsApp", "BusinessArea"])
            assert.ok(supplierForm.html.includes('name="Input.' + field + '"'), "campo de fornecedor " + field);
    }
    if (["agua-e-gas", "extintores"].includes(product)) {
        assert.ok(home.html.includes('href="' + base + '/conta/meus-dados"'), base + " exibe Meus dados");
        const account = await session.request(base + "/conta/meus-dados");
        assert.equal(account.status, 200, base + " abre Meus dados");
        assert.match(account.html, /Logotipo dos documentos/);
        assert.match(account.html, /image\/png,image\/jpeg/);
        assert.ok(home.html.includes('href="' + base + '/configuracao/comercial"'), base + " exibe configurações comerciais");
        const commercial = await session.request(base + "/configuracao/comercial");
        assert.equal(commercial.status, 200, base + " abre configurações comerciais");
        for (const label of ["Dados bancários para depósito", "Validade padrão do orçamento", "E-mail para orçamentos",
            "WhatsApp de avisos", "Mensagem no rodapé do recibo"]) assert.ok(commercial.html.includes(label), label);
    }
    if (product === "locacao") {
        const wallet = base + "/contas-a-receber";
        const api = base + "/api/v1/contas-a-receber";
        const search = "Sem-parcela-" + randomUUID();
        const filters = "?mes=2026-09&ordem=pagamento&q=" + search;
        const directory = await session.request(wallet + filters);
        assert.equal(directory.status, 200);
        assert.match(directory.html, /data-rental-receivable-portfolio/);
        assert.match(directory.html, /name="mes"[^>]+value="2026-09"/);
        assert.match(directory.html, /name="inicio"[^>]+value="2026-09-01"/);
        assert.match(directory.html, /name="fim"[^>]+value="2026-09-30"/);
        assert.match(directory.html, /data-rental-receivables-month[^>]*href="[^"]+situacao=Em%20aberto/);
        assert.match(directory.html, /data-rental-receivables-overdue[^>]*href="[^"]+situacao=Vencida/);
        assert.match(directory.html, /Nenhuma parcela neste recorte/);
        const summary = await session.request(api + "/resumo" + filters);
        assert.equal(summary.status, 200);
        assert.match(summary.cache, /no-store/);
        assert.deepEqual(JSON.parse(summary.html), {
            month: "2026-09-01", dueInMonth: { count: 0, principal: 0 }, overdue: { count: 0, principal: 0 }
        });
        const listing = await session.request(api + "/parcelas?inicio=2026-09-01&fim=2026-09-30&ordem=pagamento&q=" + search);
        assert.equal(listing.status, 200);
        assert.deepEqual(JSON.parse(listing.html), []);
        assert.equal((await session.request(api + "/parcelas?ordem=invalida")).status, 400);
        const pdf = await session.request(wallet + filters + "&formato=pdf");
        assert.equal(pdf.status, 200);
        assert.match(pdf.type, /application\/pdf/);
        assert.match(pdf.cache, /no-store/);
        assert.ok(pdf.html.startsWith("%PDF-"));
        const csv = await session.request(wallet + filters + "&formato=csv");
        assert.equal(csv.status, 200);
        assert.match(csv.type, /text\/csv/);
        assert.match(csv.html, /Saldo principal/);
        const publicExport = await new Session(origins[product], product).request(wallet + filters + "&formato=pdf");
        assert.equal(publicExport.status, 302);
        assert.ok(publicExport.location?.startsWith(base + "/login"));
        const openings = base + "/locacoes/nova";
        const operation = await session.request(base + "/locacoes");
        assert.equal(operation.status, 200);
        assert.ok(operation.html.includes('href="' + openings + '?voltar='));
        const openingPage = await session.request(openings);
        assert.equal(openingPage.status, 200);
        assert.match(openingPage.html, /data-rental-opening/);
        for (const field of ["Client", "Assets", "From", "Until", "DueOn", "AgreedSubtotal", "Freight", "Discount", "Invoice", "Site",
            "Delivery", "DeliveryDay", "DeliveryTime", "DeliveryResponsible", "Receiver"])
            assert.ok(openingPage.html.includes('name="Input.' + field + '"'), "campo de abertura " + field);
        const invalidPreview = await session.request(openings + "?handler=Prever", {
            __RequestVerificationToken: session.token(openingPage.html, openings),
            "Input.Operation": randomUUID(),
            "Input.Title": "Abertura fictícia sem equipamento"
        });
        assert.equal(invalidPreview.status, 400);
        assert.match(invalidPreview.html, /role="alert"/);
        const quotes = base + "/orcamentos";
        const quoteApi = base + "/api/v1/orcamentos";
        const noEquipment = "Sem-equipamento-" + randomUUID();
        const quotesQuery = "?q=" + noEquipment + "&situacao=Finalizados";
        const quoteList = await session.request(quotes + quotesQuery);
        assert.equal(quoteList.status, 200);
        assert.match(quoteList.html, /data-rental-quotes-pending="0"/);
        assert.match(quoteList.html, /data-rental-quotes-finished="0"/);
        assert.match(quoteList.html, /Nenhum or[cç]amento encontrado neste recorte|Nenhum or&#xE7;amento encontrado neste recorte/);
        assert.ok(quoteList.html.includes('href="' + quotes + '?q=' + noEquipment + '&amp;situacao=Pendentes"'));
        const quoteResult = await session.request(quoteApi + quotesQuery + "&p=2");
        assert.equal(quoteResult.status, 200);
        assert.match(quoteResult.cache, /no-store/);
        assert.deepEqual(JSON.parse(quoteResult.html), { rows: [], page: 2, more: false, counts: { pending: 0, finished: 0 } });
        assert.equal((await session.request(quoteApi + "?situacao=invalida")).status, 400);
        const form = await session.request(quotes + "/novo");
        assert.equal(form.status, 200);
        for (const field of ["Client", "From", "Until", "Assets", "Freight", "Discount", "DiscountMode", "Invoice", "Notes"])
            assert.ok(form.html.includes('name="Input.' + field + '"'), "campo de orçamento " + field);
        assert.match(form.html, /formaction="[^"]*handler=NovoCliente"[^>]*formnovalidate>Cadastrar cliente/);
        const quoteTitle = "Rascunho-HTTP-" + randomUUID();
        const quoteOperation = randomUUID();
        const returnTo = quotes + quotesQuery;
        const start = quotes + "/novo?handler=NovoCliente&voltar=" + encodeURIComponent(returnTo);
        const registration = await session.request(start, {
            __RequestVerificationToken: session.token(form.html, quotes + "/novo"),
            "Input.Operation": quoteOperation,
            "Input.Version": "0",
            "Input.Client": "",
            "Input.Title": quoteTitle,
            "Input.Site": "Obra fictícia HTTP",
            "Input.Freight": "22,20",
            "Input.Notes": "Observações fictícias",
            "Input.From": "2026-12-15",
            "Input.Until": "2026-12-18"
        });
        assert.equal(registration.status, 302);
        assert.match(registration.location, /\/locacao\/clientes\/novo\?rascunhoOrcamento=/);
        const clientForm = await session.request(registration.location);
        assert.equal(clientForm.status, 200);
        assert.match(clientForm.html, /name="rascunhoOrcamento"/);
        assert.match(clientForm.html, /name="name"/);
        const cancel = clientForm.html.match(/href="([^"]+)"[^>]*>Cancelar<\/a>/)?.[1]?.replaceAll("&amp;", "&");
        assert.ok(cancel?.startsWith(quotes + "/novo?voltar="));
        const back = await session.request(cancel);
        assert.equal(back.status, 200);
        assert.match(back.cache, /no-store/);
        assert.ok(back.html.includes('value="' + quoteTitle + '"'));
        assert.ok(back.html.includes('value="' + quoteOperation + '"'));
        assert.match(back.html, /value="Obra fict[^"]+HTTP"/);
        assert.match(back.html, /value="22,20"/);
        assert.match(back.html, /Observa.{0,24}es fict/);
        assert.ok(new URL(cancel, origins[product]).searchParams.get("voltar") === returnTo);
        const demoName = "Edifício Alameda · Demonstração";
        const demoClients = await session.request(base + "/api/v1/clientes?q=" + encodeURIComponent(demoName));
        assert.equal(demoClients.status, 200);
        const demo = JSON.parse(demoClients.html).find(row => row.active && row.name === demoName);
        if (demo) {
            const submitted = await session.request(registration.location, {
                __RequestVerificationToken: session.token(clientForm.html, registration.location),
                ...formContext(clientForm.html),
                rascunhoOrcamento: new URL(registration.location, origins[product]).searchParams.get("rascunhoOrcamento"),
                name: demo.name, document: demo.document ?? "", address: demo.address ?? "",
                contact: demo.contact ?? "", email: demo.email ?? ""
            });
            assert.equal(submitted.status, 302);
            const resumed = await session.request(submitted.location);
            assert.equal(resumed.status, 200);
            assert.match(resumed.html, /Cliente selecionado no or(?:[cç]|&#xE7;)amento/);
            assert.match(resumed.html, new RegExp('<option\\b(?=[^>]*value="' + demo.localId + '")(?=[^>]*\\bselected[\\s=>])[^>]*>'));
            assert.ok(resumed.html.includes('value="' + quoteTitle + '"'));
        }
        const unknownDraft = await session.request(quotes + "/novo?rascunhoOrcamento=" + randomUUID());
        assert.equal(unknownDraft.status, 404);
    }
    if (product === "climatizacao") {
        const map = await session.request(base + "/mapa");
        assert.equal(map.status, 200, base + " abre o mapa de telas");
        for (const path of ["/clientes/novo", "/custos/comissoes", "/recebimentos/novo", "/recebimentos/recorrencias/nova",
            "/transferencia-cobranca/novo", "/estoque/novo", "/estoque/baixar"]) {
            assert.ok(map.html.includes('href="' + base + path + '"'), base + " exibe o atalho " + path);
            const page = await session.request(base + path);
            assert.equal(page.status, 200, base + " abre o atalho " + path);
            assert.ok(page.html.includes('name="tela" value="' + path + '"'), base + " permite fixar " + path);
        }
    }
    if (product === "dedetizacao") {
        assert.ok(home.html.includes('href="' + base + '/financeiro/painel"'), base + " exibe o painel financeiro");
        const dashboard = await session.request(base + "/financeiro/painel");
        assert.equal(dashboard.status, 200, base + " abre o painel financeiro");
        assert.match(dashboard.html, /Vencimentos por faixa/);
        assert.ok(home.html.includes('href="' + base + '/financeiro/analises"'), base + " exibe as análises financeiras");
        const analysis = await session.request(base + "/financeiro/analises");
        assert.equal(analysis.status, 200, base + " abre as análises financeiras");
        assert.match(analysis.html, /Retenção por safra trimestral/);
        assert.match(dashboard.html, /Prazo médio de recebimento/);
        assert.ok(home.html.includes('href="' + base + '/financeiro/posicoes-de-caixa"'), base + " exibe as posições de caixa");
        const position = await session.request(base + "/financeiro/posicoes-de-caixa/novo");
        assert.equal(position.status, 200, base + " abre o formulário de posição de caixa");
        assert.match(position.html, /Saldo conferido/);
        assert.ok(home.html.includes('href="' + base + '/contratos-recorrentes"'), base + " exibe os contratos recorrentes");
        const recurring = await session.request(base + "/contratos-recorrentes");
        assert.equal(recurring.status, 200, base + " abre os contratos recorrentes");
        assert.match(recurring.html, /Vigência dos contratos da filial/i);
        assert.match(dashboard.html, /Perda de recorrência/);
    }
    const checked = new Map();
    try {
        if (product === "sst") {
            const workers = await session.request(base + "/trabalhadores");
            assert.equal(workers.status, 200);
            assert.match(workers.html, /name="vinculo"/);
            assert.doesNotMatch(workers.html, /name="s2240-desatualizado"/);
            assert.equal((await session.request(base + "/trabalhadores?s2240-desatualizado=true")).status, 403);
        }
        for (const { id, paths } of rows) for (const path of paths) {
            if (id === "login" || id === "mfa") {
                checked.set(path, { status: id === "login" ? loginPage.status : secondFactor.status });
                continue;
            }
            if (checked.has(path)) continue;
            checked.set(path, summarize(await openRow(session, path)));
        }
    } finally {
        await session.signOut(home);
    }
    if (product === "sst" && !scenarios.sst && clinicalPassword) {
        const clinical = new Session(origins[product], product);
        const clinicalHome = await clinical.signIn("clinico", clinicalPassword);
        try {
            for (const { id, paths } of rows.filter(row => protectedSst.has(row.id)))
                for (const path of paths) checked.get(path).clinical = summarize(await openRow(clinical, path));
        } finally {
            await clinical.signOut(clinicalHome);
        }
    }
    await verifyScenario(product, rows, checked);
    return {
        product, uniqueRoutes: checked.size, screenCount: rows.length,
        screens: rows.map(row => {
            const routes = row.paths.map(path => {
                const result = checked.get(path);
                const restriction = product === "sst" && protectedSst.has(row.id);
                const valid = result.scenario ? opened(result) && result.scenario.markerFound && result.scenario.restrictedStatus === result.scenario.expectedRestrictedStatus :
                    restriction ? result.status === 403 && result.clinical && opened(result.clinical) :
                    row.id === "mfa" ? result.status === 302 :
                        row.id === "login" ? result.status === 200 : opened(result);
                return { path, ...result, valid: Boolean(valid), restriction };
            });
            return { id: row.id, routes, valid: routes.every(route => route.valid) };
        })
    };
}

const results = await Promise.allSettled((testProducts.length ? testProducts : products).map(verify));
const report = [];
let failed = false;
for (const [index, result] of results.entries()) {
    if (result.status === "rejected") {
        const product = (testProducts.length ? testProducts : products)[index];
        console.error(product, result.reason.message);
        report.push({ product, error: result.reason.message });
        failed = true;
        continue;
    }
    const { product, screens, screenCount, uniqueRoutes } = result.value;
    report.push(result.value);
    const issues = screens.filter(row => !row.valid);
    console.log(product, screenCount - issues.length + "/" + screenCount, "telas", uniqueRoutes, "rotas");
    for (const issue of issues) for (const route of issue.routes.filter(route => !route.valid)) {
        const reason = route.scenario ? "cenário: HTTP " + route.scenario.restrictedStatus + " no acesso restrito"
                + (route.scenario.markerFound ? "" : " e registro esperado ausente") :
            route.restriction ? "acesso clínico: " + (route.clinical?.status ?? "sem sessão clínica") :
            route.fixture === false ? "sem registro de demonstração" : route.destination ?? "";
        console.error("  " + issue.id, route.path, route.status, reason, route.title ?? "");
    }
    failed ||= issues.length > 0;
}
if (process.env.TONNI_LOCAL_ROUTE_REPORT)
    await writeFile(process.env.TONNI_LOCAL_ROUTE_REPORT, JSON.stringify(report, null, 2) + "\n");
if (failed) process.exitCode = 1;
