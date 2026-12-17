import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { totp } from "./totp.mjs";
import { readFile, readdir } from "node:fs/promises";
import { join } from "node:path";

const origin = process.env.TONNI_QA_AUTH_ORIGIN ?? "http://localhost:5200";
const pickup = process.env.TONNI_QA_EMAIL;
const twoFactorEnabled = process.env.TONNI_QA_TWO_FACTOR === "true";
assert.equal(new URL(origin).hostname, "localhost");
assert.notEqual(new URL(origin).port, "5100", "Execute contra a instalação de teste isolada.");
assert.ok(pickup, "Informe TONNI_QA_EMAIL.");
const segments = (process.env.TONNI_QA_SEGMENTS ?? "seguranca,sst,extintores,climatizacao,dedetizacao,agua-e-gas,energia-solar,locacao").split(",");

class Browser {
    cookies = new Map();
    async get(path, method = "GET", data, headers = {}) {
        const url = new URL(path, origin);
        assert.equal(url.origin, origin, "Destino inesperado");
        const matching = [...this.cookies].filter(([key]) => {
            const route = key.split("|")[0];
            return url.pathname === route || url.pathname.startsWith(route.endsWith("/") ? route : route + "/");
        }).map(([, cookie]) => cookie).join("; ");
        const response = await fetch(url, {
            method, headers: { Cookie: matching, ...headers }, body: data === undefined ? undefined
                : headers["Content-Type"] === "application/json" ? JSON.stringify(data) : new URLSearchParams(data),
            redirect: "manual", signal: AbortSignal.timeout(15000)
        });
        for (const raw of response.headers.getSetCookie()) {
            const [cookie] = raw.split(";");
            const route = raw.match(/;\s*path=([^;]+)/i)?.[1] ?? "/";
            const [name, value] = cookie.split("=");
            if (!value || /max-age=0/i.test(raw)) this.cookies.delete(route + "|" + name);
            else this.cookies.set(route + "|" + name, cookie);
        }
        return { status: response.status, location: response.headers.get("location"), text: await response.text() };
    }

    async submit(path, fields, pagePath = path) {
        const page = await this.get(pagePath);
        const token = page.text.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/i)?.[1];
        assert.ok(token, "Formulário sem proteção em " + pagePath.split("?")[0]);
        const form = new URLSearchParams({ __RequestVerificationToken: token });
        for (const [key,value] of Object.entries(fields)) {
            for (const item of Array.isArray(value) ? value : [value]) form.append(key,item);
        }
        return this.get(path, "POST", form);
    }
}

async function signIn(browser, slug, login, password, privileged, backup) {
    const base = "/" + slug;
    const start = await browser.submit(base + "/login", { usuario: login, senha: password, voltar: base + "/" });
    assert.equal(start.status, 302, slug + " entrada");
    if (!twoFactorEnabled || !privileged) {
        assert.equal(start.location, base + "/", slug + " entrada direta");
        return [];
    }
    assert.ok(start.location?.startsWith(base + "/login/verificacao"), slug + " deve exigir MFA");
    assert.equal((await browser.get(base + "/api/v1/contexto")).status, 401, slug + " MFA pendente");
    const page = await browser.get(start.location);
    const secret = page.text.match(/<code>([A-Z2-7]{32})<\/code>/)?.[1];
    assert.ok(backup || secret, slug + " chave para configurar o segundo fator");
    const result = await browser.submit(start.location, { codigo: backup ?? totp(secret), voltar: base + "/" });
    assert.equal(result.status, backup ? 302 : 200, slug + " segundo fator");
    if (backup) return [];
    const codes = [...result.text.matchAll(/<code>([A-F0-9]{32})<\/code>/g)].map(match => match[1]);
    assert.equal(codes.length, 10, slug + " códigos de recuperação");
    return codes;
}

function unpackMail(raw) {
    const [, body] = raw.split(/\r?\n\r?\n/, 2);
    if (/Content-Transfer-Encoding:\s*base64/i.test(raw)) return Buffer.from(body.replace(/\s/g, ""), "base64").toString("utf8");
    return body.replace(/=\r?\n/g, "").replace(/=([0-9A-F]{2})/g, (_, hex) => String.fromCharCode(parseInt(hex, 16)));
}

async function linkInMail(slug, route, recipient) {
    const dir = join(pickup, slug);
    for (let attempt = 0; attempt < 30; attempt++) {
        const files = await readdir(dir).catch(() => []);
        for (const file of files) {
            const raw = await readFile(join(dir, file), "utf8");
            if (!raw.includes(recipient)) continue;
            const match = unpackMail(raw).match(/http:\/\/localhost:\d+\/[a-z-]+\/[a-z-]+\?codigo=[0-9A-F]{64}/)?.[0];
            if (match && new URL(match).pathname.endsWith(route)) return match;
        }
        await new Promise(resolve => setTimeout(resolve, 500));
    }
    throw new Error("Mensagem de teste não encontrada para " + slug + " " + route);
}

for (const slug of segments) {
    const base = "/" + slug;
    const admin = new Browser();
    const recoveryCodes = await signIn(admin, slug, "admin", "123", true);
    const dashboard = await admin.get(base + "/");
    assert.equal(dashboard.status, 200, slug + " painel");
    assert.ok(dashboard.text.includes("Visão geral"));
    const context = await admin.get(base + "/api/v1/contexto");
    assert.equal(context.status, 200, slug + " sessão na API");
    const contextData = JSON.parse(context.text);
    if (!twoFactorEnabled) {
        const account = await admin.get(base + "/conta");
        assert.equal(account.status, 200, slug + " minha conta");
        assert.ok(!account.text.includes("Verificação em duas etapas"), slug + " configuração desabilitada");
        assert.equal((await admin.submit(base + "/conta?handler=Configurar", {}, base + "/conta")).status, 404);
        assert.equal((await admin.submit(base + "/conta?handler=Renovar", {}, base + "/conta")).status, 404);
        const stale = await new Browser().get(base + "/login/verificacao");
        assert.equal(stale.status, 302, slug + " redirecionamento do desafio antigo");
        assert.equal(stale.location, base + "/login", slug + " volta à tela de login");
    }
    assert.equal((await admin.get(base + "/api/v1/campo/fila")).status, 200, slug + " campo");
    assert.equal((await admin.get(base + "/api/v1/ordens", "GET", undefined, {
        "X-Tonni-Empresa": randomUUID(), "X-Tonni-Filial": randomUUID()
    })).status, 403, slug + " filial alheia");
    const other = slug === "sst" ? "seguranca" : "sst";
    assert.equal((await admin.get("/" + other + "/api/v1/contexto")).status, 401, slug + " isolamento entre produtos");
    assert.equal((await admin.get(base + "/api/v1/ordens", "POST", undefined, { Authorization: "Bearer invalido" })).status, 400,
        slug + " CSRF exigido mesmo com cabeçalho");
    if (slug === "sst") {
        assert.ok(!JSON.stringify(contextData).includes('"clinico"'), "Administrador sem direito clínico");
        if (!twoFactorEnabled) {
            const clinician = new Browser();
            await signIn(clinician, slug, "clinico", "Tonni-Demo!2026", true);
            const clinicalContext = await clinician.get(base + "/api/v1/contexto");
            assert.equal(clinicalContext.status, 200, "Sessão clínica por senha");
            assert.ok(JSON.stringify(JSON.parse(clinicalContext.text)).includes('"clinico"'), "Direito clínico decorrente da permissão concedida");
        }
    }

    const support = new Browser();
    await signIn(support, slug, "suporte", "Tonni-Demo!2026", true);
    assert.equal((await support.get(base + "/atendimento")).status, 200, slug + " fila de suporte");
    assert.equal((await admin.get(base + "/atendimento")).status, 403, slug + " fila reservada");

    const stamp = randomUUID().slice(0, 8);
    const email = "convite-" + stamp + "@tonni.test";
    const targets = contextData.units.filter(unit=>unit.companyId===contextData.current.companyId && unit.role==="Administrador" && unit.active).slice(0,2);
    assert.equal(targets.length,2,slug+" matriz e filial autorizadas no teste");
    const operation = randomUUID();
    const api = base+"/api/v1";
    const apiHeaders = {"Content-Type":"application/json","X-Tonni-CSRF":contextData.csrf};
    const invited = await admin.submit(base+"/equipe/convites/novo",{"Input.Email":email,"Input.Name":"Pessoa fictícia QA",
        "Input.Role":"Técnico","Input.Permissions":"operacao","Input.Branches":targets.map(unit=>unit.branchId),
        "Input.Message":"Convite fictício para a matriz e a filial.","Input.Operation":operation});
    assert.equal(invited.status, 302, slug + " criação de convite");
    const repeat = await admin.get(api+"/equipe/convites","POST",{email,name:"Pessoa fictícia QA",role:"Técnico",permissions:["operacao"],
        branches:targets.map(unit=>unit.branchId),message:"Convite fictício para a matriz e a filial.",operation},apiHeaders);
    assert.equal(repeat.status,201,slug+" reenvio da mesma operação");
    assert.equal(JSON.parse(repeat.text).id,operation);
    const matchingInvites = JSON.parse((await admin.get(api+"/equipe/convites?q="+email)).text);
    assert.equal(matchingInvites.length,1,slug+" envio único por operação");
    assert.deepEqual(matchingInvites[0].branches.sort(),targets.map(unit=>unit.branchId).sort());
    const invitation = await linkInMail(slug, "ativar", email);
    const user = new Browser();
    const code = new URL(invitation).searchParams.get("codigo");
    const initial = "Senha fictícia de teste longa!";
    const nextPassword = "Outra senha fictícia longa!";
    const acceptance = { codigo: code, usuario: "convite-" + stamp, nome: "Pessoa de teste", senha: initial, confirmar: initial };
    const accepted = await Promise.all([user.submit(invitation,acceptance),new Browser().submit(invitation,acceptance)]);
    assert.deepEqual(accepted.map(result=>result.status).sort(),[200,302],slug + " aceite simultâneo cria um conjunto de vínculos");
    await signIn(user, slug, email, initial, false);
    const permitted = await user.get(api+"/contexto");
    assert.equal(permitted.status, 200, slug + " convidado autenticado");
    assert.deepEqual(JSON.parse(permitted.text).units.map(unit=>unit.branchId).sort(),targets.map(unit=>unit.branchId).sort());
    const userContext = JSON.parse(permitted.text);
    const ownHeaders = {"Content-Type":"application/json","X-Tonni-CSRF":userContext.csrf};
    const profileApi = api+"/conta/perfil";
    const profilePage = base+"/conta/perfil";
    const originalProfile = JSON.parse((await user.get(profileApi)).text);
    const preferred = targets.find(unit=>unit.branchId!==userContext.current.branchId);
    assert.ok(preferred);
    const updatedProfile = {name:"Perfil fictício "+stamp,phone:"+55 (31) 99999-0000",preferredBranchId:preferred.branchId,version:originalProfile.version};
    assert.equal((await user.get(profileApi,"PUT",{...updatedProfile,preferredBranchId:randomUUID()},ownHeaders)).status,400);
    const savedProfile = await user.submit(profilePage,{"Input.Name":updatedProfile.name,"Input.Phone":updatedProfile.phone,
        "Input.PreferredBranchId":preferred.branchId,"Input.Version":originalProfile.version});
    assert.equal(savedProfile.status,302, savedProfile.text.slice(0,250));
    assert.equal((await user.get(profileApi,"PUT",updatedProfile,ownHeaders)).status,409);
    assert.equal(JSON.parse((await user.get(profileApi)).text).phone,"+5531999990000");
    assert.ok((await user.get(profilePage)).text.includes("Perfil fict"));
    const secondSession = new Browser();
    await signIn(secondSession, slug, email, initial, false);
    assert.equal(JSON.parse((await secondSession.get(api+"/contexto")).text).current.branchId,preferred.branchId);
    const sessions = JSON.parse((await secondSession.get(api+"/conta/sessoes")).text);
    const secondId = sessions.find(row=>row.current).id;
    assert.equal((await admin.get(api+"/conta/sessoes/"+secondId+"/encerrar","POST",undefined,apiHeaders)).status,404);
    const security = base+"/conta/seguranca";
    assert.ok((await user.get(security)).text.includes("Encerrar sess"));
    assert.equal((await user.submit(security+"?handler=Encerrar",{id:secondId},security)).status,302);
    assert.equal((await secondSession.get(api+"/contexto")).status,401,slug+" sessão de outro navegador foi encerrada");
    assert.equal((await user.get(api+"/contexto")).status,200,slug+" sessão atual permanece válida");
    assert.equal((await user.get(base+"/notificacoes")).status,200,slug+" caixa de avisos pessoal");
    assert.equal((await user.get(api+"/notificacoes/ler","POST",undefined,ownHeaders)).status,204,slug+" leitura em lote com conta do produto");
    assert.equal((await user.get(api+"/equipe")).status,403,slug+" administração reservada");
    const members = JSON.parse((await admin.get(api+"/equipe?q="+email)).text);
    assert.equal(members.length,2);
    assert.equal(members[0].account,members[1].account,slug+" um login para os dois vínculos");
    const changed = members[0];
    const memberScope = {"X-Tonni-Empresa":contextData.current.companyId,"X-Tonni-Filial":changed.branch};
    const otherScope = {"X-Tonni-Empresa":contextData.current.companyId,"X-Tonni-Filial":members[1].branch};
    const grant = {role:"Técnico",permissions:["operacao","relatorios"],active:true,version:changed.version,note:"Concessao QA "+stamp};
    const edit = base+"/permissoes/"+changed.id+"/editar";
    const input = {"Input.Role":grant.role,"Input.Permissions":grant.permissions,"Input.Active":"true","Input.Version":grant.version,"Input.Note":grant.note};
    const preview = await admin.submit(edit+"?handler=Revisar",input,edit);
    assert.equal(preview.status,200);
    assert.match(preview.text,/Acesso proposto/);
    assert.equal(JSON.parse((await admin.get(api+"/equipe/"+changed.id)).text).version,changed.version);
    assert.equal((await admin.submit(edit,input)).status,302);
    assert.equal((await admin.get(api+"/equipe/"+changed.id,"PUT",grant,apiHeaders)).status,409);
    const report = api+"/relatorios?from=2026-11-01&to=2026-11-30";
    assert.equal((await user.get(report, "GET",undefined,memberScope)).status,200);
    assert.equal((await user.get(report, "GET",undefined,otherScope)).status,403);
    assert.equal((await admin.get(api+"/equipe/"+changed.id,"PUT",{...grant,active:false,version:changed.version+1},apiHeaders)).status,204);
    assert.equal((await user.get(api+"/ordens", "GET",undefined,memberScope)).status,403);
    assert.equal((await user.get(api+"/notificacoes","GET",undefined,memberScope)).status,403);
    assert.equal((await user.get(api+"/notificacoes","GET",undefined,otherScope)).status,200);
    assert.equal((await user.get(api+"/ordens", "GET",undefined,otherScope)).status,200);
    assert.equal((await admin.get(api+"/equipe/"+changed.id,"PUT",{...grant,version:changed.version+2},apiHeaders)).status,204);
    assert.equal((await user.get(report,"GET",undefined,memberScope)).status,200);

    const recovery = new Browser();
    assert.equal((await recovery.submit(base + "/esqueci-a-senha?handler=Solicitar", { usuario: email })).status, 200);
    const reset = await linkInMail(slug, "esqueci-a-senha", email);
    const recoverCode = new URL(reset).searchParams.get("codigo");
    const resetForm = { codigo: recoverCode, senha: nextPassword, confirmar: nextPassword };
    const resetAction = base + "/esqueci-a-senha?handler=Redefinir";
    const simultaneous = await Promise.all([
        recovery.submit(resetAction, resetForm, reset), new Browser().submit(resetAction, resetForm, reset)
    ]);
    assert.deepEqual(simultaneous.map(result => result.status).sort(), [200, 302], slug + " consumo único");
    assert.equal((await user.get(base + "/api/v1/contexto")).status, 401, slug + " sessão revogada após redefinição");
    await signIn(recovery, slug, email, nextPassword, false);
    assert.equal((await recovery.submit(base + "/conta?handler=Alterar", {
        atual: nextPassword, senha: initial, confirmar: initial
    }, base + "/conta")).status, 302);
    assert.equal((await recovery.get(base + "/api/v1/contexto")).status, 401, slug + " sessão revogada após troca de senha");

    if (slug === "seguranca") {
        await signIn(recovery,slug,email,initial,false);
        const updatedEmail = "alterado-"+stamp+"@tonni.test";
        const emailPage = base+"/conta/email";
        const requested = await recovery.submit(emailPage+"?handler=Solicitar",{email:updatedEmail,senhaAtual:initial},emailPage);
        assert.ok(requested.text.includes("30 minutos"),requested.text.slice(0,320));
        assert.equal(JSON.parse((await recovery.get(profileApi)).text).email,email);
        const link = await linkInMail(slug,"confirmar-email",updatedEmail);
        const confirmation = new URL(link).searchParams.get("codigo");
        assert.equal((await admin.submit(base+"/confirmar-email?handler=Confirmar",{codigo:confirmation},link)).status,200);
        assert.equal(JSON.parse((await recovery.get(profileApi)).text).email,email);
        const confirmed = await recovery.submit(base+"/confirmar-email?handler=Confirmar",{codigo:confirmation},link);
        assert.equal(confirmed.status,302,confirmed.text.slice(0,320));
        assert.equal((await recovery.get(api+"/contexto")).status,401);
        await signIn(recovery,slug,updatedEmail,initial,false);
        const updated = JSON.parse((await recovery.get(profileApi)).text);
        assert.equal(updated.email,updatedEmail);
        assert.equal(updated.emailVerified,true);
        assert.equal((await recovery.submit(base+"/confirmar-email?handler=Confirmar",{codigo:confirmation},link)).status,200);
        console.log("seguranca · alteração confirmada por e-mail de teste e revogação de sessões conferidas");
    }

    assert.equal((await admin.submit(base + "/contexto?handler=Sair", {}, base + "/")).status, 302);
    assert.equal((await admin.get(base + "/api/v1/contexto")).status, 401, slug + " encerramento da sessão");
    await signIn(admin, slug, "admin", "123", true, recoveryCodes[0]);
    assert.equal((await admin.get(base + "/api/v1/contexto")).status, 200, slug + " nova sessão");
    console.log(slug + " · " + (twoFactorEnabled ? "entrada em duas etapas" : "entrada direta") + ", perfil, unidade preferida, sessões, concessão, recuperação e isolamento");
}
