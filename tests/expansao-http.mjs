import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { createServer } from "node:net";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { expansionProducts } from "../infra/products.mjs";
import { Session, readForm } from "./local-http-session.mjs";
import { verifyAccountingCrud } from "./local-http-accounting.mjs";
import { verifyFleetCrud } from "./local-http-fleet.mjs";

const work = process.env.TONNI_TEST_WORK;
const artifacts = process.env.TONNI_BUILD_ARTIFACTS;
const url = process.env.TONNI_TEST_CONNECTIONS;
assert.ok(work && artifacts && url, "Configure a pasta de testes, os binários e as conexões do banco isolado.");
const connections = JSON.parse(await readFile(url, "utf8"));
const root = fileURLToPath(new URL("../src/Tonni.Web", import.meta.url));
const password = process.env.TONNI_DEMO_ADMIN_PASSWORD;
const teamPassword = process.env.TONNI_DEMO_TEAM_PASSWORD ?? password;
const liveTenders = process.env.TONNI_TEST_LIVE_TENDERS === "1";
const scanAll = process.env.TONNI_TEST_SCAN_ALL === "1";
const requestTimeout = scanAll || liveTenders || process.env.TONNI_TEST_OPTICAL_CRUD==="1" ? 60_000 : 20_000;
const catalog = scanAll ? JSON.parse(await readFile(new URL("../src/Tonni.Modules/ExpansionCatalog.json", import.meta.url), "utf8")) : [];
if (scanAll) assert.ok(password,"Configure a senha fictícia para verificar todos os formulários.");
const selected = process.argv.slice(2);
assert.ok(selected.every(product => expansionProducts.includes(product)), "Produto de teste inválido.");
const products = selected.length ? selected : expansionProducts;
const pages = { editais: "alertas", logistica: "depositantes", oticas: "clientes", advocacia: "clientes",
    contabilidade: "empresas", recarga: "estacoes", videoconferencia: "reunioes" };
const requiredFields = {
    editais: { "f.esfera": "Todas" },
    oticas: { "f.tipo": "Física", "f.status": "Ativo" },
    contabilidade: { "f.cnpj": "00.000.000/0001-00", "f.regime": "Simples Nacional" },
    recarga: { "f.endereco": "Rua de teste, 1", "f.cidade": "Cidade de teste" },
};

async function signIn(session, username, secret) {
    const home = session.base;
    const loginPath = home + "/login";
    const loginPage = await session.request(loginPath);
    if (scanAll && username === "admin") {
        assert.equal(loginPage.status,200,loginPath);
        const form = readForm(loginPage.html, 'name="usuario"');
        for (const key of ["usuario","senha"]) assert.ok(form.names.includes(key), loginPath + " · " + key);
        const recovery = home + "/esqueci-a-senha";
        assert.ok(loginPage.html.includes('href="' + recovery + '"'),"Link de recuperação em " + loginPath);
        const page = await session.request(recovery);
        assert.equal(page.status,200,recovery);
        assert.ok(readForm(page.html,'name="usuario"').names.includes("usuario"),recovery);
    }
    const login = await session.request(loginPath,{
        __RequestVerificationToken:session.token(loginPage.html,loginPath), usuario:username, senha:secret, voltar:home+"/"
    });
    assert.equal(login.status,302,home + " login de " + username);
    const context = await session.request(home + "/contexto");
    const {hidden} = readForm(context.html,'name="filial"');
    assert.equal((await session.request(home + "/contexto?handler=Selecionar",hidden)).status,302,home + " seleção de filial");
    return hidden;
}

async function scanShared(session, product) {
    const home = session.base;
    const shared = [
        // A ativação do segundo fator também pode solicitar a senha atual.
        ["/conta", ["confirmar","atual","senha"]],
        ["/conta/perfil", ["Input.Name","Input.Phone","Input.PreferredBranchId"]],
        ["/administracao", ["name","document"]],
        ["/configuracao/aparencia", ["Logo","Input.DisplayName","Input.Color","Input.Description"]],
        ["/equipe/convites/novo", ["Input.Name","Input.Email","Input.Role","Input.Branches","Input.Permissions","Input.Message"]],
        ["/chamados", ["Subject","Category","Priority","Text","Files"]]
    ];
    for (const [route, fields] of shared) {
        const page = await session.request(home + route);
        assert.equal(page.status,200,home + route);
        const form = readForm(page.html, 'name="' + fields[0] + '"');
        for (const key of fields) assert.ok(form.names.includes(key),home + route + " · " + key);
        if (route==="/conta/perfil") {
            assert.ok(form.hidden["Input.Version"],home+" · versão do perfil");
            assert.match(form.markup,/<input[^>]*type="email"[^>]*readonly/);
            assert.ok(page.html.includes('href="'+home+'/conta/seguranca"'));
            console.log(product+" · perfil pessoal, contato, e-mail de leitura e unidade preferida conferidos");
        }
        if (route === "/chamados") {
            assert.match(page.html,/name="q"/);
            assert.match(page.html,/name="status"/);
        }
        if (route === "/administracao")
            for (const pagePath of ["/equipe","/perfis","/permissoes"])
                assert.ok(page.html.includes('href="' + home + pagePath + '"'),home + " · link para " + pagePath);
    }
    const team = await session.request(home + "/equipe");
    assert.equal(team.status,200,home + "/equipe");
    for (const key of ["q","unidade","perfil","situacao"])
        assert.ok(team.html.includes('name="' + key + '"'),home + "/equipe · " + key);
    // O administrador pode consultar o próprio vínculo, mas não pode editá-lo.
    const member = team.html.match(/href="([^" ]+)"[^>]*>(Consultar|Gerenciar acesso)<\/a>/);
    assert.ok(member,home + "/equipe · vínculo da unidade");
    const detailPath = member[1].replaceAll("&amp;","&");
    assert.ok(detailPath.startsWith(home + "/permissoes?") && detailPath.includes("pessoa="),detailPath);
    const grants = await session.request(detailPath);
    assert.equal(grants.status,200,home + "/permissoes");
    assert.ok(grants.html.includes("<th>Permissão</th>"),home + " · permissões do vínculo");
    assert.equal(grants.html.includes(">Editar vínculo</a>"),member[2] === "Gerenciar acesso",home + " · edição do vínculo");
    const roles = await session.request(home + "/perfis");
    assert.equal(roles.status,200,home + "/perfis");
    assert.ok(roles.html.includes('name="unidade"') && roles.html.includes("/permissoes?") && roles.html.includes("Revisar padr"));
    console.log(product + " · dados da empresa, aparência e perfis por unidade verificados");
    const log = await session.request(home + "/auditoria");
    assert.equal(log.status,200,home + "/auditoria");
    for (const key of ["inicio","fim","resultado","formato"])
        assert.ok(log.html.includes('name="' + key + '"'),home + " · auditoria · " + key);
    const date = log.html.match(/name="fim" value="(\d{4}-\d{2}-\d{2})"/)?.[1];
    assert.ok(date,home + " · data da auditoria");
    const audit = await session.request(home + "/auditoria?formato=csv&inicio=" + date + "&fim=" + date + "&resultado=ok");
    assert.equal(audit.status,200,home + " · CSV de auditoria");
    assert.ok(audit.type.startsWith("text/csv") && audit.html.includes("Data;Ação;Resultado;Usuário;Observação"),home + " · cabeçalho do CSV");
    console.log(product + " · consulta de auditoria e CSV filtrado verificados");
    console.log(product + " · login, recuperação, conta, equipe, permissões, convite e suporte verificados");
}

async function withOpticalClinicalSession(admin, verify) {
    const home = admin.base;
    const clinicalPaths = ["receitas", "exames", "receitas-vencidas", "livro-receitas"].map(key => home + "/gestao/" + key);
    const clinician = new Session(admin.origin,"oticas",requestTimeout);
    const technicianUnit = await signIn(clinician,"tecnico",teamPassword);
    const adminContext = readForm((await admin.request(home + "/contexto")).html,'name="filial"').hidden;
    assert.equal((await admin.request(home + "/contexto?handler=Selecionar",{
        ...adminContext, empresa:technicianUnit.empresa, filial:technicianUnit.filial
    })).status,302,"Selecionar a filial do técnico fictício");
    for (const path of clinicalPaths) assert.equal((await admin.request(path)).status,403,path + " sem acesso clínico");
    const team = await admin.request(home + "/equipe?unidade=" + technicianUnit.filial + "&q=tecnico%40tonni.test");
    assert.equal(team.status,200,"Equipe da filial de Óticas");
    const profile = team.html.match(/href="([^" ]+)"[^>]*>Gerenciar acesso<\/a>/)?.[1]?.replaceAll("&amp;","&");
    assert.ok(profile,"Vínculo fictício de Óticas");
    const grant = await admin.request(profile);
    const editPath = grant.html.match(/href="([^" ]+)"[^>]*>Editar vínculo<\/a>/)?.[1]?.replaceAll("&amp;","&");
    assert.ok(editPath,"Formulário para editar o vínculo em Óticas");
    const initial = await admin.request(editPath);
    assert.match(initial.html,/name="Input.Permissions" value="clinico"/);
    const assignment = readForm(initial.html,'name="Input.Version"');
    const permissions = [...assignment.markup.matchAll(/<input\b[^>]*name="Input.Permissions"[^>]*>/g)]
        .map(([tag]) => tag.includes('checked=') ? tag.match(/\bvalue="([^"]+)"/)?.[1] : null).filter(Boolean);
    const changeNeeded = !permissions.includes("clinico");
    async function save(form, access) {
        const fields = new URLSearchParams({...form.hidden,"Input.Role":"Técnico","Input.Active":"true"});
        for (const permission of access) fields.append("Input.Permissions",permission);
        assert.equal((await admin.request(editPath,fields)).status,302,"Salvar vínculo de acesso clínico da filial");
    }
    if (changeNeeded) await save(assignment,[...permissions,"clinico"]);
    try {
        const granted = await admin.request(profile);
        assert.match(granted.html,/Acesso cl(?:í|&#xED;)nico<\/th><td>Concedida/u);
        await verify(clinician);
    } finally {
        if (changeNeeded) {
            const current = await admin.request(editPath);
            await save(readForm(current.html,'name="Input.Version"'),permissions);
        }
    }
    if (changeNeeded) {
        for (const path of clinicalPaths) assert.equal((await clinician.request(path)).status,403,path + " após revogar o acesso clínico");
    }
}

function checkSettingsForm(html, path, marker, fields, actions) {
    const forms = (html.match(/<form\b[^>]*>[\s\S]*?<\/form>/gi) ?? []).filter(form => form.includes(marker));
    assert.equal(forms.length, 1, path + " · formulário " + marker);
    const [form] = forms;
    assert.match(form, /<form\b[^>]*method="post"/i, path + " · gravação");
    for (const field of fields)
        assert.equal(form.split('name="f.' + field + '"').length, 2, path + " · campo " + field);
    for (const action of actions)
        assert.ok(form.includes('name="modo" value="' + action + '"'), path + " · comando " + action);
    console.log(path + " · campos e comandos de configuração conferidos");
}

async function scanCatalog(session, clinical, product) {
    const {resources} = catalog.find(module => module.slug === product);
    let forms = 0;
    let fields = 0;
    let opticalViews = 0;
    let exports = 0;
    const shortcuts = new Set();
    for (const resource of resources) {
        const authorized = clinical && ["receitas", "exames", "livro-receitas", "receitas-vencidas"].includes(resource.key) ? clinical : session;
        const path = session.base + "/gestao/" + resource.key;
        const routine = await authorized.request(path);
        const publicSearch = product === "editais" && ["editais", "atas", "contratos"].includes(resource.key);
        assert.equal(routine.status,publicSearch ? 302 : 200,path);
        if (["advocacia","oticas"].includes(product) && resource.key==="email-proprio") {
            checkSettingsForm(routine.html, path, "data-sender-form", ["email"], ["salvar"]);
            assert.ok(routine.html.includes("data-sender-status"), path + " · estado do remetente");
        } else if (product==="oticas" && resource.key==="regua-pix") {
            checkSettingsForm(routine.html, path, "data-store-settings",
                ["tipo","chave","recebedor","cidade","dias"], ["salvar"]);
        } else if (product==="oticas" && resource.key==="menu-loja") {
            assert.ok(routine.html.includes('name="alvo"'), path + " · destino do menu");
            checkSettingsForm(routine.html, path, "data-menu-edit", ["garantias","retornos"], ["salvar","restaurar"]);
        } else if (product==="oticas" && resource.key==="atendimento-dia") {
            for (const field of ["dia","pessoa","de","ate","minutos"])
                assert.ok(routine.html.includes('name="'+field+'"'),path+" · filtro "+field);
            for (const key of ["agenda","fila-balcao"])
                assert.ok(routine.html.includes('href="'+session.base+'/gestao/'+key+'/novo"'),path+" · abrir "+key);
            const day=await authorized.request(path+"?dia=2026-12-14&de=09:15&ate=14:15&minutos=45");
            assert.equal(day.status,200);
            for (const value of ["2026-12-14","09:15","14:15","45"])
                assert.ok(day.html.includes('value="'+value+'"'),path+" · filtro aplicado "+value);
            console.log("Óticas · horários e fila, filtros do dia e atalhos da agenda e do balcão conferidos.");
        } else if (product==="oticas" && !resource.create &&
            !["integracao-eventos","historico-sms","renegociacoes","historico-arquivos"].includes(resource.key)) {
            assert.ok(routine.html.includes('data-optical="'+resource.key+'"'),path+" · consulta especializada");
            const api=await authorized.request(session.base+"/api/v1/gestao/"+resource.key+"/indicadores");
            assert.equal(api.status,200,path+" · indicadores");
            const view=JSON.parse(api.html);
            assert.equal(view.key,resource.key);
            assert.ok(view.rows.every(r=>r.cells.length===view.columns.length),path+" · colunas");
            opticalViews++;
            if (view.columns.length) {
                const csv=await authorized.request(path+"?csv=1");
                assert.equal(csv.status,200,path+" · CSV");
                assert.match(csv.type,/^text\/csv/);
                assert.equal(csv.html.trimEnd().split(/\r?\n/).length,view.rows.length+1,path+" · linhas exportadas");
                exports++;
            }
            if (resource.key==="painel-loja" || resource.key==="relatorios") {
                for (const link of [...view.cards,...view.periods,...view.links]) shortcuts.add(link.url);
            }
        }
        if (!resource.create) continue;
        const create = await authorized.request(path + "/novo");
        assert.equal(create.status,200,path + "/novo");
        const controls = readForm(create.html,'name="company"').names;
        for (const field of resource.fields.filter(field => !field.calculated)) {
            assert.equal(controls.filter(name => name === "f." + field.key).length, 1,
                path + " · campo ausente ou duplicado · " + field.key);
            fields++;
        }
        for (const group of resource.groups ?? []) {
            if (group.key === "pedidosOnda") {
                assert.match(create.html,/data-wave-picker/,path + " · seleção em lote dos pedidos");
                const eligible = await authorized.request(path + "/novo?handler=WaveOrders");
                assert.equal(eligible.status,200,path + " · consulta de pedidos elegíveis");
                const first = JSON.parse(eligible.html);
                assert.ok(Array.isArray(first.rows));
                if (first.hasMore) {
                    const next = await authorized.request(path + "/novo?handler=WaveOrders&page=2");
                    assert.equal(next.status, 200, path + " · segunda página de pedidos");
                    const added = JSON.parse(next.html).rows;
                    const ids = new Set(first.rows.map(order => order.id));
                    assert.ok(added.length > 0 && added.every(order => !ids.has(order.id)),
                        "A segunda página precisa trazer novos pedidos elegíveis para a onda");
                }
                fields += group.fields.length;
                continue;
            }
            for (const field of group.fields.filter(field => field.kind !== "file")) {
                assert.equal(controls.filter(name => name === `g.${group.key}.INDEX.${field.key}`).length, 1,
                    path + " · campo da grade ausente ou duplicado · " + group.key + "." + field.key);
                fields++;
            }
        }
        forms++;
    }
    if (product==="oticas") {
        assert.equal(opticalViews,25);
        assert.equal(exports,23);
        assert.ok(shortcuts.size>=30);
        for (const url of shortcuts) {
            const path=session.base+"/gestao/"+url;
            assert.equal((await session.request(path)).status,200,path+" · atalho do painel ou relatório");
        }
        console.log(`Óticas · ${opticalViews} consultas com API, ${exports} exportações CSV e ${shortcuts.size} atalhos conferidos`);
    }
    console.log(`${product} · ${resources.length} rotinas, ${forms} formulários e ${fields} controles conferidos`);
}

async function prepareChargingDevice(session) {
    const code = randomUUID().slice(0,8);
    async function create(key,data) {
        const path = session.base + "/gestao/" + key + "/novo";
        const {hidden} = readForm((await session.request(path)).html,'name="company"');
        const response = await session.request(path,{...hidden,...Object.fromEntries(Object.entries(data).map(([k,v])=>["f."+k,v]))});
        assert.equal(response.status,302,path);
        const id = response.location.split("/").at(-1);
        assert.match(id,/^[0-9a-f-]{36}$/);
        return {id,company:hidden.company,branch:hidden.branch};
    }
    const site = await create("estacoes",{nome:"Estação Centro " + code,endereco:"Alameda de testes",cidade:"Contagem",
        latitude:"-19.94",longitude:"-44.05",codigo:code});
    const tariff = await create("tarifas",{nome:"Tarifa " + code,valor:"2.20"});
    const port = await create("conectores",{nome:"Ponto " + code,tipo:"CCS2",tarifa:tariff.id,estacao:site.id,potencia:"50",status:"Disponível"});
    await writeFile(join(work,"recarga-dispositivo.json"),JSON.stringify({company:port.company,branch:port.branch,
        connector:port.id,station:site.id,code}),{mode:0o600});
    console.log("Recarga · conector fictício cadastrado para o ensaio OCPP local.");
}

async function withWeb(product, mode, task) {
    const reservation = createServer();
    reservation.listen(0, "127.0.0.1");
    await once(reservation, "listening");
    const {port} = reservation.address();
    await new Promise(resolve => reservation.close(resolve));
    const origin = "http://127.0.0.1:" + port;
    const child = spawn("dotnet",[join(artifacts,"bin","Tonni.Web","debug","Tonni.Web.dll")],{
        cwd:root, windowsHide:true, stdio:["ignore","pipe","pipe"], env:{
            ...process.env, DOTNET_ENVIRONMENT:"Development", ASPNETCORE_ENVIRONMENT:"Development", ASPNETCORE_URLS:origin,
            Tonni__Product:product, Tonni__ExpansionMode:mode, Tonni__PublicOrigin:origin,
            Tonni__Database:connections[product]?.App, Tonni__KeyDirectory:join(work,"http-keys",product || "catalogo"),
            Tonni__S3Endpoint:"http://127.0.0.1:58333", Tonni__S3AccessKey:"teste-local", Tonni__S3SecretKey:"teste-local-sem-provedor",
        },
    });
    const exit = new Promise(resolve => child.once("close", resolve));
    let diagnostics = "";
    const collect = bytes => { diagnostics = (diagnostics + bytes.toString()).slice(-6000); };
    child.stdout.on("data",collect);
    child.stderr.on("data",collect);
    try {
        const readyPath = (product ? "/" + product : "") + "/saude";
        const deadline = Date.now() + 120000;
        while (true) {
            if (child.exitCode !== null || Date.now() >= deadline)
                throw Error("A instância local não iniciou para " + (product || "catálogo") + "\n" + diagnostics);
            const response = await fetch(origin + readyPath,{signal:AbortSignal.timeout(8000)}).catch(() => null);
            if (response?.ok) break;
            await new Promise(resolve => setTimeout(resolve,250));
        }
        await task(origin);
    } finally {
        child.kill();
        await exit;
    }
}

await mkdir(work,{recursive:true});
for (const [mode,count] of [["",8],["homologacao",15]]) {
    await withWeb("",mode,async origin => {
        const html = await (await fetch(origin + "/")).text();
        assert.equal([...html.matchAll(/class="product-card"/g)].length,count,"Itens do catálogo");
    });
}
console.log("Catálogo padrão com oito entradas e catálogo de homologação com 15.");

for (const product of products) {
    assert.ok(connections[product]?.App,"Conexão de teste ausente para " + product);
    await withWeb(product,"homologacao",async origin => {
        const session = new Session(origin,product,requestTimeout);
        const home = "/" + product;
        const loginPath = home + "/login";
        const list = home + "/gestao/" + pages[product];
        const anonymous = await session.request(list);
        assert.equal(anonymous.status,302,product + " autenticação");
        assert.ok(anonymous.location.startsWith(loginPath));
        const api = await session.request(home + "/api/v1/gestao/" + pages[product]);
        assert.equal(api.status,401,product + " API anônima");
        if (product === "editais") {
            const notices=await session.request(home + "/consulta");
            assert.match(notices.html,/Busca de editais/);
            for(const key of ["objeto","processo","orgao","municipio","situacao","prazo","ordem"])
                assert.ok(notices.html.includes('name="'+key+'"'),"Filtro de editais "+key);
            assert.equal((await session.request(home + "/consulta?buscar=true&ordem=ignorada")).status,400);
            const priceRecords=await session.request(home + "/consulta?tipo=atas");
            assert.equal(priceRecords.status,200);
            const heading=priceRecords.html.match(/<h1>([^<]+)<\/h1>/)?.[1].replace(/&#x([0-9a-f]+);/gi,(_,code)=>String.fromCodePoint(parseInt(code,16)));
            assert.equal(heading,"Atas de registro de preços");
            assert.match((await session.request(home + "/consulta?tipo=contratos")).html,/Contratos e empenhos/);
            const {verifyPublicProcurement}=await import("./local-http-procurement.mjs");
            await verifyPublicProcurement(session,home,process.env.TONNI_TEST_PUBLIC_PROCUREMENT==="1");
            if (liveTenders) {
                const query = home + "/consulta?inicio=2026-06-01&fim=2026-06-02&modalidade=6&buscar=true&prazo=encerrado&ordem=recente";
                const published = await session.request(query);
                assert.equal(published.status,200,"Consulta histórica no PNCP e no Compras.gov.br");
                assert.match(published.html,/\d{14}-1-\d+\/2026/,"Identificador PNCP retornado na página");
                const detailLink = published.html.match(/href="(\/editais\/consulta\/\d{14}\/2026\/\d+[^" ]*)"/)?.[1];
                if (!detailLink) console.log("Primeira rota publicada",published.html.match(/<a\s+[^>]*>Consultar documentos e itens<\/a>/)?.[0]?.slice(0,360) ?? "sem rota");
                assert.ok(detailLink,"Link para a contratação e seus documentos");
                assert.ok(detailLink.includes("prazo=encerrado") && detailLink.includes("ordem=recente"));
                const tender = await session.request(detailLink.replaceAll("&amp;","&"));
                if (tender.status===503) {
                    assert.match(tender.html,/<p role="alert">O PNCP est[^<]*indispon[^<]*contrata[^<]*<\/p>/);
                    assert.ok(!tender.html.includes("Abrir contratação no PNCP"),"Detalhe indisponível não pode exibir dados inventados");
                }
                const back=tender.html.match(/href="([^"]+)">Voltar à busca/)?.[1];
                assert.ok(back?.includes("prazo=encerrado") && back.includes("ordem=recente"),"Voltar ao filtro de prazo e ordenação");
                const exported = await session.request(query + "&csv=true");
                assert.equal(exported.status,200,"Exportação da consulta histórica");
                assert.match(exported.type,/^text\/csv/);
                assert.match(exported.html,/Identificador;Objeto;Órgão/);
                assert.match(exported.html,/Processo;Situação;Publicação;Encerramento/);
                const ids=[...published.html.matchAll(/<p>(\d{14}-1-\d+\/2026) · /g)].map(match=>match[1]);
                assert.ok(ids.length>0);
                if (tender.status===503)
                    console.log("Editais · PNCP indisponível no detalhe (503). Aviso, retorno com prazo e ordem e sequência do CSV conferidos.");
                assert.equal(tender.status,200,"Detalhe público de uma contratação retornada");
                assert.deepEqual([...exported.html.matchAll(/^"(\d{14}-1-\d+\/2026)";/gm)].map(match=>match[1]),ids);
                console.log("Editais · prazo encerrado, ordem de publicação, retorno do detalhe e sequência dos identificadores no CSV conferidos.");
                const ata = await session.request(home + "/consulta?tipo=atas&inicio=2025-06-01&fim=2025-06-01&cnpj=00059311000126&buscar=true");
                assert.equal(ata.status,200,"Consulta histórica de atas do PNCP");
                assert.match(ata.html,/00059311000126-1-\d+\/\d{4}-\d+/u,"Ata vinculada ao órgão informado");
                const contracts = await session.request(home + "/consulta?tipo=contratos&inicio=2025-06-01&fim=2025-06-02&cnpj=46377800000127&csv=true");
                assert.equal(contracts.status,200,"Exportação de contratos do PNCP");
                assert.match(contracts.type,/^text\/csv/);
                assert.match(contracts.html,/46377800000127-2-\d+\/2025/u,"Contrato vinculado ao órgão informado");
                console.log("Editais · consulta pública online com identificador, detalhe da contratação, CSV de editais, atas e CSV de contratos verificados.");
            }
        }
        if (password) {
            await signIn(session,"admin",password);
            if (product==="logistica" && process.env.TONNI_TEST_WAREHOUSE==="1") {
                const { verifyWarehouseCrud }=await import("./local-http-warehouse.mjs");
                await verifyWarehouseCrud(session);
            }
            if (["advocacia","recarga"].includes(product) && process.env.TONNI_TEST_EXTENDED_CRUD==="1") {
                const { verifyExtendedCrud }=await import("./local-http-extended.mjs");
                await verifyExtendedCrud(session);
            }
            if (product==="oticas" && process.env.TONNI_TEST_OPTICAL_CRUD==="1") {
                const { verifyOpticalCrud }=await import("./local-http-optical.mjs");
                await withOpticalClinicalSession(session,clinical=>verifyOpticalCrud(session,clinical));
            }
            if (scanAll) {
                await scanShared(session,product);
                if (product === "recarga" && process.env.TONNI_TEST_CHARGING_DEVICE === "1") await prepareChargingDevice(session);
                if (product === "oticas") await withOpticalClinicalSession(session, clinical => scanCatalog(session,clinical,product));
                else await scanCatalog(session,null,product);
                if (product === "contabilidade") await verifyAccountingCrud(session,catalog.find(item => item.slug === product));
                if (product === "logistica") await verifyFleetCrud(session,catalog.find(item => item.slug === product));
            }
            const directory = await session.request(list);
            assert.equal(directory.status,200,product + " lista autenticada");
            assert.match(directory.html,/Novo registro/);
            const form = await session.request(list + "/novo");
            assert.equal(form.status,200,product + " cadastro");
            const initial = readForm(form.html,'name="company"');
            assert.ok(initial.names.includes("f.nome"));
            if (product === "contabilidade") {
                const account = await session.request(home + "/gestao/contas/novo");
                assert.equal(account.status,200,"Formulário do plano de contas");
                const accountFields = readForm(account.html,'name="company"');
                assert.ok(accountFields.names.includes("f.tipoConta") && accountFields.names.includes("f.contaSuperior"));
                const trialBalance = await session.request(home + "/gestao/balancete");
                assert.equal(trialBalance.status,200,"Balancete");
                assert.match(trialBalance.html,/<th>D(?:é|&#xE9;)bito<\/th>/);
                assert.match(trialBalance.html,/<th>Cr(?:é|&#xE9;)dito<\/th>/);
            }
            const suffix = randomUUID().slice(0,8);
            const name = "Cadastro HTTP " + suffix;
            const fields = { ...requiredFields[product], "f.nome": name };
            const created = await session.request(list + "/novo",{...initial.hidden,...fields});
            assert.equal(created.status,302,product + " cadastro");
            const filters = "?q=" + suffix + "&p=1";
            const safeFilters = filters.replace("&", "&amp;");
            const filteredList = list + filters;
            const detail = await session.request(created.location + filters);
            assert.ok(detail.html.includes(name));
            assert.ok(detail.html.includes(`href="${list + safeFilters}">Voltar à lista`));
            assert.match(detail.html,/>Editar<\/a>/);
            assert.match(detail.html,/href="#excluir">Excluir<\/a>/);
            assert.match(detail.html,/Excluir registro/);
            assert.ok((await session.request(filteredList)).html.includes(created.location + safeFilters + "#excluir"),"Excluir na coluna de ações");
            const editPath = created.location + "/editar" + filters;
            const editing = await session.request(editPath);
            assert.ok(editing.html.includes(`href="${created.location + safeFilters}">Cancelar`));
            const editingForm = readForm(editing.html,'name="company"');
            const saved = await session.request(editPath,{...editingForm.hidden,...fields,"f.nome":name + " revisado"});
            assert.equal(saved.status,302,product + " edição");
            assert.equal(saved.location, created.location + filters,"Editar preserva busca e página");
            const updated = await session.request(saved.location);
            assert.ok(updated.html.includes(name + " revisado"));
            const deletion = readForm(updated.html,'>Confirmar exclusão</button>');
            const destination = deletion.markup.match(/<form\b[^>]*\baction="([^"]+)"/i)?.[1]?.replaceAll("&amp;","&");
            assert.ok(destination?.includes("arquivar"),"Ação de exclusão ligada ao registro");
            const removed = await session.request(destination,deletion.hidden);
            assert.equal(removed.status,302,product + " exclusão");
            assert.equal(removed.location, filteredList,"Excluir volta para a lista filtrada");
            assert.ok(!(await session.request(filteredList)).html.includes(name));
            console.log("CRUD "+product+" · "+pages[product]);
        }
    });
    console.log(product + (password ? " · cadastro, consulta, edição e exclusão autenticados" : " · portas públicas e acesso restrito"));
}
