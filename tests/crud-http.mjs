import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { execFileSync } from "node:child_process";
import { unlink, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { crc32, inflateRawSync } from "node:zlib";

const origin = process.env.TONNI_QA_AUTH_ORIGIN ?? "http://localhost:5200";
assert.equal(new URL(origin).hostname, "localhost");
assert.notEqual(new URL(origin).port, "5100", "Use o ambiente isolado de teste.");
const products = ["extintores","sst","climatizacao","seguranca","dedetizacao","agua-e-gas","energia-solar","locacao"];
const targets = process.env.TONNI_QA_SEGMENTS?.split(",") ?? products;

class Client {
    cookies = new Map();
    csrf;

    async ask(path, status, method = "GET", body, headers = {}) {
        const url = new URL(path, origin);
        assert.equal(url.origin, origin);
        const cookies = [...this.cookies].filter(([key]) => {
            const scope = key.split("|")[0];
            return url.pathname === scope || url.pathname.startsWith(scope.endsWith("/") ? scope : scope + "/");
        }).map(([, pair]) => pair);
        const json = body && !(body instanceof URLSearchParams) && !(body instanceof FormData) && !ArrayBuffer.isView(body);
        const response = await fetch(url, { method, redirect:"manual", signal:AbortSignal.timeout(12000),
            headers:{ Cookie:cookies.join("; "), ...(json ? {"Content-Type":"application/json"} : {}),
                ...(this.csrf ? {"X-Tonni-CSRF":this.csrf} : {}), ...headers },
            body:json ? JSON.stringify(body) : body });
        for (const raw of response.headers.getSetCookie()) {
            const pair = raw.split(";")[0];
            const scope = raw.match(/;\s*path=([^;]+)/i)?.[1] ?? "/";
            this.cookies.set(scope + "|" + pair.split("=")[0], pair);
        }
        if (response.ok && /wordprocessingml\.document|spreadsheetml\.sheet/.test(response.headers.get("content-type") ?? "")) {
            assert.equal(response.status, status, method + " " + url.pathname);
            return Buffer.from(await response.arrayBuffer());
        }
        const text = await response.text();
        const message = method + " " + url.pathname + " · " + text.slice(0,250);
        if (Array.isArray(status)) assert.ok(status.includes(response.status), `${message} · HTTP ${response.status}`);
        else assert.equal(response.status, status, message);
        if (response.status === 302) return response.headers.get("location");
        return response.headers.get("content-type")?.includes("json") && text ? JSON.parse(text) : text;
    }

    async form(path, fields, status = 302, source = path) {
        const html = await this.ask(source, 200);
        const token = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/i)?.[1];
        assert.ok(token, "Proteção do formulário em " + source);
        const context = Object.fromEntries([...html.matchAll(/name="(formCompany|formBranch)"[^>]*value="([^"]+)"/gi)]
            .map(([, name, value]) => [name, value]));
        return this.ask(path, status, "POST", new URLSearchParams({ ...context, ...fields, __RequestVerificationToken:token }));
    }

    async authenticate(slug, username = "admin", password = "123") {
        const base = "/" + slug;
        await this.form(base+"/login", { usuario:username, senha:password, voltar:base+"/" });
        const context = await this.ask(base+"/api/v1/contexto",200);
        this.csrf = context.csrf;
        return context;
    }
}

function editableFields(html) {
    const form = html.match(/<form\b[^>]*class="form-grid"[^>]*>([\s\S]*?)<\/form>/i)?.[1];
    assert.ok(form, "Formulário da página encontrado");
    return [...form.matchAll(/<(?:input|select|textarea)\b[^>]*name="([^"]+)"[^>]*>/gi)]
        .filter(([tag]) => !tag.includes('type="hidden"')).map(([, name]) => name);
}

async function checkAppearance(browser, web, api, context, suffix) {
    const page = web+"/configuracao/aparencia";
    const path = api+"/aparencia";
    const original = await browser.ask(path,200);
    const otherCompany = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const otherBranch = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
    assert.ok(otherCompany && otherBranch,"O teste usa outra empresa e outra filial.");
    const headers = unit => ({"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    const separateCompany = await browser.ask(path,200,"GET",undefined,headers(otherCompany));
    const displayName = "Identidade QA " + suffix;
    const input = { "Input.DisplayName":displayName,"Input.FieldName":"Equipe em campo QA","Input.Color":"#FFFF75",
        "Input.Description":"Comunicado fictício para a equipe.","Input.Version":original.version };
    const invalid = await browser.form(page,{...input,"Input.Color":"red"},400);
    assert.ok(invalid.includes('role="alert"') && invalid.includes(displayName));
    await browser.form(page,input);
    const saved = await browser.ask(path,200);
    assert.equal(saved.displayName,displayName);
    assert.equal(saved.fieldName,"Equipe em campo QA");
    assert.equal(saved.color,"#FFFF75");
    const values = saved.ink.slice(1).match(/../g).map(value=>parseInt(value,16)/255).map(channel=>channel<=0.04045?channel/12.92:((channel+0.055)/1.055)**2.4);
    assert.ok(1.05/(0.2126*values[0]+0.7152*values[1]+0.0722*values[2]+0.05)>=4.5,"A cor aplicada ao texto mantém contraste.");
    await browser.form(page,input,409);
    assert.deepEqual(await browser.ask(path,200,"GET",undefined,headers(otherCompany)),separateCompany);
    assert.deepEqual(await browser.ask(path,200,"GET",undefined,headers(otherBranch)),saved);
    const dashboard = await browser.ask(web+"/",200);
    assert.ok(dashboard.includes(displayName) && dashboard.includes("--segment-color:#FFFF75") && dashboard.includes("Comunicado fict"));
    for (const page of ["/mapa","/campo"]) assert.ok((await browser.ask(web+page,200)).includes(saved.fieldName));
    const manifest = await browser.ask(web+"/field.webmanifest",200);
    assert.equal(manifest.short_name,saved.fieldName);
    assert.equal(manifest.start_url,web+"/campo");

    const badFile = new FormData();
    badFile.set("arquivo",new Blob(["<svg>".repeat(20)],{type:"image/png"}),"imagem.png");
    await browser.ask(path+"/logotipo?version="+saved.version,400,"PUT",badFile);
    const png = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/Xv0AAAAASUVORK5CYII=","base64");
    const image = new FormData();
    image.set("arquivo",new Blob([png],{type:"image/png"}),"logo.png");
    await browser.ask(path+"/logotipo?version="+saved.version,204,"PUT",image);
    const withImage = await browser.ask(path,200);
    assert.match(await browser.ask(withImage.logoPath,200),/PNG/);
    await browser.ask(withImage.logoPath,404,"GET",undefined,headers(otherCompany));
    await browser.ask(withImage.logoPath,200,"GET",undefined,headers(otherBranch));
    await new Client().ask(withImage.logoPath,401);
    assert.ok((await browser.ask(web+"/",200)).includes(withImage.logoPath));

    const tech = new Client();
    const techContext = await tech.authenticate(web.slice(1),"tecnico","Tonni-Demo!2026");
    await tech.ask(page,403);
    await tech.ask(path,403,"PUT",saved);
    await tech.ask(web+"/configuracao/modelos",403);
    await tech.ask(api+"/modelos",403);
    await tech.ask(web+"/configuracao/aprovacoes",403);
    await tech.ask(web+"/configuracao/etapas",403);
    await tech.ask(api+"/aprovacoes",403);
    const techRead = await tech.ask(path,200);
    if (techContext.current.companyId === context.current.companyId) {
        assert.deepEqual(techRead,withImage);
        await tech.ask(withImage.logoPath,200);
    } else assert.notEqual(techRead.displayName,saved.displayName);
    await browser.ask(path+"/logotipo?version="+withImage.version,204,"DELETE");
    const removed = await browser.ask(path,200);
    assert.equal(removed.logoPath,null);
    await browser.ask(withImage.logoPath,404);
    await browser.ask(path,204,"PUT",{...original,version:removed.version});
    const audit = await browser.ask(web+"/auditoria?formato=csv",200);
    assert.match(audit,/Salvar configura.+ do segmento/);
}

async function checkDocumentTemplates(browser, web, api, context, customer, suffix) {
    const page = web+"/configuracao/modelos";
    const create = page+"/novo?q="+suffix;
    const path = api+"/modelos";
    const config = web+"/configuracao";
    const name = "Modelo QA " + suffix;
    const draft = {"Input.Name":name,"Input.Kind":"Relatório","Input.Heading":"Cabecalho {{protocolo}}",
        "Input.Body":"Documento original para {{cliente}}.\nOrdem {{ordem}}.","Input.Note":"Texto inicial","Input.Version":"0"};
    const form = await browser.ask(create,200);
    assert.ok(form.includes("Salvar rascunho") && form.includes("Publicar revisão"));
    const invalid = await browser.form(create,{...draft,"Input.Body":"{{campo_invalido}}"},400);
    assert.ok(invalid.includes('role="alert"') && invalid.includes("{{campo_invalido}}"));
    const preview = await browser.form(page+"/novo?handler=Previa",draft,200,create);
    assert.match(preview,/^%PDF-1\.4/);
    assert.match(preview,/Documento original para Cliente de teste/);
    assert.deepEqual(await browser.ask(path+"?q="+suffix,200),[]);
    await browser.form(create,draft);
    const [{id,hasDraft,published}] = await browser.ask(path+"?q="+suffix,200);
    assert.equal(hasDraft,true);
    assert.equal(published,0);
    const detailPath = path+"/"+id;
    const detail = page+"?id="+id;
    const edit = page+"/"+id+"/editar";
    const saved = await browser.ask(detailPath,200);
    await browser.form(edit+"?handler=Publicar",{...draft,"Input.Version":saved.template.version},302,edit);
    const first = await browser.ask(detailPath+"?revisao=1",200);
    assert.equal(first.template.hasDraft,false);
    assert.equal(first.revision.number,1);
    assert.equal(first.history[0].author,"Patrícia Melo");
    const other = context.units.find(unit=>unit.companyId!==context.current.companyId);
    assert.ok(other);
    await browser.ask(detailPath,404,"GET",undefined,{"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId});

    const readFlowVersion = async () => {
        const html = await browser.ask(config,200);
        const version = Number(html.match(/name="version" value="(\d+)"/)?.[1]);
        assert.ok(version>0);
        return {version,html};
    };
    const before = await readFlowVersion();
    assert.ok(before.html.includes(first.revision.id));
    await browser.form(config,{title:"Documento de teste",version:before.version,modelo:first.revision.id});
    assert.ok((await browser.ask(config+"/versoes",200)).includes(name));
    let orderId;
    const orderTitle = "Ordem de documento QA " + suffix;
    if (web==="/seguranca") {
        const due = new Date(Date.now()+86400000*4).toISOString().slice(0,10);
        ({id:orderId} = await browser.ask(api+"/ordens",201,"POST",{title:orderTitle,clientUnit:customer.localId,assigned:null,due}));
    }
    const revision2 = {...draft,"Input.Body":"Novo conteudo para {{ordem}}.","Input.Note":"Atualização do texto","Input.Version":first.template.version};
    await browser.form(edit,revision2);
    const working = await browser.ask(detailPath,200);
    assert.equal(working.template.hasDraft,true);
    assert.equal(working.template.published,1);
    assert.equal((await browser.ask(detailPath+"?revisao=1",200)).revision.body,draft["Input.Body"]);
    await browser.form(edit+"?handler=Publicar",revision2,409,edit);
    await browser.form(edit+"?handler=Publicar",{...revision2,"Input.Version":working.template.version},302,edit);
    const newer = await browser.ask(detailPath+"?revisao=2",200);
    assert.deepEqual(newer.history.map(item=>item.number),[2,1]);
    assert.match(await browser.ask(page+"?handler=Previa&revisao=2&id="+id,200),/Novo conteudo para Atendimento de exemplo/);
    const nextFlow = await readFlowVersion();
    await browser.form(config,{title:"Documento de teste atualizado",version:nextFlow.version,modelo:newer.revision.id});
    await browser.form(page+"?handler=Situacao",{id,version:newer.template.version,active:"false"},302,detail);
    assert.deepEqual(await browser.ask(path+"?q="+suffix,200),[]);
    const archived = await browser.ask(detailPath,200);
    assert.equal(archived.template.active,false);

    if (orderId) {
        const order = api+"/ordens/"+orderId;
        for (let step=0;step<6;step++) {
            const work = await browser.ask(order,200);
            assert.equal(work.documentRevisionId,first.revision.id);
            const values = Object.fromEntries(work.next.fields.filter(field=>field.required).map(field=>[field.key,field.kind==="date"?"2027-01-19":field.kind==="flag"?"true":"Teste de documento"]));
            await browser.ask(order+"/eventos",200,"POST",{version:work.order.version,stage:work.next.key,values,operationId:randomUUID()});
        }
        const finished = await browser.ask(order,200);
        assert.ok(finished.order.closed);
        const pdf = await browser.ask(order+"/documento",200);
        assert.match(pdf,new RegExp("Cabecalho " + finished.order.number));
        assert.ok(pdf.includes("Ordem " + orderTitle));
        assert.doesNotMatch(pdf,/Novo conteudo/);
        assert.equal(await browser.ask(web+"/ordens/"+orderId+"?handler=Documento",200),pdf);
        await browser.ask(order+"/documento",404,"GET",undefined,{"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId});
    }
    await browser.ask(detailPath+"/situacao",204,"POST",{active:true,version:archived.template.version});
    const after = await readFlowVersion();
    await browser.form(config+"?handler=Restaurar",{selection:before.version,version:after.version},302,config);
}

async function checkStageDocuments(admin, web, api, context, operation, suffix) {
    const clinical = web === "/sst";
    let operator = admin;
    let operatorContext = context;
    if (clinical) {
        operator = new Client();
        operatorContext = await operator.authenticate("sst","clinico","Tonni-Demo!2026");
        admin = new Client();
        const authorized = await admin.authenticate("sst");
        const branch = authorized.units.find(unit=>unit.companyId===operatorContext.current.companyId && unit.branchId===operatorContext.current.branchId);
        assert.ok(branch,"A filial clínica deve ter um administrador com acesso de configuração.");
        await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
        const [client] = await admin.ask(api+"/clientes",200);
        operation = {...operation,clientUnit:client.localId};
    }
    const path = api+"/configuracao/emissao", webPath = web+"/configuracao/emissao";
    const config = await admin.ask(path,200);
    const expected = {
        extintores:["certificado-manutencao","comprovante-entrega"], sst:["aso"], climatizacao:["plano-pmoc","relatorio-manutencao"],
        seguranca:["relatorio-visita"], dedetizacao:["contrato-servico","certificado-servico"],
        "agua-e-gas":["comprovante-entrega","relatorio-fechamento"], "energia-solar":["proposta-solar","termo-entrega"], locacao:["contrato-locacao","recibo-devolucao"]
    };
    assert.deepEqual(config.documents.map(row=>row.definition.key),expected[web.slice(1)]);
    const {definition} = config.documents[0];
    assert.match(await admin.ask(webPath,200),/Documentos por etapa/);
    const templates = api+"/modelos";
    const input = {name:"Modelo de etapa QA "+suffix,kind:definition.kind,heading:"Emissao da etapa {{protocolo}}",body:"Versao de referencia {{etapa}} para {{cliente}}."};
    const {id:templateId} = await admin.ask(templates+"?publicar=true",201,"POST",input);
    const first = (await admin.ask(templates+"/"+templateId+"?revisao=1",200)).revision;
    assert.ok((await admin.ask(webPath,200)).includes(first.id));
    await admin.form(webPath,{kind:definition.key,revision:first.id,version:config.version});
    const selected = await admin.ask(path,200);
    assert.equal(selected.documents[0].selected,first.id);
    await admin.ask(path+"/"+definition.key,409,"PUT",{revision:null,version:config.version});
    await admin.ask(path+"/"+definition.key,400,"PUT",{revision:randomUUID(),version:selected.version});

    const {id} = await operator.ask(api+"/ordens",201,"POST",{...operation,title:"Emissao de etapa QA "+suffix});
    const orderUrl = api+"/ordens/"+id, docUrl = orderUrl+"/documentos";
    const overview = web+"/ordens/"+id+"/documentos";
    assert.deepEqual((await operator.ask(docUrl,200)).issued,[]);
    assert.match(await operator.ask(overview,200),/Aguardando o registro da etapa/);
    await operator.ask(docUrl,400,"POST",{kind:definition.key,source:randomUUID()});
    await operator.ask(docUrl,404,"POST",{kind:"documento-de-outro-produto",source:randomUUID()});
    const templateUrl = templates+"/"+templateId;
    const firstTemplate = (await admin.ask(templateUrl,200)).template;
    await admin.ask(templateUrl+"?publicar=true",204,"PUT",{...input,body:"Versao posterior substituida",version:firstTemplate.version});
    const second = (await admin.ask(templateUrl+"?revisao=2",200)).revision;
    await admin.ask(path+"/"+definition.key,204,"PUT",{revision:second.id,version:selected.version});
    assert.equal((await operator.ask(orderUrl,200)).stageDocumentRevisions[definition.stage],first.id);

    const otherCompany = operatorContext.units.find(unit=>unit.companyId!==operatorContext.current.companyId);
    const otherBranch = operatorContext.units.find(unit=>unit.companyId===operatorContext.current.companyId && unit.branchId!==operatorContext.current.branchId);
    const headers = unit => ({"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    const docs = new Map();
    let lastPending;
    let pestLotReference;
    for(let index=0; index<12 && docs.size<config.documents.length; index++) {
        const current = await operator.ask(orderUrl,200);
        assert.ok(current.next,"As etapas com emissão devem ser alcançáveis.");
        const stage = current.next;
        const values = Object.fromEntries(stage.fields.filter(field=>field.required).map(field=>[field.key,field.kind==="date"?operation.due:
            ["integer","money","decimal"].includes(field.kind)?"1":field.kind==="flag"||field.kind==="check"?"true":field.kind==="select"?field.options[0]:"Dado registrado "+suffix]));
        if (stage.key==="clinica") values.registro = "CONTEUDO CLINICO PRIVADO "+suffix;
        if (stage.key==="reservas") {
            values.fim = new Date(Date.parse(operation.due)+86400000).toISOString().slice(0,10);
            values.quantidade = "2";
        }
        if (web==="/locacao" && stage.key==="acervo") values.equipamento = "EQ1-"+suffix+",EQ2-"+suffix;
        if (stage.key==="devolucoes" && web==="/locacao") values.quantidade = "1";
        if (web==="/dedetizacao" && stage.key==="aplicacoes") {
            const registration = await seedPestMaterial(admin,api,operation.clientUnit,suffix+"-doc");
            pestLotReference = registration.input.batch;
            Object.assign(values,pestApplicationValues(registration));
        }
        const advance = await operator.ask(orderUrl+"/eventos",200,"POST",{operationId:randomUUID(),version:current.order.version,stage:stage.key,values});
        if (stage.key==="devolucoes" && web==="/locacao" && !lastPending) assert.equal(advance.step,current.order.step,"A primeira devolução é parcial.");
        const row = config.documents.find(item=>item.definition.stage===stage.key);
        if (!row) continue;
        const kind = row.definition.key;
        const url = web+"/operacao/"+stage.key+"/"+id;
        const documentPage = url+"/documentos";
        assert.ok((await operator.ask(url,200)).includes(documentPage));
        const state = await operator.ask(docUrl+"?etapa="+stage.key,200);
        const source = state.options[0].source;
        assert.ok(state.options[0].canIssue);
        assert.ok((await operator.ask(documentPage,200)).includes("Emitir e registrar"));
        if (web==="/locacao" && stage.key==="devolucoes" && !lastPending) { lastPending=source; continue; }
        const preview = await operator.ask(documentPage+`?handler=Previa&kind=${kind}&source=${source}`,200);
        assert.match(preview,/^%PDF/);
        if (kind==="certificado-servico") {
            assert.ok(pestLotReference);
            assert.ok(preview.includes(pestLotReference),"O certificado usa o lote do fornecedor preservado no evento de aplicação.");
        }
        if (kind===definition.key) {
            assert.match(preview,/Versao de referencia/);
            assert.doesNotMatch(preview,/posterior substituida/);
        }
        if (clinical) assert.doesNotMatch(preview,/CONTEUDO CLINICO PRIVADO/);
        assert.deepEqual((await operator.ask(docUrl+"?etapa="+stage.key,200)).issued,state.issued,"Prévia não registra emissão.");
        let record;
        if (kind===definition.key) {
            const attempts = await Promise.all([operator.ask(docUrl,[200,201],"POST",{kind,source}),operator.ask(docUrl,[200,201],"POST",{kind,source})]);
            assert.equal(attempts[0].id,attempts[1].id);
            assert.deepEqual(attempts.map(reply=>reply.repeated).sort(),[false,true]);
            record = attempts[0];
        } else {
            await operator.form(documentPage,{kind,source});
            record = (await operator.ask(docUrl+"?etapa="+stage.key,200)).issued.find(item=>item.source===source);
        }
        const download = docUrl+"/"+record.id+"/pdf";
        const pdf = await operator.ask(download,200);
        assert.match(pdf,/^%PDF/);
        assert.match(pdf,/Emiss.{1,3}o registrada/);
        assert.ok((await operator.ask(documentPage,200)).includes(download));
        if (kind===definition.key) assert.match(pdf,/Versao de referencia/);
        if (clinical) {
            assert.doesNotMatch(pdf,/CONTEUDO CLINICO PRIVADO/);
            await admin.ask(download,403,"GET",undefined,headers(operatorContext.current));
            await admin.ask(documentPage,403);
        }
        if (otherCompany) await operator.ask(download,404,"GET",undefined,headers(otherCompany));
        if (otherBranch) await operator.ask(download,404,"GET",undefined,headers(otherBranch));
        if (lastPending) {
            assert.ok(state.options.some(option=>option.source===lastPending && option.canIssue),"A devolução parcial continua disponível após a devolução total.");
            const partial = await operator.ask(docUrl,201,"POST",{kind,source:lastPending});
            assert.notEqual(record.id,partial.id,"Cada devolução emite seu próprio recibo.");
            assert.match(await operator.ask(docUrl+"/"+partial.id+"/pdf",200),/^%PDF/);
        }
        docs.set(kind,{download,pdf});
    }
    assert.deepEqual([...docs.keys()],expected[web.slice(1)]);
    await admin.form(web+"/configuracao?handler=Restaurar",{selection:config.version,version:selected.version+1},302,web+"/configuracao");
    const final = await operator.ask(docUrl,200);
    assert.equal(final.issued.length,docs.size+(lastPending?1:0));
    const snapshots = [...docs.values()];
    for (const item of snapshots) assert.equal(await operator.ask(item.download,200),item.pdf);
    if (clinical) assert.deepEqual((await admin.ask(docUrl,200,"GET",undefined,headers(operatorContext.current))).issued,[]);
    console.log(web.slice(1)+" · prévia, emissão, histórico, PDF preservado e isolamento dos documentos por etapa conferidos");
}

async function checkApprovalRules(browser, web, api, context, order, suffix) {
    const settings = api+"/configuracao/aprovacoes";
    const page = web+"/configuracao/aprovacoes";
    const initial = await browser.ask(settings,200);
    const create = page+"/novo";
    const name = "Revisao operacional QA " + suffix;
    const stage = order.next;
    const rule = {"Input.Name":name,"Input.Stage":stage.key,"Input.Approver":"Administrador da filial","Input.Condition":"Sempre",
        "Input.Starts":"2026-01-01","Input.Version":initial.version,Day:"2025-12-31"};
    assert.match(await browser.ask(page,200),/Regras de aprova/);
    const inactivePreview = await browser.form(create+"?handler=Teste",rule,200,create);
    assert.match(inactivePreview,/Este exemplo segue sem aprova/);
    const activePreview = await browser.form(create+"?handler=Teste",{...rule,Day:"2027-01-01"},200,create);
    assert.match(activePreview,/Este exemplo exige aprova/);
    assert.ok(activePreview.includes('action="'+create+'"'),"O formulário continua publicando no lugar correto após a simulação.");
    await browser.form(create,{...rule,"Input.Condition":"Valor igual","Input.Field":"inexistente"},400);
    await browser.form(create,rule);
    const published = await browser.ask(settings,200);
    const saved = published.rules.find(row=>row.name===name);
    assert.ok(saved?.id && saved.active);
    assert.equal(published.version,initial.version+1);
    const edit = page+"/"+saved.id+"/editar";
    assert.deepEqual(editableFields(await browser.ask(edit,200)),editableFields(await browser.ask(create,200)));
    const other = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const isolated = await browser.ask(settings,200,"GET",undefined,{"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId});
    assert.ok(isolated.rules.every(row=>row.id!==saved.id));
    await browser.form(edit,rule,409);
    await browser.form(edit,{...rule,"Input.Version":published.version,"Input.Approver":"Administrador com acesso à matriz"});
    const edited = await browser.ask(settings,200);
    assert.equal(edited.rules.find(row=>row.id===saved.id).approver,"Administrador com acesso à matriz");
    await browser.form(page+"?handler=Situacao",{id:saved.id,version:edited.version,active:"false"},302,page);
    assert.ok((await browser.ask(page+"?arquivadas=true",200)).includes(name));
    const archived = await browser.ask(settings,200);
    const valid = archived.rules.find(row=>row.id===saved.id);
    assert.equal(valid.active,false);
    await browser.ask(settings+"/"+saved.id+"/situacao",204,"POST",{active:true,version:archived.version});
    assert.ok((await browser.ask(page,200)).includes(name));
    await browser.form(web+"/configuracao?handler=Restaurar",{selection:initial.version,version:archived.version+1},302,web+"/configuracao");
    assert.deepEqual((await browser.ask(settings,200)).rules,initial.rules);
}

async function checkStageTransitions(browser, web, api, context, order, suffix) {
    const settings = api+"/configuracao/etapas";
    const page = web+"/configuracao/etapas";
    const first = await browser.ask(settings,200);
    const field = order.next.fields[0].key;
    const edit = page+"/"+order.next.key+"/editar";
    const name = "Etapa configurada QA " + suffix;
    assert.match(await browser.ask(page,200),/Etapas e transi/);
    const form = {"Input.Title":name,"Input.Executor":"Administrador da filial","Input.Destination":"permanecer",
        "Input.Condition":"Valor igual","Input.Field":field,"Input.Value":"Revisar","Input.Version":first.version,Sample:"Revisar"};
    const preview = await browser.form(edit+"?handler=Previa",form,200,edit);
    assert.match(preview,/Permanecer nesta etapa/);
    assert.ok(preview.includes('action="'+edit+'"'));
    assert.doesNotMatch(await browser.form(edit+"?handler=Previa",{...form,Sample:"Liberado"},200,edit),/Destino previsto[^<]*Permanecer nesta etapa/);
    assert.equal((await browser.ask(settings,200)).version,first.version);
    await browser.form(edit,{...form,"Input.Destination":"inexistente"},400);
    await browser.form(edit,{...form,"Input.Condition":"Sempre"},400);
    await browser.form(edit,form);
    const published = await browser.ask(settings,200);
    assert.equal(published.rules[order.next.key].title,name);
    assert.equal(published.rules[order.next.key].transition.executor,"Administrador da filial");
    assert.equal(published.rules[order.next.key].transition.destination,"permanecer");
    assert.ok((await browser.ask(page,200)).includes(name));
    await browser.form(edit,form,409);
    const foreign = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const isolated = await browser.ask(settings,200,"GET",undefined,{"X-Tonni-Empresa":foreign.companyId,"X-Tonni-Filial":foreign.branchId});
    assert.ok(!Object.values(isolated.rules).some(rule=>rule.title===name));
    await browser.form(web+"/configuracao?handler=Restaurar",{selection:first.version,version:published.version},302,web+"/configuracao");
}

async function checkCustomStage(browser, web, api, context, original, operation) {
    const suffix = randomUUID().slice(0,8);
    const path = web+"/configuracao/etapas", settings = api+"/configuracao/etapas";
    const initial = await browser.ask(settings,200);
    const anchor = original.next.key;
    const label = "Conferencia adicional QA " + suffix;
    const create = path+"/novo";
    const firstForm = await browser.ask(create,200);
    const form = {"Input.Title":label,"Input.After":anchor,"Input.Classification":"Operacional","Input.Executor":"Equipe autorizada",
        "Input.Destination":"permanecer","Input.Condition":"Valor igual","Input.Field":"resultado","Input.Value":"Revisar","Input.Version":initial.version,Sample:"Revisar"};
    assert.match(await browser.form(create+"?handler=Previa",form,200,create),/Permanecer nesta etapa/);
    await browser.form(create,{...form,"Input.After":"etapa-inexistente"},400);
    await browser.form(create,{...form,"Input.Classification":"Financeira","Input.FieldWork":"true"},400);
    await browser.form(create,form);
    const added = await browser.ask(settings,200);
    const custom = added.stages.find(stage=>stage.title===label);
    assert.match(custom.key,/^extra-[a-f0-9]{32}$/);
    assert.equal(added.stages[1].key,custom.key);
    const edit = path+"/"+custom.key+"/editar";
    assert.ok((await browser.ask(path,200)).includes(edit));
    assert.deepEqual(editableFields(firstForm),editableFields(await browser.ask(edit,200)));
    await browser.form(edit,form,409);
    const fields = api+"/configuracao/campos";
    const customField = await browser.ask(fields,201,"POST",{name:"Referencia adicional "+suffix,stage:custom.key,kind:"text",required:true,condition:"Valor igual",
        field:"resultado",value:"Liberado",version:added.version});
    const keyField = "personalizado_"+customField.id.replaceAll("-", "");
    assert.ok((await browser.ask(web+"/configuracao/aprovacoes/novo",200)).includes(custom.key));
    assert.ok((await browser.ask(web+"/mapa",200)).includes("/operacao/"+custom.key));
    const oldOrder = await browser.ask(api+"/ordens/"+original.order.id,200);
    assert.ok(!oldOrder.workflow.some(stage=>stage.key===custom.key));
    await browser.ask(web+"/operacao/"+custom.key+"/"+original.order.id,404);
    const {id} = await browser.ask(api+"/ordens",201,"POST",{...operation,title:"Fluxo personalizado QA "+suffix});
    const liveUrl = api+"/ordens/"+id;
    const live = await browser.ask(liveUrl,200);
    assert.equal(live.workflow[1].title,label);
    const summary = await browser.ask(api+"/ordens?q="+encodeURIComponent("Fluxo personalizado QA "+suffix),200);
    assert.equal(summary[0].total,live.workflow.length);
    const visible = await browser.ask(web+"/ordens/"+id,200);
    assert.ok(visible.includes(label));
    const advance = (current, values) => browser.ask(liveUrl+"/eventos",200,"POST",{operationId:randomUUID(),version:current.order.version,stage:current.next.key,values});
    const firstValues = Object.fromEntries(live.next.fields.filter(field=>field.required).map(field=>[field.key,field.kind==="date"?operation.due:
        ["integer","money","decimal"].includes(field.kind)?"1":field.kind==="flag"||field.kind==="check"?"true":"Dado "+suffix]));
    await advance(live,firstValues);
    const stageApi = api+"/operacao/"+custom.key;
    const stageWeb = web+"/operacao/"+custom.key+"/"+id;
    assert.equal((await browser.ask(stageApi+"?q="+suffix,200))[0].id,id);
    assert.ok((await browser.ask(stageWeb,200)).includes(label));
    const current = await browser.ask(settings,200);
    await browser.form(edit,{...form,"Input.Title":label+" revisada","Input.Version":current.version});
    await browser.form(path+"?handler=Situacao",{key:custom.key,active:"false",version:current.version+1},302,path);
    const archived = await browser.ask(settings,200);
    assert.equal(archived.rules[custom.key].custom.active,false);
    assert.doesNotMatch(await browser.ask(web+"/mapa",200),new RegExp("/operacao/"+custom.key));
    const {id:later} = await browser.ask(api+"/ordens",201,"POST",{...operation,title:"Fluxo posterior QA "+suffix});
    assert.ok(!(await browser.ask(api+"/ordens/"+later,200)).workflow.some(stage=>stage.key===custom.key));
    let pinned = await browser.ask(liveUrl,200);
    assert.equal(pinned.next.title,label);
    await browser.ask(liveUrl+"/eventos",400,"POST",{operationId:randomUUID(),version:pinned.order.version,stage:custom.key,values:{resultado:"Liberado"}});
    assert.equal((await advance(pinned,{resultado:"Revisar"})).held,true);
    pinned = await browser.ask(liveUrl,200);
    assert.equal(pinned.next.key,custom.key);
    assert.equal((await browser.ask(stageApi+"?registradas=true&q="+suffix,200)).length,0);
    await advance(pinned,{resultado:"Liberado",[keyField]:"Revisado"});
    assert.equal((await browser.ask(liveUrl,200)).next.key,initial.stages[1].key);
    assert.equal((await browser.ask(stageApi+"?registradas=true&q="+suffix,200))[0].id,id);
    const other = context.units.find(unit=>unit.companyId!==context.current.companyId);
    await browser.ask(stageApi,404,"GET",undefined,{"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId});
    await browser.ask(settings+"/"+custom.key+"/situacao",204,"POST",{active:true,version:archived.version});
    assert.equal((await browser.ask(settings,200)).stages[1].title,label+" revisada");
    await browser.form(web+"/configuracao?handler=Restaurar",{selection:initial.version,version:archived.version+1},302,web+"/configuracao");
    console.log(web.slice(1)+" · etapa adicional, versão da ordem, condição, arquivamento e isolamento conferidos");
}

async function checkCustomFieldExecution(admin, tech, web, api, clientUnit, assigned) {
    const suffix = randomUUID().slice(0,8);
    const path = api+"/configuracao/etapas";
    const baseline = await admin.ask(path,200);
    const create = {title:"Conferencia de campo QA "+suffix,after:"unidades",classification:"Operacional",executor:"Responsável da ordem",
        condition:"Sempre",fieldWork:true,photoRequired:true,signatureRequired:true,version:baseline.version};
    const {key} = await admin.ask(path,201,"POST",create);
    const privateLabel = "Conferencia financeira QA "+suffix;
    const {key:financial} = await admin.ask(path,201,"POST",{...create,title:privateLabel,classification:"Financeira",executor:"Administrador da filial",
        fieldWork:false,photoRequired:false,signatureRequired:false,version:baseline.version+1});
    await admin.ask(path+"/"+financial,400,"PUT",{...create,version:baseline.version+2});
    await admin.ask(api+"/configuracao/aprovacoes",201,"POST",{name:"Aprovar etapa de campo QA "+suffix,stage:key,
        approver:"Administrador da filial",condition:"Sempre",version:baseline.version+2});
    const due = new Date(Date.now()+86400000*2).toISOString().slice(0,10);
    const {id} = await admin.ask(api+"/ordens",201,"POST",{title:"Etapas privadas QA "+suffix,clientUnit,assigned,due});
    const order = api+"/ordens/"+id;
    const first = await admin.ask(order,200);
    await admin.ask(order+"/eventos",200,"POST",{operationId:randomUUID(),version:first.order.version,stage:"unidades",values:{local:"Unidade QA",ponto:"Portaria"}});
    const queue = await tech.ask(api+"/campo/fila",200);
    const item = queue.orders.find(row=>row.id===id);
    assert.equal(item.next.key,key);
    assert.ok(item.next.photoRequired && item.next.signatureRequired);
    const image = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/Xv0AAAAASUVORK5CYII=";
    const sync = api+"/campo/"+id+"/sincronizar";
    const action = {operationId:randomUUID(),version:item.version,stage:key,values:{resultado:"Conferido em campo"},evidence:image,signature:image};
    await tech.ask(sync,400,"POST",{...action,signature:null});
    assert.equal((await tech.ask(sync,200,"POST",action)).awaitingApproval,true);
    assert.equal((await tech.ask(sync,200,"POST",action)).repeated,true);
    assert.ok((await admin.ask(api+"/aprovacoes",200)).some(row=>row.order===id));
    const review = await admin.ask(order,200);
    const pending = review.approvals.find(row=>row.pending);
    assert.equal(pending.stage,key);
    await admin.ask(order+"/aprovacoes/"+pending.id+"/decisao",200,"POST",{version:review.order.version,approve:true});
    const restricted = await tech.ask(order,200);
    assert.equal(restricted.next.title,"Etapa restrita");
    assert.deepEqual(restricted.next.fields,[]);
    assert.ok(!restricted.workflow.some(row=>row.title===privateLabel));
    assert.ok(!(await tech.ask(api+"/campo/fila",200)).orders.some(row=>row.id===id));
    await tech.ask(web+"/operacao/"+financial+"/"+id,403);
    await tech.ask(order+"/eventos",403,"POST",{operationId:randomUUID(),version:restricted.order.version,stage:financial,values:{resultado:"Não autorizado"}});
    await admin.ask(order+"/eventos",200,"POST",{operationId:randomUUID(),version:restricted.order.version,stage:financial,values:{resultado:"Financeiro confidencial QA"}});
    assert.ok(!(await tech.ask(order,200)).history.some(row=>row.stage===financial));
    assert.ok((await admin.ask(order,200)).history.some(row=>row.stage===financial));
    await admin.form(web+"/configuracao?handler=Restaurar",{selection:baseline.version,version:baseline.version+3},302,web+"/configuracao");
    console.log("seguranca · aprovação de etapa adicional offline, evidências, reenvio e restrição financeira conferidos");
}

async function checkCustomClinical(clinician, web, api, due) {
    const clinicalContext = await clinician.ask(api+"/contexto",200);
    const admin = new Client();
    const adminContext = await admin.authenticate("sst");
    const branch = adminContext.units.find(unit=>unit.companyId===clinicalContext.current.companyId && unit.branchId===clinicalContext.current.branchId);
    assert.ok(branch);
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const [{localId}] = await admin.ask(api+"/clientes",200);
    const suffix = randomUUID().slice(0,8);
    const path = api+"/configuracao/etapas";
    const before = await admin.ask(path,200);
    const {key} = await admin.ask(path,201,"POST",{title:"Conferencia clinica QA "+suffix,after:"empregadores",classification:"Clínica",
        executor:"Equipe autorizada",condition:"Sempre",version:before.version});
    const {id} = await clinician.ask(api+"/ordens",201,"POST",{title:"Atendimento ficticio QA "+suffix,clientUnit:localId,assigned:null,due});
    const work = api+"/ordens/"+id;
    const initial = await clinician.ask(work,200);
    await clinician.ask(work+"/eventos",200,"POST",{operationId:randomUUID(),version:initial.order.version,stage:"empregadores",
        values:{trabalhador:"Trabalhador fictício",matricula:"QA",funcao:"Função de teste"}});
    const restricted = await admin.ask(work,200);
    assert.equal(restricted.next.title,"Etapa restrita");
    assert.equal(restricted.canAdvance,false);
    const action = {operationId:randomUUID(),version:restricted.order.version,stage:key,values:{resultado:"Conferencia clinica de teste QA"}};
    await admin.ask(web+"/operacao/"+key+"/"+id,403);
    await admin.ask(work+"/eventos",403,"POST",action);
    await clinician.ask(api+"/campo/"+id+"/sincronizar",403,"POST",action);
    await clinician.ask(work+"/eventos",200,"POST",action);
    assert.ok((await clinician.ask(work,200)).history.some(item=>item.stage===key && item.clinical));
    assert.ok(!(await admin.ask(work,200)).history.some(item=>item.stage===key));
    await admin.form(web+"/configuracao?handler=Restaurar",{selection:before.version,version:before.version+1},302,web+"/configuracao");
    console.log("sst · etapa clínica adicional protegida no registro, no histórico e na sincronização");
}

async function checkWorkflowFields(browser, web, api, context, original, operation, suffix) {
    const page = web+"/configuracao/campos", settings = api+"/configuracao/campos";
    const initial = await browser.ask(settings,200);
    const stage = original.next;
    const name = "Campo condicional QA " + suffix;
    const input = {name,stage:stage.key,kind:"select",choices:"Liberado\nRevisar",required:true,condition:"Valor igual",
        field:stage.fields[0].key,value:"Especial",version:initial.version};
    const formInput = Object.fromEntries(Object.entries(input).map(([key,value])=>["Input."+key[0].toUpperCase()+key.slice(1),value]));
    const create = await browser.ask(page+"/novo",200);
    assert.match(await browser.ask(page,200),/Campos obrigat/);
    const preview = await browser.form(page+"/novo?handler=Previa",formInput,200,page+"/novo");
    assert.match(preview,/Liberado/);
    assert.ok(preview.includes(name));
    await browser.form(page+"/novo",{...formInput,"Input.Choices":"Única"},400);
    await browser.form(page+"/novo",formInput);
    let current = await browser.ask(settings,200);
    let row = current.fields.find(item=>item.definition.name===name);
    const custom = row.definition;
    assert.equal(row.stage,stage.key);
    assert.deepEqual(editableFields(await browser.ask(page+"/"+custom.id+"/editar",200)),editableFields(create));
    assert.match(await browser.ask(page+"?comparar="+initial.version,200),/Campo ausente/);
    assert.deepEqual((await browser.ask(settings+"?versao="+initial.version,200)).fields,initial.fields);
    const foreign = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const foreignHeaders = {"X-Tonni-Empresa":foreign.companyId,"X-Tonni-Filial":foreign.branchId};
    assert.ok(!(await browser.ask(settings,200,"GET",undefined,foreignHeaders)).fields.some(item=>item.definition.id===custom.id));
    await browser.ask(settings+"/"+custom.id,409,"PUT",input);
    const oldOrder = await browser.ask(api+"/ordens/"+original.order.id,200);
    assert.ok(!oldOrder.next.fields.some(item=>item.key===custom.key));

    let file;
    if (web === "/seguranca") {
        const added = await browser.ask(settings,201,"POST",{name:"Laudo do equipamento "+suffix,stage:stage.key,kind:"file",
            required:true,condition:"Sempre",version:current.version});
        current = await browser.ask(settings,200);
        file = current.fields.find(item=>item.definition.id===added.id).definition;
    }
    const {id} = await browser.ask(api+"/ordens",201,"POST",{...operation,title:"Ordem de campos QA "+suffix});
    const url = api+"/ordens/"+id;
    const live = await browser.ask(url,200);
    assert.equal(live.next.fields.find(field=>field.key===custom.key).requirement.field,stage.fields[0].key);
    const values = Object.fromEntries(stage.fields.filter(field=>field.required).map(field=>[field.key,field.kind==="date"?operation.due:
        ["integer","money","decimal"].includes(field.kind)?"1":field.kind==="flag"||field.kind==="check"?"true":field.kind==="select"?field.options[0]:"Relato de teste"]));
    values[stage.fields[0].key] = "Especial";
    const action = {operationId:randomUUID(),version:live.order.version,stage:stage.key,values};
    const attachment = "Evidência privada de teste. ".repeat(3300);
    const files = file ? {[file.key]:{name:"evidencia-qa.txt",content:Buffer.from(attachment).toString("base64")}} : undefined;
    await browser.ask(url+"/eventos",400,"POST",{...action,files});
    await browser.ask(url+"/eventos",400,"POST",{...action,files,values:{...values,[custom.key]:"Opção inválida"}});
    if (file) {
        await browser.ask(url+"/eventos",400,"POST",{...action,values:{...values,[custom.key]:"Revisar",[file.key]:"evidencia-qa.txt"}});
        await browser.ask(url+"/eventos",400,"POST",{...action,files:{[file.key]:{...files[file.key],name:"evidencia.html"}},values:{...values,[custom.key]:"Revisar"}});
        const endpoint = web+"/operacao/"+stage.key+"/"+id;
        const pageHtml = await browser.ask(endpoint,200);
        assert.match(pageHtml,new RegExp(`name="field_${file.key}" type="file"`));
        const form = new FormData();
        form.append("__RequestVerificationToken",pageHtml.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/i)[1]);
        form.append("version",live.order.version);
        form.append("operation",action.operationId);
        for (const [key,value] of Object.entries({...values,[custom.key]:"Revisar"})) form.append("field_"+key,value);
        form.append("field_"+file.key,new Blob([attachment],{type:"text/plain"}),"evidencia-qa.txt");
        await browser.ask(endpoint,302,"POST",form);
    } else await browser.ask(url+"/eventos",200,"POST",{...action,values:{...values,[custom.key]:"Revisar"}});
    const stored = (await browser.ask(url,200)).history.find(event=>event.stage===stage.key);
    assert.equal(JSON.parse(stored.values)[custom.key],"Revisar");
    assert.ok((await browser.ask(web+"/ordens/"+id,200)).includes(name));
    if (file) {
        assert.ok(!JSON.parse(stored.evidence).files);
        assert.equal(JSON.parse(stored.values)[file.key],"evidencia-qa.txt");
        const download = url+"/arquivos/"+stored.id+"/"+file.key;
        assert.equal(await browser.ask(download,200),attachment);
        await browser.ask(download,404,"GET",undefined,foreignHeaders);
        const branch = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
        await browser.ask(download,404,"GET",undefined,{"X-Tonni-Empresa":branch.companyId,"X-Tonni-Filial":branch.branchId});
        assert.ok((await browser.ask(web+"/ordens/"+id,200)).includes(download));
    }
    const status = settings+"/"+custom.id+"/situacao";
    await browser.ask(status,204,"POST",{active:false,version:current.version++});
    assert.ok((await browser.ask(page+"?arquivados=true",200)).includes(name));
    await browser.ask(status,204,"POST",{active:true,version:current.version++});
    await browser.ask(settings+"/"+custom.id,204,"PUT",{...input,name:name+" revisado",version:current.version++});
    assert.ok((await browser.ask(web+"/ordens/"+id,200)).includes(name));
    assert.ok(!(await browser.ask(web+"/ordens/"+id,200)).includes(name+" revisado"));
    await browser.form(web+"/configuracao?handler=Restaurar",{selection:initial.version,version:current.version},302,web+"/configuracao");
    console.log(web.slice(1)+" · campos condicionais, prévia, versões e isolamento conferidos");
}

async function checkTransitionDecisions(admin, tech, web, api, clientUnitId, suffix) {
    const settings = api+"/configuracao/etapas";
    const initial = await admin.ask(settings,200);
    const due = new Date(Date.now()+86400000*5).toISOString().slice(0,10);
    const makeOrder = async title => api+"/ordens/"+(await tech.ask(api+"/ordens",201,"POST",{title,clientUnit:clientUnitId,assigned:null,due})).id;
    const old = await makeOrder("Fluxo anterior QA "+suffix);
    const hold = {title:"Etapa com revisao QA",executor:"Responsável da ordem",destination:"permanecer",condition:"Valor igual",field:"local",value:"Revisar",version:initial.version};
    await admin.ask(settings+"/unidades",204,"PUT",hold);
    const skip = {title:"Equipamento e destino QA",executor:"Equipe autorizada",destination:"ordens",condition:"Valor igual",field:"tipo",value:"Alarme",version:initial.version+1};
    await admin.ask(settings+"/equipamentos",204,"PUT",skip);
    const configured = await admin.ask(settings,200);
    await admin.ask(api+"/configuracao/aprovacoes",400,"POST",{name:"Aprovacao de etapa pulada QA "+suffix,stage:"ocorrencias",
        approver:"Administrador da filial",condition:"Sempre",version:configured.version});
    const unit = (version,local,operationId=randomUUID()) => ({version,stage:"unidades",operationId,values:{local,ponto:"Portaria"}});
    const equipment = (version,tipo) => ({version,stage:"equipamentos",operationId:randomUUID(),values:{tipo,equipamento:"Central QA"}});
    const oldWork = await tech.ask(old,200);
    const oldResult = await tech.ask(old+"/eventos",200,"POST",unit(oldWork.order.version,"Revisar"));
    assert.equal(oldResult.held,false);
    assert.equal((await tech.ask(old+"/eventos",200,"POST",equipment(oldResult.version,"Alarme"))).step,2);
    assert.equal((await tech.ask(old,200)).next.key,"ocorrencias");
    const current = await makeOrder("Fluxo com desvio QA "+suffix);
    const opened = await tech.ask(current,200);
    assert.equal(opened.order.workflowVersion,configured.version);
    assert.equal(opened.executor,"Responsável da ordem");
    await admin.ask(current+"/eventos",403,"POST",unit(opened.order.version,"Revisar"));
    const attempt = unit(opened.order.version,"Revisar");
    const retained = await tech.ask(current+"/eventos",200,"POST",attempt);
    assert.equal(retained.held,true);
    assert.equal(retained.step,0);
    assert.equal((await tech.ask(current+"/eventos",200,"POST",attempt)).repeated,true);
    assert.equal((await tech.ask(current,200)).history[0].held,true);
    const registered = await tech.ask(current+"/eventos",200,"POST",unit(retained.version,"Portaria liberada"));
    const skipped = await tech.ask(current+"/eventos",200,"POST",equipment(registered.version,"Alarme"));
    assert.equal(skipped.step,3);
    assert.equal((await tech.ask(current,200)).next.key,"ordens");
    const app = current.replace("/api/v1", "");
    const html = await tech.ask(app,200);
    assert.match(html,/Permaneceu na etapa/);
    assert.match(html,/N(?:ã|&#xE3;)o se aplica/);
    const ordinary = await makeOrder("Fluxo com sequencia QA "+suffix);
    const baseline = await tech.ask(ordinary,200);
    const units = await tech.ask(ordinary+"/eventos",200,"POST",unit(baseline.order.version,"Portaria liberada"));
    await tech.ask(ordinary+"/eventos",200,"POST",equipment(units.version,"CFTV"));
    assert.equal((await tech.ask(ordinary,200)).next.key,"ocorrencias");
    await admin.form(web+"/configuracao?handler=Restaurar",{selection:initial.version,version:configured.version},302,web+"/configuracao");
    console.log("seguranca · retenção, reenvio, responsável, destino alternativo e pinagem do fluxo conferidos");
}

async function checkApprovalDecisions(admin, tech, web, api, clientUnitId, other, suffix) {
    const settings = api+"/configuracao/aprovacoes";
    const initial = await admin.ask(settings,200);
    const due = new Date(Date.now()+86400000*4).toISOString().slice(0,10);
    const makeOrder = async (actor,title) => (await actor.ask(api+"/ordens",201,"POST",{title,clientUnit:clientUnitId,assigned:null,due})).id;
    const oldId = await makeOrder(tech,"Antes da regra "+suffix);
    const name = "Decisao QA " + suffix;
    const {id:ruleId} = await admin.ask(settings,201,"POST",{name,stage:"unidades",approver:"Administrador com acesso à matriz",
        condition:"Valor igual",field:"local",value:"Unidade QA especial",version:initial.version});
    const rule = await admin.ask(settings,200);
    const id = await makeOrder(tech,name);
    const task = api+"/ordens/"+id;
    const old = api+"/ordens/"+oldId;
    const {order:oldOrder} = await tech.ask(old,200);
    const command = (version,local="Unidade QA especial") => ({version,stage:"unidades",operationId:randomUUID(),values:{local,ponto:"Recepção de teste"}});
    assert.equal((await tech.ask(old+"/eventos",200,"POST",command(oldOrder.version))).awaitingApproval,false);
    const otherId = await makeOrder(tech,"Sem regra aplicavel "+suffix);
    const noRule = api+"/ordens/"+otherId;
    const {order:noRuleOrder} = await tech.ask(noRule,200);
    assert.equal((await tech.ask(noRule+"/eventos",200,"POST",command(noRuleOrder.version,"Outro local"))).step,1);
    const start = await tech.ask(task,200);
    const request = command(start.order.version);
    const waiting = await tech.ask(task+"/eventos",200,"POST",request);
    assert.equal(waiting.awaitingApproval,true);
    assert.equal(waiting.step,0);
    assert.equal((await tech.ask(task+"/eventos",200,"POST",request)).repeated,true);
    await tech.ask(task+"/eventos",409,"POST",command(waiting.version));
    const view = await tech.ask(task,200);
    assert.equal(view.canAdvance,false);
    assert.equal(view.history.length,0);
    const [review] = view.approvals;
    assert.deepEqual(review.rules,[name]);
    const response = task+"/aprovacoes/"+review.id+"/decisao";
    await tech.ask(response,403,"POST",{version:waiting.version,approve:true});
    await admin.ask(response,404,"POST",{version:waiting.version,approve:true},{"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId});
    assert.ok((await admin.ask(api+"/aprovacoes",200)).some(row=>row.order===id));
    assert.ok((await admin.ask(web+"/aprovacoes",200)).includes(name));
    await admin.ask(response,400,"POST",{version:waiting.version,approve:false});
    await admin.ask(response,409,"POST",{version:waiting.version-1,approve:true});
    await admin.form(web+"/ordens/"+id+"?handler=Decidir",{approval:review.id,version:waiting.version,approve:"false",note:"Corrigir o local informado"},302,web+"/ordens/"+id);
    const returned = await tech.ask(task,200);
    assert.equal(returned.canAdvance,true);
    assert.equal(returned.approvals[0].approved,false);
    assert.equal(returned.approvals[0].note,"Corrigir o local informado");
    await admin.ask(settings+"/"+ruleId+"/situacao",204,"POST",{active:false,version:rule.version});
    const again = await tech.ask(task+"/eventos",200,"POST",command(returned.order.version));
    assert.equal(again.awaitingApproval,true);
    const pending = (await tech.ask(task,200)).approvals.find(item=>item.pending);
    const decision = task+"/aprovacoes/"+pending.id+"/decisao";
    const approval = {version:again.version,approve:true,note:"Dados conferidos"};
    const accepted = await Promise.all([admin.ask(decision,[200,409],"POST",approval),admin.ask(decision,[200,409],"POST",approval)]);
    assert.ok(accepted.some(result=>result.step===1));
    assert.equal((await admin.ask(decision,200,"POST",approval)).repeated,true);
    const final = await tech.ask(task,200);
    assert.equal(final.history.length,1);
    assert.equal(final.order.step,1);
    assert.equal(final.approvals.filter(item=>item.approved===true).length,1);
    assert.ok((await tech.ask(web+"/ordens/"+id,200)).includes("Dados conferidos"));
    assert.ok(!(await admin.ask(api+"/aprovacoes",200)).some(row=>row.order===id));
    const archived = await admin.ask(settings,200);
    await admin.form(web+"/configuracao?handler=Restaurar",{selection:initial.version,version:archived.version},302,web+"/configuracao");
    console.log("seguranca · condição, reprovação, reenvio, decisão concorrente e isolamento conferidos");
}

async function checkClientDirectory(browser, web, api, customer, branch, suffix) {
    const name = "Contato e local QA " + suffix;
    const fields = {"Input.ClientId":customer.localId,"Input.Name":name};
    const contact = {"Input.JobTitle":"Responsável local","Input.Email":suffix+"@tonni.test","Input.Phone":"(31) 3333-4444",
        "Input.PreferredChannel":"Telefone"};
    const address = {"Input.PostalCode":"30140071","Input.Street":"Rua de teste","Input.Number":"s/n","Input.District":"Centro",
        "Input.City":"Belo Horizonte","Input.State":"MG"};
    const records = [];
    const filter = "cliente="+customer.localId+"&q="+suffix;
    const scope = {"X-Tonni-Empresa":branch.companyId,"X-Tonni-Filial":branch.branchId};
    const customerDetail = await browser.ask(web+"/clientes?id="+customer.localId,200);
    for (const [kind, values, bad, update, property, expected] of [
        ["contatos",contact,{"Input.Phone":""},{"Input.JobTitle":"Atendimento"},"jobTitle","Atendimento"],
        ["enderecos",address,{"Input.PostalCode":"ABCDE"},{"Input.City":"Contagem"},"city","Contagem"]]) {
        const page = web+"/"+kind;
        const path = api+"/"+kind;
        assert.ok(customerDetail.includes(page+"?cliente="+customer.localId));
        const create = page+"/novo?"+filter+"&p=2";
        const addForm = await browser.ask(create,200);
        assert.ok(addForm.includes(page+"?cliente="+customer.localId+"&amp;q="+suffix+"&amp;p=2"));
        const invalid = await browser.form(create,{...fields,...values,...bad},400);
        assert.ok(invalid.includes('role="alert"') && invalid.includes(name));
        await browser.form(create,{...fields,...values});
        const [{entry,client,clientActive}] = await browser.ask(path+"?"+filter,200);
        assert.equal(entry.clientUnitId,customer.localId);
        assert.equal(client,customer.name);
        assert.equal(clientActive,true);
        if(kind==="contatos") assert.equal(entry.preferredChannel,"Telefone");
        else assert.equal(entry.postalCode,"30140-071");
        const detail = page+"?id="+entry.id+"&"+filter;
        const url = path+"/"+entry.id;
        const view = await browser.ask(detail,200);
        assert.ok(view.includes(customer.localId) && view.includes(name));
        const edit = page+"/"+entry.id+"/editar?"+filter;
        assert.deepEqual(editableFields(await browser.ask(edit,200)),editableFields(addForm));
        await browser.form(edit,{...fields,...values,...update,"Input.Version":entry.version});
        await browser.form(edit,{...fields,...values,"Input.Version":entry.version},409);
        const edited = (await browser.ask(url,200)).entry;
        assert.equal(edited[property],expected);
        await browser.ask(url,404,"GET",undefined,scope);
        await browser.ask(path+"?cliente="+customer.localId,404,"GET",undefined,scope);
        assert.deepEqual(await browser.ask(path+"?q="+suffix,200,"GET",undefined,scope),[]);
        await browser.ask(path,400,"POST",{clientId:customer.localId,name,street:"Rua QA",number:"8",city:"Belo Horizonte",state:"MG"},scope);
        await browser.form(page+"?handler=Situacao&"+filter,{id:entry.id,version:edited.version,active:"false"},302,detail);
        assert.deepEqual(await browser.ask(path+"?"+filter,200),[]);
        const [archived] = await browser.ask(path+"?arquivados=true&"+filter,200);
        assert.equal(archived.entry.active,false);
        await browser.ask(url+"/situacao",204,"POST",{active:true,version:archived.entry.version});
        assert.equal((await browser.ask(url,200)).entry.active,true);
        records.push({path,url});
    }
    const audit = await browser.ask(web+"/auditoria?formato=csv",200);
    assert.match(audit,/Consultar contato da filial/);
    assert.match(audit,/Editar endereço da filial/);
    assert.ok(!audit.includes(suffix+"@tonni.test"),"O e-mail do contato não deve constar na auditoria.");
    return records;
}

async function securityStock(admin,tech,web,api,system,order,other,suffix) {
    const base = api+"/pecas";
    const name = "Peça QA "+suffix;
    const partInput = {"Input.Name":name,"Input.Location":"Almoxarifado QA","Input.Supplier":"Fornecedor QA","Input.SystemId":system.id};
    assert.match(await admin.ask(web+"/pecas",200),/Estoque de pe.as e materiais/);
    await admin.form(web+"/pecas/novo",{...partInput,"Input.OpeningBalance":"4"});
    let [{part}] = await admin.ask(base+"?q="+suffix,200);
    assert.match(part.number,/^[A-Z]{2}\d{3}$/);
    const partUrl = base+"/"+part.id;
    const moves = partUrl+"/movimentos";
    await admin.ask(partUrl,404,"GET",undefined,{"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId});
    await admin.ask(partUrl+"/situacao",400,"POST",{active:false,version:part.version});
    await admin.form(web+"/pecas/"+part.id+"/editar",{...partInput,"Input.Location":"Depósito QA","Input.Version":part.version});
    ({part} = await admin.ask(partUrl,200));
    assert.equal(part.location,"Depósito QA");
    assert.equal(part.balance,4);
    const issue = {kind:"Baixa",quantity:2,orderId:order,reason:"Peças aplicadas no atendimento",operationId:randomUUID(),version:part.version};
    await tech.ask(moves,403,"POST",{...issue,kind:"Entrada"});
    const moveForm = web+"/pecas/"+part.id+"/movimentar?ordem="+order;
    await tech.form(moveForm,{"Input.Kind":issue.kind,"Input.Quantity":issue.quantity,"Input.OrderId":issue.orderId,
        "Input.Reason":issue.reason,"Input.OperationId":issue.operationId,"Input.Version":issue.version});
    const repeated = await tech.ask(moves,200,"POST",issue);
    assert.equal(repeated.repeated,true);
    assert.equal(repeated.balance,2);
    await tech.ask(moves,409,"POST",{...issue,quantity:1});
    const concurrent = {...issue,version:repeated.version};
    const outputs = await Promise.all([tech.ask(moves,[200,409],"POST",{...concurrent,operationId:randomUUID()}),
        tech.ask(moves,[200,409],"POST",{...concurrent,operationId:randomUUID()})]);
    const [winner] = outputs.filter(result=>result.id);
    assert.equal(outputs.filter(result=>result.id).length,1);
    assert.equal(winner.balance,0);
    await tech.ask(moves,400,"POST",{...issue,quantity:1,operationId:randomUUID(),version:winner.version});
    await tech.ask(moves,400,"POST",{...issue,kind:"Devolução",quantity:5,operationId:randomUUID(),version:winner.version});
    const returned = await tech.ask(moves,200,"POST",{...issue,kind:"Devolução",quantity:1,operationId:randomUUID(),version:winner.version});
    assert.equal(returned.balance,1);
    const orderMoves = await tech.ask(api+"/ordens/"+order+"/pecas",200);
    assert.equal(orderMoves.length,3);
    assert.equal(orderMoves.reduce((sum,row)=>sum+row.movement.quantity,0),-3);
    assert.ok(orderMoves.every(row=>row.orderId===order && !row.order));
    const detail = await tech.ask(web+"/ordens/"+order,200);
    assert.ok(detail.includes(part.number));
    assert.ok(detail.includes("Abrir estoque da ordem"));
    assert.equal((await admin.ask(moves,200)).length,4);
    return async () => {
        await tech.ask(moves,400,"POST",{...issue,quantity:1,operationId:randomUUID(),version:returned.version});
        const zero = await admin.ask(moves,200,"POST",{kind:"Ajuste",quantity:-1,reason:"Contagem de teste",operationId:randomUUID(),version:returned.version});
        assert.equal(zero.balance,0);
        await admin.ask(partUrl+"/situacao",204,"POST",{active:false,version:zero.version});
        assert.equal((await admin.ask(base+"?q="+suffix+"&arquivados=true",200))[0].part.active,false);
        await admin.ask(partUrl+"/situacao",204,"POST",{active:true,version:zero.version+1});
    };
}

async function securitySchedule(admin, tech, web, api, site, system, person, other, suffix) {
    const checklist = {name:"Checklist QA "+suffix,systemKind:"Alarme",questions:"Conferir sensor QA\nVerificar aviso QA",
        requirePhoto:true,requireSignature:true};
    const checklistForm = {"Input.Name":checklist.name,"Input.SystemKind":checklist.systemKind,"Input.Questions":checklist.questions,
        "Input.RequirePhoto":"true","Input.RequireSignature":"true"};
    await tech.ask(api+"/checklists",403,"POST",checklist);
    await admin.form(web+"/checklists/novo",checklistForm);
    const [{template,revision}] = await admin.ask(api+"/checklists?q="+suffix,200);
    assert.equal(revision.revision,1);
    const checklistUrl = api+"/checklists/"+template.id;

    const startYear = parseInt(suffix.slice(0,4),16)%68;
    let year;
    for (let offset=0; offset<68; offset++) {
        const candidate = 2030 + (startYear + offset)%68;
        const visits = await admin.ask(`${api}/agenda?tecnico=${person}&inicio=${candidate}-01-31&fim=${candidate}-03-01&size=100`,200);
        if (visits.every(row=>row.visit.cancelled)) { year = candidate; break; }
    }
    assert.ok(year,"Nenhum período livre na agenda de QA para conferir a recorrência mensal.");
    const minute = String(parseInt(suffix.slice(4),16)%60).padStart(2,"0");
    const startTime = "09:"+minute;
    const january = year+"-01-31";
    const february = new Date(Date.UTC(year,2,0)).toISOString().slice(0,10);
    const march = year+"-03-31";
    const planForm = {"Input.Name":"Plano QA "+suffix,"Input.SiteId":site.id,"Input.SystemId":system.id,"Input.ChecklistId":template.id,
        "Input.TechnicianId":person,"Input.Months":"1","Input.NextDate":january,"Input.StartTime":startTime,"Input.Duration":"15"};
    const planNew = web+"/preventivas/novo";
    await admin.form(planNew,planForm);
    const [{plan}] = await admin.ask(api+"/preventivas?q="+suffix,200);
    const planUrl = api+"/preventivas/"+plan.id;
    const planDetail = web+"/preventivas?id="+plan.id;
    const systemUrl = api+"/instalacoes/"+system.id;
    const systemVersion = (await admin.ask(systemUrl,200)).system.version;
    assert.deepEqual(editableFields(await admin.ask(web+"/preventivas/"+plan.id+"/editar",200)),editableFields(await admin.ask(planNew,200)));
    await tech.ask(planUrl,403);
    await admin.ask(checklistUrl+"/situacao",400,"POST",{active:false,version:template.version});
    await admin.ask(systemUrl+"/situacao",400,"POST",{active:false,version:systemVersion});
    await admin.form(web+"/preventivas?handler=Gerar",{id:plan.id,version:plan.version},302,planDetail);
    assert.equal((await admin.ask(planUrl,200)).plan.nextDate,february);
    await admin.ask(planUrl+"/visitas",409,"POST",{version:plan.version});

    const calendar = "/agenda?plano="+plan.id+"&inicio="+january+"&fim="+january;
    const [{visit}] = await tech.ask(api+calendar,200);
    assert.equal(visit.planDate,january);
    assert.equal(visit.technicianId,person);
    assert.ok((await admin.ask(web+calendar,200)).includes(startTime));
    const visitUrl = api+"/agenda/"+visit.id;
    const otherScope = {"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId};
    await admin.ask(visitUrl,404,"GET",undefined,otherScope);
    await tech.ask(web+"/agenda/novo",403);
    const manual = {siteId:site.id,systemId:system.id,checklistId:template.id,technicianId:person,kind:"Corretiva",
        date:january,startTime,duration:15,note:"Visita avulsa de teste"};
    await admin.ask(api+"/agenda",409,"POST",manual);
    const manualForm = {"Input.SiteId":site.id,"Input.SystemId":system.id,"Input.ChecklistId":template.id,"Input.TechnicianId":person,
        "Input.Kind":"Corretiva","Input.Date":january,"Input.StartTime":"16:"+minute,"Input.Duration":"15","Input.Note":manual.note};
    const newVisit = web+"/agenda/novo";
    await admin.form(newVisit,manualForm);
    const [manualRow] = (await admin.ask(api+"/agenda?unidade="+site.id+"&inicio="+january+"&fim="+january,200)).filter(row=>!row.visit.planId);
    const manualUrl = api+"/agenda/"+manualRow.visit.id;
    const editVisit = web+"/agenda/"+manualRow.visit.id+"/editar";
    assert.deepEqual(editableFields(await admin.ask(editVisit,200)),editableFields(await admin.ask(newVisit,200)));
    await admin.form(editVisit,{...manualForm,"Input.StartTime":"17:"+minute,"Input.Version":manualRow.visit.version});
    await admin.ask(manualUrl+"/cancelar",204,"POST",{version:manualRow.visit.version+1});
    assert.equal((await admin.ask(manualUrl,200)).status,"Cancelada");

    await admin.form(web+"/checklists/"+template.id+"/editar",{...checklistForm,"Input.Questions":"Pergunta da revisão nova","Input.Version":template.version});
    const second = await admin.ask(checklistUrl,200);
    assert.equal(second.revision.revision,2);
    assert.equal((await admin.ask(checklistUrl+"?revisao=1",200)).revision.id,revision.id);
    await admin.ask(checklistUrl,204,"PUT",{...checklist,questions:"Pergunta da revisão nova",version:second.template.version});
    assert.equal((await admin.ask(checklistUrl,200)).revision.revision,2);
    const {id:nextVisitId} = await admin.ask(planUrl+"/visitas",201,"POST",{version:plan.version+1});
    assert.equal((await admin.ask(api+"/agenda/"+nextVisitId,200)).revision,2);
    assert.equal((await admin.ask(planUrl,200)).plan.nextDate,march);
    assert.equal((await admin.ask(visitUrl,200)).revision,1);

    const configuration = api+"/configuracao/campos";
    const initial = await admin.ask(configuration,200);
    const manualField = await admin.ask(configuration,201,"POST",{name:"Autorização da visita "+suffix,stage:"ordens",kind:"text",required:true,
        condition:"Valor igual",field:"prioridade",value:"Normal",version:initial.version});
    const visitDetail = web+"/agenda?id="+visit.id;
    await admin.form(web+"/agenda?handler=Ordem",{id:visit.id,version:visit.version},302,visitDetail);
    const linked = await tech.ask(visitUrl,200);
    assert.equal(linked.status,"Em atendimento");
    const order = linked.visit.orderId;
    assert.ok(order);
    assert.equal((await admin.ask(visitUrl+"/ordem",200,"POST",{version:visit.version})).orderId,order);
    const task = api+"/ordens/"+order;
    const partial = await tech.ask(task,200);
    const manualKey = "personalizado_"+manualField.id.replaceAll("-", "");
    assert.equal(partial.next.key,"ordens","O preenchimento automático deve parar na etapa que exige dados adicionais.");
    assert.deepEqual(partial.history.map(entry=>entry.stage),["unidades","equipamentos","ocorrencias"]);
    await admin.form(web+"/configuracao?handler=Restaurar",{selection:initial.version,version:initial.version+1},302,web+"/configuracao");
    await tech.ask(task+"/eventos",200,"POST",{operationId:randomUUID(),version:partial.order.version,stage:"ordens",
        values:{prioridade:"Normal",janela:january,[manualKey]:"Autorizado pela equipe de teste"}});
    const detail = await tech.ask(task,200);
    assert.equal(detail.visitId,visit.id);
    assert.deepEqual(detail.checklist.questions,checklist.questions.split("\n"));
    assert.equal(detail.next.photoRequired,true);
    assert.equal(detail.next.signatureRequired,true);
    assert.ok((await tech.ask(web+"/ordens/"+order,200)).includes("Abrir visita agendada"));
    assert.ok((await tech.ask(api+"/campo/fila",200)).orders.some(item=>item.id===order));
    const image = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/Xv0AAAAASUVORK5CYII=";
    const event = {operationId:randomUUID(),version:detail.order.version,stage:"checklists",evidence:image,signature:image,
        values:{diagnostico:"Visita QA",teste:"Checklist QA",conforme:"true",item_1:"Sim",item_2:"Não se aplica"}};
    const sync = api+"/campo/"+order+"/sincronizar";
    const progress = {operationId:randomUUID(),version:detail.order.version,stage:"checklists",values:{},
        fieldReport:{status:"Aguardando revisão",note:"Aguardar conferência da equipe"}};
    await admin.ask(sync,403,"POST",progress);
    await tech.ask(sync,400,"POST",{...progress,fieldReport:{status:"Fechado"}});
    await tech.ask(sync,400,"POST",{...progress,evidence:image});
    const advanced = await tech.ask(sync,200,"POST",progress);
    assert.deepEqual([advanced.held,advanced.completed,advanced.fieldStatus],[true,false,"Aguardando revisão"]);
    assert.equal((await tech.ask(sync,200,"POST",progress)).repeated,true);
    await tech.ask(sync,409,"POST",{...progress,fieldReport:{...progress.fieldReport,note:"Outra operação"}});
    await tech.ask(sync,409,"POST",event);
    assert.equal((await tech.ask(api+"/campo/fila",200)).orders.find(row=>row.id===order).fieldStatus,"Aguardando revisão");
    event.version = advanced.version;
    event.fieldReport = {status:"Concluído",note:"Entrega de teste",
        checklist:{identified:true,evidenceChecked:true,conclusionChecked:true,note:"Equipamento identificado"},
        signer:{signer:"Pessoa de teste",relation:"Responsável pela visita",acknowledged:true}};
    await tech.ask(sync,400,"POST",{...event,fieldReport:{...event.fieldReport,signer:{...event.fieldReport.signer,acknowledged:false}}});
    await tech.ask(sync,400,"POST",{...event,evidence:null});
    await tech.ask(sync,400,"POST",{...event,signature:null});
    await tech.ask(sync,400,"POST",{...event,values:{...event.values,item_2:"Indefinido"}});
    await tech.ask(sync,200,"POST",event);
    await tech.ask(sync,200,"POST",event);
    const completed = await tech.ask(task,200);
    const checklistHistory = completed.history.filter(entry=>entry.stage==="checklists");
    assert.equal(checklistHistory.length,2);
    assert.equal(JSON.parse(checklistHistory[0].evidence).field.status,"Aguardando revisão");
    assert.equal(JSON.parse(checklistHistory[1].evidence).field.checklist.identified,true);
    assert.ok((await tech.ask(web+"/ordens/"+order,200)).includes("Equipamento identificado"));
    await tech.ask(task+"/eventos",200,"POST",{operationId:randomUUID(),version:completed.order.version,stage:"relatorio-visita",values:{conclusao:"Visita concluída"}});
    assert.equal((await tech.ask(visitUrl,200)).status,"Concluída");
    const pdf = await tech.ask(web+"/ordens/"+order+"?handler=Documento",200);
    assert.match(pdf,/^%PDF-1\.4/);
    assert.match(pdf,/Conferir sensor QA.*Sim/);
    assert.doesNotMatch(pdf,/Pergunta da revisão nova/);
    await admin.ask(api+"/agenda/"+nextVisitId+"/cancelar",204,"POST",{version:1});
    await admin.ask(planUrl+"/situacao",204,"POST",{active:false,version:plan.version+2});
    const {template:latest} = await admin.ask(checklistUrl,200);
    await admin.ask(checklistUrl+"/situacao",204,"POST",{active:false,version:latest.version});
    await admin.ask(systemUrl+"/situacao",204,"POST",{active:false,version:systemVersion});
    console.log("seguranca · agenda, recorrência, checklist versionado, evidências, sincronização e relatório da visita conferidos");
}

async function checkSecurityQuotes(admin, tech, web, api, site, person, outsideUnits, suffix) {
    const base=api+"/orcamentos", page=web+"/orcamentos";
    const date=new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"});
    const day=offset=>date.format(new Date(Date.now()+offset*86400000));
    const [today,tomorrow,expiry]=[0,1,30].map(day);
    const installation=await admin.ask(api+"/instalacoes",201,"POST",{siteId:site.id,name:"Alarme comercial QA "+suffix,kind:"Alarme"});
    const {system}=await admin.ask(api+"/instalacoes/"+installation.id,200);
    const secondSite=await admin.ask(api+"/unidades",201,"POST",{clientUnitId:site.clientUnitId,name:"Outra unidade do orçamento "+suffix,address:"Rua de teste"});
    const foreign=await admin.ask(api+"/instalacoes",201,"POST",{siteId:secondSite.id,name:"Sistema de outra unidade",kind:"Alarme"});
    const additional=await admin.ask(api+"/instalacoes",201,"POST",{siteId:site.id,name:"Câmera de orçamento QA "+suffix,kind:"CFTV"});
    const {sites,systems}=await admin.ask(base+"/opcoes?unidade="+site.id,200);
    assert.deepEqual(sites.map(row=>row.id),[site.id]);
    assert.ok(systems.some(row=>row.id===system.id) && !systems.some(row=>row.id===foreign.id));
    assert.ok((await admin.ask(web+"/unidades?id="+site.id,200)).includes(page+"/novo?origem="+site.id));
    const createPage=page+"/novo?origem="+site.id;
    assert.ok((await admin.ask(createPage,200)).includes(site.id));
    const input={operation:randomUUID(),clientUnitId:site.clientUnitId,siteId:site.id,equipment:[system.id,additional.id],services:"Ajuste técnico QA "+suffix};
    await admin.ask(base,400,"POST",{...input,equipment:[foreign.id]});
    await admin.ask(base,400,"POST",{...input,clientUnitId:randomUUID()});
    const created=await Promise.all([1,2].map(()=>admin.ask(base,201,"POST",input)));
    assert.deepEqual(created[0],created[1]);
    await admin.ask(base,409,"POST",{...input,services:"Alteração da mesma operação"});
    const {id}=created[0], detail=base+"/"+id, screen=page+"/"+id;
    const draft=await admin.ask(detail,200);
    assert.match(draft.quote.code,/^OT\d{3,}$/);
    const conversion={operation:randomUUID(),version:draft.quote.version,technician:person,due:tomorrow};
    await admin.ask(detail+"/ordem/previa",400,"POST",conversion);
    await admin.ask(detail+"/decisao",400,"POST",{version:draft.quote.version,status:"Aprovado",note:"Teste sem valor e validade"});
    const editor=screen+"/editar";
    const html=await admin.ask(editor,200);
    const operation=html.match(/name="Input.Operation"[^>]*value="([0-9a-f-]{36})"/)?.[1];
    assert.ok(operation);
    const fields={"Input.Operation":operation,"Input.ClientUnitId":site.clientUnitId,"Input.SiteId":site.id,
        "Input.Equipment":system.id,"Input.Services":input.services,"Input.ValidUntil":expiry,Total:"1200.75","Input.Version":draft.quote.version};
    const invalid=await admin.form(editor,{...fields,Total:"1.200,75"},400);
    assert.ok(invalid.includes("Informe o total em reais") && invalid.includes('value="1.200,75"'));
    await admin.form(editor,fields);
    const current=await admin.ask(detail,200);
    assert.deepEqual([current.quote.id,current.quote.total,current.quote.validUntil,current.quote.siteId],[id,1200.75,expiry,site.id]);
    assert.deepEqual(current.equipment.map(row=>row.id),[system.id]);
    await admin.ask(detail,409,"PUT",{...input,version:draft.quote.version});
    await admin.form(screen+"?handler=Decidir",{version:current.quote.version,decision:"Aprovado",DecisionNote:"Aceite fictício"},302,screen);
    const approved=await admin.ask(detail,200);
    assert.equal(approved.quote.status,"Aprovado");
    assert.deepEqual(approved.history.map(row=>row.status),["Aprovado","Rascunho","Rascunho"]);
    const pdf=await admin.ask(detail+"/pdf",200);
    assert.ok(pdf.startsWith("%PDF") && pdf.includes(current.quote.code) && pdf.includes(system.name));
    const ready={...conversion,version:approved.quote.version};
    const preview=await admin.ask(detail+"/ordem/previa",200,"POST",ready);
    assert.equal(preview.quote.id,id);
    assert.equal(preview.technician,"Marina Souza");
    assert.equal(preview.due,tomorrow);
    await admin.ask(detail+"/ordem/previa",400,"POST",{...ready,due:day(-1)});
    const quoteOrder=await Promise.all([1,2].map(()=>admin.ask(detail+"/ordem",200,"POST",ready)));
    assert.deepEqual(quoteOrder[0],quoteOrder[1]);
    await admin.ask(detail+"/ordem",409,"POST",{...ready,due:today});
    const order=api+"/ordens/"+quoteOrder[0].id;
    const task=await tech.ask(order,200);
    assert.equal(task.order.clientUnitId,site.clientUnitId);
    assert.equal(task.order.assignedId,person);
    assert.equal(task.securityQuote.services,input.services);
    assert.deepEqual(task.securityQuote.equipment.map(row=>row.id),[system.id]);
    assert.equal(task.securityQuote.total,undefined);
    assert.deepEqual(task.history,[]);
    const stage=await tech.ask(web+"/operacao/unidades/"+quoteOrder[0].id,200);
    const local=stage.match(/name="field_local"[^>]*value="([^"]*)"/)?.[1];
    const point=stage.match(/name="field_ponto"[^>]*value="([^"]*)"/)?.[1];
    const decode=value=>value?.replace(/&#x([a-f0-9]+);/gi,(_,hex)=>String.fromCodePoint(parseInt(hex,16)));
    assert.deepEqual([decode(local),decode(point)],[site.name,site.reference || site.address]);
    await admin.ask(order,400,"PUT",{title:task.order.title,clientUnit:randomUUID(),assigned:person,due:tomorrow,version:task.order.version});
    const final=await admin.ask(detail,200);
    assert.deepEqual([final.quote.status,final.quote.orderId,final.history[0].status],["Convertido",quoteOrder[0].id,"Convertido"]);
    assert.ok((await admin.ask(base+"?unidade="+site.id+"&situacao=Convertido&q="+final.quote.code,200)).items.some(row=>row.id===id));
    await tech.ask(detail,403);
    await tech.ask(detail+"/pdf",403);
    for (const unit of outsideUnits) {
        const foreignScope={"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(detail,404,"GET",undefined,foreignScope);
        await admin.ask(detail+"/pdf",404,"GET",undefined,foreignScope);
    }
    const audit=await admin.ask(web+"/auditoria?formato=csv",200);
    for (const label of ["Cadastrar orçamento técnico","Editar orçamento técnico","Registrar decisão do orçamento técnico",
        "Converter orçamento técnico em ordem","Baixar orçamento técnico"]) assert.ok(audit.includes(label),label);
    console.log("seguranca · orçamento técnico, edição, PDF, aceite, prévia, conversão concorrente e escopo da ordem conferidos");
    await checkSecurityContracts(admin,tech,web,api,site,system,additional.id,person,outsideUnits,final.quote,suffix,day);
}

async function checkSecurityContracts(admin, tech, web, api, site, system, extraSystem, person, outsideUnits, quote, suffix, day) {
    const base=api+"/contratos", page=web+"/contratos", origin=page+"/novo?orcamento="+quote.id;
    assert.ok((await admin.ask(web+"/orcamentos/"+quote.id,200)).includes(origin));
    assert.ok((await admin.ask(origin,200)).includes(quote.code));
    const source=await admin.ask(base+"/orcamento/"+quote.id,200);
    assert.deepEqual([source.id,source.siteId,source.clientUnitId,source.service],[quote.id,site.id,site.clientUnitId,quote.services]);
    const input={operation:randomUUID(),quoteId:quote.id,siteId:site.id,clientUnitId:site.clientUnitId,service:"Manutencao QA "+suffix,
        coverage:"Sensores e central",months:1,startsOn:day(0),endsOn:day(60)};
    await admin.ask(base,400,"POST",{...input,endsOn:day(-1)});
    await admin.ask(base,400,"POST",{...input,clientUnitId:randomUUID()});
    const created=await Promise.all([1,2].map(()=>admin.ask(base,201,"POST",input)));
    assert.deepEqual(created[0],created[1]);
    await admin.ask(base,409,"POST",{...input,operation:randomUUID()});
    const {id}=created[0], detail=base+"/"+id, screen=page+"/"+id;
    const draft=await admin.ask(detail,200);
    assert.match(draft.contract.code,/^CM\d{3,}$/);
    assert.deepEqual([draft.quoteId,draft.contract.state,draft.plans.length],[quote.id,"Rascunho",0]);
    await admin.ask(origin,302);
    const editor=screen+"/editar";
    const operation=(await admin.ask(editor,200)).match(/name="Input.Operation"[^>]*value="([0-9a-f-]{36})"/)?.[1];
    assert.ok(operation);
    const fields={"Input.Operation":operation,"Input.QuoteId":quote.id,"Input.SiteId":site.id,"Input.ClientUnitId":site.clientUnitId,
        "Input.Service":input.service,"Input.Coverage":"Cobertura atualizada QA","Input.Months":input.months,
        "Input.StartsOn":input.startsOn,"Input.EndsOn":input.endsOn,"Input.Version":draft.contract.version};
    const invalid=await admin.form(editor,{...fields,"Input.EndsOn":day(-1)},400);
    assert.ok(invalid.includes("Cobertura atualizada QA"));
    await admin.form(editor,fields);
    const edited=await admin.ask(detail,200);
    assert.equal(edited.coverage,fields["Input.Coverage"]);
    await admin.ask(detail,409,"PUT",{...input,version:draft.contract.version});
    const preview=await admin.ask(detail+"/pdf",200);
    assert.ok(preview.startsWith("%PDF") && preview.includes(quote.code) && preview.includes(edited.contract.code));
    const checklist=await admin.ask(api+"/checklists",201,"POST",{name:"Plano contratual QA "+suffix,systemKind:system.kind,questions:"Conferir cobertura"});
    const calendar=await admin.ask(api+"/agenda?inicio="+day(2)+"&fim="+day(10)+"&tecnico="+person+"&size=100",200);
    const nextDate=Array.from({length:9},(_,index)=>day(index+2)).find(date=>{
        const start=Date.parse(date+"T17:45:00-03:00");
        return calendar.every(({visit})=>visit.cancelled || Date.parse(visit.ends)<=start || Date.parse(visit.starts)>=start+30*60000);
    });
    assert.ok(nextDate,"Horário livre para a visita de teste.");
    const planInput={contractId:id,siteId:site.id,systemId:system.id,checklistId:checklist.id,technicianId:person,
        name:"Preventiva vinculada QA "+suffix,months:1,nextDate,startTime:"17:45",duration:30};
    const plans=api+"/preventivas", planForm=web+"/preventivas/novo?contrato="+id;
    await admin.ask(plans,400,"POST",planInput);
    const decide=async (version,state)=>admin.ask(detail+"/decisao",204,"POST",{version,state,note:"Decisão QA "+state});
    await decide(edited.contract.version,"Arquivado");
    assert.ok((await admin.ask(base+"?situacao=Arquivado&q="+edited.contract.code,200)).items.some(row=>row.id===id));
    await decide(edited.contract.version+1,"Rascunho");
    await admin.form(screen+"?handler=Decidir",{version:edited.contract.version+2,decision:"Ativo",DecisionNote:"Ativação fictícia"},302,screen);
    const active=await admin.ask(detail,200);
    assert.deepEqual(active.history.slice(0,3).map(row=>row.state),["Ativo","Rascunho","Arquivado"]);
    await admin.ask(detail,400,"PUT",{...input,version:active.contract.version});
    await admin.ask(plans,400,"POST",{...planInput,months:12});
    await admin.ask(plans,400,"POST",{...planInput,systemId:extraSystem});
    await admin.ask(plans,400,"POST",{...planInput,nextDate:day(61)});
    const form=await admin.ask(planForm,200);
    assert.ok(form.includes(edited.contract.code) && form.includes(system.id) && !form.includes(extraSystem));
    await admin.form(planForm,{"Input.ContractId":id,"Input.Name":planInput.name,"Input.SiteId":site.id,"Input.SystemId":system.id,
        "Input.ChecklistId":checklist.id,"Input.TechnicianId":person,"Input.Months":1,"Input.NextDate":planInput.nextDate,
        "Input.StartTime":planInput.startTime,"Input.Duration":30,"Input.Version":0});
    const withPlan=await admin.ask(detail,200);
    assert.equal(withPlan.plans.length,1);
    const plan=plans+"/"+withPlan.plans[0].id;
    const saved=await admin.ask(plan,200);
    assert.equal(saved.contract.id,id);
    const appointment=await admin.ask(plan+"/visitas",201,"POST",{version:saved.plan.version});
    const visit=await tech.ask(api+"/agenda/"+appointment.id,200);
    assert.equal(visit.visit.planId,saved.plan.id);
    const service=await admin.ask(api+"/agenda/"+appointment.id+"/ordem",200,"POST",{version:visit.visit.version});
    assert.equal((await tech.ask(api+"/ordens/"+service.orderId,200)).order.assignedId,person);
    await decide(active.contract.version,"Encerrado");
    const updated=await admin.ask(plan,200);
    await admin.ask(plan+"/visitas",400,"POST",{version:updated.plan.version});
    assert.equal((await admin.ask(detail,200)).plans[0].id,saved.plan.id);
    await tech.ask(detail,403);
    await tech.ask(detail+"/pdf",403);
    for (const unit of outsideUnits) {
        const foreignScope={"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(detail,404,"GET",undefined,foreignScope);
        await admin.ask(detail+"/pdf",404,"GET",undefined,foreignScope);
    }
    const unitEntry=page+"/novo?origem="+site.id;
    assert.ok((await admin.ask(web+"/unidades?id="+site.id,200)).includes(unitEntry));
    const looseService="Manutencao avulsa "+suffix;
    await admin.form(unitEntry,{...fields,"Input.Operation":randomUUID(),"Input.Version":0,"Input.QuoteId":"",
        "Input.Service":looseService,"Input.EndsOn":""});
    const [loose]=(await admin.ask(base+"?q="+encodeURIComponent(looseService),200)).items;
    const avulso=await admin.ask(base+"/"+loose.id,200);
    assert.deepEqual([avulso.quoteId,avulso.contract.siteId,avulso.contract.endsOn],[null,site.id,null]);
    const audit=await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(audit.includes("Alterar situação do contrato de manutenção"));
    console.log("seguranca · contrato de orçamento, PDF, vigência, plano, visita, ordem, encerramento e isolamento conferidos");
}

async function checkSecurityInitialAddress(admin, web, api) {
    const stamp = randomUUID().slice(0,8);
    const name = "Cliente do endereço inicial "+stamp;
    const invalid = await admin.form(web+"/clientes/novo",{name,address:"","initialAddress.Street":"Rua do endereço inicial",
        "initialAddress.Number":"10","initialAddress.City":"Belo Horizonte"},400);
    assert.ok(invalid.includes("Selecione uma UF v"));
    assert.deepEqual(await admin.ask(api+"/clientes?nome="+encodeURIComponent(name),200),[]);
    const created = await admin.ask(api+"/clientes",201,"POST",{name,address:"",contact:"",email:"",
        initialAddress:{postalCode:"30100100",street:"Rua do endereço inicial",number:"10",complement:"Sala 2",district:"Centro",city:"Belo Horizonte",state:"MG"}});
    const [{entry}] = await admin.ask(api+"/enderecos?cliente="+created.id,200);
    assert.equal(entry.complement,"Sala 2");
    const formPath = web+"/unidades/novo?clienteOrigem="+created.id;
    const unitName = "Unidade do endereço inicial "+stamp;
    const copied = await admin.form(formPath+"&handler=CopiarEndereco",{
        "Input.ClientUnitId":created.id,"Input.Name":unitName,endereco:entry.id},200,formPath);
    const form = copied.match(/<form\b(?=[^>]*class="form-grid")([^>]*)>([\s\S]*?)<\/form>/i);
    assert.ok(form,"Formulário da unidade após a cópia");
    const action = form[1].match(/action="([^"]+)"/)?.[1]?.replaceAll("&amp;","&");
    assert.equal(action,formPath,"Salvar deve gravar a unidade após copiar o endereço");
    const input = key => {
        const field = [...form[2].matchAll(/<input\b[^>]*>/gi)].find(([tag])=>tag.includes('name="'+key+'"'))?.[0];
        return (field?.match(/value="([^"]*)"/)?.[1] ?? "")
            .replace(/&#x([0-9a-f]+);/gi,(_,hex)=>String.fromCodePoint(parseInt(hex,16)))
            .replaceAll("&amp;","&");
    };
    const id = input("Input.ClientUnitId"), renderedUnitName = input("Input.Name"), complement = input("Input.AddressDetails.Complement");
    assert.deepEqual([id,renderedUnitName,complement],[created.id,unitName,"Sala 2"]);
    const saved = await admin.ask(action,302,"POST",new URLSearchParams({
        __RequestVerificationToken:input("__RequestVerificationToken"),"Input.ClientUnitId":id,"Input.Name":renderedUnitName,
        "Input.AddressDetails.PostalCode":input("Input.AddressDetails.PostalCode"),"Input.AddressDetails.Street":input("Input.AddressDetails.Street"),
        "Input.AddressDetails.Number":input("Input.AddressDetails.Number"),"Input.AddressDetails.Complement":complement,
        "Input.AddressDetails.District":input("Input.AddressDetails.District"),"Input.AddressDetails.City":input("Input.AddressDetails.City"),
        "Input.AddressDetails.State":"MG"
    }));
    const siteId = new URL(saved,origin).searchParams.get("unidade");
    assert.ok(siteId,"A unidade salva deve retomar o cadastro do equipamento");
    const {site} = await admin.ask(api+"/unidades/"+siteId,200);
    assert.equal(site.addressDetails.complement,"Sala 2");
}

async function securityPilot() {
    const web = "/seguranca";
    const api = web + "/api/v1";
    const admin = new Client();
    const context = await admin.authenticate("seguranca");
    const branch = context.units.find(unit => unit.company === "Órbita Segurança Eletrônica" && unit.branch === "Filial Contagem");
    assert.ok(branch, "Filial de teste do técnico");
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const [{localId:clientUnitId}] = await admin.ask(api+"/clientes",200);
    await checkSecurityInitialAddress(admin,web,api);
    const suffix = randomUUID().slice(0,8);
    const name = "Unidade QA "+suffix;
    const ref = "CENTRAL-"+suffix;
    const keys = ["unidades","instalacoes","ocorrencias","triagem","integracao-central"];
    for (const key of keys) assert.match(await admin.ask(web+"/"+key,200),/<h1>/);
    const siteInput = {"Input.ClientUnitId":clientUnitId,"Input.Name":name,"Input.Address":"Rua QA 100",
        "Input.Reference":"Portaria","Input.Contact":"Recepção de teste","Input.BusinessHours":"08h às 18h"};
    const invalid = await admin.form(web+"/unidades/novo",{...siteInput,"Input.Address":""},400);
    assert.ok(invalid.includes(name));
    await admin.form(web+"/unidades/novo",siteInput);
    let [{site}] = await admin.ask(api+"/unidades?q="+suffix,200);
    const editSite = web+"/unidades/"+site.id+"/editar";
    assert.match(await admin.ask(editSite,200),/Editar unidade monitorada/);
    await admin.form(editSite,{...siteInput,"Input.Address":"Rua QA 200","Input.Version":site.version});
    ({site} = await admin.ask(api+"/unidades/"+site.id,200));
    assert.equal(site.address,"Rua QA 200");
    const systemInput = {"Input.SiteId":site.id,"Input.Name":"Alarme QA "+suffix,"Input.Kind":"Alarme","Input.Points":"4",
        "Input.Connection":"IP","Input.Technology":"Central de teste","Input.MonitoringReference":ref};
    await admin.form(web+"/instalacoes/novo?unidade="+site.id,systemInput);
    let [{system}] = await admin.ask(api+"/instalacoes?unidade="+site.id,200);
    await admin.form(web+"/instalacoes/"+system.id+"/editar",{...systemInput,"Input.Points":"6","Input.Version":system.version});
    ({system} = await admin.ask(api+"/instalacoes/"+system.id,200));
    assert.equal(system.points,6);
    assert.equal((await admin.ask(api+"/unidades/"+site.id,200)).systems,1);
    await admin.ask(api+"/unidades/"+site.id+"/situacao",400,"POST",{active:false,version:site.version});
    const spare = await admin.ask(api+"/unidades",201,"POST",{clientUnitId,name:"Unidade de concorrência "+suffix,address:"Rua QA 300"});
    await admin.ask(api+"/ocorrencias",400,"POST",{siteId:spare.id,systemId:system.id,category:"Alarme",priority:"Normal"});
    const [installation, archived] = await Promise.all([
        admin.ask(api+"/instalacoes",[201,400],"POST",{siteId:spare.id,name:"Instalação concorrente",kind:"Alarme"}),
        admin.ask(api+"/unidades/"+spare.id+"/situacao",[204,400],"POST",{active:false,version:1})]);
    assert.notEqual(Boolean(installation.id),archived === "","A instalação e o arquivamento não podem vencer simultaneamente.");
    const other = context.units.find(item=>item.companyId!==branch.companyId);
    assert.ok(other);
    await admin.ask(api+"/unidades/"+site.id,404,"GET",undefined,{"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId});
    const otherProduct = new Client();
    await otherProduct.authenticate("extintores");
    await otherProduct.ask("/extintores/unidades",404);
    await otherProduct.ask("/extintores/api/v1/instalacoes",404);

    const localTime = extraMs => new Date(Date.now() - 3*3600000 + extraMs).toISOString().slice(0,16);
    const manual = {"Input.SiteId":site.id,"Input.SystemId":system.id,"Input.Category":"Acesso","Input.Priority":"Normal",
        "Input.Description":"Ocorrência manual "+suffix,LocalDate:localTime(-60000)};
    await admin.form(web+"/ocorrencias/novo?unidade="+site.id,manual);
    const [{occurrence:unassigned}] = await admin.ask(api+"/ocorrencias?unidade="+site.id,200);
    const editOccurrence = web+"/ocorrencias/"+unassigned.id+"/editar";
    await admin.form(editOccurrence,{...manual,"Input.Priority":"Alta","Input.Version":unassigned.version});
    assert.equal((await admin.ask(api+"/ocorrencias/"+unassigned.id,200)).occurrence.priority,"Alta");
    const event = {reference:ref,protocol:"EVT-"+suffix,environment:"Demonstração",category:"Alarme",priority:"Normal",description:"Evento de teste"};
    const receipts = await Promise.all([admin.ask(api+"/integracao-central",[200,201],"POST",event),admin.ask(api+"/integracao-central",[200,201],"POST",event)]);
    const [{occurrenceId}] = receipts;
    assert.equal(receipts[1].occurrenceId,occurrenceId);
    assert.deepEqual(receipts.map(receipt=>receipt.repeated).sort(),[false,true]);
    const monitored = web+"/integracao-central";
    await admin.form(monitored,{"Input.Reference":ref.toUpperCase(),"Input.Protocol":event.protocol,"Input.Environment":event.environment,
        "Input.Category":event.category,"Input.Priority":event.priority,"Input.Description":event.description});
    const caseUrl = api+"/ocorrencias/"+occurrenceId;
    const [[receipt],{occurrence}] = await Promise.all([admin.ask(api+"/integracao-central?q="+suffix,200),admin.ask(caseUrl,200)]);
    assert.equal(receipt.occurrence.id,occurrenceId);
    assert.equal(occurrence.siteId,site.id);
    assert.equal(occurrence.systemId,system.id);
    assert.match(occurrence.number,/^[A-Z]{2}\d{3}$/);

    const tech = new Client();
    await tech.authenticate("seguranca","tecnico","Tonni-Demo!2026");
    await tech.ask(caseUrl,404);
    await tech.ask(web+"/triagem",403);
    await tech.ask(web+"/integracao-central",403);
    const triageUrl = web+"/triagem?id="+occurrenceId;
    const selection = await admin.ask(triageUrl,200);
    const person = selection.match(/<option value="([0-9a-f-]{36})"[^>]*>Marina Souza<\/option>/i)?.[1];
    assert.ok(person);
    await admin.form(triageUrl,{id:occurrenceId,Technician:person,Priority:"Alta",Deadline:localTime(86400000),CreateOrder:"true",Note:"Atendimento para o técnico",Version:occurrence.version});
    const {occurrence:linked} = await admin.ask(caseUrl,200);
    assert.equal(linked.status,"Em atendimento");
    assert.ok(linked.orderId);
    await tech.ask(api+"/ocorrencias/"+unassigned.id,404);
    await tech.ask(caseUrl+"/resolver",400,"POST",{version:linked.version,note:"Ordem em aberto"});
    const task = api+"/ordens/"+linked.orderId;
    const before = await tech.ask(task,200);
    assert.match(await tech.ask(web+"/ordens/"+linked.orderId,200),/Abrir ocorr.ncia vinculada/);
    await admin.ask(task,400,"PUT",{title:before.order.title,clientUnit:clientUnitId,assigned:null,due:localTime(86400000).slice(0,10),version:before.order.version});
    assert.deepEqual(before.history.map(entry=>entry.stage),["unidades","equipamentos","ocorrencias","ordens"]);
    assert.equal(before.next.key,"checklists");
    assert.equal((await tech.ask(api+"/campo/fila",200)).orders.some(order=>order.id===linked.orderId),true);
    const verifyClosedStock = await securityStock(admin,tech,web,api,system,linked.orderId,other,suffix);
    await tech.ask(task+"/eventos",200,"POST",{operationId:randomUUID(),version:before.order.version,stage:"checklists",
        values:{diagnostico:"Diagnóstico de teste",teste:"Checklist de teste",conforme:"true"}});
    const afterChecklist = await tech.ask(task,200);
    await tech.ask(task+"/eventos",200,"POST",{operationId:randomUUID(),version:afterChecklist.order.version,stage:"relatorio-visita",values:{conclusao:"Visita concluída"}});
    await verifyClosedStock();
    await tech.form(web+"/ocorrencias?handler=Resolver",{id:occurrenceId,version:linked.version,resolution:"Atendimento encerrado"},302,web+"/ocorrencias?id="+occurrenceId);
    assert.equal((await admin.ask(caseUrl,200)).occurrence.status,"Resolvida");
    assert.deepEqual((await admin.ask(caseUrl+"/historico",200)).map(item=>item.action),["Recebida da central","Ocorrência encaminhada","Ocorrência resolvida"]);
    const period = "inicio="+localTime(-86400000).slice(0,10)+"&fim="+localTime(0).slice(0,10);
    const history = "/historico?unidade="+site.id+"&sistema="+system.id+"&"+period;
    const timeline = await tech.ask(api+history,200);
    assert.ok(timeline.every(item=>item.occurrenceId===occurrenceId));
    assert.equal(timeline.length,3);
    assert.match(await admin.ask(web+history,200),/Hist.rico da unidade e dos ativos/);
    const report = "/desempenho?filial="+branch.branchId+"&unidade="+site.id+"&tecnico="+person+"&categoria=Alarme&"+period;
    const performances = await admin.ask(api+report,200);
    assert.equal(performances.length,1);
    const [performance] = performances;
    assert.equal(performance.siteId,site.id);
    assert.equal(performance.site,name);
    assert.equal(performance.technician,"Marina Souza");
    assert.equal(performance.resolved,1);
    assert.equal(performance.withinDeadline,1);
    assert.equal(performance.visits,1);
    assert.equal(typeof performance.averageMinutes,"number");
    assert.ok(performance.averageMinutes>=0);
    const reportView = await tech.ask(web+report,200);
    assert.ok(reportView.includes(name) && reportView.includes("Atendimento por unidade e t"));
    const csv = await admin.ask(web+report+"&formato=csv",200);
    assert.ok(csv.includes('"'+name+'";"Marina Souza";1;0;1;1;1;1;'));
    await admin.ask(api+"/desempenho?filial="+other.branchId+"&"+period,403);
    await admin.ask(api+"/ocorrencias/"+unassigned.id+"/resolver",204,"POST",{version:unassigned.version+1,note:"Ocorrência manual verificada"});
    await admin.ask(api+"/instalacoes/"+system.id+"/situacao",204,"POST",{active:false,version:system.version});
    await admin.ask(api+"/unidades/"+site.id+"/situacao",204,"POST",{active:false,version:site.version});
    await admin.ask(api+"/instalacoes/"+system.id+"/situacao",400,"POST",{active:true,version:system.version+1});
    await admin.ask(api+"/unidades/"+site.id+"/situacao",204,"POST",{active:true,version:site.version+1});
    await admin.ask(api+"/instalacoes/"+system.id+"/situacao",204,"POST",{active:true,version:system.version+1});
    await securitySchedule(admin,tech,web,api,site,system,person,other,suffix);
    await checkApprovalDecisions(admin,tech,web,api,clientUnitId,other,suffix);
    await checkTransitionDecisions(admin,tech,web,api,clientUnitId,suffix);
    await checkCustomFieldExecution(admin,tech,web,api,clientUnitId,person);
    const sibling=context.units.find(unit=>unit.companyId===branch.companyId && unit.branchId!==branch.branchId);
    assert.ok(sibling,"Outra filial da mesma empresa");
    await checkSecurityQuotes(admin,tech,web,api,site,person,[other,sibling],suffix);
    console.log("seguranca · unidade, instalação, evento deduplicado, triagem, ordem atribuída e resolução conferidos");
    console.log("seguranca · estoque, baixas concorrentes, devolução, histórico, arquivamento e isolamento conferidos");
    console.log("seguranca · histórico por unidade e indicadores por técnico validados no relatório e no CSV");
}

async function approveWorkshopQuote(admin, api, order, items) {
    const validUntil = new Date(Date.now()+15*86400000).toISOString().slice(0,10);
    const quotes = api+"/orcamentos";
    const draft = await admin.ask(quotes,201,"POST",{operation:randomUUID(),order,validUntil,items});
    const path = quotes+"/"+draft.id;
    await admin.ask(path+"/apresentar",204,"POST",{version:1});
    await admin.ask(path+"/decisao",204,"POST",{version:2,approved:true,respondent:"Cliente fictício",method:"Presencial"});
}

async function checkWorkshopPurchaseMaterial(admin, web, draft, material) {
    const purchase = web + "/compras/nova?q=Compra%20fict%C3%ADcia&p=2";
    const open = () => admin.form(purchase + "&handler=NovoMaterial", draft, 302, purchase);
    const materialForm = await open();
    const source = new URL(materialForm, origin);
    assert.equal(source.pathname, web + "/estoque/novo");
    const draftId = source.searchParams.get("rascunhoCompra");
    assert.match(draftId, /^[0-9a-f-]{36}$/);
    await admin.ask(web + "/fornecedores/novo?rascunhoCompra=" + draftId, 404);
    const form = await admin.ask(materialForm, 200);
    const cancel = form.match(/href="([^"]+)"[^>]*>Cancelar<\/a>/)?.[1]?.replaceAll("&amp;", "&");
    assert.equal(cancel, purchase + "&rascunhoCompra=" + draftId);
    const restored = await admin.ask(cancel, 200);
    assert.ok(restored.includes(draft.Items));
    assert.ok(restored.includes(draft.Total));
    assert.ok(restored.includes(draft.ExpectedOn));

    const second = await open();
    const invalid = await admin.form(second, { ...material, "Input.Batch": "" }, 400);
    assert.ok(invalid.includes(material["Input.Code"]));
    assert.match(invalid.match(/role="alert">([^<]+)/)?.[1] ?? "", /^Lote: informe um valor v(?:á|&#xE1;)lido/);
    const saved = await admin.form(second, material);
    const result = new URL(saved, origin);
    assert.equal(result.pathname, web + "/compras/nova");
    assert.equal(result.searchParams.get("q"), "Compra fictícia");
    assert.equal(result.searchParams.get("p"), "2");
    const id = result.searchParams.get("materialCriado");
    assert.match(id, /^[0-9a-f-]{36}$/);
    const returned = await admin.ask(saved, 200);
    assert.ok(returned.includes(draft.Items));
    assert.ok(returned.includes(material["Input.Code"] + ": "));
    assert.ok(returned.includes("Informe a quantidade a comprar."));
    return id;
}

async function checkExtinguisherWorkshop(web, api, operation, suffix) {
    const tech = new Client();
    const field = await tech.authenticate("extintores","tecnico","Tonni-Demo!2026");
    const admin = new Client();
    const adminContext = await admin.authenticate("extintores");
    const otherBranch = adminContext.units.find(unit=>unit.companyId===field.current.companyId && unit.branchId!==field.current.branchId);
    const foreignCompany = adminContext.units.find(unit=>unit.companyId!==field.current.companyId);
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:field.current.companyId,filial:field.current.branchId},302,web+"/contexto");
    const [client] = await admin.ask(api+"/clientes",200);
    operation = {...operation,clientUnit:client.localId};
    const serials = ["EXT-A-"+suffix.toUpperCase(),"EXT-B-"+suffix.toUpperCase()];
    const assets = await Promise.all(serials.map((serial,index)=>admin.ask(api+"/cadastros",201,"POST",
        {code:serial,name:"Extintor fictício " + (index+1),detail:"Ponto de instalação QA"})));
    const [asset] = assets;
    const create = (title) => admin.ask(api+"/ordens",201,"POST",{...operation,title:title+" "+suffix});
    const {id} = await create("Lote de oficina QA");
    const {id:conflict} = await create("Novo recebimento QA");
    const order = api+"/ordens/"+id;
    const workshop = order+"/oficina";
    const stagePath = (stage) => web+"/operacao/"+stage+"/"+id;
    const intake = stagePath("recebimentos");
    const form = await admin.ask(intake,200);
    assert.ok(editableFields(form).includes("field_equipamentos"));
    assert.ok(editableFields(form).includes("field_origem"));
    const intakeValues = {ponto:"Almoxarifado de teste",data:operation.due,origem:"Coleta externa",responsavel_entrada:"Pessoa de teste",
        equipamentos:serials.join("\n"),observacoes_entrada:"Dois extintores de teste"};
    const browserInput = Object.fromEntries(Object.entries(intakeValues).map(([key,value])=>["field_"+key,value]));
    const pending = await admin.ask(order,200);
    const submission = {...browserInput,version:pending.order.version,operation:randomUUID()};
    assert.match(await admin.form(intake,{...submission,field_equipamentos:serials[0]+"\n"+serials[0].toLowerCase()},400),/distintos/);
    assert.ok((await admin.form(intake,{...submission,field_equipamentos:"INEXISTENTE-"+suffix},400)).includes("cadastro desta filial"));
    await admin.form(intake,submission);
    await admin.form(intake,submission);
    const received = await admin.ask(workshop,200);
    assert.match(received.number,/^[A-Z]{2}\d{3}$/);
    assert.match(received.batchNumber,/^[A-Z]{2}\d{3}$/);
    assert.equal(received.batchedOn,null);
    assert.equal(received.origin,"Coleta externa");
    assert.deepEqual(received.items.map(item=>item.serial),serials);
    assert.deepEqual(received.items.map(item=>item.assetId),assets.map(item=>item.id));
    assert.equal(received.releasedOn,null);
    const assetUrl = api+"/cadastros/"+asset.id;
    const {version:assetVersion} = await admin.ask(assetUrl,200);
    await admin.ask(assetUrl+"?version="+assetVersion,400,"DELETE");

    const orderB = api+"/ordens/"+conflict;
    const second = await admin.ask(orderB,200);
    const retry = {operationId:randomUUID(),version:second.order.version,stage:"recebimentos",values:intakeValues};
    await admin.ask(orderB+"/eventos",409,"POST",retry);
    for (const unit of [otherBranch,foreignCompany])
        await admin.ask(workshop,404,"GET",undefined,{"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    await tech.ask(workshop,404);

    const batchForm = await admin.ask(stagePath("lotes"),200);
    assert.ok(serials.every(serial=>batchForm.includes(serial)));
    assert.ok(batchForm.includes(received.batchNumber));
    assert.ok(!editableFields(batchForm).includes("field_quantidade"));
    const beforeBatch = await admin.ask(order,200);
    await admin.ask(order+"/eventos",400,"POST",{operationId:randomUUID(),version:beforeBatch.order.version,stage:"lotes",values:{quantidade:"7"}});
    const badDate = new Date(Date.parse(operation.due)-86400000).toISOString().slice(0,10);
    assert.match(await admin.form(stagePath("lotes"),{version:beforeBatch.order.version,operation:randomUUID(),field_entrada_lote:badDate},400),/entrada no lote deve ocorrer/);
    await admin.form(stagePath("lotes"),{version:beforeBatch.order.version,operation:randomUUID(),field_responsavel_lote:"Pessoa da oficina"});
    const fitted = await admin.ask(workshop,200);
    assert.equal(fitted.batchedOn,operation.due);
    assert.equal(fitted.batchKeeper,"Pessoa da oficina");
    const inspectionForm = await admin.ask(stagePath("inspecoes"),200);
    assert.ok(inspectionForm.includes(received.batchNumber));
    for (const serial of serials) assert.ok(inspectionForm.includes("<legend>Extintor " + serial + "</legend>"));
    const team = await admin.ask(api+"/equipe?unidade="+field.current.branchId+"&q="+encodeURIComponent(field.user),200);
    const assignee = team.find(person=>person.email==="tecnico@tonni.test")?.account;
    assert.ok(assignee,"O técnico fictício pode receber a ordem de inspeção.");
    const beforeInspection = await admin.ask(order,200);
    await admin.ask(order,204,"PUT",{...operation,title:beforeInspection.order.title,assigned:assignee,version:beforeInspection.order.version});
    const allocated = (await tech.ask(api+"/campo/fila",200)).orders.find(row=>row.id===id);
    assert.equal(allocated?.next.key,"inspecoes");
    assert.equal(new Set(allocated.next.fields.map(field=>field.group).filter(Boolean)).size,2);
    assert.equal(allocated.next.fields.find(field=>field.key==="resultado").calculated,true);
    const group = (assetId,name) => `inspecao_${assetId.replaceAll("-", "")}_${name}`;
    const inspections = {};
    const valuesByItem = [
        {lacre:"Sim",visual:"Adequada",manometro:"Não se aplica",pressao:"12.5",resultado:"Aprovado",revisao:operation.due,observacoes:"Lacre conferido"},
        {lacre:"Não",visual:"Requer revisão",manometro:"Requer revisão",resultado:"Recarga indicada",observacoes:"Encaminhado para a oficina"}
    ];
    for (const [index, item] of assets.entries())
        for (const [name,value] of Object.entries(valuesByItem[index])) inspections[group(item.id,name)] = value;
    const artifact = group(asset.id,"foto");
    const image = {name:"inspecao-extintor.png",content:"iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aBq0AAAAASUVORK5CYII="};
    const change = {operationId:randomUUID(),version:allocated.version,stage:"inspecoes",values:inspections,files:{[artifact]:image}};
    const synchronize = api+"/campo/"+id+"/sincronizar";
    await tech.ask(synchronize,400,"POST",{...change,values:{resultado:"Aprovado"},files:{}});
    await tech.ask(synchronize,400,"POST",{...change,values:{...inspections,[group(assets[1].id,"resultado")]:"Aprovado"}});
    await tech.ask(synchronize,400,"POST",{...change,files:{[artifact]:{name:"arquivo.txt",content:Buffer.from("Falso anexo de inspeção").toString("base64")}}});
    await tech.ask(synchronize,400,"POST",{...change,files:{[group(randomUUID(),"foto")]:image}});
    await tech.ask(synchronize,200,"POST",change);
    assert.equal((await tech.ask(synchronize,200,"POST",change)).repeated,true);
    const inspected = await tech.ask(workshop,200);
    assert.deepEqual(inspected.items.map(item=>item.inspection.result),["Aprovado","Recarga indicada"]);
    assert.deepEqual(inspected.items.map(item=>item.inspection.nextReview),[operation.due,null]);
    assert.equal(inspected.items[0].inspection.pressure,12.5);
    assert.equal(inspected.items[0].inspection.photoName,image.name);
    const attached = order+`/arquivos/${inspected.items[0].inspection.eventId}/${artifact}`;
    assert.match(await tech.ask(attached,200),/PNG/);
    await admin.ask(attached,404,"GET",undefined,{"X-Tonni-Empresa":otherBranch.companyId,"X-Tonni-Filial":otherBranch.branchId});
    const afterInspection = await tech.ask(order,200);
    const inspectedEntry = afterInspection.history.find(item=>item.stage==="inspecoes");
    assert.equal(JSON.parse(inspectedEntry.values).resultado,"Recarga indicada");
    assert.ok(!JSON.parse(inspectedEntry.evidence).files);
    assert.ok((await tech.ask(stagePath("inspecoes"),200)).includes(image.name));

    const report = "/validade?q="+suffix;
    const validity = (params = "") => tech.ask(api+report+params,200);
    const dateAt = days => new Date(Date.parse(operation.due)+86400000*days).toISOString().slice(0,10);
    const review = await validity("&data="+operation.due+"&dias=0");
    assert.deepEqual(review.metrics,{overdue:0,withinSeven:1,withinThirty:1,withoutDate:1});
    assert.deepEqual(review.rows.map(item=>item.serial),[serials[0]]);
    assert.equal(review.rows[0].technician,field.user);
    assert.equal(review.rows[0].orderId,id);
    assert.deepEqual((await validity("&data="+dateAt(1)+"&situacao=vencidos")).rows.map(item=>item.serial),[serials[0]]);
    assert.equal((await validity("&data="+dateAt(-7)+"&situacao=sete")).total,1);
    assert.equal((await validity("&data="+dateAt(-8)+"&situacao=sete")).total,0);
    assert.equal((await validity("&data="+dateAt(-30)+"&situacao=trinta")).total,1);
    assert.equal((await validity("&data="+dateAt(-31)+"&situacao=trinta")).total,0);
    assert.deepEqual((await validity("&situacao=sem-prazo")).rows.map(item=>item.serial),[serials[1]]);
    assert.deepEqual((await validity("&situacao=recargas")).rows.map(item=>item.serial),[serials[1]]);
    assert.equal((await validity("&situacao=todos&size=1&page=2")).rows[0].serial,serials[1]);
    const dueReport = web+report+"&data="+operation.due+"&dias=0";
    const dashboard = await tech.ask(dueReport,200);
    assert.ok(dashboard.includes(serials[0]) && !dashboard.includes(serials[1]) && dashboard.includes("Vence hoje"));
    const previewAlert = await tech.ask(dueReport+"&alerta="+asset.id,200);
    assert.ok(previewAlert.includes('id="previa-aviso"') && previewAlert.includes("Almoxarifado de teste"));
    await tech.ask(dueReport+"&alerta="+assets[1].id,404);
    const reportCsv = await tech.ask(dueReport+"&formato=csv",200);
    const reportPdf = await tech.ask(dueReport+"&formato=pdf",200);
    for (const content of [reportCsv,reportPdf]) assert.ok(content.includes(serials[0]) && !content.includes(serials[1]));
    assert.match(reportPdf,/^%PDF/);
    assert.ok((await admin.ask(web+"/auditoria?formato=csv",200)).includes("Exportar validades dos extintores"));
    await tech.ask(api+report+"&filial="+otherBranch.branchId,403);
    await admin.ask(web+report+"&filial="+foreignCompany.branchId+"&formato=pdf",403);
    assert.equal((await admin.ask(api+report+"&filial="+otherBranch.branchId+"&situacao=todos",200)).total,0);
    await tech.ask(api+report+"&dias=-1",400);
    await tech.ask(api+report+"&data=9999-12-31&dias=1",400);

    const appointmentDate = dateAt(30 + (Number.parseInt(suffix.slice(0,4),16) % 720));
    const appointmentAsset = assets[1];
    const sourceEvent = inspected.items[1].inspection.eventId;
    const calendar = api+"/agenda";
    const appointmentPage = web+"/agenda";
    const fromReport = `${appointmentPage}/novo?origem=${id}&equipamento=${appointmentAsset.id}&inspecao=${sourceEvent}`;
    const listed = await admin.ask(web+report+"&situacao=recargas",200);
    assert.ok(listed.includes('href="'+fromReport.replaceAll("&","&amp;")+'"') && listed.includes("Agendar recarga"));
    const plannedForm = await admin.ask(fromReport,200);
    assert.ok(plannedForm.includes(serials[1]) && plannedForm.includes(inspectedEntry.id));
    await tech.ask(fromReport,403);
    const scheduling = { operation:randomUUID(),kind:"Recarga",clientUnitId:operation.clientUnit,orderId:id,sourceOrderId:id,
        assetId:appointmentAsset.id,inspectionEventId:sourceEvent,technicianId:assignee,day:appointmentDate,time:"09:00",duration:60,note:"Recarga agendada QA" };
    const postFields = Object.fromEntries(Object.entries(scheduling).map(([key,value])=>["Input."+key[0].toUpperCase()+key.slice(1),value]));
    await admin.form(fromReport,postFields);
    const appointmentId = scheduling.operation;
    const appointmentUrl = calendar+"/"+appointmentId;
    const appointmentView = appointmentPage+"/"+appointmentId;
    const scheduled = await tech.ask(appointmentUrl,200);
    assert.equal(scheduled.appointment.orderId,id);
    assert.equal(scheduled.appointment.inspectionEventId,sourceEvent);
    assert.equal(scheduled.status,"Agendado");
    assert.equal(scheduled.serial,serials[1]);
    assert.equal((await admin.ask(calendar,201,"POST",scheduling)).id,appointmentId);
    await admin.ask(calendar,409,"POST",{...scheduling,operation:randomUUID()});
    const otherContext = {"X-Tonni-Empresa":otherBranch.companyId,"X-Tonni-Filial":otherBranch.branchId};
    await admin.ask(appointmentUrl,404,"GET",undefined,otherContext);
    await tech.ask(appointmentUrl+"/cancelar",403,"POST",{version:scheduled.appointment.version});
    await admin.ask(calendar,409,"POST",{operation:randomUUID(),kind:"Entrega",clientUnitId:operation.clientUnit,technicianId:assignee,
        day:appointmentDate,time:"09:30",duration:15});
    const editPath = appointmentView+"/editar";
    assert.deepEqual(editableFields(await admin.ask(editPath,200)),editableFields(plannedForm));
    const editFields = {...postFields,"Input.Version":scheduled.appointment.version,"Input.Time":"10:00","Input.Note":"Horário atualizado QA"};
    await admin.form(editPath,editFields);
    await admin.form(editPath,editFields,409);
    assert.equal((await tech.ask(appointmentUrl,200)).appointment.startMinute,600);
    assert.ok((await tech.ask(calendar+`?inicio=${appointmentDate}&fim=${appointmentDate}&tipo=Recarga&situacao=Agendado&q=${suffix}`,200))
        .some(row=>row.appointment.id===appointmentId));
    assert.ok((await admin.ask(web+"/ordens/"+id,200)).includes(appointmentId));
    const cancelInput = {operation:randomUUID(),kind:"Coleta",clientUnitId:operation.clientUnit,day:appointmentDate};
    await admin.ask(calendar,201,"POST",cancelInput);
    await tech.ask(calendar+"/"+cancelInput.operation,404);
    await admin.ask(calendar+"/"+cancelInput.operation+"/cancelar",204,"POST",{version:1});
    assert.equal((await admin.ask(calendar+"/"+cancelInput.operation,200)).status,"Cancelado");

    const inventory = api+"/estoque";
    const inventoryPage = web+"/estoque";
    const code = "MAT-"+suffix.toUpperCase();
    const batch = "LOTE-"+suffix.toUpperCase();
    const material = {code,name:"Material de oficina QA",category:"Consumível",batch,unit:"un.",
        location:"Depósito QA",supplier:"Fornecedor fictício"};
    const inventoryFields = Object.fromEntries(Object.entries(material).map(([key,value])=>["Input."+key[0].toUpperCase()+key.slice(1),value]));
    await tech.ask(inventoryPage+"/novo",403);
    await admin.form(inventoryPage+"/novo",{...inventoryFields,Opening:"3,5"});
    const [registeredMaterial] = await admin.ask(inventory+"?q="+code+"&categoria=Consum%C3%ADvel",200);
    const stockItem = inventory+"/"+registeredMaterial.id;
    const stockPage = inventoryPage+"/"+registeredMaterial.id;
    const movements = stockItem+"/movimentos";
    assert.equal(registeredMaterial.balance,3.5);
    assert.equal(registeredMaterial.batch,batch);
    await admin.ask(inventory,409,"POST",{...material,code:code.toLowerCase()});
    await admin.ask(stockItem,404,"GET",undefined,otherContext);
    await admin.ask(stockItem,404,"GET",undefined,{"X-Tonni-Empresa":foreignCompany.companyId,"X-Tonni-Filial":foreignCompany.branchId});
    const sealStock = {...material,code:"SELO-"+suffix.toUpperCase(),category:"Selo",openingBalance:2};
    const {id:sealStockId} = await admin.ask(inventory,201,"POST",sealStock);
    const sealInventory = inventory+"/"+sealStockId;
    await admin.ask(inventory,400,"POST",{...sealStock,code:sealStock.code+"-FRAC",openingBalance:0.5});
    const shortSealStock = {...sealStock,code:sealStock.code+"-UNIT",openingBalance:1};
    const {id:shortSealStockId} = await admin.ask(inventory,201,"POST",shortSealStock);
    const entry = {operation:randomUUID(),kind:"Entrada",quantity:2.25,reason:"Conferência de entrada QA",version:registeredMaterial.version};
    await tech.ask(movements,403,"POST",entry);
    const entryResults = await Promise.all([1,2].map(()=>admin.ask(movements,200,"POST",entry)));
    assert.deepEqual(entryResults.map(result=>result.id),[entry.operation,entry.operation]);
    assert.equal((await admin.ask(stockItem,200)).balance,5.75);
    const serviceKey = (device,key) => `oficina_${device.replaceAll("-","")}_${key}`;
    const serviceFields = (device, details) => Object.fromEntries(Object.entries(details).map(([key,value])=>[serviceKey(device,key),value]));
    const sealKey = (device,key) => `selo_${device.replaceAll("-","")}_${key}`;
    const sealFields = (device, details) => Object.fromEntries(Object.entries(details).map(([key,value])=>[sealKey(device,key),value]));
    const sealNumbers = ["SG-A-"+suffix.toUpperCase(),"SG-B-"+suffix.toUpperCase()];
    const seals = Object.assign({}, ...assets.map((item,index)=>sealFields(item.id,{situacao:"Aplicado",numero:sealNumbers[index],
        material:sealStock.code,data:operation.due})));
    const services = {
        ...serviceFields(asset.id,{tipo:"Manutenção",servico:"Serviço fictício no primeiro equipamento",data:operation.due,materiais:code+": 1,25"}),
        ...serviceFields(assets[1].id,{tipo:"Recarga",servico:"Serviço fictício no segundo equipamento",agente:"ABC",massa:"6",data:operation.due,materiais:code+": 2,5"})
    };
    await approveWorkshopQuote(admin,api,(await admin.ask(order,200)).order.id,[
        {asset:asset.id,service:"Manutenção",description:"Manutenção fictícia",amount:"60.00"},
        {asset:assets[1].id,service:"Recarga",description:"Recarga fictícia",amount:"60.50"}
    ]);
    const steps = {
        orcamentos:{},
        recargas:services,selos:seals,
        certificados:{responsavel:"Pessoa de teste",validade:operation.due},expedicao:{recebedor:"Cliente fictício",data:operation.due}
    };
    for (const [stage,values] of Object.entries(steps)) {
        const current = await admin.ask(order,200);
        assert.equal(current.next.key,stage);
        const action = {operationId:randomUUID(),version:current.order.version,stage,values};
        if (stage === "selos") {
            const page = stagePath("selos");
            const form = await tech.ask(page,200);
            assert.ok(form.includes('href="/extintores/selos"') && form.includes('field_'+sealKey(assets[1].id,"material")));
            const second = (key) => sealKey(assets[1].id,key);
            await tech.ask(order+"/eventos",400,"POST",{...action,values:{...values,[second("numero")]:sealNumbers[0].toLowerCase()}});
            await tech.ask(order+"/eventos",400,"POST",{...action,values:{...values,[second("material")]:code}});
            await tech.ask(order+"/eventos",400,"POST",{...action,values:{...values,[second("data")]:badDate}});
            const short = {...values,[sealKey(asset.id,"material")]:shortSealStock.code,[second("material")]:shortSealStock.code};
            await tech.ask(order+"/eventos",400,"POST",{...action,values:short});
            assert.equal((await admin.ask(inventory+"/"+shortSealStockId,200)).balance,1);
            assert.equal((await admin.ask(sealInventory,200)).balance,2);
            const fields = {...Object.fromEntries(Object.entries(seals).map(([key,value])=>["field_"+key,value])),
                version:current.order.version,operation:action.operationId};
            await tech.form(page,fields);
            assert.equal((await tech.ask(order+"/eventos",200,"POST",action)).repeated,true);
            const movements = await admin.ask(sealInventory+"/movimentos",200);
            assert.deepEqual(movements.filter(row=>row.kind==="Aplicação de selo").map(row=>[row.serial,row.quantity,row.balance]),
                [[serials[1],-1,0],[serials[0],-1,1]]);
            const lot = await admin.ask(sealInventory,200);
            await admin.ask(sealInventory+"/situacao",204,"POST",{active:false,version:lot.version});
            const trace = api+"/selos?q="+sealStock.code+"&situacao=Aplicado";
            assert.deepEqual((await tech.ask(trace,200)).map(row=>row.number).sort(),sealNumbers);
            assert.equal((await admin.ask(trace,200,"GET",undefined,otherContext)).length,0);
            assert.equal((await admin.ask(trace,200,"GET",undefined,
                {"X-Tonni-Empresa":foreignCompany.companyId,"X-Tonni-Filial":foreignCompany.branchId})).length,0);
            const traced = await tech.ask(web+"/selos?q="+sealNumbers[0],200);
            assert.ok(traced.includes(sealNumbers[0]) && traced.includes(serials[0]) && traced.includes(batch));
            continue;
        }
        if (stage !== "recargas") { await admin.ask(order+"/eventos",200,"POST",action); continue; }
        const page = stagePath("recargas");
        const fields = {...Object.fromEntries(Object.entries(services).map(([key,value])=>["field_"+key,value])),
            version:current.order.version,operation:action.operationId};
        const serviceForm = await tech.ask(page,200);
        assert.ok(serviceForm.includes('handler=Prever') && serviceForm.includes('field_'+serviceKey(assets[1].id,"materiais")));
        const preview = await tech.form(page+"?handler=Prever",fields,200,page);
        assert.ok(preview.includes(batch) && preview.includes("3,75") && preview.includes("5,75"));
        assert.equal((await admin.ask(stockItem,200)).balance,5.75);
        const secondMaterial = serviceKey(assets[1].id,"materiais");
        await tech.ask(synchronize,400,"POST",{...action,values:{...values,[secondMaterial]:code+":9"}});
        await tech.ask(synchronize,400,"POST",{...action,values:{...values,[secondMaterial]:sealStock.code+":1"}});
        assert.equal((await admin.ask(inventory+"/"+sealStockId,200)).balance,2);
        assert.equal((await admin.ask(order,200)).order.version,current.order.version);
        assert.equal((await admin.ask(stockItem,200)).balance,5.75);
        await tech.ask(synchronize,200,"POST",action);
        assert.equal((await tech.ask(synchronize,200,"POST",action)).repeated,true);
    }
    assert.equal((await validity("&situacao=recargas")).total,0);
    assert.equal((await tech.ask(appointmentUrl,200)).status,"Concluído");
    await admin.ask(appointmentUrl+"/cancelar",400,"POST",{version:scheduled.appointment.version+1});
    const followUpInput = {...scheduling,operation:randomUUID(),orderId:null,time:null,duration:null};
    await admin.ask(calendar,201,"POST",followUpInput);
    const followUpUrl = calendar+"/"+followUpInput.operation;
    const followUp = await admin.ask(followUpUrl,200);
    assert.equal(followUp.appointment.orderId,null);
    const [opened, repeat] = await Promise.all([1,2].map(()=>admin.ask(followUpUrl+"/ordem",200,"POST",{version:followUp.appointment.version})));
    assert.equal(opened.orderId,repeat.orderId);
    assert.notEqual(opened.orderId,id);
    const futureOrder = api+"/ordens/"+opened.orderId;
    const future = await tech.ask(futureOrder,200);
    assert.equal(future.order.clientUnitId,operation.clientUnit);
    assert.equal(future.order.assignedId,assignee);
    const scheduledIntake = await tech.ask(web+"/operacao/recebimentos/"+opened.orderId,200);
    assert.ok(scheduledIntake.includes(">"+serials[1]+"</textarea>"));
    await tech.ask(futureOrder+"/eventos",400,"POST",{operationId:randomUUID(),version:future.order.version,stage:"recebimentos",
        values:{...intakeValues,equipamentos:serials[0]}});
    const delivered = await admin.ask(workshop,200);
    assert.equal(delivered.releasedOn,operation.due);
    assert.deepEqual(delivered.items.map(item=>[item.seal.number,item.seal.actor,item.seal.batch]),
        sealNumbers.map(number=>[number,field.user,batch]));
    assert.deepEqual(delivered.items.map(item=>item.service.kind),["Manutenção","Recarga"]);
    assert.deepEqual(delivered.items.map(item=>item.service.materials[0].quantity),[1.25,2.5]);
    assert.equal(delivered.items[1].service.materials[0].batch,batch);
    assert.equal(delivered.items[0].service.actor,field.user);
    assert.equal((await admin.ask(stockItem,200)).balance,2);
    const debits = (await admin.ask(movements,200)).filter(item=>item.kind==="Baixa em serviço");
    assert.deepEqual(debits.map(item=>[item.serial,item.quantity,item.balance]),[[serials[1],-2.5,2],[serials[0],-1.25,4.5]]);
    assert.ok((await admin.ask(stockPage,200)).includes("Histórico de movimentações"));
    assert.match(await admin.ask(stagePath("recargas"),200), /href="\/extintores\/recargas-programadas">Consultar e programar/);
    assert.doesNotMatch(await tech.ask(stagePath("recargas"),200), /Consultar e programar próximas recargas/);
    const stockAudit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(stockAudit.includes("Movimentar estoque da oficina") && stockAudit.includes("Registrar serviços por extintor"));
    const pendingEdit = await admin.ask(stockItem,200);
    await admin.form(stockPage+"/editar",{...inventoryFields,"Input.Version":pendingEdit.version,"Input.Location":"Prateleira de QA"});
    assert.equal((await admin.ask(stockItem,200)).location,"Prateleira de QA");
    await admin.ask(stockItem+"/situacao",400,"POST",{active:false,version:pendingEdit.version+1});
    await admin.ask(movements,200,"POST",{operation:randomUUID(),kind:"Ajuste",quantity:-2,reason:"Acerto QA",version:pendingEdit.version+1});
    await admin.ask(stockItem+"/situacao",204,"POST",{active:false,version:pendingEdit.version+2});
    assert.equal((await admin.ask(stockItem,200)).active,false);
    await admin.ask(stockItem+"/situacao",204,"POST",{active:true,version:pendingEdit.version+3});
    console.log("extintores · estoque por lote, prévia, serviço por série, baixa atômica offline, reenvio, histórico e isolamento conferidos");
    const countApi = api+"/inventario/contagens";
    const countPage = web+"/inventario/contagens";
    const countReason = "Conferência física "+suffix;
    const reviewedCode = "ZZ-CONTA-"+suffix.toUpperCase();
    const reviewedSealCode = "SEL-CONTA-"+suffix.toUpperCase();
    const {id:reviewedId} = await admin.ask(inventory,201,"POST",{...material,code:reviewedCode,openingBalance:4.25});
    const {id:reviewedSealId} = await admin.ask(inventory,201,"POST",{...sealStock,code:reviewedSealCode,openingBalance:2});
    const reviewedItem = inventory+"/"+reviewedId;
    const reviewedSeal = inventory+"/"+reviewedSealId;
    const firstCount = {operation:randomUUID(),reason:countReason,items:[{code,counted:2.5},{code:reviewedCode,counted:4.25},{code:reviewedSealCode,counted:1}]};
    await tech.ask(countPage+"/nova",403);
    await tech.ask(countApi+"/previa",403,"POST",firstCount);
    await admin.ask(countApi+"/previa",400,"POST",{...firstCount,items:[{code:reviewedSealCode,counted:1.5}]});
    await admin.ask(countApi+"/previa",400,"POST",{...firstCount,items:[{code,counted:1},{code:code.toLowerCase(),counted:0}]});
    await admin.ask(countApi+"/previa",400,"POST",firstCount,otherContext);
    const snapshot = (items) => items.map(row=>({code:row.code,counted:row.counted,version:row.version}));
    const preview = await admin.ask(countApi+"/previa",200,"POST",firstCount);
    assert.deepEqual(preview.map(row=>[row.code,row.expected,row.difference]),[[code,0,2.5],[reviewedSealCode,2,-1],[reviewedCode,4.25,0]]);
    await admin.ask(countApi,400,"POST",firstCount);
    await admin.ask(reviewedItem+"/movimentos",200,"POST",{operation:randomUUID(),kind:"Saída",quantity:0.25,reason:"Retirada antes da contagem",
        version:preview.find(row=>row.code===reviewedCode).version});
    await admin.ask(countApi,409,"POST",{...firstCount,items:snapshot(preview)});
    assert.equal((await admin.ask(stockItem,200)).balance,0);
    assert.equal((await admin.ask(reviewedSeal,200)).balance,2);
    await admin.ask(countApi+"/"+firstCount.operation,404);

    const nextCount = {...firstCount,items:firstCount.items.map(row=>row.code===reviewedCode?{...row,counted:4}:row)};
    const currentPreview = await admin.ask(countApi+"/previa",200,"POST",nextCount);
    const confirmation = {...nextCount,items:snapshot(currentPreview)};
    const submissions = await Promise.all([1,2].map(()=>admin.ask(countApi,[200,201],"POST",confirmation)));
    assert.deepEqual(submissions.map(row=>row.repeated).sort(),[false,true]);
    assert.ok(submissions.every(row=>row.id===firstCount.operation));
    await admin.ask(countApi,409,"POST",{...confirmation,reason:"Outros dados com a mesma operação"});
    const confirmed = await tech.ask(countApi+"/"+firstCount.operation,200);
    assert.match(confirmed.header.number,/^[A-Z]{2}\d{3}$/);
    assert.equal(confirmed.header.reason,countReason);
    assert.equal(confirmed.header.items,3);
    assert.equal(confirmed.header.adjusted,2);
    assert.deepEqual(confirmed.lines.map(row=>row.difference),[2.5,-1,0]);
    assert.equal((await admin.ask(stockItem,200)).balance,2.5);
    assert.equal((await admin.ask(reviewedSeal,200)).balance,1);
    assert.equal((await admin.ask(reviewedItem,200)).balance,4);
    await admin.ask(countApi+"/"+firstCount.operation,404,"GET",undefined,otherContext);
    assert.deepEqual(await admin.ask(countApi+"?q="+confirmed.header.number,200,"GET",undefined,otherContext),[]);
    const movementsApi = api+"/inventario/movimentos";
    const adjustments = await tech.ask(movementsApi+"?tipo=Ajuste&q="+confirmed.header.number,200);
    assert.equal(adjustments.length,2);
    assert.ok(adjustments.every(row=>row.inventoryId===firstCount.operation && row.inventoryNumber===confirmed.header.number));
    assert.equal((await admin.ask(movementsApi+"?tipo=Sa%C3%ADda&q="+reviewedCode,200))[0].quantity,-0.25);
    await admin.ask(movementsApi+"?tipo=Falho",400);
    assert.ok((await admin.ask(web+"/inventario?q="+confirmed.header.number,200)).includes("Contagem "+confirmed.header.number));
    assert.match(await tech.ask(countPage+"/"+firstCount.operation,200),/Sem diferen(?:ç|&#xE7;)a/i);
    assert.ok((await admin.ask(web+"/auditoria?formato=csv",200)).includes("Confirmar contagem de inventário"));
    console.log("extintores · prévia de inventário, versão por lote, confirmação atômica, reenvio e histórico conferidos");

    const vendors = api+"/fornecedores";
    const vendorPage = web+"/fornecedores";
    const vendor = {name:"Fornecedor de oficina "+suffix,taxId:String(Number.parseInt(suffix,16)).padStart(10,"0")+"4321",
        category:"Materiais",phone:"(31) 3000-0000",whatsApp:"(31) 90000-0000",email:suffix+"@tonni.test",city:"Belo Horizonte",address:"Rua fictícia de QA"};
    await tech.ask(vendorPage+"/novo",403);
    await admin.ask(vendors,400,"POST",{...vendor,email:"dado inválido"});
    const supplierFields = Object.fromEntries(Object.entries(vendor).map(([key,value])=>["Input."+key[0].toUpperCase()+key.slice(1),value]));
    await admin.form(vendorPage+"/novo",supplierFields);
    const [savedVendor] = await admin.ask(vendors+"?q="+vendor.taxId,200);
    const supplierUrl = vendors+"/"+savedVendor.id;
    await admin.ask(vendors,409,"POST",vendor);
    await admin.ask(supplierUrl,404,"GET",undefined,otherContext);
    assert.deepEqual(editableFields(await admin.ask(vendorPage+"/novo",200)),editableFields(await admin.ask(vendorPage+"/"+savedVendor.id+"/editar",200)));
    await admin.form(vendorPage+"/"+savedVendor.id+"/editar",{...supplierFields,"Input.Version":savedVendor.version,"Input.City":"Contagem"});
    assert.equal((await admin.ask(supplierUrl,200)).city,"Contagem");

    const purchaseApi = api+"/compras";
    const purchasePage = web+"/compras";
    const extraCode = "COM-"+suffix.toUpperCase();
    const extraId = await checkWorkshopPurchaseMaterial(admin, web,
        {SupplierId:savedVendor.id,OrderedOn:operation.due,ExpectedOn:dateAt(2),Items:code+": 3",Total:"150,50",Freight:"15"},
        {...inventoryFields,"Input.Code":extraCode});
    const extraStock = inventory+"/"+extraId;
    const purchase = {supplierId:savedVendor.id,orderedOn:operation.due,expectedOn:dateAt(2),
        items:[{code,quantity:3},{code:extraCode,quantity:2},{code:reviewedSealCode,quantity:1}],total:150.50,freight:15,payment:"Boleto fictício"};
    const purchaseFields = {SupplierId:savedVendor.id,OrderedOn:purchase.orderedOn,ExpectedOn:purchase.expectedOn,
        Items:purchase.items.map(item=>item.code+": "+item.quantity).join("\n"),Total:"150,50",Freight:"15",Payment:purchase.payment};
    await tech.ask(purchasePage+"/nova",403);
    await admin.ask(purchaseApi,400,"POST",{...purchase,items:[{code:reviewedSealCode,quantity:1.5}]});
    await admin.ask(purchaseApi,400,"POST",{...purchase,expectedOn:badDate});
    await admin.ask(purchaseApi,400,"POST",purchase,otherContext);
    await admin.form(purchasePage+"/nova",purchaseFields);
    const [placed] = await admin.ask(purchaseApi+"?fornecedor="+savedVendor.id+"&inicio="+operation.due,200);
    assert.equal(placed.total,150.5);
    assert.match(placed.number,/^[A-Z]{2}\d{3}$/);
    const purchaseUrl = purchaseApi+"/"+placed.id;
    const purchaseWeb = purchasePage+"/"+placed.id;
    const events = purchaseUrl+"/recebimentos";
    await admin.ask(purchaseUrl,404,"GET",undefined,otherContext);
    const fieldPurchase = await tech.ask(purchaseUrl,200);
    assert.equal(fieldPurchase.header.total,null);
    assert.equal(fieldPurchase.header.payment,null);
    assert.doesNotMatch(await tech.ask(purchaseWeb,200),/Forma de pagamento/);
    assert.deepEqual(editableFields(await admin.ask(purchasePage+"/nova",200)),editableFields(await admin.ask(purchaseWeb+"/editar",200)));
    await admin.ask(purchaseUrl,204,"PUT",{...purchase,items:purchase.items.slice(0,2),version:placed.version});
    const beforeReceipt = (await admin.ask(purchaseUrl,200));
    assert.equal(beforeReceipt.items.length,2);
    await admin.ask(supplierUrl+"/situacao",400,"POST",{active:false,version:savedVendor.version+1});
    await admin.ask(extraStock+"/situacao",400,"POST",{active:false,version:1});
    const receipt = {operation:randomUUID(),receivedOn:operation.due,items:[{code,quantity:1}],reference:"Documento QA",version:beforeReceipt.header.version};
    await tech.ask(events,403,"POST",receipt);
    const [incoming] = await admin.ask(events+"/previa",200,"POST",receipt);
    assert.equal(incoming.pending,3);
    assert.equal(incoming.current,2.5);
    assert.equal(incoming.result,3.5);
    await admin.ask(events,400,"POST",{...receipt,receivedOn:badDate});
    await admin.ask(events,400,"POST",{...receipt,items:[...receipt.items,{code:extraCode,quantity:3}]});
    assert.equal((await admin.ask(stockItem,200)).balance,2.5);
    assert.equal((await admin.ask(extraStock,200)).balance,0);
    const receivedEvents = await Promise.all([1,2].map(()=>admin.ask(events,[200,201],"POST",receipt)));
    assert.deepEqual(receivedEvents.map(row=>row.repeated).sort(),[false,true]);
    const partialReceipt = await admin.ask(purchaseUrl,200);
    assert.equal(partialReceipt.header.status,"Parcial");
    assert.equal(partialReceipt.receipts.length,1);
    assert.equal((await admin.ask(stockItem,200)).balance,3.5);
    await admin.ask(purchaseUrl,400,"PUT",{...purchase,version:partialReceipt.header.version});
    await admin.ask(events,409,"POST",{...receipt,operation:randomUUID()});
    const remainder = {...receipt,operation:randomUUID(),receivedOn:dateAt(1),items:[{code,quantity:2},{code:extraCode,quantity:2}],version:partialReceipt.header.version};
    await admin.ask(events,201,"POST",remainder);
    const finished = await admin.ask(purchaseUrl,200);
    assert.equal(finished.header.status,"Recebida");
    assert.equal(finished.header.lastReceivedOn,dateAt(1));
    assert.ok(finished.items.every(item=>item.pending===0));
    assert.equal((await admin.ask(stockItem,200)).balance,5.5);
    assert.equal((await admin.ask(extraStock,200)).balance,2);
    const latestRef = finished.receipts.find(row=>row.id===remainder.operation).number;
    const entriesByReceipt = await tech.ask(movementsApi+"?tipo=Entrada&q="+latestRef,200);
    assert.equal(entriesByReceipt.length,2);
    assert.ok(entriesByReceipt.every(row=>row.purchaseId===placed.id && row.receiptNumber===latestRef));
    assert.ok((await admin.ask(purchaseWeb,200)).includes(latestRef));
    assert.ok((await admin.ask(web+"/inventario?q="+latestRef,200)).includes(placed.number));

    const {id:otherPurchaseId} = await admin.ask(purchaseApi,201,"POST",{...purchase,items:[{code:extraCode,quantity:2}]});
    const otherPurchase = purchaseApi+"/"+otherPurchaseId;
    await admin.ask(otherPurchase+"/recebimentos",201,"POST",{...receipt,operation:randomUUID(),items:[{code:extraCode,quantity:0.5}],version:1});
    await admin.ask(otherPurchase+"/cancelar",204,"POST",{version:2,reason:"Saldo cancelado no teste"});
    const cancelled = await admin.ask(otherPurchase,200);
    assert.equal(cancelled.header.status,"Cancelada");
    assert.equal(cancelled.items[0].received,0.5);
    assert.equal((await admin.ask(extraStock,200)).balance,2.5);
    await admin.ask(otherPurchase+"/recebimentos",400,"POST",{...receipt,operation:randomUUID(),version:3});
    await admin.ask(supplierUrl+"/situacao",204,"POST",{active:false,version:savedVendor.version+1});
    await admin.ask(purchaseApi,400,"POST",purchase);
    await admin.ask(supplierUrl+"/situacao",204,"POST",{active:true,version:savedVendor.version+2});
    console.log("extintores · fornecedor, compra, recebimentos parciais, baixa de saldo pendente, estoque, reenvio e acesso financeiro conferidos");

    const billingApi = api+"/contas-a-pagar";
    const billingPage = web+"/contas-a-pagar";
    const on = days => new Date(Date.now()-3*3600000+days*86400000).toISOString().slice(0,10);
    await tech.ask(billingApi,403);
    await tech.ask(billingPage+"?formato=csv",403);
    const {id:billablePurchase} = await admin.ask(purchaseApi,201,"POST",{...purchase,orderedOn:on(-1),expectedOn:on(0),
        items:[{code:extraCode,quantity:1}],total:120.5});
    const sourcePurchase = purchaseApi+"/"+billablePurchase;
    await admin.ask(billingApi+"/compra/"+billablePurchase,400);
    await admin.ask(sourcePurchase+"/recebimentos",201,"POST",{...receipt,operation:randomUUID(),receivedOn:on(0),
        items:[{code:extraCode,quantity:1}],version:1});
    const payableSource = await admin.ask(billingApi+"/compra/"+billablePurchase,200);
    assert.equal(payableSource.amount,120.5);
    assert.equal(payableSource.existingPayableId,null);
    const account = {supplierId:savedVendor.id,purchaseId:billablePurchase,description:"Compra para contas a pagar "+suffix,
        reference:"Título de QA",issuedOn:on(0),parts:[{dueOn:on(1),amount:50.5},{dueOn:on(8),amount:70}]};
    await admin.ask(billingApi,400,"POST",{...account,parts:[{dueOn:on(1),amount:121}]});
    await admin.ask(billingApi,400,"POST",{...account,parts:[{dueOn:on(-1),amount:120.5}]});
    await admin.ask(billingApi,404,"POST",account,otherContext);
    const linkedForm = billingPage+"/nova?compra="+billablePurchase;
    assert.ok((await admin.ask(web+"/compras/"+billablePurchase,200)).includes("Gerar conta a pagar"));
    assert.ok((await admin.ask(linkedForm,200)).includes(payableSource.number));
    await admin.form(linkedForm,{SupplierId:savedVendor.id,compra:billablePurchase,Description:account.description,Reference:account.reference,
        IssuedOn:account.issuedOn,Parts:account.parts.map(row=>row.dueOn+": "+String(row.amount).replace(".",",")).join("\n")});
    const linkedId = (await admin.ask(billingApi+"/compra/"+billablePurchase,200)).existingPayableId;
    assert.ok(linkedId);
    const bill = billingApi+"/"+linkedId;
    const billView = billingPage+"/"+linkedId;
    await admin.ask(billingApi,409,"POST",account);
    await admin.ask(bill,404,"GET",undefined,otherContext);
    await tech.ask(bill,403);
    const currentBill = await admin.ask(bill,200);
    assert.equal(currentBill.header.total,120.5);
    assert.equal(currentBill.header.purchaseNumber,payableSource.number);
    assert.deepEqual(currentBill.parts.map(row=>row.balance),[50.5,70]);
    assert.ok((await admin.ask(web+"/compras/"+billablePurchase,200)).includes("Abrir conta a pagar"));
    await admin.ask(bill,204,"PUT",{...account,description:account.description+" revisada",version:currentBill.header.version});
    const paymentPath = bill+"/parcelas/1/pagamentos";
    const payment = {operation:randomUUID(),paidOn:on(0),amount:20,method:"Pix",reference:"Registro fictício QA",version:currentBill.header.version+1};
    await tech.ask(paymentPath,403,"POST",payment);
    await admin.ask(paymentPath,400,"POST",{...payment,amount:50.501});
    await admin.ask(paymentPath,400,"POST",{...payment,paidOn:on(1)});
    await admin.ask(paymentPath,400,"POST",{...payment,amount:60});
    const confirmations = await Promise.all([1,2].map(()=>admin.ask(paymentPath,[200,201],"POST",payment)));
    assert.deepEqual(confirmations.map(item=>item.repeated).sort(),[false,true]);
    const partPaid = await admin.ask(bill,200);
    assert.equal(partPaid.parts[0].status,"Parcial");
    assert.equal(partPaid.parts[0].balance,30.5);
    await admin.ask(bill,400,"PUT",{...account,version:partPaid.header.version});
    await admin.ask(bill+"/cancelar",400,"POST",{version:partPaid.header.version,reason:"Tentativa QA"});
    await admin.ask(paymentPath,409,"POST",{...payment,operation:randomUUID()});
    const [payableReport] = await admin.ask(billingApi+"?q="+partPaid.header.number+"&situacao=Parcial&inicio="+on(1)+"&fim="+on(1),200);
    assert.equal(payableReport.lastPayment,on(0));
    assert.equal(payableReport.method,"Pix");
    const payableCsv = await admin.ask(billingPage+"?formato=csv&q="+partPaid.header.number+"&situacao=Parcial",200);
    assert.ok(payableCsv.includes(payableSource.number) && payableCsv.includes("30,50") && payableCsv.includes("Parcial") && payableCsv.includes("Pix"));

    const reversalPath = bill+"/pagamentos/"+payment.operation+"/estornar";
    const reversing = {operation:randomUUID(),version:partPaid.header.version,reason:"Corrigir lançamento QA"};
    await admin.ask(reversalPath,201,"POST",reversing);
    assert.equal((await admin.ask(reversalPath,200,"POST",reversing)).repeated,true);
    const reversed = await admin.ask(bill,200);
    assert.equal(reversed.parts[0].balance,50.5);
    assert.ok(reversed.payments.some(row=>row.id===payment.operation && row.reversed));
    assert.ok(reversed.payments.some(row=>row.reversesId===payment.operation && row.amount===-20));
    assert.equal((await admin.ask(billingApi+"?q="+partPaid.header.number+"&inicio="+on(1)+"&fim="+on(1),200))[0].lastPayment,null);
    await admin.ask(reversalPath,409,"POST",{...reversing,operation:randomUUID(),version:reversed.header.version});
    await admin.form(billView+"/parcelas/1/pagar",{Operation:randomUUID(),Version:reversed.header.version,
        PaidOn:on(0),Amount:"50,50",Method:"Boleto",Reference:"Pagamento de QA"});
    const settled = await admin.ask(bill,200);
    assert.equal(settled.parts[0].status,"Quitada");
    assert.equal(settled.parts[1].status,"A pagar");
    assert.ok((await admin.ask(billView,200)).includes("Histórico de pagamentos"));

    const expense = {...account,purchaseId:null,issuedOn:on(-4),description:"Despesa de teste "+suffix,parts:[{dueOn:on(-1),amount:31}]};
    const {id:expenseId} = await admin.ask(billingApi,201,"POST",expense);
    const expenseUrl = billingApi+"/"+expenseId;
    const expenseView = billingPage+"/"+expenseId;
    assert.deepEqual(editableFields(await admin.ask(billingPage+"/nova",200)),editableFields(await admin.ask(expenseView+"/editar",200)));
    assert.equal((await admin.ask(expenseUrl,200)).parts[0].status,"Vencida");
    await admin.ask(expenseUrl+"/cancelar",204,"POST",{version:1,reason:"Cancelamento de despesa QA"});
    assert.equal((await admin.ask(expenseUrl,200)).parts[0].status,"Cancelada");
    await admin.ask(expenseUrl+"/restaurar",204,"POST",{version:2});
    assert.equal((await admin.ask(expenseUrl,200)).parts[0].status,"Vencida");
    const payableAudit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(["Estornar lançamento de pagamento","Consultar conta a pagar","Exportar contas a pagar"].every(label=>payableAudit.includes(label)));
    console.log("extintores · conta da compra, parcelas, filtros, pagamento parcial, estorno, reenvio e acesso financeiro conferidos");
    const beforeBilling = await admin.ask(order,200);
    assert.equal(beforeBilling.next.key,"cobranca");
    const approved = beforeBilling.history.find(item=>item.stage==="certificados").id;
    const certificate = await admin.ask(order+`/documentos/previa?kind=certificado-manutencao&source=${approved}`,200);
    assert.ok(serials.every(serial=>certificate.includes(serial)));
    assert.ok(sealNumbers.every(number=>certificate.includes(number)) && certificate.includes(batch));
    assert.ok(!certificate.includes(image.name));
    const issuedSealCertificate = await admin.ask(order+"/documentos",201,"POST",{kind:"certificado-manutencao",source:approved});
    const sealPdf = order+"/documentos/"+issuedSealCertificate.id+"/pdf";
    const issuedPdf = await tech.ask(sealPdf,200);
    assert.ok(sealNumbers.every(number=>issuedPdf.includes(number)));
    await admin.ask(sealPdf,404,"GET",undefined,otherContext);
    const shipment = beforeBilling.history.find(item=>item.stage==="expedicao").id;
    const receiptWithSeals = await tech.ask(order+`/documentos/previa?kind=comprovante-entrega&source=${shipment}`,200);
    assert.ok(sealNumbers.every(number=>receiptWithSeals.includes(number)));

    const recurring = api+"/recargas-programadas";
    const recurringPage = web+"/recargas-programadas";
    const source = inspected.items[0].inspection.eventId;
    const planPath = `${recurringPage}/novo?origem=${id}&equipamento=${asset.id}&inspecao=${source}`;
    assert.ok((await admin.ask(web+report+"&situacao=todos",200)).includes(planPath.replaceAll("&","&amp;")));
    assert.ok((await admin.ask(recurringPage+"/novo?serie="+serials[0],200)).includes(serials[0]));
    const planForm = await admin.ask(planPath,200);
    assert.ok(planForm.includes(serials[0]) && planForm.includes("Semestral"));
    const plan = {operation:randomUUID(),sourceOrderId:id,assetId:asset.id,inspectionEventId:source,technicianId:assignee,
        months:1,nextDay:"2031-01-31",price:145.90,note:"Plano mensal QA"};
    const planFields = {"Input.Operation":plan.operation,"Input.SourceOrderId":id,"Input.AssetId":asset.id,
        "Input.InspectionEventId":source,"Input.TechnicianId":assignee,"Input.Months":1,"Input.NextDay":plan.nextDay,
        PriceText:"145,90","Input.Note":plan.note};
    await admin.form(planPath,planFields);
    const planUrl = recurring+"/"+plan.operation;
    const planView = recurringPage+"/"+plan.operation;
    const listFilter = "?q="+serials[0]+"&situacao=em-dia&p=2";
    assert.ok((await admin.ask(planView+listFilter,200)).includes(`href="${recurringPage}${listFilter.replaceAll("&","&amp;")}">Voltar aos planos`));
    const savedPlan = await admin.ask(planUrl,200);
    assert.equal(savedPlan.price,145.90);
    assert.ok((await admin.ask(recurring+"?q="+serials[0]+"&situacao=em-dia",200)).some(item=>item.id===plan.operation));
    assert.deepEqual(editableFields(await admin.ask(planView+"/editar",200)),editableFields(planForm));
    await admin.ask(planUrl,404,"GET",undefined,otherContext);
    await tech.ask(planUrl,403);
    await admin.ask(recurring,409,"POST",{...plan,operation:randomUUID()});
    await admin.ask(planUrl,400,"PUT",{...plan,version:savedPlan.version,price:145.999});
    const cycle = {operation:randomUUID(),version:savedPlan.version};
    const cycles = await Promise.all([1,2].map(()=>admin.ask(planUrl+"/agenda",200,"POST",cycle)));
    assert.deepEqual(cycles.map(result=>result.appointmentId),[cycle.operation,cycle.operation]);
    const nextPlan = await admin.ask(planUrl,200);
    assert.equal(nextPlan.nextDay,"2031-02-28");
    await admin.ask(planUrl+"/agenda",409,"POST",{...cycle,operation:randomUUID()});
    const plannedBooking = calendar+"/"+cycle.operation;
    assert.equal((await tech.ask(plannedBooking,200)).rechargePlanId,plan.operation);
    assert.match(await admin.ask(web+"/agenda/"+cycle.operation,200), /href="\/extintores\/agenda(?:\?[^"]*)?">Voltar à agenda/);
    await admin.ask(planUrl,204,"PUT",{...plan,nextDay:nextPlan.nextDay,version:nextPlan.version,price:300.05});
    const firstHistory = await admin.ask(planUrl+"/historico",200);
    assert.equal(firstHistory.length,1);
    assert.equal(firstHistory[0].price,145.90);
    const plannedOrder = (await admin.ask(plannedBooking+"/ordem",200,"POST",{version:1})).orderId;
    const plannedOrderUrl = api+"/ordens/"+plannedOrder;
    const oneInspection = Object.fromEntries(Object.entries(inspections).filter(([key])=>key.startsWith(group(asset.id,""))));
    oneInspection[group(asset.id,"revisao")] = plan.nextDay;
    const recurringSteps = {
        recebimentos:{...intakeValues,data:plan.nextDay,equipamentos:serials[0]},lotes:{},inspecoes:oneInspection,
        ...steps,recargas:serviceFields(asset.id,{tipo:"Sem intervenção",data:plan.nextDay}),
        selos:sealFields(asset.id,{situacao:"Mantido",data:plan.nextDay}),
        certificados:{responsavel:"Responsável QA",validade:plan.nextDay},expedicao:{recebedor:"Cliente QA",data:plan.nextDay}
    };
    for (const [stage,values] of Object.entries(recurringSteps)) {
        const current = await admin.ask(plannedOrderUrl,200);
        if (stage === "orcamentos") {
            const estimateForm = await admin.ask(web+"/orcamentos/novo?ordem="+plannedOrder,200);
            assert.ok(estimateForm.includes('value="145.90"'));
            await tech.ask(web+"/operacao/orcamentos/"+plannedOrder,403);
            await approveWorkshopQuote(admin,api,plannedOrder,[
                {asset:asset.id,service:"Sem intervenção",description:"Conferência programada fictícia",amount:"145.90"}
            ]);
        }
        if (stage === "selos") {
            const reused = sealFields(asset.id,{situacao:"Aplicado",numero:sealNumbers[0].toLowerCase(),material:sealStock.code,data:plan.nextDay});
            await admin.ask(plannedOrderUrl+"/eventos",409,"POST",{stage,values:reused,version:current.order.version,operationId:randomUUID()});
        }
        await admin.ask(plannedOrderUrl+"/eventos",200,"POST",{stage,values,version:current.order.version,operationId:randomUUID()});
    }
    const maintained = await admin.ask(api+"/selos?q="+sealNumbers[0]+"&situacao=Mantido",200);
    assert.deepEqual(maintained.map(row=>[row.orderId,row.batch]),[[plannedOrder,batch]]);
    assert.equal((await admin.ask(sealInventory+"/movimentos",200)).filter(row=>row.kind==="Aplicação de selo").length,2);
    assert.equal(await admin.ask(sealPdf,200),issuedPdf);
    assert.ok((await admin.ask(web+"/auditoria?formato=csv",200)).includes("Registrar selos por extintor"));
    console.log("extintores · selos por série, baixa inteira, número único, conferência sem nova baixa, certificado e escopo verificados");
    assert.equal((await admin.ask(plannedBooking,200)).status,"Concluído");
    const updatedPlan = await admin.ask(planUrl,200);
    const secondCycle = {operation:randomUUID(),version:updatedPlan.version};
    await admin.ask(planUrl+"/agenda",200,"POST",secondCycle);
    const afterFebruary = await admin.ask(planUrl,200);
    assert.equal(afterFebruary.nextDay,"2031-03-31");
    assert.deepEqual((await admin.ask(planUrl+"/historico",200)).map(item=>item.price),[300.05,145.9]);
    await admin.ask(planUrl+"/situacao",204,"POST",{version:afterFebruary.version,active:false});
    assert.ok((await admin.ask(recurring+"?q="+serials[0]+"&situacao=cancelados",200)).some(item=>item.id===plan.operation));
    await admin.ask(planUrl+"/agenda",400,"POST",{version:afterFebruary.version+1,operation:randomUUID()});
    await admin.ask(planUrl+"/situacao",204,"POST",{version:afterFebruary.version+1,active:true});
    assert.equal((await admin.ask(planUrl,200)).active,true);

    const {id:parallel} = await create("Recebimento concorrente QA");
    const orderC = api+"/ordens/"+parallel;
    const third = await admin.ask(orderC,200);
    const competing = [retry,{...retry,operationId:randomUUID(),version:third.order.version}];
    const candidates = [orderB,orderC];
    const races = await Promise.all(candidates.map((url,index)=>admin.ask(url+"/eventos",[200,409],"POST",competing[index])));
    assert.equal(races.filter(result=>result.status===409).length,1);
    const winner = races.findIndex(result=>result.status!==409);
    assert.equal((await admin.ask(candidates[winner]+"/oficina",200)).items.length,2);
    assert.equal((await admin.ask(candidates[winner]+"/eventos",200,"POST",competing[winner])).repeated,true);
    const secondInspection = { ...inspections,[group(asset.id,"revisao")]:null,[group(assets[1].id,"revisao")]:dateAt(12) };
    const latestOrder = candidates[winner];
    for (const [stage,values] of [["lotes",{}],["inspecoes",secondInspection]]) {
        const current = await admin.ask(latestOrder,200);
        await admin.ask(latestOrder+"/eventos",200,"POST",{operationId:randomUUID(),version:current.order.version,stage,values});
    }
    assert.equal((await validity("&situacao=todos")).total,0);
    const currentDates = await admin.ask(api+report+"&situacao=todos",200);
    assert.equal(currentDates.total,2);
    assert.deepEqual(currentDates.rows.map(item=>[item.serial,item.nextReview]),[[serials[1],dateAt(12)],[serials[0],null]]);
    assert.equal((await admin.ask(api+report+"&data="+operation.due+"&dias=0",200)).total,0);
    await admin.ask(calendar,409,"POST",{...followUpInput,operation:randomUUID()});
    console.log("extintores · recebimento, lote, inspeção por série, foto privada, sincronização, certificado, entrega e isolamento conferidos");
    console.log("extintores · validades, recarga indicada, revisão mais recente, prévia, CSV, PDF, auditoria e isolamento conferidos");
    console.log("extintores · agenda, edição, conflito de horário e versão, cancelamento, conclusão, recarga futura e ordem sem duplicidade conferidos");
    console.log("extintores · planos de recarga, calendário mensal, compromisso único, preço histórico no orçamento e isolamento conferidos");
    await checkExtinguisherReceivables(web, api, admin, tech, order, client.localId, otherContext, suffix);
    await checkWorkshopCash(web, api, admin, tech, client.localId, otherContext, suffix);
}

async function checkWorkshopCash(web, api, admin, tech, clientUnitId, otherContext, suffix) {
    const today = new Date(Date.now()-3*3600000);
    const day = (month, n) => new Date(Date.UTC(today.getUTCFullYear(),today.getUTCMonth()+month,n)).toISOString().slice(0,10);
    const from = day(-1,1);
    const to = day(0,0);
    const range = "?inicio="+from+"&fim="+to;
    const cash = api+"/caixa";
    const page = web+"/caixa";
    const closes = api+"/fechamentos";
    const before = await admin.ask(cash+range,200);
    await tech.ask(cash+range,403);
    await tech.ask(web+"/fechamentos",403);
    const deposit = {operation:randomUUID(),day:day(-1,10),kind:"Entrada avulsa",description:"Entrada QA "+suffix,amount:55.25};
    await admin.ask(cash,400,"POST",{...deposit,kind:"Pagamento"});
    const deduction = await admin.ask(cash+"/previa",200,"POST",{...deposit,kind:"Saída avulsa"});
    assert.equal(deduction.amount,-55.25);
    await admin.ask(cash+"/"+deposit.operation,404);
    const {id:entry} = await admin.ask(cash,201,"POST",deposit);
    assert.equal((await admin.ask(cash,201,"POST",deposit)).id,entry);
    await admin.ask(cash,409,"POST",{...deposit,amount:56});
    await admin.ask(cash+"/"+entry,404,"GET",undefined,otherContext);
    const resource = cash+"/"+entry;
    const detail = page+"/"+entry;
    assert.deepEqual(editableFields(await admin.ask(page+"/novo",200)),editableFields(await admin.ask(detail+"/editar",200)));
    await admin.ask(cash,201,"POST",{...deposit,operation:randomUUID(),day:day(-1,0),amount:10,description:"Saldo anterior QA "+suffix});
    const {id:expense} = await admin.ask(cash,201,"POST",{...deposit,operation:randomUUID(),kind:"Saída avulsa",
        amount:12.05,description:"Despesa QA "+suffix});
    const expenseSituation = cash+"/"+expense+"/situacao";
    await admin.ask(expenseSituation,204,"POST",{version:1,cancel:true,reason:"Cancelamento QA"});
    assert.ok((await admin.ask(page+range,200)).includes("Lançamentos cancelados no período"));
    await admin.ask(expenseSituation,204,"POST",{version:2,cancel:false});
    await admin.ask(resource,409,"PUT",{...deposit,version:2});

    const receivables = api+"/contas-a-receber";
    const {id:receivable} = await admin.ask(receivables,201,"POST",{clientUnitId,description:"Receita de caixa QA "+suffix,
        issuedOn:from,dueOn:to,amount:120});
    const receive = receivables+"/"+receivable+"/baixas";
    const received = {operation:randomUUID(),version:1,receivedOn:day(-1,11),amount:28.75,method:"Pix",reference:"Entrada em caixa QA "+suffix};
    await admin.ask(receive,201,"POST",received);
    const [supplier] = await admin.ask(api+"/fornecedores",200);
    const payables = api+"/contas-a-pagar";
    const {id:payable} = await admin.ask(payables,201,"POST",{supplierId:supplier.id,description:"Pagamento de caixa QA "+suffix,
        issuedOn:from,parts:[{dueOn:to,amount:99}]});
    const pay = payables+"/"+payable+"/parcelas/1/pagamentos";
    const paid = {operation:randomUUID(),version:1,paidOn:day(-1,12),amount:7,method:"Dinheiro",reference:"Saída em caixa QA "+suffix};
    await admin.ask(pay,201,"POST",paid);
    const report = await admin.ask(cash+range,200);
    assert.deepEqual([report.opening-before.opening,report.incoming-before.incoming,report.outgoing-before.outgoing,report.lines.length-before.lines.length]
        .map(value=>Number(value.toFixed(2))),[10,84,19.05,4]);
    assert.equal(Number((report.closing-before.closing).toFixed(2)),74.95);
    const only = range+"&q="+suffix+"&tipo=Recebimento";
    const filtered = await admin.ask(cash+only,200);
    assert.deepEqual([filtered.opening,filtered.closing,filtered.incoming,filtered.outgoing,filtered.lines.length],
        [report.opening,report.closing,28.75,0,1]);
    const csv = await admin.ask(page+only+"&formato=csv",200);
    assert.ok(csv.includes(received.reference) && !csv.includes(paid.reference));
    assert.match(await admin.ask(page+only+"&formato=pdf",200),/^%PDF/);
    await tech.ask(page+range+"&formato=pdf",403);

    await admin.ask(closes+"/previa",400,"POST",{month:day(0,1)});
    const show = () => admin.ask(closes+"/previa",200,"POST",{month:from});
    const oldPreview = await show();
    await admin.ask(resource,204,"PUT",{...deposit,amount:55.5,version:1});
    await admin.ask(closes,409,"POST",{operation:randomUUID(),month:from,fingerprint:oldPreview.fingerprint});
    const preview = await show();
    const commit = {operation:randomUUID(),month:from,fingerprint:preview.fingerprint};
    const {id} = await admin.ask(closes,201,"POST",commit);
    assert.equal((await admin.ask(closes,201,"POST",commit)).id,id);
    const closing = closes+"/"+id;
    const closingPage = web+"/fechamentos/"+id;
    const snapshot = await admin.ask(closing,200);
    assert.match(snapshot.info.code,/^FC\d{3}$/);
    assert.deepEqual(snapshot.report,preview.report);
    await admin.ask(closing,404,"GET",undefined,otherContext);
    await tech.ask(closingPage+"?formato=csv",403);
    const frozen = await admin.ask(closingPage+"?formato=pdf",200);
    assert.match(frozen,/Fechamento mensal FC/);
    await admin.ask(cash,400,"POST",{...deposit,operation:randomUUID()});
    await admin.ask(resource,400,"PUT",{...deposit,day:day(0,1),version:2});
    await admin.ask(receive,400,"POST",{...received,operation:randomUUID(),version:2});
    await admin.ask(pay,400,"POST",{...paid,operation:randomUUID(),version:2});
    assert.equal((await admin.ask(pay,200,"POST",paid)).repeated,true);
    await admin.ask(receivables+"/"+receivable+"/baixas/"+received.operation+"/estornar",201,"POST",
        {operation:randomUUID(),version:2,reason:"Estorno caixa QA "+suffix});
    await admin.ask(payables+"/"+payable+"/pagamentos/"+paid.operation+"/estornar",201,"POST",
        {operation:randomUUID(),version:2,reason:"Estorno caixa QA "+suffix});
    const current = await admin.ask(cash+"?inicio="+day(0,1)+"&fim="+today.toISOString().slice(0,10)+"&q=Estorno%20caixa%20QA%20"+suffix,200);
    assert.deepEqual(current.lines.map(line=>[line.kind,line.amount]),[["Estorno de recebimento",-28.75],["Estorno de pagamento",7]]);
    assert.match(await admin.ask(page+"?inicio="+day(0,1)+"&fim="+today.toISOString().slice(0,10)+"&q="+suffix+"&formato=csv",200),
        /;-28,75;/);
    await admin.ask(closing+"/reabrir",204,"POST",{reason:"Correção da competência QA"});
    await admin.ask(closing+"/reabrir",409,"POST",{reason:"Segunda tentativa QA"});
    await admin.ask(resource,204,"PUT",{...deposit,amount:57,version:2});
    const reissue = await show();
    const {id:revision} = await admin.ask(closes,201,"POST",{...commit,operation:randomUUID(),fingerprint:reissue.fingerprint});
    assert.equal((await admin.ask(closes+"/"+revision,200)).info.revision,snapshot.info.revision+1);
    assert.equal(await admin.ask(closingPage+"?formato=pdf",200),frozen);
    await admin.ask(closes+"/"+revision+"/reabrir",204,"POST",{reason:"Encerrar cenário de teste"});
    const audit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(["Confirmar fechamento mensal","Reabrir fechamento mensal","Exportar fluxo de caixa"].every(label=>audit.includes(label)));
    console.log("extintores · caixa por competência, saldos, baixas, estornos, prévia desatualizada, fechamento e revisão preservada conferidos");
}

async function checkExtinguisherReceivables(web, api, admin, tech, order, clientUnitId, otherContext, suffix) {
    const receivables = api+"/contas-a-receber";
    const page = web+"/contas-a-receber";
    const day = offset => new Date(Date.now()-3*3600000+offset*86400000).toISOString().slice(0,10);
    const existing = (await admin.ask(order,200)).order;
    const stage = web+"/operacao/cobranca/"+existing.id;
    const newBilling = {operationId:randomUUID(),version:existing.version,stage:"cobranca",
        values:{valor:"120.50",vencimento:day(4),meio:"Pix"}};
    await tech.ask(receivables,403);
    await tech.ask(page+"?formato=csv",403);
    await admin.ask(receivables+"/ordem/"+existing.id,400,"POST");
    await admin.ask(order+"/eventos",400,"POST",{...newBilling,values:{...newBilling.values,vencimento:"0900-01-01"}});
    assert.equal((await admin.ask(order,200)).order.version,existing.version);
    const advance = await admin.ask(order+"/eventos",200,"POST",newBilling);
    assert.equal(advance.completed,true);
    assert.equal((await admin.ask(order+"/eventos",200,"POST",newBilling)).repeated,true);
    const search = "?q="+existing.number;
    const charges = await admin.ask(receivables+search,200);
    assert.equal(charges.length,1);
    const [charge] = charges;
    assert.match(charge.number,/^CR\d{3}$/);
    assert.deepEqual([charge.orderId,charge.orderNumber,charge.amount,charge.balance,charge.dueOn,charge.expectedMethod],
        [existing.id,existing.number,120.5,120.5,day(4),"Pix"]);
    assert.equal((await admin.ask(receivables+"/ordem/"+existing.id,200,"POST")).id,charge.id);
    const resource = receivables+"/"+charge.id;
    const detail = page+"/"+charge.id;
    assert.ok((await admin.ask(stage,200)).includes(detail));
    assert.ok((await admin.ask(detail,200)).includes(stage));
    await admin.ask(resource,404,"GET",undefined,otherContext);
    assert.deepEqual(await admin.ask(receivables+search,200,"GET",undefined,otherContext),[]);
    await tech.ask(detail,403);
    await admin.ask(resource+"/cancelar",400,"POST",{version:charge.version,reason:"Origem vinculada"});

    const schedulePage = detail+"/parcelar";
    const orderParts = [{dueOn:day(4),amount:60},{dueOn:day(15),amount:60.50}];
    await tech.ask(schedulePage,403);
    await admin.ask(resource+"/parcelas",404,"PUT",{version:charge.version,parts:orderParts},otherContext);
    const planned = await admin.form(schedulePage+"?handler=Prever",{Version:charge.version,
        Schedule:orderParts.map(part=>part.dueOn+": "+part.amount.toFixed(2)).join("\n")},200,schedulePage);
    assert.ok(planned.includes('id="previa-parcelas"') && planned.includes("1/2") && planned.includes("2/2"));
    assert.deepEqual((await admin.ask(resource,200)).parts.map(part=>part.amount),[120.5]);
    await admin.ask(resource+"/parcelas",204,"PUT",{version:charge.version,parts:orderParts});
    const changed = await admin.ask(resource,200);
    assert.deepEqual(changed.parts.map(part=>part.amount),[60,60.5]);
    assert.equal((await admin.ask(order,200)).order.amount,120.5);
    assert.equal((await admin.ask(receivables+search,200)).length,1);
    assert.equal((await admin.ask(receivables+"/parcelas"+search,200)).length,2);
    await admin.ask(resource+"/parcelas",409,"PUT",{version:charge.version,parts:orderParts});
    await admin.ask(resource+"/parcelas",204,"PUT",{version:changed.header.version,parts:[{dueOn:day(4),amount:120.5}]});
    charge.version = (await admin.ask(resource,200)).header.version;

    const payment = {operation:randomUUID(),version:charge.version,receivedOn:day(0),amount:20,method:"Pix",reference:"Baixa de teste "+suffix};
    const pay = resource+"/baixas";
    await tech.ask(pay,403,"POST",payment);
    await admin.ask(pay,400,"POST",{...payment,amount:120.51});
    await admin.ask(pay,400,"POST",{...payment,receivedOn:day(1)});
    const confirmations = await Promise.all([1,2].map(()=>admin.ask(pay,[200,201],"POST",payment)));
    assert.deepEqual(confirmations.map(result=>result.repeated).sort(),[false,true]);
    await admin.ask(pay,409,"POST",{...payment,operation:randomUUID()});
    const partial = await admin.ask(resource,200);
    assert.deepEqual([partial.header.status,partial.header.balance,partial.payments.length],["Parcial",100.5,1]);
    const [movement] = partial.payments;
    assert.match(movement.number,/^RR\d{3}$/);
    assert.ok(movement.actor);
    const pdf = pay+"/"+movement.id+"/recibo";
    const preview = detail+"/recibos/"+movement.id;
    await tech.ask(pdf,403);
    await admin.ask(pdf,404,"GET",undefined,otherContext);
    const original = await admin.ask(pdf,200);
    assert.ok(original.startsWith("%PDF") && original.includes(movement.number) && original.includes(payment.reference));
    assert.ok((await admin.ask(preview,200)).includes("Baixar recibo em PDF"));
    assert.equal(await admin.ask(preview+"?formato=pdf",200),original);
    const filter = search+"&situacao=Parcial&inicio="+day(4)+"&fim="+day(4);
    const [report] = await admin.ask(receivables+filter,200);
    assert.equal(report.lastPayment,day(0));
    assert.equal(report.lastMethod,"Pix");
    const csv = await admin.ask(page+filter+"&formato=csv",200);
    assert.ok([charge.number,existing.number,"100,50","Parcial","Pix"].every(value=>csv.includes(value)));

    const reverse = pay+"/"+movement.id+"/estornar";
    const reversal = {operation:randomUUID(),version:partial.header.version,reason:"Corrigir recebimento QA"};
    assert.ok((await admin.ask(detail,200)).includes(`action="${detail}?handler=Estornar"`));
    await admin.form(detail+"?handler=Estornar",{...reversal,payment:movement.id},302,detail);
    assert.equal((await admin.ask(reverse,200,"POST",reversal)).repeated,true);
    const reversed = await admin.ask(resource,200);
    assert.equal(reversed.header.balance,120.5);
    assert.ok(reversed.payments.some(row=>row.id===movement.id && row.reversed));
    assert.ok(reversed.payments.some(row=>row.reversesId===movement.id && row.amount===-20));
    assert.equal((await admin.ask(receivables+search,200))[0].lastPayment,null);
    assert.ok((await admin.ask(preview,200)).includes("Recebimento estornado"));
    assert.equal(await admin.ask(pdf,200),original);
    await admin.ask(pay+"/"+reversal.operation+"/recibo",404);
    await admin.form(detail+"/baixar"+search,{Operation:randomUUID(),Version:reversed.header.version,ReceivedOn:day(0),
        Amount:"120,50",Method:"Pix",Reference:"Quitação fictícia",q:existing.number});
    assert.equal((await admin.ask(resource,200)).header.status,"Quitada");

    const manual = {clientUnitId,description:"Cobrança manual QA "+suffix,reference:"Referência QA",expectedMethod:"Pix",
        issuedOn:day(-6),dueOn:day(-1),amount:72.5};
    await admin.ask(receivables,400,"POST",{...manual,dueOn:day(-7)});
    const {id} = await admin.ask(receivables,201,"POST",manual);
    const manualApi = receivables+"/"+id;
    const manualPage = page+"/"+id;
    assert.deepEqual(editableFields(await admin.ask(page+"/nova",200)),editableFields(await admin.ask(manualPage+"/editar",200)));
    await admin.ask(manualApi,204,"PUT",{...manual,amount:50,version:1});
    assert.equal((await admin.ask(manualApi,200)).header.balance,50);
    assert.ok((await admin.ask(manualPage,200)).includes(`action="${manualPage}?handler=Cancelar"`));
    await admin.form(manualPage+"?handler=Cancelar",{version:2,reason:"Cobrança manual de teste"},302,manualPage);
    assert.equal((await admin.ask(manualApi,200)).header.status,"Cancelada");
    assert.ok((await admin.ask(manualPage,200)).includes(`action="${manualPage}?handler=Restaurar"`));
    await admin.form(manualPage+"?handler=Restaurar",{version:3},302,manualPage);
    assert.equal((await admin.ask(manualApi,200)).header.status,"Vencida");

    const split = {...manual,description:"Parcelamento QA "+suffix,amount:111.13,
        parts:[{dueOn:day(-1),amount:40.01},{dueOn:day(5),amount:30},{dueOn:day(20),amount:41.12}]};
    await admin.ask(receivables,400,"POST",{...split,amount:111.12});
    await admin.ask(receivables,400,"POST",{...split,dueOn:day(-2)});
    const {id:splitId} = await admin.ask(receivables,201,"POST",split);
    const splitApi = receivables+"/"+splitId;
    const splitPage = page+"/"+splitId;
    const splitDetail = await admin.ask(splitApi,200);
    assert.deepEqual(splitDetail.parts.map(row=>row.amount),[40.01,30,41.12]);
    assert.match(await admin.ask(splitPage+"/editar",200),/40,01/);
    await admin.ask(splitApi,204,"PUT",{...split,parts:null,version:1});
    assert.equal((await admin.ask(splitApi,200)).parts.length,3);
    const paySplit = splitApi+"/baixas";
    const entry = {...payment,operation:randomUUID(),version:2,amount:40.01};
    await admin.ask(paySplit,400,"POST",entry);
    await admin.ask(paySplit,400,"POST",{...entry,partNumber:2});
    await admin.ask(paySplit,404,"POST",{...entry,partNumber:4});
    await admin.form(splitPage+"/parcelas/1/baixar",{Operation:entry.operation,Version:2,ReceivedOn:day(0),Amount:"40,01",Method:"Pix"});
    assert.equal((await admin.ask(paySplit,200,"POST",{...entry,reference:"",partNumber:1})).repeated,true);
    await admin.ask(paySplit,409,"POST",{...entry,reference:"",partNumber:2});
    const afterSplit = await admin.ask(splitApi,200);
    assert.deepEqual([afterSplit.header.dueOn,afterSplit.header.received,afterSplit.header.balance,afterSplit.header.status],
        [day(5),40.01,71.12,"Parcial"]);
    assert.deepEqual(afterSplit.parts.map(row=>row.status),["Quitada","A receber","A receber"]);
    const filterParts = "?q="+splitDetail.header.number+"&situacao=A%20receber&inicio="+day(5)+"&fim="+day(5);
    const [matching] = await admin.ask(receivables+"/parcelas"+filterParts,200);
    assert.deepEqual([matching.partNumber,matching.partCount,matching.amount,matching.balance],[2,3,30,30]);
    const splitCsv = await admin.ask(page+filterParts+"&formato=csv",200);
    assert.ok(splitCsv.includes('"2/3"') && !splitCsv.includes('"1/3"'));
    const splitReceipt = paySplit+"/"+entry.operation+"/recibo";
    assert.match(await admin.ask(splitReceipt,200),/Parcela: 1\/3/);
    await admin.ask(splitApi+"/parcelas",400,"PUT",{version:afterSplit.header.version,parts:split.parts});
    await admin.ask(paySplit+"/"+entry.operation+"/estornar",201,"POST",{operation:randomUUID(),version:afterSplit.header.version,reason:"Reabrir parcela QA"});
    const reopened = await admin.ask(splitApi,200);
    assert.deepEqual([reopened.header.dueOn,reopened.header.balance,reopened.parts[0].status],[day(-1),111.13,"Vencida"]);
    assert.ok(reopened.payments.every(row=>row.partNumber===1));

    const audit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(["Gerar cobrança da ordem","Alterar parcelas da cobrança","Exportar contas a receber","Consultar recibo","Estornar recebimento"].every(label=>audit.includes(label)));
    console.log("extintores · cobrança da ordem, conta manual, parcelamento, baixas por parcela, recibo PDF, estorno, CSV, auditoria e isolamento conferidos");
}

async function checkSstStructure(admin, web, api, context, operation, suffix, legacyItem) {
    const structure = api+"/estrutura";
    const portal = resource => web+"/"+resource;
    const get = (resource, id) => admin.ask(structure+"/"+resource+"/"+id,200);
    const create = (resource, input) => admin.ask(structure+"/"+resource,201,"POST",input);
    const change = (resource, id, active, version, expected=204) =>
        admin.ask(structure+"/"+resource+"/"+id+"/situacao",expected,"POST",{active,version});
    const other = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
    const scope = {"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId};
    const [outsideClient] = await admin.ask(api+"/clientes",200,"GET",undefined,scope);
    const outsideId = outsideClient?.localId ?? (await admin.ask(api+"/clientes",201,"POST",
        {name:"Empregador de outra filial QA "+suffix,address:"Rua fictícia, 20",contact:"Contato de teste",email:""},scope)).id;
    const establishment = {parent:operation.clientUnit,name:"Estabelecimento QA "+suffix,taxId:"12.345.678/0001-90",
        responsible:"Responsável de teste",address:"Rua de teste, 14"};
    await admin.ask(structure+"/empregadores",400,"POST",{...establishment,parent:outsideId});
    const start = portal("empregadores")+"/novo?pai="+operation.clientUnit;
    assert.ok((await admin.ask(web+"/clientes?id="+operation.clientUnit,200)).includes(start));
    await admin.form(start,{"Input.Parent":establishment.parent,"Input.Name":establishment.name,"Input.TaxId":establishment.taxId,
        "Input.Responsible":establishment.responsible,"Input.Address":establishment.address});
    const [site] = await admin.ask(structure+"/empregadores?pai="+operation.clientUnit+"&q="+suffix,200);
    assert.equal(site.form.taxId,"12345678000190");
    const sitePage = portal("empregadores")+"/"+site.id;
    assert.deepEqual(editableFields(await admin.ask(start,200)),editableFields(await admin.ask(sitePage+"/editar",200)));
    const employer = await admin.ask(api+"/clientes/"+operation.clientUnit,200);
    await admin.ask(api+"/clientes/"+operation.clientUnit+"?version="+employer.version,400,"DELETE");
    const role = {parent:site.id,name:"Função QA "+suffix,sector:"Atendimento",cbo:"4110-05",notes:"Descrição de teste"};
    const {id:roleId} = await create("setores",role);
    const {id:otherRole} = await create("setores",{...role,name:"Função alternativa "+suffix});
    assert.ok((await admin.ask(sitePage,200)).includes(portal("trabalhadores")+"/novo?pai="+site.id));
    const worker = {parent:site.id,role:roleId,name:"Trabalhador QA "+suffix,code:"TR-"+suffix.toUpperCase(),employment:"Terceiro",admittedOn:"2024-01-10"};
    const {id:person} = await create("trabalhadores",worker);
    await admin.ask(structure+"/trabalhadores",409,"POST",{...worker,name:"Duplicado QA"});
    const profile = await get("trabalhadores",person);
    assert.equal(profile.form.admittedOn,"2024-01-10");
    assert.equal((await admin.ask(api+"/cadastros/"+person,200)).code,worker.code);
    await admin.ask(api+"/cadastros/"+person,400,"PUT",{name:"Alteração pela rota anterior",version:profile.form.version});
    await admin.ask(structure+"/trabalhadores/"+person,404,"GET",undefined,scope);
    const legacy = await admin.ask(api+"/cadastros/"+legacyItem.id,200);
    const adoption = portal("trabalhadores")+"/"+legacy.id+"/vincular";
    assert.ok((await admin.ask(web+"/cadastros?id="+legacy.id,200)).includes(adoption));
    await admin.form(adoption,{"Input.Parent":site.id,"Input.Role":roleId,"Input.Code":legacy.code,"Input.Name":legacy.name,
        "Input.Employment":"Próprio","Input.Version":legacy.version});
    assert.equal((await get("trabalhadores",legacy.id)).form.code,legacy.code);

    const group = {parent:site.id,name:"Grupo QA "+suffix,environment:"Sala de QA",roles:[roleId],workers:[person,legacy.id]};
    await admin.ask(structure+"/ghe",400,"POST",{...group,roles:[otherRole]});
    const {id:groupId} = await create("ghe",group);
    const roster = await get("ghe",groupId);
    assert.match(roster.code,/^GH\d{3}$/);
    assert.equal((await admin.ask(structure+"/ghe?q="+roster.code,200))[0].id,groupId);
    assert.deepEqual(new Set(roster.form.workers),new Set([person,legacy.id]));
    await change("empregadores",site.id,false,site.form.version,400);
    await change("setores",roleId,false,1,400);
    await admin.ask(structure+"/trabalhadores/"+person,400,"PUT",{...worker,role:otherRole,version:profile.form.version});
    await admin.ask(structure+"/ghe/"+groupId,404,"GET",undefined,scope);
    await admin.ask(api+"/ordens",404,"POST",{...operation,sstWorkerId:randomUUID(),sstGroupId:groupId});
    const groupPage = portal("ghe")+"/"+groupId;
    const open = web+"/ordens/novo?trabalhador="+person+"&ghe="+groupId;
    assert.ok((await admin.ask(groupPage,200)).includes(open.replace("&","&amp;")));
    const title = "Ordem vinculada SST "+suffix;
    await admin.form(open,{title,due:operation.due,trabalhador:person,ghe:groupId});
    const [{id:order}] = await admin.ask(api+"/ordens?q="+encodeURIComponent(title),200);
    const path = api+"/ordens/"+order;
    let detail = await admin.ask(path,200);
    assert.deepEqual([detail.sstExposure.worker,detail.sstExposure.role,detail.sstExposure.group,detail.sstExposure.clientUnitId],
        [worker.name,role.name,group.name,operation.clientUnit]);
    await change("trabalhadores",person,false,profile.form.version,400);
    await change("ghe",groupId,false,roster.form.version,400);
    await admin.ask(structure+"/ghe/"+groupId,204,"PUT",{...group,name:"Grupo vigente "+suffix,environment:"Novo ambiente",version:roster.form.version});
    await admin.ask(structure+"/setores/"+roleId,204,"PUT",{...role,name:"Função vigente "+suffix,version:1});
    await admin.ask(structure+"/trabalhadores/"+person,204,"PUT",{...worker,name:"Trabalhador vigente "+suffix,version:profile.form.version});
    const step = web+"/operacao/empregadores/"+order;
    assert.match(await admin.ask(step,200),/name="field_matricula"[^>]*readonly/);
    await admin.ask(path+"/eventos",400,"POST",{operationId:randomUUID(),version:detail.order.version,stage:"empregadores",values:{funcao:"Outra função"}});
    await admin.form(step,{operation:randomUUID(),version:detail.order.version});
    detail = await admin.ask(path,200);
    assert.equal(JSON.parse(detail.history[0].values).funcao,role.name);
    const stageGroup = await admin.ask(web+"/operacao/ghe/"+order,200);
    assert.ok(stageGroup.includes("Sala de QA"));
    await admin.ask(path+"/eventos",200,"POST",{operationId:randomUUID(),version:detail.order.version,stage:"ghe",values:{}});
    detail = await admin.ask(path,200);
    assert.equal(detail.next.key,"inventario-riscos");
    assert.equal(JSON.parse(detail.history[1].values).ambiente,group.environment);
    assert.equal(detail.sstExposure.group,group.name);
    await admin.ask(path,404,"GET",undefined,scope);
    await checkSstPrevention(admin, web, api, context, { ...operation, ...detail }, groupId, suffix, scope);
    await checkSstImport(admin, web, api, site.id, roleId, suffix, scope);
    await checkSstInspection(admin, web, api, site.id, groupId, suffix, scope);
    await checkSstAccident(admin, web, api, site.id, person, groupId, suffix, scope);
    await checkSstPpe(admin, web, api, site.id, person, groupId, suffix, scope);
    await checkSstTraining(admin, web, api, site.id, roleId, person, legacy.id, suffix, scope);
    await checkSstAgenda(admin, web, api, site.id, person, groupId, operation.clientUnit, suffix, scope);
    const tenant = context.units.find(unit=>unit.companyId!==context.current.companyId);
    await checkSstRelationships(admin, web, api, site.id, person, operation.clientUnit, suffix, scope,
        {"X-Tonni-Empresa":tenant.companyId,"X-Tonni-Filial":tenant.branchId});

    const {id:unused} = await create("ghe",{...group,name:"Grupo sem ordem "+suffix,workers:[]});
    await change("ghe",unused,false,1);
    assert.equal((await get("ghe",unused)).active,false);
    await change("ghe",unused,true,2);
    const audit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(audit.includes("Vincular trabalhador anterior de SST") && audit.includes("Consultar registro da estrutura de SST"));
    console.log("sst · empregador, estabelecimento, função, vínculo, GHE, isolamento e dados preservados na ordem conferidos");
}

async function checkSstInspection(admin, web, api, site, group, suffix, other) {
    const lists = api+"/checklists", inspections = api+"/inspecoes", actions = api+"/prevencao/acoes";
    const question = "Sinalizacao adequada QA "+suffix;
    const template = {name:"Checklist SST QA "+suffix,kind:"Inspeção de campo",questions:question+"\nOutra pergunta QA",evidenceRequired:true,operation:randomUUID()};
    await admin.ask(lists,400,"POST",{...template,questions:"Repetida\nRepetida"});
    const {id:checklist} = await admin.ask(lists,201,"POST",template);
    assert.equal((await admin.ask(lists,201,"POST",template)).id,checklist);
    const templatePage = web+"/checklists/"+checklist;
    const start = web+"/checklists/novo";
    assert.deepEqual(editableFields(await admin.ask(start,200)),editableFields(await admin.ask(templatePage+"/editar",200)));
    assert.match((await admin.ask(lists+"/"+checklist,200)).code,/^CL\d{3}$/);
    await admin.ask(lists+"/"+checklist,404,"GET",undefined,other);
    const create = web+"/inspecoes/nova?pai="+site;
    assert.ok((await admin.ask(web+"/empregadores/"+site,200)).includes(create));
    const form = await admin.ask(create,200);
    const owner = form.match(/<select[^>]*name="Input.Responsible"[^>]*>([\s\S]+?)<\/select>/i)?.[1].match(/value="([0-9a-f-]{36})"/)?.[1];
    assert.ok(owner);
    const draft = {establishment:site,group,checklist,responsible:owner,kind:"Checklist",location:"Corredor de teste "+suffix,
        day:"2025-04-03",operation:randomUUID()};
    await admin.ask(inspections,400,"POST",{...draft,kind:"Visual"});
    await admin.ask(inspections,400,"POST",{...draft,checklist:null});
    await admin.ask(inspections,400,"POST",{...draft,group:randomUUID()});
    await admin.ask(inspections,400,"POST",draft,other);
    const {id:inspection} = await admin.ask(inspections,201,"POST",draft);
    const inspectionPath = inspections+"/"+inspection;
    const page = web+"/inspecoes/"+inspection;
    assert.equal((await admin.ask(inspections,201,"POST",draft)).id,inspection);
    await admin.ask(actions,400,"POST",{source:inspection,name:"Inspeção ainda aberta",assignee:owner,deadline:"2026-12-01"});
    await admin.ask(lists+"/"+checklist,204,"PUT",{...template,questions:"Pergunta revista QA",version:1});
    await admin.ask(lists+"/"+checklist+"/situacao",204,"POST",{active:false,version:2});
    await admin.ask(inspections,400,"POST",{...draft,operation:randomUUID()});
    assert.deepEqual(await admin.ask(lists+"/"+checklist+"/revisoes",200),[2,1]);
    assert.ok((await admin.ask(templatePage+"?revisao=1",200)).includes(question));
    const old = await admin.ask(inspectionPath,200);
    assert.equal(old.record.checklistRevision,1);
    assert.deepEqual(old.questions,[question,"Outra pergunta QA"]);
    assert.match(old.code,/^IN\d{3}$/);
    const review = await admin.ask(page+"/editar",200);
    assert.ok(review.includes(question) && !review.includes("Pergunta revista QA"));
    const complete = {...draft,version:1,operation:randomUUID(),complete:true};
    await admin.ask(inspectionPath,400,"PUT",{...complete,answers:{1:"Sim"}});
    await admin.ask(inspectionPath,400,"PUT",{...complete,answers:{1:"Não",2:"Sim"}});
    await admin.ask(inspectionPath,400,"PUT",{...complete,answers:{1:"Não",2:"Sim"},deviation:"Desvio QA"});
    const evidence = (name,text) => {
        const payload = new FormData();
        payload.set("arquivo",new Blob([text]),name);
        return payload;
    };
    const attachment = inspectionPath+"/evidencias?version=1&operation="+randomUUID();
    await admin.ask(attachment,400,"POST",evidence("arquivo.svg","<svg></svg>"));
    const {id:file} = await admin.ask(attachment,201,"POST",evidence("evidencia-inspecao.txt","Sinalizacao ficticia"));
    assert.equal((await admin.ask(attachment,201,"POST",evidence("evidencia-inspecao.txt","Sinalizacao ficticia"))).id,file);
    assert.equal(await admin.ask(inspectionPath+"/evidencias/"+file,200),"Sinalizacao ficticia");
    await admin.ask(inspectionPath+"/evidencias/"+file,404,"GET",undefined,other);
    const deviation = "Desvio na placa de teste "+suffix;
    await admin.form(page+"/editar",{
        "Input.Operation":complete.operation,"Input.Version":1,"Input.Establishment":site,"Input.Group":group,"Input.Checklist":checklist,
        "Input.Kind":draft.kind,"Input.Responsible":owner,"Input.Location":draft.location,"Input.Day":draft.day,
        "Input.Answers[1]":"Não","Input.Answers[2]":"Sim","Input.Deviation":deviation,concluir:"true"
    });
    await admin.ask(inspectionPath,204,"PUT",{...complete,answers:{1:"Não",2:"Sim"},deviation});
    await admin.ask(inspectionPath,400,"PUT",{...complete,version:2,complete:false});
    const done = await admin.ask(inspectionPath,200);
    assert.equal(done.situation,"Desvio encontrado");
    assert.deepEqual(done.answers,{1:"Não",2:"Sim"});
    assert.equal(done.evidence.length,1);
    assert.equal((await admin.ask(inspections+"?situacao=desvios&q="+suffix,200))[0].record.id,inspection);
    await admin.ask(inspectionPath,404,"GET",undefined,other);
    const report = await admin.ask(inspectionPath+"/relatorio",200);
    assert.match(report,/^%PDF/);
    assert.ok(report.includes(question) && report.includes(deviation));
    assert.ok((await admin.ask(page,200)).includes(web+"/acoes/novo?origem="+inspection));
    const action = {source:inspection,name:"Ajustar sinalização QA "+suffix,assignee:owner,deadline:"2026-12-01",category:"Alta"};
    const {id:actionId} = await admin.ask(actions,201,"POST",action);
    const actionView = await admin.ask(actions+"/"+actionId,200);
    assert.equal(actionView.inspectionSource,true);
    assert.equal(actionView.groupId,group);
    assert.ok((await admin.ask(web+"/acoes/"+actionId,200)).includes(page));
    const [program] = await admin.ask(api+"/prevencao/pgr?ghe="+group,200);
    assert.ok((await admin.ask(api+"/prevencao/pgr/"+program.id+"/previa",200)).actions.some(row=>row.id===actionId));
    await admin.ask(inspectionPath+"/situacao",400,"POST",{active:false,version:2});
    await admin.ask(actions+"/"+actionId+"/situacao",204,"POST",{active:false,version:1});
    await admin.ask(inspectionPath+"/situacao",204,"POST",{active:false,version:2});
    await admin.ask(actions+"/"+actionId+"/situacao",400,"POST",{active:true,version:2});
    await admin.ask(inspectionPath+"/situacao",204,"POST",{active:true,version:3});
    await admin.ask(actions+"/"+actionId+"/situacao",204,"POST",{active:true,version:2});

    const photo = {...draft,checklist:null,group:null,kind:"Fotográfica",location:"Foto de teste "+suffix,operation:randomUUID()};
    const {id:photoId} = await admin.ask(inspections,201,"POST",photo);
    const photoPath = inspections+"/"+photoId;
    await admin.ask(photoPath+"/evidencias?version=1",400,"POST",evidence("arquivo.txt","A foto é obrigatória"));
    const png = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/Xv0AAAAASUVORK5CYII=","base64");
    await admin.ask(photoPath+"/evidencias?version=1",201,"POST",evidence("foto.png",png));
    await admin.ask(photoPath,204,"PUT",{...photo,version:1,operation:randomUUID(),complete:true,deviation:"Luz de teste apagada"});
    const {id:noGroup} = await admin.ask(actions,201,"POST",{...action,source:photoId});
    assert.equal((await admin.ask(actions+"/"+noGroup,200)).groupId,null);
    const period = "pai="+site+"&de=2025-04-03&ate=2025-04-03";
    const totals = await admin.ask(inspections+"/painel?"+period,200);
    assert.deepEqual(totals.map(row=>[row.kind,row.total,row.deviations]),[["Checklist",1,1],["Visual",0,0],["Fotográfica",1,1]]);
    assert.equal((await admin.ask(inspections+"?"+period+"&tipo=Checklist&situacao=desvios",200))[0].record.id,inspection);
    assert.deepEqual((await admin.ask(inspections+"/painel?"+period,200,"GET",undefined,other)).map(row=>row.total),[0,0,0]);
    await admin.ask(inspections+"/painel?de=2025-04-04&ate=2025-04-03",400);
    const dashboard = await admin.ask(web+"/inspecoes/painel?"+period,200);
    assert.ok(dashboard.includes("Totais por tipo") && dashboard.includes("situacao=desvios") && dashboard.includes("de=2025-04-03"));
    console.log("sst · checklist versionado, inspeção fotográfica, desvio, evidências, painel e recorte conferidos");
}

async function checkSstAccident(admin, web, api, site, worker, group, suffix, other) {
    const base = api+"/acidentes", actions = api+"/prevencao/acoes", source = web+"/acidentes/novo?pai="+site;
    const form = await admin.ask(source,200);
    const owner = form.match(/<select[^>]*name="Input.Investigator"[^>]*>([\s\S]+?)<\/select>/i)?.[1].match(/value="([0-9a-f-]{36})"/)?.[1];
    assert.ok(owner);
    const input = {establishment:site,worker,group,investigator:owner,occurred:"2025-04-03T12:00:00-03:00",status:"Aberto",
        description:"Ocorrencia ficticia "+suffix,operation:randomUUID()};
    await admin.ask(base,400,"POST",{...input,group:randomUUID()});
    await admin.ask(base,400,"POST",{...input,occurred:"2999-04-03T12:00:00-03:00"});
    await admin.ask(base,400,"POST",input,other);
    const {id} = await admin.ask(base,201,"POST",input);
    assert.equal((await admin.ask(base,201,"POST",input)).id,id);
    const path = base+"/"+id, view = web+"/acidentes/"+id;
    assert.deepEqual(editableFields(form),editableFields(await admin.ask(view+"/editar",200)));
    await admin.ask(path,404,"GET",undefined,other);
    const first = await admin.ask(path,200);
    assert.match(first.code,/^AC\d{3}$/);
    assert.equal(first.record.occurred,"2025-04-03T15:00:00+00:00");
    await admin.ask(path,400,"PUT",{...input,status:"Concluído",findings:"Apurado",version:1});
    await admin.ask(actions,400,"POST",{source:id,name:"Ajuste pendente QA",assignee:owner,deadline:"2026-12-01"});
    const body = new FormData();
    body.set("arquivo",new Blob(["Evidencia de acidente ficticio"]),"acidente-qa.txt");
    await admin.ask(path+"/evidencias?version=1",204,"POST",body);
    const [evidence] = (await admin.ask(path,200)).evidence;
    assert.equal(await admin.ask(path+"/evidencias/"+evidence.id,200),"Evidencia de acidente ficticio");
    await admin.ask(path+"/evidencias/"+evidence.id,404,"GET",undefined,other);
    await admin.ask(path,409,"PUT",{...input,status:"Em investigação",version:1});
    await admin.ask(path,204,"PUT",{...input,status:"Em investigação",version:2});
    await admin.ask(path,400,"PUT",{...input,status:"Concluído",version:3});
    const findings = "Medida de prevencao QA "+suffix;
    await admin.ask(path,204,"PUT",{...input,status:"Concluído",version:3,findings});
    const page = await admin.ask(view,200);
    assert.ok(page.includes(findings) && page.includes("acidente-qa.txt") && page.includes("12:00"));
    assert.ok((await admin.ask(path+"/relatorio",200)).includes(findings));
    await admin.ask(path+"/rascunho-s2210",403,"POST");
    const {id:previousDay} = await admin.ask(base,201,"POST",{...input,occurred:"2025-04-03T01:00:00Z",operation:randomUUID()});
    const period = "?pai="+site+"&de=2025-04-03&ate=2025-04-03";
    assert.deepEqual(await admin.ask(base+"/painel"+period,200),[
        {status:"Aberto",count:0},{status:"Em investigação",count:0},{status:"Concluído",count:1}]);
    const listing = await admin.ask(base+period+"&situacao="+encodeURIComponent("Concluído"),200);
    assert.deepEqual(listing.map(row=>row.record.id),[id]);
    const dashboard = await admin.ask(web+"/acidentes/painel"+period,200);
    assert.ok(dashboard.includes("Total de ocorr") && dashboard.includes("situacao=Conclu%C3%ADdo"));
    await admin.ask(web+"/acidentes/painel?pai=invalido",400);
    assert.ok((await admin.ask(base+"/painel"+period,200,"GET",undefined,other)).every(row=>row.count===0));
    await admin.ask(base+"/painel?de=2025-04-04&ate=2025-04-03",400);
    await admin.ask(base+"/"+previousDay+"/situacao",204,"POST",{active:false,version:1});
    const {id:action} = await admin.ask(actions,201,"POST",{source:id,name:"Corrigir causa da ocorrência QA "+suffix,assignee:owner,deadline:"2026-12-01"});
    assert.equal((await admin.ask(actions+"/"+action,200)).accidentSource,true);
    assert.ok((await admin.ask(web+"/acoes/"+action,200)).includes(view));
    await admin.ask(path+"/situacao",400,"POST",{active:false,version:4});
    await admin.ask(actions+"/"+action+"/situacao",204,"POST",{active:false,version:1});
    await admin.ask(path+"/situacao",204,"POST",{active:false,version:4});
    assert.equal((await admin.ask(base+"?arquivados=true&q="+first.code,200))[0].record.id,id);
    assert.ok((await admin.ask(base+"/painel"+period,200)).every(row=>row.count===0));
    console.log("sst · investigação de acidente, evidência, PDF, ação corretiva, painel, datas locais e isolamento conferidos");
}

async function checkSstPpe(admin, web, api, site, worker, group, suffix, other) {
    const base = api+"/epis", stock = base+"/estoque", screen = web+"/epis";
    const lot = {name:"Protetor QA "+suffix,approval:"12345",batch:"LOTE-A-"+suffix,expiry:"2099-12-31"};
    const amount = {quantity:6,note:"Recebimento QA",version:1,operation:randomUUID()};
    const {id:lotA} = await admin.ask(stock,201,"POST",lot);
    await admin.ask(stock,400,"POST",lot);
    const stockScreen = screen+"/estoque";
    assert.deepEqual(editableFields(await admin.ask(stockScreen+"/novo",200)),editableFields(await admin.ask(stockScreen+"/"+lotA+"/editar",200)));
    await admin.ask(stock+"/"+lotA+"/movimentos",204,"POST",amount);
    await admin.ask(stock+"/"+lotA+"/movimentos",204,"POST",amount);
    let current = await admin.ask(stock+"/"+lotA,200);
    assert.equal(current.record.balance,6);
    assert.equal(current.movements.length,1);
    assert.match((await admin.ask(stockScreen+"/"+lotA,200)),/EP\d{3}/);
    await admin.ask(stock+"/"+lotA,400,"PUT",{...lot,batch:"LOTE-OUTRO",version:2});
    await admin.ask(stock+"/"+lotA+"/situacao",400,"POST",{active:false,version:2});
    await admin.ask(stock+"/"+lotA,404,"GET",undefined,other);
    const {id:expired} = await admin.ask(stock,201,"POST",{...lot,batch:"LOTE-VENCIDO-"+suffix,expiry:"2005-04-01"});
    await admin.ask(stock+"/"+expired+"/movimentos",400,"POST",{...amount,operation:randomUUID()});

    const draft = {worker,lot:lotA,quantity:3,day:"2025-04-03",replacement:"2025-06-01",confirm:false,operation:randomUUID()};
    const {id} = await admin.ask(base,201,"POST",draft);
    assert.equal((await admin.ask(base,201,"POST",draft)).id,id);
    const path = base+"/"+id, details = screen+"/"+id;
    await admin.ask(path,404,"GET",undefined,other);
    await admin.ask(path+"/ficha",400);
    assert.deepEqual(editableFields(await admin.ask(screen+"/nova",200)),editableFields(await admin.ask(details+"/editar",200)));
    assert.equal((await admin.ask(stock+"/"+lotA,200)).record.balance,6);
    await admin.ask(path,400,"PUT",{...draft,confirm:true,version:1});
    const customReceiver = "Recebedor QA "+suffix;
    const confirm = {...draft,receiver:customReceiver,confirm:true,version:1};
    await admin.ask(path,204,"PUT",confirm);
    await admin.ask(path,409,"PUT",confirm);
    const initial = await admin.ask(path,200);
    assert.equal(initial.status,"Com o trabalhador");
    assert.equal(initial.receivedBy,customReceiver);
    assert.ok((await admin.ask(details,200)).includes(customReceiver));
    assert.match(await admin.ask(path+"/ficha",200),/EE\d{3}/);
    assert.equal((await admin.ask(stock+"/"+lotA,200)).record.balance,3);
    const filtered = "?pai="+site+"&ghe="+group+"&de=2025-04-03&ate=2025-04-03";
    assert.deepEqual(await admin.ask(base+"/painel"+filtered,200),{pending:0,inUse:1,due:1,closed:0});
    assert.deepEqual(await admin.ask(base+"/painel"+filtered,200,"GET",undefined,other),{pending:0,inUse:0,due:0,closed:0});
    assert.equal((await admin.ask(base+filtered+"&ca=12345&troca-prevista=true",200))[0].id,id);
    const sheetQuery = "?trabalhador="+worker+"&de=2025-04-01&ate=2025-04-30";
    assert.ok((await admin.ask(base+"/fichas"+sheetQuery,200)).includes(customReceiver));
    assert.ok((await admin.ask(screen+"/fichas"+sheetQuery+"&acao=previa",200)).includes(customReceiver));
    assert.ok((await admin.ask(base+"/fichas?pai="+site+"&todos=true&de=2025-04-01&ate=2025-04-30",200)).includes(customReceiver));
    assert.ok(!(await admin.ask(base+"/fichas"+sheetQuery,200,"GET",undefined,other)).includes(customReceiver));

    const {id:lotB} = await admin.ask(stock,201,"POST",{...lot,batch:"LOTE-B-"+suffix});
    await admin.ask(stock+"/"+lotB+"/movimentos",204,"POST",{...amount,quantity:1,operation:randomUUID()});
    const exchange = {...confirm,lot:lotB,exchange:id,exchangeVersion:2,returnOld:true,operation:randomUUID()};
    await admin.ask(base,400,"POST",exchange);
    assert.equal((await admin.ask(path,200)).status,"Com o trabalhador");
    assert.equal((await admin.ask(stock+"/"+lotA,200)).record.balance,3);
    await admin.ask(stock+"/"+lotB+"/movimentos",204,"POST",{...amount,quantity:5,version:2,operation:randomUUID()});
    const {id:replacement} = await admin.ask(base,201,"POST",exchange);
    assert.equal((await admin.ask(base,201,"POST",exchange)).id,replacement);
    assert.equal((await admin.ask(base+"/"+replacement,200)).exchangeOfId,id);
    assert.equal((await admin.ask(path,200)).status,"Trocada");
    assert.equal((await admin.ask(stock+"/"+lotA,200)).record.balance,6);
    assert.equal((await admin.ask(stock+"/"+lotB,200)).record.balance,3);
    const competing = await Promise.all([1,2].map(() => admin.ask(base,[201,400],"POST",{...confirm,lot:lotB,operation:randomUUID()})));
    assert.equal(competing.filter(item=>item.id).length,1);
    assert.equal((await admin.ask(stock+"/"+lotB,200)).record.balance,0);
    await admin.ask(base+"/"+replacement+"/baixa",204,"POST",{version:1,reason:"Devolução em bom estado QA",returnToStock:true});
    current = await admin.ask(stock+"/"+lotB,200);
    assert.equal(current.record.balance,3);
    await admin.ask(stock+"/"+lotB+"/movimentos",204,"POST",{quantity:-3,note:"Ajuste de QA",version:current.record.version,operation:randomUUID()});
    await admin.ask(stock+"/"+lotB+"/situacao",204,"POST",{active:false,version:current.record.version+1});
    await admin.ask(stock+"/"+lotB+"/situacao",204,"POST",{active:true,version:current.record.version+2});
    const audit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(audit.includes("Confirmar entrega de EPI") && audit.includes("Exportar fichas de entrega de EPI"));
    console.log("sst · EPI com estoque concorrente, confirmação, troca atômica, baixa, ficha, auditoria e isolamento conferidos");
}

async function checkSstTraining(admin, web, api, site, role, worker, absent, suffix, other) {
    const base = api+"/treinamentos", screen = web+"/treinamentos", catalog = base+"/catalogo";
    const contract = await admin.ask(api+"/openapi.json",200);
    assert.ok(contract.paths["/api/v1/treinamentos/portal/matriculas"]);
    const groupInput = {site,role,name:"Grupo treinamento QA "+suffix};
    const {id:group} = await admin.ask(catalog+"/grupos",201,"POST",groupInput);
    await admin.ask(catalog+"/grupos",400,"POST",groupInput);
    await admin.ask(catalog+"/grupos/"+group,404,"GET",undefined,other);
    const courseInput = {group,acronym:"QA-"+suffix,title:"Treinamento QA "+suffix,curriculum:"Conteudo preservado "+suffix,hours:7.5,renewalMonths:12};
    const {id:course} = await admin.ask(catalog+"/modelos",201,"POST",courseInput);
    await admin.ask(catalog+"/grupos/"+group+"/situacao",400,"POST",{active:false,version:1});
    assert.deepEqual(editableFields(await admin.ask(screen+"/catalogo/modelos/novo?grupo="+group,200)),
        editableFields(await admin.ask(screen+"/catalogo/modelos/"+course+"/editar",200)));

    const request = {site,course,title:"Solicitacao QA "+suffix,day:"2025-04-03",requestNote:"Motivo QA "+suffix,operation:randomUUID()};
    const {id} = await admin.ask(base+"/solicitacoes",201,"POST",request);
    assert.equal((await admin.ask(base+"/solicitacoes",201,"POST",request)).id,id);
    const path = base+"/"+id, details = screen+"/"+id, query = "?pai="+site+"&de=2025-04-01&ate=2025-04-30&solicitacoes=true";
    assert.equal((await admin.ask(path,200)).record.status,"Solicitada");
    assert.match(await admin.ask(details+"?solicitacoes=true",200),/TR\d{3}/);
    assert.ok((await admin.ask(details,200)).includes(request.requestNote));
    assert.deepEqual(editableFields(await admin.ask(screen+"/solicitar",200)),editableFields(await admin.ask(details+"/editar",200)));
    assert.deepEqual(await admin.ask(base+"/painel"+query,200),{requested:1,planned:0,held:0,canceled:0});
    assert.deepEqual(await admin.ask(base+"/painel"+query,200,"GET",undefined,other),{requested:0,planned:0,held:0,canceled:0});
    const schedule = {site,course,className:"Turma QA",instructor:"Instrutor QA "+suffix,day:request.day,workers:[worker,absent],version:1};
    await admin.ask(path+"/programar",400,"POST",{...schedule,workers:[worker,randomUUID()]});
    await admin.ask(path+"/programar",204,"POST",schedule);
    const scheduled = await admin.ask(path,200);
    assert.equal(scheduled.record.status,"Programada");
    assert.equal(scheduled.record.title,courseInput.title);
    assert.equal(scheduled.record.hours,7.5);
    assert.equal(scheduled.record.expiresOn,"2026-04-03");
    assert.equal(scheduled.record.requestTitle,request.title);
    assert.equal(scheduled.record.requestNote,request.requestNote);
    assert.deepEqual(editableFields(await admin.ask(screen+"/nova",200)),editableFields(await admin.ask(details+"/editar",200)));
    assert.equal((await admin.ask(base+"/calendario?pai="+site+"&de=2025-04-01",200))[0].id,id);
    assert.ok((await admin.ask(screen+"/calendario?pai="+site+"&mes=2025-04",200)).includes(courseInput.title));
    await admin.ask(path+"/certificados/"+worker,400);

    const body = new FormData();
    const content = "%PDF-1.4\nComprovante de teste " + suffix + "\n%%EOF\n";
    body.set("arquivo",new Blob([content],{type:"application/pdf"}),"comprovante-qa.pdf");
    await admin.ask(path+"/arquivos?version=2&operation="+randomUUID(),204,"POST",body);
    const [file] = (await admin.ask(path,200)).files;
    assert.equal(await admin.ask(path+"/arquivos/"+file.id,200),content);
    await admin.ask(path+"/arquivos/"+file.id,404,"GET",undefined,other);
    await admin.ask(path+"/presenca",400,"POST",{version:3,present:[]});
    const attempts = await Promise.all([1,2].map(()=>admin.ask(path+"/presenca",[204,409],"POST",{version:3,present:[worker]})));
    assert.equal(attempts.filter(result=>result==="").length,1);
    const complete = await admin.ask(path,200);
    assert.equal(complete.record.status,"Realizada");
    assert.equal(complete.participants.find(item=>item.workerId===absent).present,false);
    assert.equal((await admin.ask(base+"/pessoas?trabalhador="+worker+"&pai="+site,200))[0].participant.present,true);
    assert.deepEqual(await admin.ask(base+"/painel"+query,200),{requested:0,planned:0,held:1,canceled:0});
    await admin.ask(path+"/certificados/"+absent,400);
    await admin.ask(path+"/certificados/"+worker,404,"GET",undefined,other);
    const certificate = await admin.ask(path+"/certificados/"+worker,200);
    assert.ok(certificate.includes(courseInput.title) && certificate.includes(courseInput.curriculum) && certificate.includes("7,5 h"));
    await admin.ask(catalog+"/modelos/"+course,204,"PUT",{...courseInput,curriculum:"Novo conteudo QA",version:1});
    assert.equal(await admin.ask(path+"/certificados/"+worker,200),certificate);
    await admin.ask(catalog+"/modelos/"+course+"/situacao",204,"POST",{active:false,version:2});
    await admin.ask(catalog+"/grupos/"+group+"/situacao",204,"POST",{active:false,version:1});
    await admin.ask(catalog+"/modelos/"+course+"/situacao",400,"POST",{active:true,version:3});
    await admin.ask(catalog+"/grupos/"+group+"/situacao",204,"POST",{active:true,version:2});
    await admin.ask(catalog+"/modelos/"+course+"/situacao",204,"POST",{active:true,version:3});

    const {id:future} = await admin.ask(base,201,"POST",{...schedule,day:"2099-04-03",version:0});
    await admin.ask(base+"/"+future+"/presenca",400,"POST",{version:1,present:[worker]});
    await admin.ask(base+"/"+future+"/cancelar",204,"POST",{version:1,reason:"Turma cancelada QA"});
    assert.equal((await admin.ask(base+"/"+future,200)).record.status,"Cancelada");
    const audit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(audit.includes("Programar turma solicitada") && audit.includes("Exportar certificado de treinamento"));
    console.log("sst · solicitação, catálogo, calendário, presença concorrente, comprovantes, certificado e isolamento conferidos");
}

async function checkSstRelationships(admin, web, api, site, worker, employer, suffix, other, tenant) {
    const people = api+"/profissionais", projects = api+"/contratos", peoplePage = web+"/profissionais", projectPage = web+"/contratos";
    const specification = await admin.ask(api+"/openapi.json",200);
    assert.ok(specification.paths["/api/v1/profissionais/{id}/situacao"]?.post);
    assert.ok(specification.paths["/api/v1/contratos/{id}/arquivos/{file}"]?.get);
    const date = days => new Date(Date.now()-3*3600000+days*86400000).toISOString().slice(0,10);
    const draft = {name:"Instrutor ficticio "+suffix,category:"Técnico",scope:"Capacitação em SST",
        credential:"QA-"+suffix,employer,expiresOn:date(30),operation:randomUUID()};
    const nearExpiry = {...draft,name:"Credencial vencida "+suffix,employer:null,expiresOn:date(-1),operation:randomUUID()};
    const {id:expired} = await admin.ask(people,201,"POST",nearExpiry);
    await admin.ask(people,400,"POST",{...draft,category:"Inválida"});
    const {id:person} = await admin.ask(people,201,"POST",draft);
    assert.equal((await admin.ask(people,201,"POST",draft)).id,person);
    await admin.ask(people,400,"POST",{...draft,operation:randomUUID()});
    assert.equal((await admin.ask(people+"?vencidos=true&q="+suffix,200)).rows[0].record.id,expired);
    const personPath = people+"/"+person, personScreen = peoplePage+"/"+person;
    const profile = await admin.ask(personPath,200);
    assert.match(profile.code,/^PF\d{3}$/);
    assert.equal((await admin.ask(people+"?q="+profile.code+"&empregador="+employer+"&credencial="+draft.credential,200)).rows[0].record.id,person);
    assert.deepEqual(editableFields(await admin.ask(peoplePage+"/novo",200)),editableFields(await admin.ask(personScreen+"/editar",200)));
    for (const scope of [other,tenant]) {
        await admin.ask(personPath,404,"GET",undefined,scope);
        assert.equal((await admin.ask(people+"?q="+suffix,200,"GET",undefined,scope)).rows.length,0);
    }
    const classInput = {site,title:"Turma com instrutor "+suffix,instructorId:person,day:date(0),hours:4,workers:[worker],operation:randomUUID()};
    await admin.ask(api+"/treinamentos",400,"POST",{...classInput,instructorId:expired});
    const {id:training} = await admin.ask(api+"/treinamentos",201,"POST",classInput);
    const trainingPath = api+"/treinamentos/"+training;
    assert.equal((await admin.ask(trainingPath,200)).instructorId,person);
    assert.ok((await admin.ask(web+"/treinamentos/"+training,200)).includes(personScreen));
    await admin.ask(personPath+"/situacao",400,"POST",{version:1,active:false});

    const contract = {employer,site,professional:person,name:"Contrato SST "+suffix,services:"Prevenção e treinamento",
        startsOn:date(-1),endsOn:date(20),monthlyFee:250.75,operation:randomUUID()};
    const {id:otherEmployer} = await admin.ask(api+"/clientes",201,"POST",{name:"Outro empregador de SST "+suffix,address:"Rua fictícia, 17"});
    await admin.ask(projects,400,"POST",{...contract,endsOn:date(-2)});
    await admin.ask(projects,400,"POST",{...contract,employer:otherEmployer});
    await admin.ask(projects,400,"POST",{...contract,employer:otherEmployer,site:null});
    const {id} = await admin.ask(projects,201,"POST",contract);
    assert.equal((await admin.ask(projects,201,"POST",contract)).id,id);
    const projectPath = projects+"/"+id, projectScreen = projectPage+"/"+id, edit = projectScreen+"/editar";
    const proposal = await admin.ask(projectPath,200);
    assert.equal(proposal.record.status,"Proposta");
    assert.match(proposal.record.code,/^CS\d{3}$/);
    assert.equal(proposal.record.responsible,draft.name);
    const form = await admin.ask(edit,200);
    assert.deepEqual(editableFields(await admin.ask(projectPage+"/novo",200)),editableFields(form));
    await admin.ask(projectPath+"/situacao",400,"POST",{version:1,status:"Encerrado",reason:"Prematuro"});

    const sendPdf = (filename, monthly = "250,75") => {
        const attachment = new FormData();
        for (const [name,value] of Object.entries({"Input.Employer":employer,"Input.Site":site,"Input.Professional":person,
            "Input.Name":contract.name,"Input.Services":contract.services,"Input.StartsOn":contract.startsOn,"Input.EndsOn":contract.endsOn,
            "Monthly":monthly,"Input.Version":"1","Input.Operation":randomUUID(),
            "__RequestVerificationToken":form.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/i)?.[1]})) attachment.set(name,value);
        const pdf = filename.endsWith(".pdf");
        attachment.set("Document",new Blob([pdf ? "%PDF-1.4\nDocumento ficticio\n%%EOF\n" : "Arquivo de teste"],
            {type:pdf ? "application/pdf" : "text/plain"}),filename);
        return attachment;
    };
    await admin.ask(edit,400,"POST",sendPdf("contrato.txt"));
    await admin.ask(edit,400,"POST",sendPdf("contrato-qa.pdf","250,7,5"));
    await admin.ask(edit,302,"POST",sendPdf("contrato-qa.pdf"));
    const attached = await admin.ask(projectPath,200);
    assert.equal(attached.record.monthlyFee,250.75);
    const [file] = attached.files;
    assert.equal(file.name,"contrato-qa.pdf");
    assert.equal(file.objectKey,undefined);
    const download = projectPath+"/arquivos/"+file.id;
    assert.match(await admin.ask(download,200),/^%PDF-1.4/);
    assert.match(await admin.ask(projectScreen+"?handler=Arquivo&arquivo="+file.id,200),/^%PDF-1.4/);
    for (const scope of [other,tenant]) {
        await admin.ask(projectPath,404,"GET",undefined,scope);
        await admin.ask(download,404,"GET",undefined,scope);
        assert.equal((await admin.ask(projects+"?q="+suffix,200,"GET",undefined,scope)).rows.length,0);
    }
    await admin.ask(projectPath+"/situacao",204,"POST",{version:2,status:"Ativo"});
    await admin.ask(projectPath+"/situacao",409,"POST",{version:2,status:"Ativo"});
    const ending = await admin.ask(projects+"?empregador="+employer+"&situacao=vencendo&q="+suffix,200);
    assert.equal(ending.totals.activeMonthlyValue,250.75);
    assert.deepEqual(ending.rows.map(row=>row.id),[id]);
    const activeDetails = await admin.ask(projectScreen,200);
    assert.ok(activeDetails.includes(web+"/agenda?empregador="+employer+"&amp;pai="+site) && activeDetails.includes("contrato-qa.pdf"));
    await admin.ask(personPath,204,"PUT",{...draft,name:"Nome atualizado "+suffix,version:1});
    assert.equal((await admin.ask(projectPath,200)).record.responsible,draft.name);
    await admin.ask(trainingPath,204,"PUT",{...classInput,title:"Turma revisada "+suffix,version:1});
    assert.equal((await admin.ask(trainingPath,200)).record.instructor,draft.name);
    await admin.ask(trainingPath+"/presenca",204,"POST",{version:2,present:[worker]});
    assert.ok((await admin.ask(trainingPath+"/certificados/"+worker,200)).includes(draft.name));
    await admin.ask(personPath+"/situacao",400,"POST",{version:2,active:false});
    await admin.ask(projectPath+"/situacao",400,"POST",{version:3,status:"Encerrado"});
    await admin.ask(projectPath+"/situacao",204,"POST",{version:3,status:"Encerrado",reason:"Atendimento entregue"});
    const closed = await admin.ask(projectPath,200);
    assert.ok(closed.history.some(entry=>entry.action==="sst.contrato_encerrar" && entry.detail==="Atendimento entregue"));
    await admin.ask(projectPath,400,"PUT",{...contract,version:4});
    await admin.ask(personPath+"/situacao",204,"POST",{version:2,active:false});
    assert.equal((await admin.ask(people+"?arquivados=true&q="+suffix,200)).rows[0].record.id,person);
    await admin.ask(personPath+"/situacao",204,"POST",{version:3,active:true});
    assert.equal((await admin.ask(personPath,200)).record.active,true);
    console.log("sst · profissionais e contratos, instrutor preservado, anexo privado, vigência, auditoria e isolamento");
}

async function checkSstClinicalAuthorizations(web, api, clinician, suffix) {
    const tech = new Client();
    const context = await tech.authenticate("sst","tecnico","Tonni-Demo!2026");
    const {companyId,branchId} = context.current;
    const admin = new Client();
    const owner = await admin.authenticate("sst");
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:companyId,filial:branchId},302,web+"/contexto");
    const path = api+"/permissoes-clinicas", screen = web+"/permissoes-clinicas";
    const team = api+"/equipe";
    const [clinicianMember] = await admin.ask(team+"?unidade="+branchId+"&q=Helena%20Prado",200);
    const [technicianMember] = await admin.ask(team+"?unidade="+branchId+"&q=Marina%20Souza",200);
    const members = await admin.ask(team+"?unidade="+branchId,200);
    const originalAdmin = members.find(member=>member.role==="Administrador");
    const changeRole = async (member,role) => {
        const uri=team+"/"+member.id;
        const current=await admin.ask(uri,200);
        await admin.ask(uri,204,"PUT",{active:true,role,permissions:member.permissions,version:current.version});
    };
    await admin.ask(path,403);
    await tech.ask(screen,403);
    await clinician.ask(screen,403);
    await changeRole(clinicianMember,"Administrador");
    const date=days=>new Date(Date.now()-3*3600000+days*86400000).toISOString().slice(0,10);
    const personApi=api+"/profissionais";
    const professionalInput={name:"Médica fictícia "+suffix,category:"Medicina",credential:"TESTE-"+suffix,
        scope:"Atendimento e validação de teste",expiresOn:date(45)};
    let grantPath;
    try {
        let prior=(await clinician.ask(path+"?q=Marina%20Souza",200)).rows.find(item=>item.grant.accountId===technicianMember.account)?.grant;
        if (prior && !prior.revokedAt) {
            await clinician.ask(path+"/"+prior.id+"/revogar",204,"POST",{version:prior.version,reason:"Reinício da verificação com dados fictícios"});
            prior=(await clinician.ask(path+"/"+prior.id,200)).record.grant;
        }
        await tech.ask(web+"/operacao/clinica",403);
        const {id:professional}=await clinician.ask(personApi,201,"POST",professionalInput);
        const input={account:technicianMember.account,professional,scope:"Atendimento clínico de teste "+suffix,
            expiresOn:date(20),operation:randomUUID(),version:prior?.version ?? 0};
        const previewApi=prior ? path+"/"+prior.id+"/previa" : path+"/previa";
        await clinician.ask(path,400,"POST",{proof:"inválida"});
        await clinician.ask(previewApi,403,"POST",{...input,account:clinicianMember.account});
        await clinician.ask(previewApi,400,"POST",{...input,expiresOn:date(46)});
        await clinician.ask(previewApi,400,"POST",{...input,expiresOn:date(-1)});
        const technician=await admin.ask(team+"/"+technicianMember.id,200);
        await clinician.ask(api+"/equipe/"+technicianMember.id,400,"PUT",{role:technicianMember.role,
            permissions:[...technicianMember.permissions,"clinico"],active:true,version:technician.version});
        const specification=await clinician.ask(api+"/openapi.json",200);
        assert.ok(specification.paths["/api/v1/permissoes-clinicas/{id}/previa"]?.post);
        const origin=web+"/profissionais/"+professional;
        const start=screen+"/nova?profissional="+professional;
        assert.ok((await clinician.ask(origin,200)).includes(start));
        const edit=prior ? screen+"/"+prior.id+"/editar" : start;
        const form={ "Input.Account":input.account,"Input.Professional":professional,"Input.Scope":input.scope,
            "Input.ExpiresOn":input.expiresOn,"Input.Operation":input.operation,"Input.Version":input.version };
        const preview=await clinician.form(edit+(prior?"?":"&")+"handler=Previa",form,200,edit);
        assert.ok(preview.includes(professionalInput.credential) && preview.includes("Confirmar os dados da prévia") && preview.includes("Helena Prado"));
        const proof=preview.match(/name="Proof" value="([^"]+)"/)?.[1];
        assert.ok(proof);
        await tech.ask(web+"/operacao/clinica",403);
        await admin.ask(path,403,"POST",{proof});
        await clinician.form(edit,{Proof:proof});
        let id=prior?.id;
        if (id) await clinician.ask(path+"/"+id+"/confirmar",204,"POST",{proof});
        else ({id}=await clinician.ask(path,201,"POST",{proof}));
        grantPath=path+"/"+id;
        const grantScreen=screen+"/"+id;
        const row=await clinician.ask(grantPath,200);
        assert.equal(row.record.status,"Vigente");
        assert.equal(row.record.grant.accountId,technicianMember.account);
        assert.equal(row.record.grant.validator,"Helena Prado");
        assert.match(row.record.code,/^AU\d{3}$/);
        const listing=await clinician.ask(path+"?q="+row.record.code+"&situacao=Vigente",200);
        assert.deepEqual(listing.rows.map(item=>item.grant.id),[id]);
        assert.deepEqual(editableFields(await clinician.ask(screen+"/nova",200)),editableFields(await clinician.ask(grantScreen+"/editar",200)));
        const outside=owner.units.find(unit=>unit.companyId!==companyId);
        await clinician.ask(grantPath,403,"GET",undefined,{"X-Tonni-Empresa":outside.companyId,"X-Tonni-Filial":outside.branchId});
        await tech.ask(screen,403);
        await tech.ask(web+"/operacao/clinica",200);
        await admin.ask(web+"/operacao/clinica",403);
        await clinician.ask(personApi+"/"+professional+"/situacao",400,"POST",{active:false,version:1});
        await tech.ask(personApi+"/"+professional,400,"PUT",{...professionalInput,credential:"Credencial alterada indevidamente",version:1});
        const encounter=await checkSstEncounters(tech,clinician,admin,web,api,technicianMember.account,professional,professionalInput.name,suffix,date);
        const otherBranch=owner.units.find(unit=>unit.companyId===companyId && unit.branchId!==branchId);
        assert.ok(otherBranch && outside);
        for (const unit of [otherBranch,outside]) {
            const headers={"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
            await admin.ask(encounter.exam,404,"GET",undefined,headers);
            await admin.ask(encounter.exam+"/situacao",404,"POST",{version:4,status:"Cancelado",reason:"Mudança fora da filial de teste"},headers);
            assert.equal((await admin.ask(api+"/exames?q="+encodeURIComponent("Trabalhador clinico QA "+suffix),200,"GET",undefined,headers)).rows.length,0);
        }
        await checkSstPcmso(admin, clinician, tech, web, api, encounter, professional, suffix, date, [otherBranch, outside]);
        const certificate=await checkSstCertificates(tech, clinician, admin, web, api, encounter, suffix, date, otherBranch);

        const [{localId}] = await tech.ask(api+"/clientes",200);
        const note="Prontuario ficticio QA "+suffix;
        const {id:work}=await tech.ask(api+"/ordens",201,"POST",{title:"Ordem do técnico QA "+suffix,clientUnit:localId,assigned:technicianMember.account,due:date(1)});
        const workPath=api+"/ordens/"+work;
        for(let step=0;step<8;step++) {
            const current=await tech.ask(workPath,200);
            const stage=current.next;
            const values=Object.fromEntries(stage.fields.filter(field=>!field.calculated)
                .map(field=>[field.key,field.kind==="date"?date(0):stage.key==="clinica"?note:"Informação fictícia"]));
            await tech.ask(workPath+"/eventos",200,"POST",{operationId:randomUUID(),version:current.order.version,stage:stage.key,values});
            if (stage.key==="clinica") break;
        }
        assert.ok(JSON.stringify(await tech.ask(workPath,200)).includes(note),"Registro clínico acessível ao titular autorizado.");
        const review={...input,scope:"Revisão da autorização "+suffix,version:row.record.grant.version,operation:randomUUID()};
        const stale=await clinician.ask(grantPath+"/previa",200,"POST",review);
        await tech.ask(personApi+"/"+professional,204,"PUT",{...professionalInput,name:"Nome atualizado "+suffix,version:1});
        await clinician.ask(grantPath+"/confirmar",409,"POST",{proof:stale.proof});
        const refreshed=await clinician.ask(grantPath+"/previa",200,"POST",review);
        await clinician.ask(grantPath+"/confirmar",204,"POST",{proof:refreshed.proof});
        assert.equal((await clinician.ask(grantPath,200)).record.grant.scope,review.scope);
        const schema=process.env.TONNI_QA_CLINICAL_SCHEMA;
        if (schema) {
            assert.match(schema,/^tonni_qa_[a-z0-9_]+$/i);
            assert.match(id,/^[0-9a-f-]{36}$/i);
            const mysql=process.env.TONNI_QA_CLINICAL_MYSQL ?? "mysql";
            execFileSync(mysql,["--user=root","--host=127.0.0.1","--database="+schema,
                "--execute=UPDATE sst_autorizacao_clinica SET expires_on = '2000-01-01', version = version + 1 WHERE id = '"+id+"'"]);
            await tech.ask(web+"/operacao/clinica",403);
            await tech.ask(encounter.path,403);
            await tech.ask(encounter.file,403);
            await tech.ask(encounter.hearing,403);
            await tech.ask(certificate.file,403);
            await tech.ask(certificate.panel,403);
            assert.ok(!JSON.stringify(await tech.ask(workPath,200)).includes(note));
            const expired=await clinician.ask(grantPath,200);
            assert.equal(expired.record.status,"Vencida");
            const renewal=await clinician.ask(grantPath+"/previa",200,"POST",{...review,version:expired.record.grant.version,operation:randomUUID()});
            await clinician.ask(grantPath+"/confirmar",204,"POST",{proof:renewal.proof});
            await tech.ask(web+"/operacao/clinica",200);
        }
        const active=await clinician.ask(grantPath,200);
        const revoke={version:active.record.grant.version,reason:"Encerramento de teste"};
        await clinician.ask(grantPath+"/revogar",400,"POST",{...revoke,reason:""});
        await clinician.form(grantScreen+"?handler=Revogar",{Version:revoke.version,Reason:revoke.reason},302,grantScreen);
        await tech.ask(web+"/operacao/clinica",403);
        await tech.ask(encounter.screen,403);
        await tech.ask(encounter.path+"/pdf",403);
        await tech.ask(encounter.hearing,403);
        await tech.ask(certificate.screen,403);
        assert.ok(!(await tech.ask(encounter.examScreen,200)).includes("MEDICOES RESERVADAS"));
        assert.ok(!JSON.stringify(await tech.ask(workPath,200)).includes(note));
        const revoked=await clinician.ask(grantPath,200);
        assert.equal(revoked.record.status,"Revogada");
        assert.ok(revoked.history.some(event=>event.action==="sst.autorizacao_revogar" && event.detail===revoke.reason));
        if (process.env.TONNI_QA_CLINICAL_WORKER_DLL && schema) {
            const file=join(tmpdir(),"tonni-clinica-qa-"+randomUUID()+".json");
            const connection=process.env.TONNI_MIGRATION_DATABASE;
            assert.ok(connection?.match(/(?:^|;)Database=([a-z_0-9]+);/i)?.[1]===schema);
            await writeFile(file,JSON.stringify({company:companyId,branch:branchId,validator:originalAdmin.account,
                account:technicianMember.account,professional,scope:"Recuperação clínica de teste",expiresOn:input.expiresOn}),{flag:"wx"});
            const bootstrap=()=>execFileSync("dotnet",[process.env.TONNI_QA_CLINICAL_WORKER_DLL,"--autorizacao-clinica-inicial"],
                {env:{...process.env,TONNI_PRODUCT:"sst",TONNI_SST_INITIAL_GRANT_FILE:file},stdio:["ignore","pipe","pipe"],encoding:"utf8"});
            try {
                await changeRole(technicianMember,"Administrador");
                assert.throws(bootstrap,error=>String(error.stderr).includes("Já existe um administrador"));
                await changeRole(clinicianMember,clinicianMember.role);
                assert.match(bootstrap(),/Autorização clínica provisionada/);
                await tech.ask(web+"/operacao/clinica",200);
                assert.throws(bootstrap,error=>String(error.stderr).includes("Já existe um administrador"));
                await changeRole(clinicianMember,"Administrador");
                const recovered=await clinician.ask(grantPath,200);
                assert.ok(recovered.history.some(event=>event.action==="sst.autorizacao_inicial"));
                await clinician.ask(grantPath+"/revogar",204,"POST",{version:recovered.record.grant.version,reason:"Fim da recuperação de teste"});
                await changeRole(technicianMember,technicianMember.role);
                await tech.ask(web+"/operacao/clinica",403);
            } finally { await unlink(file); }
        }
        console.log("sst · autorização clínica revisada, vigência, histórico e revogação na sessão aberta conferidos");
    } finally {
        await changeRole(clinicianMember,"Administrador");
        if (grantPath) {
            const remaining=await clinician.ask(grantPath,200);
            if (!remaining.record.grant.revokedAt) await clinician.ask(grantPath+"/revogar",204,"POST",{
                version:remaining.record.grant.version,reason:"Encerramento da verificação com dados fictícios"
            });
        }
        await changeRole(technicianMember,technicianMember.role);
        await changeRole(clinicianMember,clinicianMember.role);
    }
}

async function checkSstEncounters(tech, clinician, admin, web, api, assigned, professional, professionalName, suffix, date) {
    const path=api+"/clinica", screen=web+"/clinica", base=api+"/estrutura";
    await admin.ask(path,403);
    await admin.ask(screen,403);
    const [{localId}]=await tech.ask(api+"/clientes",200);
    const {id:site}=await tech.ask(base+"/empregadores",201,"POST",{parent:localId,name:"Unidade clinica QA "+suffix,responsible:"Equipe de teste"});
    const {id:role}=await tech.ask(base+"/setores",201,"POST",{parent:site,name:"Funcao QA "+suffix,sector:"Teste"});
    const {id:worker}=await tech.ask(base+"/trabalhadores",201,"POST",{parent:site,role,name:"Trabalhador clinico QA "+suffix,code:"TESTE-"+suffix,employment:"Próprio"});
    const {id:group}=await tech.ask(base+"/ghe",201,"POST",{parent:site,name:"GHE clinico QA "+suffix,environment:"Ambiente fictício",roles:[role],workers:[worker]});
    const {id:order}=await tech.ask(api+"/ordens",201,"POST",{clientUnit:localId,title:"Fluxo clinico QA "+suffix,
        due:date(3),assigned,sstWorkerId:worker,sstGroupId:group});
    const orderPath=api+"/ordens/"+order, clinicalStep=web+"/operacao/clinica/"+order;
    const initial={worker,order,professional,title:"Atendimento ficticio "+suffix,day:date(0),note:"ANOTACAO RESERVADA "+suffix,operation:randomUUID()};
    await tech.ask(path,400,"POST",{...initial,professional:randomUUID()});
    await tech.ask(path,400,"POST",{...initial,day:date(1)});
    const {id:old}=await tech.ask(path,201,"POST",{...initial,title:"Atendimento cancelado",operation:randomUUID()});
    await tech.ask(path+"/"+old+"/situacao",400,"POST",{version:1,status:"Cancelado"});
    await tech.ask(path+"/"+old+"/situacao",204,"POST",{version:1,status:"Cancelado",reason:"Motivo privado QA "+suffix});
    const {id}=await tech.ask(path,201,"POST",initial);
    assert.equal((await tech.ask(path,201,"POST",initial)).id,id);
    const recordPath=path+"/"+id, details=screen+"/"+id;
    await tech.ask(path,400,"POST",{...initial,operation:randomUUID()});
    const first=await tech.ask(recordPath,200);
    assert.match(first.code,/^CL\d{3}$/);
    assert.equal(first.record.workerId,worker);
    assert.equal(first.record.orderId,order);
    assert.equal(first.record.status,"Triagem");
    assert.ok((await tech.ask(web+"/trabalhadores/"+worker,200)).includes(screen+"?trabalhador="+worker));
    assert.ok(!(await admin.ask(web+"/trabalhadores/"+worker,200)).includes(screen+"?trabalhador="+worker));
    assert.ok((await tech.ask(clinicalStep,200)).includes(details));
    assert.deepEqual(editableFields(await tech.ask(screen+"/novo?ordem="+order,200)),editableFields(await tech.ask(details+"/editar",200)));
    await tech.ask(recordPath+"/pdf",400);
    await tech.ask(recordPath+"/situacao",400,"POST",{version:1,status:"Finalizado"});
    await tech.ask(recordPath+"/situacao",204,"POST",{version:1,status:"Em atendimento"});
    await tech.ask(recordPath+"/situacao",400,"POST",{version:2,status:"Finalizado"});
    await tech.ask(recordPath+"/situacao",204,"POST",{version:2,status:"Aguardando exames"});
    const upload=new FormData();
    upload.set("arquivo",new Blob(["%PDF-1.4\nExame ficticio de QA\n%%EOF\n"],{type:"application/pdf"}),"laudo-qa.pdf");
    const unsupported=new FormData();
    unsupported.set("arquivo",new Blob(["Arquivo ficticio"],{type:"text/plain"}),"rascunho.txt");
    await tech.ask(recordPath+"/arquivos?version=3",400,"POST",unsupported);
    await tech.ask(recordPath+"/arquivos?version=3",204,"POST",upload);
    const attached=await tech.ask(recordPath,200);
    const [file]=attached.files;
    const download=recordPath+"/arquivos/"+file.id;
    assert.equal(file.objectKey,undefined);
    assert.match(await tech.ask(download,200),/Exame ficticio de QA/);
    await admin.ask(download,403);
    await new Client().ask(download,401);
    const exams=api+"/exames", examScreen=web+"/exames", examStep=web+"/operacao/exames/"+order;
    const scheduled={worker,order,professional,kind:"Periódico",day:date(2),origin:"Agenda QA",procedure:"Procedimento fictício "+suffix,
        operation:randomUUID()};
    const newExam=examScreen+"/novo?ordem="+order;
    assert.ok((await tech.ask(web+"/trabalhadores/"+worker,200)).includes(examScreen+"?trabalhador="+worker));
    const examForm=await tech.ask(newExam,200);
    assert.ok(examForm.includes('name="Input.Worker" value="'+worker+'"'));
    const {id:exam}=await tech.ask(exams,201,"POST",scheduled);
    const examPath=exams+"/"+exam, examDetails=examScreen+"/"+exam;
    assert.equal((await tech.ask(exams,201,"POST",scheduled)).id,exam);
    await tech.ask(exams,400,"POST",{...scheduled,operation:randomUUID()});
    const examRecord=await tech.ask(examPath,200);
    assert.match(examRecord.code,/^EX\d{3}$/);
    assert.equal(examRecord.record.role,"Funcao QA "+suffix);
    assert.deepEqual(editableFields(examForm),editableFields(await tech.ask(examDetails+"/editar",200)));
    assert.deepEqual((await tech.ask(exams+"?ghe="+group+"&situacao=pendentes",200)).rows.map(item=>item.id),[exam]);
    const workerWithExam=base+"/trabalhadores?pai="+site+"&exames-pendentes=true";
    assert.deepEqual((await tech.ask(workerWithExam,200)).map(row=>row.id),[worker]);
    const calendar=api+"/agenda/calendario?ghe="+group+"&tipo="+encodeURIComponent("Exame ocupacional");
    const oldDay="&de="+date(2)+"&ate="+date(2);
    assert.equal((await tech.ask(calendar+oldDay,200)).find(item=>item.id===exam)?.status,"Agendada");
    assert.match(await tech.ask(examPath+"/convocacao",200),/^%PDF-1\.4/);
    await new Client().ask(examPath+"/convocacao",401);
    await tech.ask(examPath+"/situacao",204,"POST",{version:1,status:"Convocado"});
    await tech.ask(examPath,409,"PUT",{...scheduled,version:1,day:date(3)});
    await tech.ask(examPath,204,"PUT",{...scheduled,version:2,day:date(3)});
    assert.ok(!(await tech.ask(calendar+oldDay,200)).some(item=>item.id===exam));
    const moved=await tech.ask(examPath,200);
    assert.equal(moved.record.status,"Agendado");
    assert.ok(moved.history.some(item=>item.detail?.startsWith("Reagendado")));
    await tech.ask(examPath+"/situacao",400,"POST",{version:3,status:"Faltou",reason:"Ocorrência fictícia"});
    await admin.ask(examPath+"/situacao",403,"POST",{version:3,status:"Realizado",performedOn:date(0)});
    for (let step=0;step<10;step++) {
        const state=await tech.ask(orderPath,200);
        const stage=state.next;
        if (stage.key==="clinica") break;
        const values=["empregadores","ghe"].includes(stage.key) ? {} : Object.fromEntries(stage.fields.filter(field=>!field.calculated)
            .map(field=>[field.key,field.kind==="date"?date(0):"Informacao ficticia"]));
        if (stage.key==="exames") {
            const nextExam={operationId:randomUUID(),version:state.order.version,stage:"exames",values:{}};
            assert.ok((await tech.ask(examStep,200)).includes(examDetails));
            await tech.ask(orderPath+"/eventos",400,"POST",nextExam);
            await tech.ask(examPath+"/situacao",204,"POST",{version:3,status:"Realizado",performedOn:date(0)});
            await tech.ask(orderPath+"/eventos",400,"POST",{...nextExam,values:{tipo:"Outro exame"}});
            const examPage=await tech.ask(examStep,200);
            assert.match(examPage,/name="field_tipo"[^>]*readonly/);
            assert.match(examPage,/name="field_data"[^>]*readonly/);
            await tech.ask(orderPath+"/eventos",200,"POST",nextExam);
            continue;
        }
        await tech.ask(orderPath+"/eventos",200,"POST",{operationId:randomUUID(),version:state.order.version,stage:stage.key,values});
    }
    const before=await tech.ask(orderPath,200);
    assert.equal(before.next.key,"clinica");
    const next={operationId:randomUUID(),version:before.order.version,stage:"clinica",values:{}};
    await tech.ask(orderPath+"/eventos",400,"POST",next);
    await tech.ask(recordPath+"/situacao",204,"POST",{version:4,status:"Em atendimento"});
    await tech.ask(recordPath+"/situacao",204,"POST",{version:5,status:"Finalizado"});
    const completed=await tech.ask(recordPath,200);
    assert.equal(completed.record.status,"Finalizado");
    assert.equal(completed.record.examType,"Periódico");
    assert.equal(completed.record.examDay,date(0));
    assert.ok(completed.record.examEventId);
    assert.equal(completed.origin.scheduledExam.id,exam);
    await tech.ask(recordPath,409,"PUT",{...initial,version:5});
    await tech.ask(recordPath,400,"PUT",{...initial,version:6});
    assert.match(await tech.ask(recordPath+"/pdf",200),/ANOTACAO RESERVADA/);
    await clinician.ask(recordPath+"/pdf",403);
    await tech.ask(orderPath+"/eventos",400,"POST",{...next,values:{registro:"Referencia substituida"}});
    const operation=await tech.ask(clinicalStep,200);
    assert.match(operation,/name="field_registro"[^>]*readonly/);
    assert.ok(operation.includes(completed.code));
    await tech.form(clinicalStep,{operation:next.operationId,version:next.version});
    const after=await tech.ask(orderPath,200);
    assert.equal(after.next.key,"aso");
    const event=after.history.find(item=>item.stage==="clinica");
    assert.deepEqual(JSON.parse(event.values),{registro:"Prontuário "+completed.code,profissional:professionalName});
    assert.ok(!JSON.stringify(after).includes(initial.note));
    assert.equal((await admin.ask(orderPath,200)).sstEncounter,null);
    const view=await tech.ask(details,200);
    assert.ok(view.includes(web+"/operacao/aso/"+order));
    await tech.ask(orderPath+"/eventos",200,"POST",{operationId:randomUUID(),version:after.order.version,stage:"aso",
        values:{resultado:"Em revisão",registro:"Registro ficticio",emissao:date(0)}});
    const asoHistory=await tech.ask(orderPath,200);
    const aso=asoHistory.history.find(item=>item.stage==="aso");
    const preview=orderPath+"/documentos/previa?kind=aso&source="+aso.id;
    const pdf=await tech.ask(preview,200);
    assert.match(pdf,/^%PDF-1\.4/);
    assert.ok(pdf.includes("Profissional") && !pdf.includes(initial.note));
    await admin.ask(preview,403);
    const found=await tech.ask(path+"?trabalhador="+worker+"&situacao=Finalizado&de="+date(0)+"&ate="+date(0),200);
    assert.deepEqual(found.rows.map(row=>row.id),[id]);
    assert.equal(found.counts.Cancelado,1);
    assert.ok(!JSON.stringify(found).includes(initial.note));
    const performed=await tech.ask(exams+"?trabalhador="+worker+"&q="+examRecord.code+"&situacao=Realizado&de="+date(0)+"&ate="+date(0),200);
    assert.deepEqual(performed.rows.map(item=>item.id),[exam]);
    assert.equal((await tech.ask(exams+"?ghe="+group+"&situacao=pendentes",200)).rows.length,0);
    assert.equal((await tech.ask(workerWithExam,200)).length,0);
    assert.ok((await tech.ask(api+"/agenda/obrigacoes?ghe="+group+"&situacao=resolvidas",200)).rows.some(item=>item.id===exam));
    const {id:audio}=await tech.ask(exams,201,"POST",{...scheduled,kind:"Audiometria",order:null,day:date(0),operation:randomUUID()});
    const audioPath=exams+"/"+audio, hearingPath=audioPath+"/audiometria", audioDetails=examScreen+"/"+audio;
    const hearing={version:1,status:"Realizado",performedOn:date(0),note:"MEDICOES RESERVADAS "+suffix,
        readings:[{frequency:1000,right:13.5,left:15},{frequency:500,right:10}]};
    await tech.ask(audioPath+"/situacao",400,"POST",{...hearing,readings:[hearing.readings[0],hearing.readings[0]]});
    await admin.ask(audioPath+"/situacao",403,"POST",hearing);
    await tech.ask(audioPath+"/situacao",204,"POST",hearing);
    await tech.ask(audioPath+"/situacao",409,"POST",hearing);
    await admin.ask(hearingPath,403);
    await new Client().ask(hearingPath,401);
    const audioResult=await tech.ask(hearingPath,200);
    assert.deepEqual(audioResult.readings.map(item=>item.frequency),[500,1000]);
    assert.equal(audioResult.readings[1].right,13.5);
    assert.equal(audioResult.note,hearing.note);
    assert.ok(!(await admin.ask(audioDetails,200)).includes(hearing.note));
    assert.ok((await tech.ask(audioDetails,200)).includes(hearing.note));
    assert.ok(!JSON.stringify(await admin.ask(audioPath,200)).includes(hearing.note));
    const {id:cancel}=await tech.ask(exams,201,"POST",{...scheduled,order:null,day:date(0),operation:randomUUID()});
    await tech.ask(exams+"/"+cancel+"/situacao",204,"POST",{version:1,status:"Faltou",reason:"Ausência fictícia"});
    await tech.ask(exams+"/"+cancel+"/situacao",204,"POST",{version:2,status:"Cancelado",reason:"Cancelamento fictício"});
    assert.ok(!(await tech.ask(api+"/agenda/obrigacoes?ghe="+group+"&situacao=abertas",200)).rows.some(item=>item.id===cancel));
    const {id:standalone}=await tech.ask(path,201,"POST",{...initial,order:null,operation:randomUUID(),title:"Retorno avulso "+suffix});
    assert.equal((await tech.ask(path+"/"+standalone,200)).record.orderId,null);
    const {id:restricted}=await clinician.ask(path,201,"POST",{...initial,order:null,operation:randomUUID(),title:"Atendimento de outro responsável "+suffix});
    await tech.ask(path+"/"+restricted,404);
    assert.ok(!(await tech.ask(path+"?trabalhador="+worker,200)).rows.some(row=>row.id===restricted));
    const audit=await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(audit.includes("Exportar prontu") && !audit.includes(initial.note) && !audit.includes("Motivo privado QA "+suffix));
    assert.ok(audit.includes("Consultar audiometria") && audit.includes("Exportar convocação") && !audit.includes(hearing.note));
    console.log("sst · atendimento, exame vinculado, PDF privado, nota reservada e referência para ASO conferidos");
    return {path:recordPath,screen:details,file:download,exam:examPath,hearing:hearingPath,examScreen:audioDetails,site,role,group,worker};
}

async function checkSstPcmso(admin, clinician, tech, web, api, context, doctor, suffix, date, otherUnits) {
    const path=api+"/pcmso", screen=web+"/pcmso";
    const procedure="Protocolo inicial QA "+suffix;
    const input={site:context.site,role:context.role,doctor,title:"Programa ocupacional fictício "+suffix,startsOn:date(-3),endsOn:date(20),
        legalRepresentative:"Responsável legal de teste",revisionNote:"Primeira revisão de teste",remarks:"Considerações fictícias",
        model:"Detalhado",showWorkerCount:true,protocols:[{kind:"Periódico",procedure,intervalMonths:1}],operation:randomUUID()};
    await tech.ask(screen+"/novo",403);
    await admin.ask(path,400,"POST",{...input,group:context.group});
    await admin.ask(path,400,"POST",{...input,endsOn:date(-4)});
    await admin.ask(path,400,"POST",{...input,protocols:[input.protocols[0],input.protocols[0]]});
    const {id}=await admin.ask(path,201,"POST",input);
    const url=path+"/"+id, view=screen+"/"+id;
    assert.equal((await admin.ask(path,201,"POST",input)).id,id);
    assert.equal((await admin.ask(url,200)).status,"Rascunho");
    await tech.ask(url,404);
    await tech.ask(url+"/previa",403);
    assert.deepEqual(editableFields(await admin.ask(screen+"/novo?pai="+context.site,200)),editableFields(await admin.ask(view+"/editar",200)));
    assert.match(await admin.ask(url+"/previa",200),/Protocolo inicial QA/);
    const publication={version:1,operation:randomUUID()};
    const {id:revision}=await admin.ask(url+"/publicacoes",201,"POST",publication);
    assert.equal((await admin.ask(url+"/publicacoes",201,"POST",publication)).id,revision);
    const pdf=await admin.ask(url+"/publicacoes/"+revision,200);
    assert.match(pdf,/Primeira revis.o de teste/);
    assert.ok(pdf.includes(procedure));
    const read=await tech.ask(url,200);
    assert.equal(read.draft,null);
    assert.equal(read.published.id,revision);
    assert.match(read.code,/^PC\d{3}$/);
    assert.equal((await admin.ask(path+"?pai="+context.site+"&situacao=vence",200)).dueSoon,1);
    const due=api+"/agenda/obrigacoes?pai="+context.site+"&tipo="+encodeURIComponent("Revisão do PCMSO");
    assert.equal((await admin.ask(due,200)).rows.find(row=>row.id===id)?.day,date(20));
    const protocols=path+"/protocolos?pai="+context.site+"&funcao="+context.role+"&q="+encodeURIComponent(procedure);
    assert.deepEqual((await admin.ask(protocols,200)).rows.map(row=>row.protocol.procedure),[procedure]);
    for (const outside of otherUnits) {
        const scope={"X-Tonni-Empresa":outside.companyId,"X-Tonni-Filial":outside.branchId};
        await admin.ask(url,404,"GET",undefined,scope);
        await admin.ask(url+"/publicacoes/"+revision,404,"GET",undefined,scope);
        assert.equal((await admin.ask(protocols,200,"GET",undefined,scope)).rows.length,0);
    }
    const planner=url+"/agendamentos", plan={revision,protocol:1,day:date(0)};
    await tech.ask(planner+"/previa",403,"POST",plan);
    await admin.ask(planner+"/previa",400,"POST",{...plan,day:date(21)});
    assert.ok((await admin.ask(view+"/agendar?revisao="+revision+"&protocolo=1",200)).includes("Planejar exames do PCMSO"));
    const preview=await admin.ask(planner+"/previa",200,"POST",plan);
    assert.deepEqual(preview.workers.map(row=>row.id),[context.worker]);
    const selected={...plan,workers:preview.workers.map(row=>row.id)};
    const batches=await Promise.all([admin.ask(planner,200,"POST",selected),admin.ask(planner,200,"POST",selected)]);
    assert.deepEqual(batches.map(row=>row.created).sort(),[0,1]);
    const [exam]=batches.flatMap(row=>row.exams);
    const examination=api+"/exames/"+exam;
    assert.equal((await admin.ask(examination,200)).program.revision,revision);
    assert.ok((await admin.ask(web+"/exames/"+exam,200)).includes(view));
    await clinician.ask(examination+"/situacao",204,"POST",{version:1,status:"Realizado",performedOn:date(0)});
    assert.equal((await admin.ask(planner+"/previa",200,"POST",{...plan,day:date(1)})).beforeInterval,1);
    const annual=url+"/relatorio-anual", range="?de="+date(0)+"&ate="+date(0);
    const report=await admin.ask(annual+range,200);
    assert.equal(report.workers,1);
    assert.equal(report.results.find(row=>row.kind==="Periódico")?.performed,1);
    await clinician.ask(annual+range,403);
    const exportInput={from:date(0),to:date(0),remarks:"Observação fictícia via exportação"};
    assert.match(await admin.ask(annual+"/exportacao",200,"POST",{...exportInput,format:"pdf"}),/^%PDF-1\.4/);
    const word=await admin.ask(annual+"/exportacao",200,"POST",{...exportInput,format:"word"});
    assert.ok(word.includes(Buffer.from("[Content_Types].xml")));
    const body=wordDocument(word);
    assert.ok(body.includes(exportInput.remarks) && body.includes("Realizados 1") && body.includes("Relatório anual"));
    assert.ok((await admin.ask(view+"/relatorio-anual",200)).includes("Gerar Word"));
    const change={...input,title:"Rascunho privativo "+suffix,version:1,endsOn:date(25),revisionNote:"Segunda revisão de teste"};
    await admin.ask(url,204,"PUT",change);
    await admin.ask(url,409,"PUT",change);
    assert.equal((await tech.ask(path+"?q="+encodeURIComponent(change.title),200)).rows.length,0);
    assert.equal((await tech.ask(url,200)).title,input.title);
    assert.equal((await admin.ask(due,200)).rows.find(row=>row.id===id)?.day,date(20));
    const {id:next}=await admin.ask(url+"/publicacoes",201,"POST",{version:2,operation:randomUUID()});
    assert.notEqual(next,revision);
    assert.equal(await admin.ask(url+"/publicacoes/"+revision,200),pdf);
    assert.equal((await admin.ask(due,200)).rows.find(row=>row.id===id)?.day,date(25));
    await admin.ask(planner,409,"POST",selected);
    await admin.ask(url+"/situacao",204,"POST",{version:2,active:false});
    assert.ok(!(await admin.ask(due,200)).rows.some(row=>row.id===id));
    assert.equal((await admin.ask(annual+range,200)).workers,1);
    await admin.ask(url+"/situacao",204,"POST",{version:3,active:true});
    assert.ok((await admin.ask(due,200)).rows.some(row=>row.id===id));
    const structures=api+"/estrutura";
    const {id:emptyRole}=await admin.ask(structures+"/setores",201,"POST",{parent:context.site,name:"Função sem trabalhadores "+suffix,sector:"QA"});
    const {id:linked}=await admin.ask(path,201,"POST",{...input,role:emptyRole,operation:randomUUID()});
    const roleStatus=structures+"/setores/"+emptyRole+"/situacao";
    await admin.ask(roleStatus,400,"POST",{version:1,active:false});
    await admin.ask(path+"/"+linked+"/situacao",204,"POST",{version:1,active:false});
    await admin.ask(roleStatus,204,"POST",{version:1,active:false});
    console.log("sst · PCMSO, protocolos, PDF preservado, agendamento concorrente, relatório anual e isolamento conferidos");
}

async function checkSstCertificates(tech, clinician, admin, web, api, context, suffix, date, outside) {
    const path=api+"/atestados", screen=web+"/atestados", encounter=context.path.split("/").at(-1);
    const input={worker:context.worker,encounter,kind:"Atestado de afastamento",startsOn:date(-3),endsOn:date(2),issuedOn:date(-4),
        issuer:"Documento de teste",countsAsAbsence:true,classification:"QA-"+suffix,classificationGroup:"Grupo fictício "+suffix,operation:randomUUID()};
    const view=screen+"/novo?atendimento="+encounter;
    await admin.ask(path,403);
    await admin.ask(screen+"/painel",403);
    await admin.ask(view,403);
    await tech.ask(path,400,"POST",{...input,endsOn:date(-4)});
    await tech.ask(path,400,"POST",{...input,classification:""});
    assert.ok((await tech.ask(context.screen,200)).includes(view));
    const form=await tech.ask(view,200);
    assert.ok(form.includes('name="Input.Worker" value="'+context.worker+'"'));
    const {id}=await tech.ask(path,201,"POST",input);
    const record=path+"/"+id, detail=screen+"/"+id;
    assert.equal((await tech.ask(path,201,"POST",input)).id,id);
    const first=await tech.ask(record,200);
    assert.match(first.code,/^AT\d{3}$/);
    assert.equal(first.record.status,"Rascunho");
    assert.equal(first.origin.id,encounter);
    assert.deepEqual(editableFields(form),editableFields(await tech.ask(detail+"/editar",200)));
    await tech.ask(record,409,"PUT",{...input,version:0});
    await tech.ask(record,204,"PUT",{...input,version:1,issuer:"Emissor revisado "+suffix});
    const invalid=new FormData();
    invalid.set("arquivo",new Blob(["arquivo não suportado"],{type:"text/plain"}),"documento.txt");
    await tech.ask(record+"/arquivos?version=2",400,"POST",invalid);
    const upload=new FormData();
    upload.set("arquivo",new Blob(["%PDF-1.4\nAtestado de teste\n%%EOF\n"],{type:"application/pdf"}),"atestado-ficticio.pdf");
    const operation=randomUUID();
    await tech.ask(record+"/arquivos?version=2&operation="+operation,204,"POST",upload);
    await tech.ask(record+"/arquivos?version=2&operation="+operation,204,"POST",upload);
    const current=await tech.ask(record,200);
    assert.equal(current.files.length,1);
    assert.equal(current.files[0].objectKey,undefined);
    assert.ok(current.history.some(event=>event.action==="sst.atestado_anexar" && event.actor));
    const file=record+"/arquivos/"+current.files[0].id;
    await admin.ask(file,403);
    await new Client().ask(file,401);
    await tech.ask(file,403,"GET",undefined,{"X-Tonni-Empresa":outside.companyId,"X-Tonni-Filial":outside.branchId});
    assert.match(await tech.ask(file,200),/Atestado de teste/);
    const unofficial=await tech.ask(record+"/previa",200);
    assert.ok(unofficial.includes("Uso interno") && !unofficial.includes(input.classification));
    await clinician.ask(record+"/previa",403);
    const range="?pai="+context.site+"&ghe="+context.group+"&trabalhador="+context.worker+"&de="+date(-2)+"&ate="+date(2);
    const panel=path+"/painel"+range;
    assert.equal((await tech.ask(panel,200)).certificates,0);
    const simultaneous=await Promise.all([1,2].map(()=>tech.ask(record+"/situacao",[204,409],"POST",{version:3,status:"Registrado"})));
    assert.equal(simultaneous.filter(row=>row==="").length,1);
    await tech.ask(record,400,"PUT",{...input,version:4});
    const {id:overlap}=await tech.ask(path,201,"POST",{...input,encounter:null,startsOn:date(-1),endsOn:date(4),operation:randomUUID()});
    const {id:attendance}=await tech.ask(path,201,"POST",{...input,encounter:null,kind:"Declaração de comparecimento",
        countsAsAbsence:false,operation:randomUUID()});
    for (const entry of [overlap,attendance]) await tech.ask(path+"/"+entry+"/situacao",204,"POST",{version:1,status:"Registrado"});
    const dashboard=await tech.ask(panel,200);
    assert.equal(dashboard.certificates,3);
    assert.equal(dashboard.workers,1);
    assert.equal(dashboard.calendarDays,5);
    assert.equal(dashboard.absentToday,1);
    assert.equal(dashboard.months.reduce((total,row)=>total+row.count,0),5);
    assert.equal(dashboard.sectors.reduce((total,row)=>total+row.count,0),5);
    assert.equal(dashboard.codes.find(row=>row.label===input.classification.toUpperCase())?.count,2);
    assert.equal(dashboard.groups.find(row=>row.label===input.classificationGroup)?.count,2);
    assert.equal(dashboard.ranking[0].id,context.worker);
    const openEnd=await tech.ask(path+"/painel?trabalhador="+context.worker+"&de="+date(-2),200);
    assert.equal(openEnd.to,date(0));
    assert.equal(openEnd.calendarDays,3);
    const {id:unrelated}=await clinician.ask(path,201,"POST",{...input,encounter:null,operation:randomUUID()});
    await tech.ask(path+"/"+unrelated,404);
    assert.ok(!(await tech.ask(path+"?trabalhador="+context.worker,200)).rows.some(row=>row.id===unrelated));
    const html=await tech.ask(screen+"/painel"+range,200);
    assert.ok(html.includes("Painel de absenteísmo") && html.includes("Exportar CSV") && html.includes("Dias de afastamento por setor"));
    const exportPath=path+"/painel/exportar"+range;
    assert.match(await tech.ask(exportPath+"&formato=pdf",200),/^%PDF-1\.4/);
    assert.ok((await tech.ask(exportPath+"&formato=csv",200)).includes('"Dias calendário de afastamento";5'));
    await clinician.ask(panel,403);
    const workerFilter=api+"/estrutura/trabalhadores?afastados-hoje=true&pai="+context.site;
    assert.deepEqual((await tech.ask(workerFilter,200)).map(row=>row.id),[context.worker]);
    await admin.ask(workerFilter,403);
    assert.ok((await tech.ask(web+"/trabalhadores?afastados-hoje=true&pai="+context.site,200)).includes("Afastados hoje"));
    const today=await tech.ask(path+"?hoje=true&trabalhador="+context.worker,200);
    assert.deepEqual(new Set(today.rows.map(row=>row.id)),new Set([id,overlap]));
    await tech.ask(record+"/situacao",400,"POST",{version:4,status:"Cancelado"});
    await tech.ask(record+"/situacao",204,"POST",{version:4,status:"Cancelado",reason:"Motivo reservado "+suffix});
    assert.equal((await tech.ask(panel,200)).calendarDays,4);
    assert.match(await tech.ask(file,200),/Atestado de teste/);
    const audit=await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(audit.includes("Exportar relat") && !audit.includes(input.classification.toUpperCase()) && !audit.includes("Motivo reservado "+suffix));
    console.log("sst · atestados, prontuário de origem, anexo privado, afastados hoje, sobreposição e CSV e PDF conferidos");
    return {file,panel,screen:detail};
}

function wordDocument(archive) {
    return officeEntry(archive,"word/document.xml");
}

function officeEntry(archive, path) {
    const end=archive.lastIndexOf(Buffer.from([0x50,0x4b,0x05,0x06]));
    assert.ok(end>=0,"Diretório do arquivo Office encontrado");
    let offset=archive.readUInt32LE(end+16);
    for (let index=0;index<archive.readUInt16LE(end+10);index++) {
        assert.equal(archive.readUInt32LE(offset),0x02014b50);
        const nameLength=archive.readUInt16LE(offset+28);
        const name=archive.toString("utf8",offset+46,offset+46+nameLength);
        if (name===path) {
            const local=archive.readUInt32LE(offset+42);
            const start=local+30+archive.readUInt16LE(local+26)+archive.readUInt16LE(local+28);
            const content=archive.subarray(start,start+archive.readUInt32LE(offset+20));
            const bytes=archive.readUInt16LE(offset+10)===8 ? inflateRawSync(content) : content;
            return bytes.toString("utf8");
        }
        offset+=46+nameLength+archive.readUInt16LE(offset+30)+archive.readUInt16LE(offset+32);
    }
    assert.fail("Entrada ausente no pacote Office: "+path);
}

async function checkSstAgenda(admin, web, api, site, worker, group, employer, suffix, other) {
    const base = api+"/agenda", screen = web+"/agenda", create = screen+"/nova?trabalhador="+worker;
    const specification = await admin.ask(api+"/openapi.json",200);
    assert.ok(specification.paths["/api/v1/agenda/calendario"]?.get);
    assert.ok(specification.paths["/api/v1/agenda/obrigacoes/situacao"]?.post);
    const form = await admin.ask(create,200);
    const responsible = form.match(/<select[^>]*name="Input.Responsible"[^>]*>([\s\S]+?)<\/select>/i)?.[1].match(/value="([0-9a-f-]{36})"/)?.[1];
    assert.ok(responsible && form.includes('name="Input.Worker" value="'+worker+'"'));
    const input = {site,worker,group,responsible,kind:"Convocação",title:"Convocacao QA "+suffix,day:"2025-04-03",dueOn:"2025-04-08",
        note:"Nota de agenda QA",operation:randomUUID()};
    await admin.ask(base,400,"POST",{...input,kind:"Treinamento"});
    await admin.ask(base,400,"POST",{...input,dueOn:"2025-04-02"});
    const {id} = await admin.ask(base,201,"POST",input);
    assert.equal((await admin.ask(base,201,"POST",input)).id,id);
    const path = base+"/"+id, details = screen+"/"+id;
    await admin.ask(path,404,"GET",undefined,other);
    const first = await admin.ask(path,200);
    assert.equal(first.record.workerId,worker);
    assert.ok(first.history.some(item=>item.action==="sst.agenda_atividade_cadastrar"));
    assert.match(await admin.ask(details,200),/AG\d{3}/);
    assert.deepEqual(editableFields(form),editableFields(await admin.ask(details+"/editar",200)));

    const calendarValues = "?pai="+site+"&ghe="+group+"&empregador="+employer+"&de=2025-04-03&ate=2025-04-03";
    const calendar = await admin.ask(base+"/calendario"+calendarValues,200);
    assert.ok(calendar.some(item=>item.id===id && item.source==="agenda"));
    assert.ok(calendar.some(item=>item.source==="treinamentos"));
    const inspections = await admin.ask(base+"/calendario?pai="+site+"&de=2025-04-03&ate=2025-04-03",200);
    assert.ok(inspections.some(item=>item.source==="inspecoes"));
    for (const mode of ["mes","semana","dia"]) {
        const page = await admin.ask(screen+"?pai="+site+"&modo="+mode+"&data=2025-04-03",200);
        assert.ok(page.includes("Calendário de atividades") && page.includes(input.title));
    }
    const obligations = base+"/obrigacoes?pai="+site;
    const all = await admin.ask(obligations+"&situacao=todas",200);
    assert.ok(["agenda","pgr","treinamentos","epis","acoes"].every(source=>all.rows.some(item=>item.source===source)));
    assert.equal((await admin.ask(obligations,200,"GET",undefined,other)).rows.length,0);
    const program = all.rows.find(item=>item.source==="pgr");
    const ignore = base+"/obrigacoes/situacao";
    const change = {source:"pgr",id:program.id,day:program.day,version:0,ignore:true,reason:"Prazo revisado fora da rotina QA"};
    await admin.ask(ignore,404,"POST",change,other);
    await admin.ask(ignore,204,"POST",change);
    await admin.ask(ignore,409,"POST",change);
    const hidden = await admin.ask(obligations+"&situacao=ignoradas",200);
    assert.equal(hidden.rows[0].id,program.id);
    assert.equal(hidden.rows[0].dismissal.reason,change.reason);
    assert.ok(!(await admin.ask(obligations,200)).rows.some(item=>item.id===program.id));
    const hiddenWeb = await admin.ask(screen+"/obrigacoes?pai="+site+"&situacao=ignoradas",200);
    assert.ok(hiddenWeb.includes(change.reason));
    await admin.ask(ignore,204,"POST",{...change,ignore:false,version:1,reason:"Prazo restabelecido QA"});
    assert.ok((await admin.ask(obligations,200)).rows.some(item=>item.id===program.id));
    const formOrigin = screen+"/obrigacoes?pai="+site+"&situacao=abertas";
    await admin.form(formOrigin+"&handler=Obrigacao",{Source:change.source,Id:change.id,Day:change.day,Version:"2",Ignore:"true",
        Reason:"Pausa pelo formulário QA"},302,formOrigin);
    assert.equal((await admin.ask(obligations+"&situacao=ignoradas",200)).rows[0].dismissal.reason,"Pausa pelo formulário QA");
    await admin.ask(ignore,204,"POST",{...change,ignore:false,version:3,reason:"Prazo reativado após testar formulário QA"});
    const manual = (source, day) => ({source,id,day,version:0,ignore:true,reason:"Reavaliar atividade QA"});
    await admin.ask(ignore,204,"POST",manual("agenda",input.dueOn));
    const moved = {...input,dueOn:"2025-04-10",version:1,title:"Convocacao reagendada QA "+suffix};
    await admin.ask(path,204,"PUT",moved);
    await admin.ask(ignore,404,"POST",manual("agenda",input.dueOn));
    const current = (await admin.ask(obligations+"&situacao=vencidas",200)).rows.find(item=>item.id===id);
    assert.equal(current.day,moved.dueOn);
    assert.equal(current.ignored,false);
    const closed = await Promise.all([1,2].map(()=>admin.ask(path+"/situacao",[204,409],"POST",{version:2,status:"Realizada"})));
    assert.equal(closed.filter(item=>item==="").length,1);
    assert.ok((await admin.ask(obligations+"&situacao=resolvidas",200)).rows.some(item=>item.id===id));
    await admin.ask(path+"/situacao",400,"POST",{version:3,status:"Agendada",reason:""});
    await admin.ask(path+"/situacao",204,"POST",{version:3,status:"Agendada",reason:"Revisão de QA"});
    assert.equal((await admin.ask(path,200)).record.status,"Agendada");
    const future = await admin.ask(base,201,"POST",{...input,operation:randomUUID(),day:"2099-12-01",dueOn:null});
    await admin.ask(base+"/"+future.id+"/situacao",400,"POST",{version:1,status:"Realizada"});
    await admin.ask(base+"/"+future.id+"/situacao",204,"POST",{version:1,status:"Cancelada",reason:"Cancelamento QA"});
    const audit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.ok(audit.includes("Ignorar prazo de obrigação de SST") && audit.includes("Reabrir atividade de SST"));
    console.log("sst · agenda mensal, semanal e diária, obrigações automáticas, prazo ignorado, remarcação, histórico e isolamento conferidos");
}

function workerWorkbook(entries) {
    const local = [], directory = [];
    let position = 0;
    for (const [path, xml] of Object.entries(entries)) {
        const name = Buffer.from(path), data = Buffer.from(xml);
        const checksum = crc32(data);
        const entry = Buffer.alloc(30);
        entry.writeUInt32LE(0x04034b50,0); entry.writeUInt16LE(20,4);
        entry.writeUInt32LE(checksum,14); entry.writeUInt32LE(data.length,18); entry.writeUInt32LE(data.length,22); entry.writeUInt16LE(name.length,26);
        const index = Buffer.alloc(46);
        index.writeUInt32LE(0x02014b50,0); index.writeUInt16LE(20,4); index.writeUInt16LE(20,6);
        index.writeUInt32LE(checksum,16); index.writeUInt32LE(data.length,20); index.writeUInt32LE(data.length,24);
        index.writeUInt16LE(name.length,28); index.writeUInt32LE(position,42);
        local.push(entry,name,data); directory.push(index,name);
        position += entry.length + name.length + data.length;
    }
    const catalog = Buffer.concat(directory);
    const end = Buffer.alloc(22);
    end.writeUInt32LE(0x06054b50,0); end.writeUInt16LE(Object.keys(entries).length,8); end.writeUInt16LE(Object.keys(entries).length,10);
    end.writeUInt32LE(catalog.length,12); end.writeUInt32LE(position,16);
    return Buffer.concat([...local,catalog,end]);
}

async function checkSstImport(admin, web, api, site, roleId, suffix, outsideBranch) {
    const base = api+"/estrutura/trabalhadores/importacoes";
    const workerBase = api+"/estrutura/trabalhadores";
    const portal = web+"/trabalhadores/importar";
    const rolePath = api+"/estrutura/setores/"+roleId;
    const role = (await admin.ask(rolePath,200)).form;
    const oldCode = "TR-ANTIGO-"+suffix.toUpperCase();
    const newCode = "000-"+suffix.toUpperCase();
    const oldName = "Trabalhadora anterior de teste "+suffix;
    const {id:oldId} = await admin.ask(api+"/cadastros",201,"POST",{name:oldName,code:oldCode});
    const template = await admin.ask(portal+"?handler=Modelo",200);
    assert.match(template,/Matrícula;Nome;Setor;Função;Data de admissão;Vínculo/);
    assert.ok((await admin.ask(web+"/empregadores/"+site,200)).includes(portal+"?pai="+site));
    const post = (bytes, name = "teste.csv", establishment = site) => {
        const form = new FormData();
        form.set("estabelecimento",establishment);
        form.set("planilha",new Blob([bytes]),name);
        return form;
    };
    const newLine = `${newCode};"Trabalhadora, QA ${suffix}";${role.sector};${role.name};06/01/2025;Próprio`;
    const legacyLine = `${oldCode};${oldName};${role.sector};${role.name};;Terceiro`;
    const valid = template.trim()+"\n"+newLine+"\n"+legacyLine;
    const invalid = template.trim()+"\n"+newLine+"\n\n"+newLine.replace(newCode,newCode.toLowerCase())+"\n"
        +legacyLine.replace(role.name,"Função de outro estabelecimento")+"\n"+`ERR-${suffix};Pessoa QA;${role.sector};${role.name};31/02/2025;Próprio`;
    const preview = await admin.ask(base+"/previa",200,"POST",post(invalid));
    assert.equal(preview.errors,4);
    assert.equal(preview.token,null);
    assert.deepEqual(preview.rows.map(row=>row.line),[2,4,5,6]);
    assert.match(preview.rows[0].error,/mais de uma vez/);
    assert.match(preview.rows[2].error,/setor e a função/);
    assert.match(preview.rows[3].error,/admissão/);
    await admin.ask(base+"/previa",400,"POST",post(valid),outsideBranch);
    await admin.ask(base+"/previa",400,"POST",post(valid,"teste.xlsx"));
    await admin.ask(base+"/previa",400,"POST",post(valid,"teste.txt"));
    const first = await admin.ask(base+"/previa",200,"POST",post(valid));
    assert.deepEqual([first.inserted,first.linked,first.errors],[1,1,0]);
    assert.equal(first.rows[0].admission,"2025-01-06");
    assert.equal(first.rows[0].code,newCode);
    const confirm = (value, status=201, scope={}) => admin.ask(base+"/confirmar",status,"POST",{previa:value},scope);
    await confirm(first.token,404,outsideBranch);
    await confirm(first.token.slice(0,24)+"INVALID"+first.token.slice(31),400);
    await admin.ask(rolePath,204,"PUT",{...role,notes:"Atualizado durante a prévia QA"});
    await confirm(first.token,409);
    assert.deepEqual(await admin.ask(workerBase+"?q="+newCode,200),[]);
    const second = await admin.ask(base+"/previa",200,"POST",post(valid));
    const [result,repeated] = await Promise.all([confirm(second.token),confirm(second.token)]);
    assert.equal(result.id,repeated.id);
    assert.match(result.code,/^[A-Z]{2}\d{3}$/);
    assert.deepEqual([result.inserted,result.linked,result.unchanged],[1,1,0]);
    assert.equal(result.rows[1].worker,oldId);
    assert.equal((await admin.ask(workerBase+"/"+oldId,200)).form.code,oldCode);
    assert.equal((await admin.ask(base+"/"+result.id,200)).rows[0].worker,result.rows[0].worker);
    await admin.ask(base+"/"+result.id,404,"GET",undefined,outsideBranch);
    const receipt = await admin.ask(web+"/trabalhadores/importacoes/"+result.id,200);
    assert.ok(receipt.includes(result.code) && receipt.includes(result.rows[0].worker));
    const already = await admin.ask(base+"/previa",200,"POST",post(valid));
    assert.deepEqual([already.inserted,already.linked,already.unchanged],[0,0,2]);

    const sheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const relNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const packageNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    const date = Math.round((Date.UTC(2024,5,8)-Date.UTC(1904,0,1))/86400000);
    const excelCode = "000X-"+suffix.toUpperCase();
    const inline = (cell,value) => `<c r="${cell}" t="inlineStr"><is><t>${value}</t></is></c>`;
    const sheet = formula => {
        const names = template.trim().split(";");
        const data = `<row r="1">${names.map((name,i)=>inline("ABCDEF"[i]+"1",name)).join("")}</row><row r="3">`
            +`<c r="A3" t="s"><v>0</v></c>${inline("B3","Trabalhador XLSX QA "+suffix)}${inline("C3",role.sector)}${inline("D3",role.name)}`
            +`<c r="E3">${formula ? "<f>TODAY()</f>" : ""}<v>${date}</v></c>${inline("F3","Terceiro")}</row>`;
        return workerWorkbook({
            "xl/workbook.xml":`<workbook xmlns="${sheetNs}" xmlns:r="${relNs}"><workbookPr date1904="1"/><sheets><sheet name="Trabalhadores" sheetId="1" r:id="rId1"/></sheets></workbook>`,
            "xl/_rels/workbook.xml.rels":`<Relationships xmlns="${packageNs}"><Relationship Id="rId1" Type="${relNs}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>`,
            "xl/sharedStrings.xml":`<sst xmlns="${sheetNs}"><si><t>${excelCode}</t></si></sst>`,
            "xl/worksheets/sheet1.xml":`<worksheet xmlns="${sheetNs}"><sheetData>${data}</sheetData></worksheet>`
        });
    };
    const formula = await admin.ask(base+"/previa",200,"POST",post(sheet(true),"trabalhadores.xlsx"));
    assert.equal(formula.token,null);
    assert.match(formula.rows[0].error,/Substitua fórmulas/);
    const fromExcel = await admin.ask(base+"/previa",200,"POST",post(sheet(false),"trabalhadores.xlsx"));
    assert.equal(fromExcel.rows[0].line,3);
    assert.equal(fromExcel.rows[0].admission,"2024-06-08");
    const done = await confirm(fromExcel.token);
    assert.equal((await admin.ask(workerBase+"/"+done.rows[0].worker,200)).form.code,excelCode);
    assert.equal((await admin.ask(base+"?estabelecimento="+site,200)).length,2);
    console.log("sst · importação CSV e XLSX com prévia, erros por linha, vínculo anterior, confirmação concorrente, recibo e isolamento conferidos");
}

async function checkSstPrevention(admin, web, api, context, order, group, suffix, outsideBranch) {
    const prevention = api+"/prevencao";
    const risks = prevention+"/inventario-riscos";
    const actions = prevention+"/acoes";
    const programs = prevention+"/pgr";
    const outsider = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const outsideCompany = {"X-Tonni-Empresa":outsider.companyId,"X-Tonni-Filial":outsider.branchId};
    const title = "Ruido QA "+suffix;
    const input = {source:group,name:title,category:"Físico",exposure:"Exposicao de teste",probability:2,severity:3,control:"Controle original QA "+suffix,
        operation:randomUUID()};
    const start = web+"/inventario-riscos/novo?origem="+group;
    assert.ok((await admin.ask(web+"/ghe/"+group,200)).includes(start));
    await admin.ask(risks,400,"POST",{...input,source:randomUUID()});
    await admin.ask(risks,400,"POST",{...input,severity:null});
    const {id:riskId} = await admin.ask(risks,201,"POST",input);
    assert.equal((await admin.ask(risks,201,"POST",input)).id,riskId);
    await admin.ask(risks,400,"POST",{...input,operation:randomUUID()});
    const risk = risks+"/"+riskId;
    const assessment = await admin.ask(risk,200);
    assert.equal(assessment.evaluation,"Alto");
    assert.match(assessment.code,/^[A-Z]{2}\d{3}$/);
    assert.equal((await admin.ask(risks+"?ghe="+group+"&q="+suffix+"&filtro=F%C3%ADsico",200))[0].id,riskId);
    const portal = web+"/inventario-riscos/"+riskId;
    const create = await admin.ask(start,200);
    assert.deepEqual(editableFields(create),editableFields(await admin.ask(portal+"/editar",200)));
    assert.ok((await admin.ask(web+"/inventario-riscos?ghe="+group+"&handler=Matriz",200)).includes(title));
    assert.equal((await admin.ask(risks+"/matriz?ghe="+group,200))[0].id,riskId);
    for (const scope of [outsideBranch,outsideCompany]) {
        await admin.ask(risk,404,"GET",undefined,scope);
        assert.deepEqual(await admin.ask(risks+"/matriz?ghe="+group,200,"GET",undefined,scope),[]);
    }
    const orderPath = api+"/ordens/"+order.order.id;
    const stage = web+"/operacao/inventario-riscos/"+order.order.id;
    assert.match(await admin.ask(stage,200),/name="field_risco_origem"/);
    await admin.ask(orderPath+"/eventos",400,"POST",{operationId:randomUUID(),version:order.order.version,stage:"inventario-riscos",
        values:{risco_origem:randomUUID()}});
    await admin.form(stage,{operation:randomUUID(),version:order.order.version,field_risco_origem:riskId});
    const recorded = JSON.parse((await admin.ask(orderPath,200)).history.find(row=>row.stage==="inventario-riscos").values);
    assert.deepEqual([recorded.risco_origem,recorded.risco,recorded.controle],[riskId,assessment.code+" · "+title,input.control]);

    const actionStart = web+"/acoes/novo?origem="+riskId;
    assert.ok((await admin.ask(portal,200)).includes(actionStart));
    const form = await admin.ask(actionStart,200);
    const selected = form.match(/<select[^>]*name="Input.Assignee"[^>]*>([\s\S]+?)<\/select>/i)?.[1].match(/value="([0-9a-f-]{36})"/)?.[1];
    assert.ok(selected,"Responsável da filial no formulário da ação.");
    const action = {source:riskId,name:"Acao QA "+suffix,assignee:selected,deadline:order.due,category:"Alta",state:"Aberto",control:"Medida de teste"};
    const {id:actionId} = await admin.ask(actions,201,"POST",action);
    const actionPath = actions+"/"+actionId;
    const actionWeb = web+"/acoes/"+actionId;
    assert.deepEqual(editableFields(form),editableFields(await admin.ask(actionWeb+"/editar",200)));
    await admin.ask(actionPath,400,"PUT",{...action,state:"Concluído",version:1});
    await admin.ask(actionPath,204,"PUT",{...action,state:"Em andamento",version:1});
    await admin.ask(actionPath,409,"PUT",{...action,version:1});
    await admin.ask(actionPath,204,"PUT",{...action,state:"Concluído",version:2});
    const createEvidence = message => {
        const attachment = new FormData();
        attachment.set("arquivo",new Blob([message],{type:"text/plain"}),"evidencia-qa.txt");
        return attachment;
    };
    const attachOperation = randomUUID();
    const evidencePath = actionPath+"/evidencias";
    const {id:evidence} = await admin.ask(evidencePath+"?operation="+attachOperation,201,"POST",createEvidence("Arquivo QA SST"));
    assert.equal((await admin.ask(evidencePath+"?operation="+attachOperation,201,"POST",createEvidence("Arquivo QA SST"))).id,evidence);
    assert.equal(await admin.ask(evidencePath+"/"+evidence,200),"Arquivo QA SST");
    await admin.ask(evidencePath+"/"+evidence,404,"GET",undefined,outsideBranch);
    assert.ok((await admin.ask(actionWeb,200)).includes("evidencia-qa.txt"));
    const report = actions+"/relatorio?ghe="+group+"&filtro=Conclu%C3%ADdo&q="+suffix;
    assert.ok((await admin.ask(report,200)).includes(action.name));
    assert.ok(!(await admin.ask(actions+"/relatorio?ghe="+group+"&filtro=Aberto&q="+suffix,200)).includes(action.name));
    await admin.ask(risk+"/situacao",400,"POST",{active:false,version:1});

    const program = {source:group,responsible:"Responsavel QA",includeActions:true,deadline:order.due,notes:"Revisao inicial de teste"};
    const {id:programId} = await admin.ask(programs,201,"POST",program);
    const programPath = programs+"/"+programId;
    const previewPath = programPath+"/previa";
    const issued = programPath+"/revisoes";
    const preview = await admin.ask(previewPath,200);
    assert.deepEqual([preview.risks[0].id,preview.actions[0].id],[riskId,actionId]);
    const webPreview = web+"/pgr/"+programId+"?handler=Previa";
    assert.ok((await admin.ask(webPreview,200)).includes(action.name));
    assert.match(await admin.ask(webPreview+"&pdf=true",200),/^%PDF/);
    const release = {operation:randomUUID(),fingerprint:preview.fingerprint};
    const revisions = await Promise.all([release,{...release,operation:randomUUID()}].map(send=>admin.ask(issued,201,"POST",send)));
    const first = revisions[0].id;
    assert.equal(revisions[1].id,first);
    assert.equal((await admin.ask(issued,200)).length,1);
    const firstPdf = await admin.ask(issued+"/"+first,200);
    assert.match(firstPdf,/^%PDF/);
    assert.ok(firstPdf.includes(input.control) && firstPdf.includes(action.name));
    await admin.ask(issued+"/"+first,404,"GET",undefined,outsideCompany);
    await admin.ask(issued+"/"+first,404,"GET",undefined,outsideBranch);
    const revisedControl = "Controle revisado QA "+suffix;
    await admin.ask(risk,204,"PUT",{...input,control:revisedControl,version:1});
    await admin.ask(issued,409,"POST",{...release,operation:randomUUID()});
    const newPreview = await admin.ask(previewPath,200);
    const {id:second} = await admin.ask(issued,201,"POST",{operation:randomUUID(),fingerprint:newPreview.fingerprint});
    assert.notEqual(first,second);
    assert.equal(await admin.ask(issued+"/"+first,200),firstPdf);
    assert.ok((await admin.ask(issued+"/"+second,200)).includes(revisedControl));
    assert.ok((await admin.ask(stage,200)).includes(input.control));
    await admin.ask(actionPath+"/situacao",204,"POST",{active:false,version:3});
    await admin.ask(risk+"/situacao",400,"POST",{active:false,version:2});
    await admin.ask(programPath+"/situacao",204,"POST",{active:false,version:1});
    await admin.ask(risk+"/situacao",204,"POST",{active:false,version:2});
    await admin.ask(programPath+"/situacao",400,"POST",{active:true,version:2});
    await admin.ask(risk+"/situacao",204,"POST",{active:true,version:3});
    await admin.ask(programPath+"/situacao",204,"POST",{active:true,version:2});
    await checkSstActionAssignment(web, api, context, {name:action.name,deadline:order.due});
    console.log("sst · matriz de risco, ordem vinculada, ação com evidência, revisão do PGR, isolamento e PDF histórico conferidos");
}

async function checkSstActionAssignment(web, api, adminContext, input) {
    const tech = new Client();
    const technician = await tech.authenticate("sst","tecnico","Tonni-Demo!2026");
    const branch = technician.current;
    assert.ok(adminContext.units.some(unit=>unit.companyId===branch.companyId && unit.branchId===branch.branchId));
    const admin = new Client();
    await admin.authenticate("sst");
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const [{localId}] = await admin.ask(api+"/clientes",200);
    const {id:site} = await admin.ask(api+"/estrutura/empregadores",201,"POST",{parent:localId,name:input.name,responsible:"Equipe QA"});
    const {id:role} = await admin.ask(api+"/estrutura/setores",201,"POST",{parent:site,name:"Função QA",sector:"Operação"});
    const {id:group} = await admin.ask(api+"/estrutura/ghe",201,"POST",{parent:site,name:"Grupo QA",environment:"Área de teste",roles:[role],workers:[]});
    const path = api+"/prevencao";
    const {id:risk} = await admin.ask(path+"/inventario-riscos",201,"POST",{source:group,name:input.name,category:"Acidente",control:"Controle QA"});
    const actionForm = web+"/acoes/novo?origem="+risk;
    const owners = html => [...(html.match(/<select[^>]*name="Input.Assignee"[^>]*>([\s\S]+?)<\/select>/i)?.[1] ?? "")
        .matchAll(/<option value="([0-9a-f-]{36})"/g)].map(match=>match[1]);
    const [owner] = owners(await tech.ask(actionForm,200));
    const different = owners(await admin.ask(actionForm,200)).find(id=>id!==owner);
    assert.ok(owner && different,"O administrador pode selecionar outro responsável da mesma filial.");
    const action = {...input,source:risk,assignee:different};
    const {id:otherAction} = await admin.ask(path+"/acoes",201,"POST",action);
    await tech.ask(path+"/acoes/"+otherAction,404);
    await tech.ask(path+"/acoes/"+otherAction,404,"PUT",{...action,state:"Em andamento",version:1});
    await tech.ask(path+"/acoes",400,"POST",action);
    const {id:ownAction} = await tech.ask(path+"/acoes",201,"POST",{...action,assignee:owner});
    await tech.ask(path+"/acoes/"+ownAction,204,"PUT",{...action,assignee:owner,state:"Em andamento",version:1});
    assert.deepEqual((await tech.ask(path+"/acoes?ghe="+group,200)).map(row=>row.id),[ownAction]);
    const agenda = api+"/agenda";
    const schedule = {site,group,responsible:different,kind:"Revisão documental",title:"Agenda por responsável QA",day:"2025-05-03"};
    const {id:otherActivity} = await admin.ask(agenda,201,"POST",schedule);
    await tech.ask(agenda+"/"+otherActivity,404);
    await tech.ask(agenda,400,"POST",schedule);
    const {id:ownActivity} = await tech.ask(agenda,201,"POST",{...schedule,responsible:owner});
    assert.deepEqual((await tech.ask(agenda+"?pai="+site+"&minha=true&tipo="+encodeURIComponent(schedule.kind),200)).rows.map(row=>row.id),[ownActivity]);
    const dismiss = {source:"agenda",id:otherActivity,day:schedule.day,version:0,ignore:true,reason:"Teste de atribuição"};
    await tech.ask(agenda+"/obrigacoes/situacao",404,"POST",dismiss);
    await tech.ask(agenda+"/obrigacoes/situacao",204,"POST",{...dismiss,id:ownActivity});
    await tech.ask(path+"/pgr",403,"POST",{source:group,responsible:"Equipe QA"});
    const inspectionInput = {establishment:site,group,kind:"Visual",location:"Vistoria da placa QA",responsible:different,
        day:"2025-05-03",deviation:"Placa fictícia danificada",complete:true,operation:randomUUID()};
    const {id:inspection} = await admin.ask(api+"/inspecoes",201,"POST",inspectionInput);
    const inspectionPath = api+"/inspecoes/"+inspection;
    await tech.ask(inspectionPath,404);
    await admin.ask(path+"/acoes",201,"POST",{...action,source:inspection,assignee:owner});
    assert.equal((await tech.ask(inspectionPath,200)).record.id,inspection);
    await tech.ask(inspectionPath,404,"PUT",{...inspectionInput,version:1,complete:false});
    const {id:worker} = await admin.ask(api+"/estrutura/trabalhadores",201,"POST",{parent:site,role,name:"Trabalhador fictício S-2210",
        code:"TR-"+randomUUID().slice(0,8),employment:"Próprio"});
    const occurrence = {establishment:site,worker,investigator:different,occurred:"2025-04-03T15:00:00Z",description:"Registro de teste"};
    const {id:accident} = await admin.ask(api+"/acidentes",201,"POST",occurrence);
    const accidentApi = api+"/acidentes/"+accident;
    await tech.ask(accidentApi,404);
    await admin.ask(accidentApi,204,"PUT",{...occurrence,version:1,status:"Em investigação"});
    await admin.ask(accidentApi,204,"PUT",{...occurrence,version:2,status:"Concluído",findings:"Correção fictícia"});
    const clinician = new Client();
    await clinician.authenticate("sst","clinico","Tonni-Demo!2026");
    const {id:project} = await admin.ask(api+"/contratos",201,"POST",{employer:localId,site,
        name:"Contrato com mensalidade reservada",responsible:"Equipe fictícia",monthlyFee:192.50});
    const projectUri = api+"/contratos/"+project;
    const publicView = await tech.ask(projectUri,200);
    assert.equal(publicView.record.monthlyFee,null);
    assert.equal((await tech.ask(api+"/contratos",200)).totals.activeMonthlyValue,null);
    assert.ok(!(await tech.ask(web+"/contratos/"+project,200)).includes("Mensalidade"));
    await tech.ask(web+"/contratos/"+project+"/editar",403);
    await tech.ask(web+"/profissionais/novo",200);
    const specialist = {name:"Instrutor cadastrado pelo técnico",category:"Técnico",scope:"Treinamento de teste",employer:localId};
    const {id:specialistId} = await tech.ask(api+"/profissionais",201,"POST",specialist);
    const specialistPath = api+"/profissionais/"+specialistId;
    await tech.ask(specialistPath,204,"PUT",{...specialist,version:1});
    await tech.ask(specialistPath+"/situacao",403,"POST",{version:2,active:false});
    await tech.ask(projectUri+"/situacao",403,"POST",{version:1,status:"Ativo"});
    await clinician.ask(projectUri+"/arquivos/"+randomUUID(),403);
    assert.equal((await clinician.ask(accidentApi,200)).record.id,accident);
    await clinician.ask(accidentApi+"/relatorio",403);
    await clinician.form(web+"/acidentes/"+accident+"?handler=Rascunho",{},302,web+"/acidentes/"+accident);
    const draft = await clinician.ask(accidentApi+"/rascunho-s2210",200);
    assert.equal(draft.name,"Trabalhador fictício S-2210");
    assert.equal((await clinician.ask(accidentApi+"/rascunho-s2210",200,"POST")).id,draft.id);
    assert.match(await clinician.ask(web+"/acidentes/"+accident,200),/Preparado para revisão interna/);
    await admin.ask(accidentApi+"/rascunho-s2210",403);
    await tech.ask(accidentApi+"/rascunho-s2210",403);
    await clinician.ask(api+"/acidentes/painel",403);
    await clinician.ask(web+"/acidentes/painel",403);
    await clinician.ask(web+"/acidentes/painel?pai=invalido",403);
    await clinician.ask(api+"/inspecoes/painel",403);
    await clinician.ask(web+"/inspecoes/painel?de=invalido",403);
    await clinician.ask(web+"/epis/estoque/novo",403);
    await clinician.ask(api+"/epis/estoque",403,"POST",{name:"Lote sem permissão",approval:"123",batch:"TP-1"});
    await clinician.ask(web+"/epis/fichas",403);
    await clinician.ask(api+"/epis/painel",403);
    await clinician.ask(web+"/treinamentos/catalogo/grupos/novo",403);
    await clinician.ask(web+"/treinamentos/painel",403);
    await clinician.ask(api+"/treinamentos/painel",403);
}

async function checkClimateEquipmentDrafts(admin, web, api, context, place, room, modelId, suffix) {
    const assets = api + "/ativos";
    const equipmentPath = web + "/equipamentos";
    const url = path => new URL(path, origin);
    const decode = value => value.replace(/&#x([a-f0-9]+);/gi, (_, hex) => String.fromCodePoint(Number.parseInt(hex, 16)))
        .replaceAll("&amp;", "&");
    const handler = (html, name) => {
        const candidate = [...html.matchAll(/formaction="([^"]+)"/g)].map(match => decode(match[1]))
            .find(path => url(path).searchParams.get("handler") === name);
        assert.ok(candidate, "Atalho de cadastro " + name);
        return candidate;
    };
    const cancel = html => decode(html.match(/href="([^"]+)">Cancelar<\/a>/)?.[1] ?? "");
    const selected = (html, name, value) => {
        const select = html.split('name="' + name + '"')[1]?.split("</select>")[0] ?? "";
        assert.ok(new RegExp('value="' + value + '"[^>]*\\bselected\\b').test(select), "Seleção em " + name);
    };
    const created = path => {
        const id = url(path).searchParams.get("cadastrado");
        assert.match(id ?? "", /^[a-f0-9-]{36}$/i);
        return id;
    };
    const draftToken = path => url(path).searchParams.get("rascunhoEquipamento");
    const begin = async (path, name, data) => admin.form(handler(await admin.ask(path, 200), name),
        { ...data, rascunhoEquipamento: draftToken(path) ?? "" }, 302, path);
    const beginAt = web + "/equipamentos/novo?" + new URLSearchParams({
        pai: room.id, origemAmbiente: "true", q: "rascunho " + suffix, p: "2", situacao: "Ativos", tamanho: "25"
    });
    const fields = { "Input.ParentId": room.id, "Input.ModelId": modelId, "Input.Version": "0",
        "Input.Code": "EN-" + suffix, "Input.Serial": "ENC-" + suffix, "Input.InstalledOn": "2025-11-30",
        "Input.Notes": "Equipamento encadeado " + suffix, "Equipment.Position": "Parede leste " + suffix,
        "Equipment.RatedCapacity": "18", "Equipment.RatedUnit": "TR" };
    const roomForm = await begin(beginAt, "NovoAmbiente", fields);
    assert.equal(url(roomForm).pathname, web + "/ambientes/novo");
    const roomHtml = await admin.ask(roomForm, 200);
    selected(roomHtml, "Input.ParentId", place.id);
    const cancelled = await admin.ask(cancel(roomHtml), 200);
    selected(cancelled, "Input.ParentId", room.id);
    assert.ok(cancelled.includes(fields["Equipment.Position"]));
    const roomName = "Ambiente encadeado " + suffix;
    const roomFields = { "Input.ParentId": place.id, "Input.Name": roomName, "Input.Kind": "Escritório", "Room.Type": "Ambiente climatizado" };
    const rejected = await admin.form(roomForm, { ...roomFields, "Room.Type": "" }, 400);
    assert.ok(rejected.includes(roomName) && rejected.includes("Selecione o tipo do ambiente"));
    const withRoom = await admin.form(roomForm, roomFields);
    const roomId = created(withRoom);
    assert.equal(url(withRoom).pathname, url(beginAt).pathname);
    assert.equal(url(withRoom).searchParams.get("q"), "rascunho " + suffix);
    assert.equal(url(withRoom).searchParams.get("p"), "2");
    assert.equal(url(withRoom).searchParams.get("origemAmbiente"), "true");
    selected(await admin.ask(withRoom, 200), "Input.ParentId", roomId);

    const other = context.units.find(unit => unit.companyId === context.current.companyId && unit.branchId !== context.current.branchId);
    assert.ok(other, "Filial fictícia para conferir o isolamento");
    const outsider = new Client();
    await outsider.authenticate("climatizacao");
    await outsider.form(web + "/contexto?handler=Selecionar", { empresa: other.companyId, filial: other.branchId }, 302, web + "/contexto");
    await outsider.ask(roomForm, 400);
    await outsider.ask(withRoom, 400);
    await outsider.form(web + "/contexto?handler=Sair", {}, 302, web + "/contexto");
    await admin.ask(web + "/modelos-equipamentos/novo?rascunhoEquipamento=" + draftToken(roomForm), 404);

    fields["Input.ParentId"] = roomId;
    const modelForm = await begin(withRoom, "NovoModelo", fields);
    const modelFields = { "Input.Name": "Modelo encadeado " + suffix, "Input.Capacity": "18000", "Input.Notes": "Detalhes técnicos " + suffix };
    const makerForm = await begin(modelForm, "NovoFabricante", modelFields);
    const restoredModel = cancel(await admin.ask(makerForm, 200));
    assert.ok(decode(await admin.ask(restoredModel, 200)).includes(modelFields["Input.Notes"]), "Dados preservados ao cancelar o fabricante");
    const withMaker = await admin.form(makerForm, { "Input.Name": "Fabricante encadeado " + suffix, ReferenceActive: "true" });
    modelFields["Input.ManufacturerId"] = created(withMaker);
    selected(await admin.ask(withMaker, 200), "Input.ManufacturerId", modelFields["Input.ManufacturerId"]);
    const typeForm = await begin(withMaker, "NovoTipo", modelFields);
    const withType = await admin.form(typeForm, { "Input.Name": "Tipo encadeado " + suffix, ReferenceActive: "true" });
    modelFields["Input.EquipmentTypeId"] = created(withType);
    selected(await admin.ask(withType, 200), "Input.EquipmentTypeId", modelFields["Input.EquipmentTypeId"]);
    assert.equal(draftToken(withType), draftToken(modelForm));
    const withModel = await admin.form(withType, modelFields);
    const branchModel = created(withModel);
    const equipmentHtml = await admin.ask(withModel, 200);
    selected(equipmentHtml, "Input.ParentId", roomId);
    selected(equipmentHtml, "Input.ModelId", branchModel);
    assert.ok(equipmentHtml.includes(fields["Input.Notes"]) && equipmentHtml.includes(fields["Equipment.Position"]));

    fields["Input.ModelId"] = branchModel;
    const detail = await admin.form(withModel, fields);
    const equipmentId = url(detail).pathname.split("/").at(-1);
    const read = () => admin.ask(assets + "/equipamentos/" + equipmentId, 200);
    const saved = await read();
    assert.equal(saved.form.modelId, branchModel);
    assert.equal(saved.form.parentId, roomId);
    assert.equal(saved.form.equipment.position, fields["Equipment.Position"]);
    assert.equal(saved.form.installedOn, fields["Input.InstalledOn"]);
    assert.equal(saved.form.equipment.ratedUnit, "TR");

    const edit = equipmentPath + "/" + equipmentId + "/editar";
    const pendingEdit = { ...fields, "Input.Version": saved.form.version, "Input.Notes": "Equipamento revisado " + suffix };
    const editChild = await begin(edit, "NovoAmbiente", pendingEdit);
    selected(await admin.ask(editChild, 200), "Input.ParentId", place.id);
    const editReturn = cancel(await admin.ask(editChild, 200));
    assert.equal(url(editReturn).pathname, edit);
    assert.ok((await admin.ask(editReturn, 200)).includes(pendingEdit["Input.Notes"]));
    await admin.form(editReturn, pendingEdit);
    const edited = await read();
    assert.equal(edited.form.notes, pendingEdit["Input.Notes"]);
    assert.equal(edited.form.code, saved.form.code);
    assert.equal(edited.form.version, saved.form.version + 1);
    const staleName = "Ambiente obsoleto " + suffix;
    await admin.form(editChild, { ...roomFields, "Input.Name": staleName }, 409, web + "/ambientes/novo");
    assert.equal((await admin.ask(assets + "/ambientes?q=" + encodeURIComponent(staleName), 200)).length, 0);

    const code = "LEG-" + suffix.toUpperCase();
    const legacyCatalog = await admin.ask(api + "/cadastros", 201, "POST", { code, name: "Vínculo encadeado " + suffix, detail: "Ficha fictícia" });
    const legacy = await admin.ask(api + "/cadastros/" + legacyCatalog.id, 200);
    const linking = equipmentPath + "/" + legacy.id + "/vincular?pai=" + roomId;
    const legacyFields = { ...fields, "Input.Code": code, "Input.Serial": "SERIE-" + code, "Input.Version": legacy.version };
    const legacyModel = await begin(linking, "NovoModelo", legacyFields);
    const legacyReturn = await admin.form(legacyModel, { ...modelFields, "Input.Name": "Modelo do vínculo " + suffix });
    const legacyModelId = created(legacyReturn);
    assert.equal(url(legacyReturn).pathname, url(linking).pathname);
    selected(await admin.ask(legacyReturn, 200), "Input.ModelId", legacyModelId);
    await admin.form(legacyReturn, { ...legacyFields, "Input.ModelId": legacyModelId });
    const linked = await admin.ask(assets + "/equipamentos/" + legacy.id, 200);
    assert.equal(linked.form.code, code);
    assert.equal(linked.form.modelId, legacyModelId);
}

async function checkClimateAssets(admin, web, api, context, operation, suffix, oldCatalog) {
    const assets = api + "/ativos";
    const suffixText = suffix.toUpperCase();
    const other = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId
        && /^Filial (Contagem|Nova Lima)$/.test(unit.branch));
    const otherScope = {"X-Tonni-Empresa":other.companyId,"X-Tonni-Filial":other.branchId};
    const [otherClient] = await admin.ask(api+"/clientes",200,"GET",undefined,otherScope);
    const local = {parentId:operation.clientUnit,name:"Local QA "+suffix,address:"Rua de teste, 18",contact:"Pessoa de teste",notes:"Acesso pelo portão de serviço"};
    await admin.ask(assets+"/locais",400,"POST",{...local,parentId:otherClient.localId});
    const makePlace = web+"/locais/novo?pai="+local.parentId;
    const localFields = {"Input.ParentId":local.parentId,"Input.Name":local.name,"Input.Address":local.address,
        "Input.Contact":local.contact,"Input.Notes":local.notes,pai:local.parentId};
    assert.ok((await admin.ask(web+"/clientes?id="+local.parentId,200)).includes("Cadastrar local atendido"));
    await admin.form(makePlace,localFields);
    const [place] = await admin.ask(assets+"/locais?q="+suffix,200);
    assert.equal(place.form.parentId,local.parentId);
    const onPlace = web+"/locais/"+place.id;
    assert.deepEqual(editableFields(await admin.ask(makePlace,200)),editableFields(await admin.ask(onPlace+"/editar",200)));
    await admin.ask(assets+"/locais/"+place.id,404,"GET",undefined,otherScope);
    await admin.ask(assets+"/locais/"+place.id,409,"PUT",local);
    const client = await admin.ask(api+"/clientes/"+local.parentId,200);
    await admin.ask(api+"/clientes/"+local.parentId+"?version="+client.version,400,"DELETE");
    const [linkedPlace] = await admin.ask(assets+"/locais?pai="+local.parentId+"&q="+suffix,200);
    assert.equal(linkedPlace.id,place.id);
    const roomInput = {parentId:place.id,name:"Sala QA "+suffix,kind:"Clínica",area:42.25,occupants:9,notes:"Rotina de filtragem QA "+suffix};
    const newRoom = web+"/ambientes/novo?pai="+place.id;
    assert.ok((await admin.ask(onPlace,200)).includes(newRoom));
    await admin.form(newRoom,{"Input.ParentId":place.id,"Input.Name":roomInput.name,"Input.Kind":roomInput.kind,
        "Room.Type":"Ambiente climatizado",AreaText:"42.25","Input.Occupants":9,"Input.Notes":roomInput.notes,pai:place.id});
    const [room] = await admin.ask(assets+"/ambientes?pai="+place.id,200);
    assert.equal(room.form.area,42.25);
    await admin.ask(assets+"/locais/"+place.id+"/situacao",400,"POST",{active:false,version:place.form.version});
    const {id:racePlace} = await admin.ask(assets+"/locais",201,"POST",{...local,name:"Concorrencia QA "+suffix});
    const [createdRoom, archivePlace] = await Promise.all([
        admin.ask(assets+"/ambientes",[201,400],"POST",{...roomInput,parentId:racePlace}),
        admin.ask(assets+"/locais/"+racePlace+"/situacao",[204,400],"POST",{active:false,version:1})
    ]);
    assert.equal(Boolean(createdRoom.id),archivePlace.status===400,"Criação de ambiente e arquivamento do local devem ser consistentes.");
    const scopedPlace = await admin.ask(assets+"/locais/"+racePlace,200);
    const scopedRooms = await admin.ask(assets+"/ambientes?pai="+racePlace,200);
    assert.equal(scopedPlace.active,scopedRooms.length===1,"Um local arquivado não pode ficar com ambiente ativo.");

    const model = {name:"Modelo QA "+suffix,manufacturer:"Fabricante de teste",kind:"Split",capacity:18000,refrigerant:"R-32",notes:"Modelo inverter"};
    const {id:modelId} = await admin.ask(assets+"/modelos-equipamentos",201,"POST",model);
    await checkClimateEquipmentDrafts(admin, web, api, context, place, room, modelId, suffix);
    const input = {parentId:room.id,modelId,code:"CL-"+suffixText,serial:"SERIE-"+suffixText,notes:"Equipamento fictício",installedOn:"2025-11-30"};
    const newEquipment = web+"/equipamentos/novo?pai="+room.id;
    assert.ok((await admin.ask(web+"/ambientes/"+room.id,200)).includes(newEquipment));
    const {id:equipmentId} = await admin.ask(assets+"/equipamentos",201,"POST",input);
    const equipmentApi = assets+"/equipamentos/"+equipmentId;
    const equipmentPage = web+"/equipamentos/"+equipmentId;
    const equipment = await admin.ask(equipmentApi,200);
    assert.equal(equipment.form.capacity,18000);
    assert.equal(equipment.form.refrigerant,"R-32");
    assert.equal(equipment.form.installedOn,"2025-11-30");
    assert.equal((await admin.ask(api+"/cadastros/"+equipmentId,200)).id,equipmentId);
    assert.ok((await admin.ask(assets+"/equipamentos?q="+input.serial,200)).some(row=>row.id===equipmentId));
    assert.deepEqual(editableFields(await admin.ask(newEquipment,200)),editableFields(await admin.ask(equipmentPage+"/editar",200)));
    await admin.ask(assets+"/equipamentos",409,"POST",{...input,code:"CL-DUP-"+suffixText});
    await admin.ask(equipmentApi,404,"GET",undefined,otherScope);
    await admin.ask(assets+"/modelos-equipamentos/"+modelId+"/situacao",400,"POST",{active:false,version:1});
    await admin.ask(assets+"/ambientes/"+room.id+"/situacao",400,"POST",{active:false,version:room.form.version});

    const legacyPath = web+"/equipamentos/"+oldCatalog.id+"/vincular";
    assert.ok((await admin.ask(web+"/cadastros?id="+oldCatalog.id,200)).includes(legacyPath));
    const currentLegacy = await admin.ask(api+"/cadastros/"+oldCatalog.id,200);
    await admin.form(legacyPath,{"Input.ParentId":room.id,"Input.ModelId":modelId,"Input.Code":oldCatalog.code,
        "Input.Serial":"ANTIGA-"+suffixText,"Input.Version":currentLegacy.version});
    const oldEquipment = assets+"/equipamentos/"+oldCatalog.id;
    const legacy = await admin.ask(oldEquipment,200);
    assert.equal(legacy.form.code,oldCatalog.code);
    const labels = web+"/equipamentos/etiquetas";
    const single = labels+"?equipamento="+equipmentId;
    const batch = single+"&equipamento="+oldCatalog.id;
    assert.ok((await admin.ask(equipmentPage,200)).includes(single));
    const sheet = await admin.ask(batch,200);
    assert.equal((sheet.match(/alt="QR do equipamento /g) ?? []).length,2);
    assert.ok(sheet.includes("Imprimir etiquetas") && sheet.includes(input.code) && sheet.includes(oldCatalog.code));
    assert.equal(((await admin.ask(single+"&equipamento="+equipmentId,200)).match(/alt="QR do equipamento /g) ?? []).length,1);
    await admin.ask(labels+"?equipamento=invalido",400);
    await admin.ask(single+"&equipamento="+randomUUID(),404);
    await admin.ask(labels+"?"+new URLSearchParams(Array.from({length:26},()=>["equipamento",randomUUID()])),400);
    await new Client().ask(single,302);
    await new Client().ask(equipmentPage,302);
    await admin.form(labels+"?handler=Codigo",{Code:input.code.toLowerCase()},302,labels);
    const wrongUnit = new Client();
    await wrongUnit.authenticate(web.slice(1));
    await wrongUnit.form(web+"/contexto?handler=Selecionar",{empresa:other.companyId,filial:other.branchId},302,web+"/contexto");
    await wrongUnit.ask(single,404);
    await wrongUnit.ask(equipmentPage,404);
    await wrongUnit.form(labels+"?handler=Codigo",{Code:input.code},404,labels);
    const scan = api+"/equipamentos/escanear";
    const scanHeaders = {"Content-Type":"application/octet-stream","X-Tonni-Largura":"32","X-Tonni-Altura":"32"};
    const blank = new Uint8Array(32*32).fill(255);
    assert.match((await admin.ask(scan,400,"POST",blank,scanHeaders)).title,/Nenhum QR legível/);
    await admin.ask(scan,400,"POST",blank.slice(0,-1),scanHeaders);
    await admin.ask(scan,400,"POST",blank,{...scanHeaders,"X-Tonni-CSRF":"token-invalido"});
    await new Client().ask(scan,401,"POST",blank,scanHeaders);
    const audit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.match(audit,/Gerar etiqueta QR de equipamento/);
    assert.match(audit,/Localizar equipamento pela etiqueta QR/);
    await admin.ask(oldEquipment+"/situacao",204,"POST",{active:false,version:legacy.form.version});
    assert.equal((await admin.ask(oldEquipment,200)).active,false);
    await admin.ask(batch,404);
    await admin.ask(web+"/equipamentos/"+oldCatalog.id,200);
    await admin.ask(oldEquipment+"/situacao",204,"POST",{active:true,version:legacy.form.version+1});
    assert.equal((await admin.ask(oldEquipment,200)).active,true);
    console.log("climatizacao · etiquetas individuais e em lote, código, auditoria, arquivo e isolamento conferidos");

    const orderForm = web+"/ordens/novo?equipamento="+equipmentId;
    assert.ok((await admin.ask(equipmentPage,200)).includes(orderForm));
    assert.ok((await admin.ask(orderForm,200)).includes(local.name));
    const orderTitle = "Manutencao CL QA "+suffix;
    await admin.form(orderForm,{equipamento:equipmentId,title:orderTitle,due:operation.due});
    const [{id:orderId}] = await admin.ask(api+"/ordens?q="+encodeURIComponent(orderTitle),200);
    const order = api+"/ordens/"+orderId;
    const initial = await admin.ask(order,200);
    assert.deepEqual([initial.climateEquipment.place,initial.climateEquipment.room,initial.climateEquipment.serial],
        [local.name,roomInput.name,input.serial]);
    assert.ok((await admin.ask(equipmentPage,200)).includes(orderTitle));
    await admin.ask(equipmentApi+"/situacao",400,"POST",{active:false,version:equipment.form.version});
    await admin.ask(equipmentApi,400,"PUT",{...input,serial:"TROCA-"+suffixText,version:equipment.form.version});
    await admin.ask(order+"/eventos",400,"POST",{operationId:randomUUID(),version:initial.order.version,stage:"locais",values:{local:"Outro local"}});
    const placeStage = web+"/operacao/locais/"+orderId;
    assert.match(await admin.ask(placeStage,200), /name="field_local"[^>]*readonly/);
    await admin.form(placeStage,{version:initial.order.version,operation:randomUUID(),field_local:local.name,field_ambiente:roomInput.name});
    const stages = [
        ["equipamentos",{}],["contratos",{contrato:"Contrato QA",frequencia:"30"}],
        ["pmoc",{responsavel:"Profissional de teste",atividade:"Limpeza e revisao",revisao:operation.due}]
    ];
    for (const [stage, values] of stages) {
        const current = await admin.ask(order,200);
        assert.equal(current.next.key,stage);
        await admin.ask(order+"/eventos",200,"POST",{operationId:randomUUID(),version:current.order.version,stage,values});
    }
    const current = await admin.ask(order,200);
    const source = current.history.find(row=>row.stage==="pmoc").id;
    const preview = order+`/documentos/previa?kind=plano-pmoc&source=${source}`;
    const bytes = await admin.ask(preview,200);
    assert.ok([local.name,roomInput.name,input.serial,"18000 BTU/h","R-32",roomInput.notes].every(value=>bytes.includes(value)));
    await admin.ask(assets+"/locais/"+place.id,204,"PUT",{...local,name:local.name+" alterado",version:place.form.version});
    assert.equal((await admin.ask(order,200)).climateEquipment.place,local.name);
    const preserved = await admin.ask(preview,200);
    assert.ok(preserved.includes(local.name) && !preserved.includes(local.name+" alterado"));
    assert.ok((await admin.ask(web+"/auditoria?formato=csv",200)).includes("Climatização"));
    console.log("climatizacao · cliente, local, ambiente, modelo, equipamento, catálogo anterior, ordem e prévia de PMOC conferidos");
    return {equipmentId, officeEquipment:oldCatalog.id, otherClient:otherClient.localId, otherScope};
}

async function checkClimatePlans(admin, web, api, operation, stamp, assets) {
    const { equipmentId, officeEquipment, otherClient, otherScope } = assets;
    const name = "Contrato de manutenção QA " + stamp;
    const year = new Date().getUTCFullYear() + 1;
    const jan = `${year}-01-31`, feb = `${year}-02-${new Date(Date.UTC(year,2,0)).getUTCDate()}`;
    const contract = {operation:randomUUID(),client:operation.clientUnit,name,scope:"Revisão e filtragem previstas",
        startsOn:`${year}-01-01`,endsOn:`${year}-03-31`,months:1,monthlyValue:1125.50,equipment:[equipmentId]};
    const contractPath = api+"/contratos";
    const contractForm = web+"/contratos/novo";
    await admin.ask(contractPath,400,"POST",{...contract,client:otherClient});
    const form = {"Input.Operation":contract.operation,"Input.Client":contract.client,"Input.Name":name,"Input.Instructions":contract.scope,
        "Input.StartsOn":contract.startsOn,"Input.EndsOn":contract.endsOn,"Input.Months":1,"Input.MonthlyValue":"1125,50","Input.Equipment":equipmentId};
    await admin.form(contractForm,form);
    const id = contract.operation;
    const detail = web+"/contratos/"+id;
    const contractApi = contractPath+"/"+id;
    const saved = await admin.ask(contractApi,200);
    assert.equal(saved.contract.monthlyValue,1125.50);
    assert.deepEqual(saved.equipment.map(row=>row.id),[equipmentId]);
    assert.deepEqual(editableFields(await admin.ask(contractForm,200)),editableFields(await admin.ask(detail+"/editar",200)));
    assert.equal((await admin.ask(contractPath,201,"POST",contract)).id,id);
    await admin.ask(contractApi,404,"GET",undefined,otherScope);
    await admin.ask(contractApi,409,"PUT",{...contract,version:0});

    const tech = new Client();
    const technician = await tech.authenticate("climatizacao","tecnico","Tonni-Demo!2026");
    await tech.ask(detail,403);
    const routinePath = api+"/rotinas";
    const newRoutineLink = web+"/rotinas/novo?contrato="+id;
    assert.ok((await admin.ask(detail,200)).includes(newRoutineLink));
    const newRoutine = await admin.ask(newRoutineLink,200);
    const people = html => html.match(/<select[^>]*name="Input.Technician"[^>]*>([\s\S]+?)<\/select>/i)?.[1] ?? "";
    const person = people(newRoutine).match(/<option value="([0-9a-f-]{36})"/i)?.[1];
    assert.ok(person,"Responsável de teste disponível na filial.");
    const routine = {operation:randomUUID(),equipment:equipmentId,contract:id,technician:person,name:"Rotina QA "+stamp,months:1,nextDay:jan,
        procedure:"Limpar filtros e medir a temperatura do retorno\nConferir o encaixe"};
    const createFromContract = newRoutineLink+"&origem=contrato";
    const fromContractForm = await admin.ask(createFromContract,200);
    assert.ok(!fromContractForm.includes(`<option value="${officeEquipment}">`),"Só aparecem os equipamentos cobertos pelo contrato de origem.");
    const wrongOrigin = await admin.form(createFromContract,{origem:"contrato",contrato:id,"Input.Operation":randomUUID(),"Input.Asset":equipmentId,
        "Input.Contract":"","Input.Technician":person,"Input.Name":routine.name,"Input.Instructions":routine.procedure,"Input.NextDay":jan,"Input.Months":1},400);
    assert.ok(wrongOrigin.includes("Mantenha o contrato"));
    await admin.ask(routinePath,400,"POST",{...routine,equipment:officeEquipment});
    await admin.ask(routinePath,400,"POST",{...routine,nextDay:`${year}-04-01`});
    const {id:routineId} = await admin.ask(routinePath,201,"POST",routine);
    const routineApi = routinePath+"/"+routineId;
    const routineDetail = web+"/rotinas/"+routineId;
    assert.equal((await admin.ask(`${routinePath}?contrato=${id}&q=${stamp}`,200))[0].id,routineId);
    assert.deepEqual(editableFields(newRoutine),editableFields(await admin.ask(routineDetail+"/editar",200)));
    await tech.ask(routineDetail,404);
    await tech.ask(routineDetail+"/editar",403);
    await admin.ask(routineApi,404,"GET",undefined,otherScope);
    await admin.ask(contractApi,400,"PUT",{...contract,equipment:[officeEquipment],version:1});
    await admin.ask(contractApi+"/situacao",400,"POST",{active:false,version:1});
    const request = {operation:randomUUID(),version:1};
    await tech.ask(routineApi+"/gerar",403,"POST",request);
    const attempts = await Promise.all([admin.ask(routineApi+"/gerar",[200,409],"POST",request),
        admin.ask(routineApi+"/gerar",[200,409],"POST",{...request,operation:randomUUID()})]);
    assert.deepEqual(attempts.map(value=>value.status??200).sort(),[200,409]);
    const index = attempts.findIndex(value=>value.order);
    const first = attempts[index].order;
    const history = await admin.ask(routineApi+"/ciclos",200);
    assert.equal(history.length,1);
    assert.equal(history[0].orderId,first);
    assert.equal(history[0].plannedDay,jan);
    assert.equal((await admin.ask(routineApi,200)).nextDay,feb);
    if (index===0) assert.equal((await admin.ask(routineApi+"/gerar",200,"POST",request)).order,first);
    else await admin.ask(routineApi+"/gerar",409,"POST",request);
    await admin.ask(routineApi+"/gerar",200,"POST",{operation:randomUUID(),version:2});
    assert.equal((await admin.ask(routineApi,200)).nextDay,contract.endsOn);
    await admin.ask(contractApi,204,"PUT",{...contract,name:name+" revisado",version:1});
    await admin.ask(routineApi,204,"PUT",{...routine,nextDay:contract.endsOn,procedure:"Procedimento futuro",version:3});
    const order = api+"/ordens/"+first;
    await tech.ask(order,404);
    const read = await admin.ask(order,200);
    assert.equal(read.order.assignedId,person);
    assert.equal(read.climateRoutine.contract,name);
    assert.equal(read.climateRoutine.procedure,routine.procedure);
    for (const stage of ["locais","equipamentos","contratos","pmoc"]) {
        const detail = await admin.ask(order,200);
        assert.equal(detail.next.key,stage);
        const action = {operationId:randomUUID(),version:detail.order.version,stage,values:{}};
        if (stage==="pmoc") {
            await admin.ask(order+"/eventos",400,"POST",{...action,values:{atividade:"Procedimento diferente"}});
            const pmoc = web+"/operacao/pmoc/"+first;
            assert.match(await admin.ask(pmoc,200),/name="field_atividade"[^>]*readonly/);
            await admin.form(pmoc,{version:detail.order.version,operation:action.operationId,field_responsavel:"Técnico QA",
                field_atividade:routine.procedure.replaceAll("\n","\r\n"),field_revisao:operation.due});
        }
        else await admin.ask(order+"/eventos",200,"POST",action);
    }
    const source = (await admin.ask(order,200)).history.find(row=>row.stage==="pmoc").id;
    const pdf = await admin.ask(order+`/documentos/previa?kind=plano-pmoc&source=${source}`,200);
    assert.ok(routine.procedure.split("\n").every(line=>pdf.includes(line)) && !pdf.includes("Procedimento futuro"));
    await admin.ask(routineApi+"/situacao",204,"POST",{active:false,version:4});
    await admin.ask(contractApi+"/situacao",204,"POST",{active:false,version:2});
    await admin.ask(routineApi+"/situacao",400,"POST",{active:true,version:5});
    await admin.ask(contractApi+"/situacao",204,"POST",{active:true,version:3});
    await admin.ask(routineApi+"/situacao",204,"POST",{active:true,version:5});
    assert.equal((await admin.ask(routineApi+"/ciclos",200)).length,2);
    const context = await admin.ask(api+"/contexto",200);
    const switchTo = unit => admin.form(web+"/contexto?handler=Selecionar",{empresa:unit.companyId,filial:unit.branchId},302,web+"/contexto");
    await switchTo(technician.current);
    try {
        const branchAssets = api+"/ativos";
        const assetsForOwner = (await admin.ask(api+"/clientes",200))[0];
        const {id:local} = await admin.ask(branchAssets+"/locais",201,"POST",{parentId:assetsForOwner.localId,name:"Filial QA "+stamp,address:"Rua de ensaio"});
        const {id:room} = await admin.ask(branchAssets+"/ambientes",201,"POST",{parentId:local,name:"Ambiente QA "+stamp,kind:"Loja"});
        const {id:modelId} = await admin.ask(branchAssets+"/modelos-equipamentos",201,"POST",{name:"Máquina QA "+stamp,manufacturer:"Fictício",kind:"Split",capacity:12000});
        const {id:equipment} = await admin.ask(branchAssets+"/equipamentos",201,"POST",{parentId:room,modelId,code:"QA-"+stamp,serial:"SER-"+stamp});
        const selection = people(await admin.ask(web+"/rotinas/novo",200));
        const assigned = [...selection.matchAll(/<option value="([0-9a-f-]{36})"[^>]*>([^<]+)<\/option>/gi)]
            .find(([, , label])=>label===technician.user)?.[1];
        assert.ok(assigned,"Técnico da filial de teste disponível.");
        const {id:ownRoutine} = await admin.ask(routinePath,201,"POST",{...routine,operation:randomUUID(),equipment,contract:null,technician:assigned});
        const {order:ownOrder} = await admin.ask(`${routinePath}/${ownRoutine}/gerar`,200,"POST",{operation:randomUUID(),version:1});
        await tech.ask(web+"/rotinas/"+ownRoutine,200);
        assert.equal((await tech.ask(`${routinePath}/${ownRoutine}/ciclos`,200))[0].orderId,ownOrder);
        assert.equal((await tech.ask(api+"/ordens/"+ownOrder,200)).order.assignedId,assigned);
        const visitTime = await climateFreeSlot(admin, api, operation.due, assigned);
        const ownVisit = {operation:randomUUID(),orderId:ownOrder,clientId:assetsForOwner.localId,technicianId:assigned,kind:"Preventiva",
            day:operation.due,time:visitTime,minutes:30};
        const {id:visibleVisit} = await admin.ask(api+"/agenda",201,"POST",ownVisit);
        assert.equal((await tech.ask(api+"/agenda/"+visibleVisit,200)).visit.orderId,ownOrder);
        await tech.ask(api+"/agenda/"+visibleVisit,403,"PUT",ownVisit);
        const given = await tech.ask(api+`/relatorio-pmoc?modo=carteira&inicio=${operation.due}&fim=${operation.due}&equipamento=QA-${stamp}`,200);
        assert.equal(given.rows[0].orderId,ownOrder);
        await checkClimateStockApproval(admin, tech, api, assetsForOwner.localId, equipment, modelId, operation.due, stamp);
    } finally { await switchTo(context.current); }
    console.log("climatizacao · contrato, rotina recorrente, autorização, reenvio, concorrência, arquivo e PMOC com histórico conferidos");
    return {first, jan, feb, person, year, tech};
}

async function climateFreeSlot(actor, api, day, technician) {
    const occupied = [];
    const path = `${api}/agenda?inicio=${day}&fim=${day}&tecnico=${technician}`;
    for (let page=1;;page++) {
        const rows = await actor.ask(path+"&page="+page,200);
        occupied.push(...rows.filter(row=>row.status!=="Cancelada").map(row=>[Date.parse(row.visit.starts),Date.parse(row.visit.ends)]));
        if (rows.length<30) break;
    }
    for (let slot=14; slot<40; slot++) {
        const local=`${String(Math.floor(slot/2)).padStart(2,"0")}:${slot%2===0?"00":"30"}`;
        const instant = Date.parse(`${day}T${local}:00-03:00`);
        if (occupied.every(([a,b])=>a>=instant+1800000 || b<=instant)) return local;
    }
    throw Error("Sem janela de teste livre em "+day);
}

async function checkClimateAgendaPmoc(admin, web, api, operation, stamp, assets, plan) {
    const {equipmentId, otherScope, otherClient} = assets;
    const {first, jan, feb, person, year, tech} = plan;
    const scheduleDay = operation.due;
    const time = await climateFreeSlot(admin, api, scheduleDay, person);
    const page = web+"/agenda", endpoint = api+"/agenda";
    const visit = {operation:randomUUID(),orderId:first,clientId:operation.clientUnit,equipmentId,technicianId:person,
        kind:"Preventiva",day:scheduleDay,time,minutes:30,note:"Visita QA "+stamp};
    assert.ok((await admin.ask(web+"/ordens?id="+first,200)).includes(page+"/novo?ordem="+first));
    const sourceForm = page+"/novo?ordem="+first;
    const initialHtml = await admin.ask(sourceForm,200);
    assert.ok(/<h1>Agendar visita t(?:é|&#xE9;)cnica<\/h1>/i.test(initialHtml));
    await admin.ask(endpoint,400,"POST",{...visit,clientId:otherClient});
    await admin.form(sourceForm,{"Input.Operation":visit.operation,"Input.OrderId":first,"Input.ClientId":visit.clientId,
        "Input.EquipmentId":equipmentId,"Input.TechnicianId":person,"Input.Kind":"Preventiva","Input.Day":visit.day,"Input.Time":time,
        "Input.Minutes":30,"Input.Note":visit.note,ordem:first});
    const id=visit.operation, detailUrl=endpoint+"/"+id;
    const agenda = await admin.ask(detailUrl,200);
    assert.equal(agenda.visit.orderId,first);
    assert.equal(agenda.status,"Agendada");
    assert.equal((await admin.ask(endpoint,201,"POST",visit)).id,id);
    assert.deepEqual(editableFields(initialHtml),editableFields(await admin.ask(page+"/"+id+"/editar",200)));
    const calendar = await admin.ask(`${page}?inicio=${scheduleDay}&fim=${scheduleDay}&q=${stamp}`,200);
    assert.ok(calendar.includes("climate-calendar") && calendar.includes(id) && calendar.includes("Próxima semana"));
    await admin.ask(detailUrl,404,"GET",undefined,otherScope);
    await tech.ask(detailUrl,404);
    await admin.ask(endpoint,409,"POST",{...visit,operation:randomUUID(),orderId:null});
    await admin.ask(endpoint,409,"POST",{...visit,operation:randomUUID(),time:"23:00"});
    const order = api+"/ordens/"+first;
    const before = await admin.ask(order,200);
    assert.equal(before.climateVisit.id,id);
    await admin.ask(order,400,"PUT",{...operation,title:before.order.title,assigned:null,due:visit.day,version:before.order.version});
    const moved = await climateFreeSlot(admin, api, scheduleDay, person);
    await admin.ask(detailUrl,204,"PUT",{...visit,time:moved,version:1});
    await admin.ask(detailUrl,409,"PUT",{...visit,time:moved,version:1});
    assert.equal((await admin.ask(detailUrl,200)).visit.version,2);
    await admin.form(page+"/"+id+"?handler=Cancelar",{version:2},302,page+"/"+id);
    assert.equal((await admin.ask(detailUrl,200)).status,"Cancelada");
    assert.equal((await admin.ask(order,200)).climateVisit,null);
    const {id:rescheduled} = await admin.ask(endpoint,201,"POST",{...visit,operation:randomUUID(),time});
    assert.notEqual(rescheduled,id);
    assert.equal((await admin.ask(order,200)).climateVisit.id,rescheduled);
    assert.ok((await admin.ask(`${endpoint}?inicio=${visit.day}&fim=${visit.day}&status=Cancelada&q=${stamp}`,200)).some(row=>row.visit.id===id));

    const raceTime = await climateFreeSlot(admin, api, scheduleDay, person);
    const draft = {...visit,orderId:null,time:raceTime,note:"Concorrência QA "+stamp};
    const competing = await Promise.all([1,2].map(()=>admin.ask(endpoint,[201,409],"POST",{...draft,operation:randomUUID()})));
    assert.deepEqual(competing.map(row=>row.status??201).sort(),[201,409]);
    const booked = competing.find(row=>row.id).id;
    await admin.ask(endpoint+"/"+booked+"/cancelar",204,"POST",{version:1});

    const next = async (orderId, stage, values={}) => {
        const path=api+"/ordens/"+orderId;
        const data=await admin.ask(path,200);
        assert.equal(data.next.key,stage);
        return admin.ask(path+"/eventos",200,"POST",{operationId:randomUUID(),version:data.order.version,stage,values});
    };
    const current = await admin.ask(order,200);
    await admin.ask(order+"/eventos",400,"POST",{operationId:randomUUID(),version:current.order.version,stage:"agenda",values:{visita:jan}});
    const stage = await admin.ask(web+"/operacao/agenda/"+first,200);
    assert.match(stage,/name="field_visita"[^>]*readonly/);
    await next(first,"agenda");
    const result="Limpeza concluída QA "+stamp;
    await next(first,"ordens",{servico:result,temperatura:"21.5"});
    await admin.ask(endpoint+"/"+rescheduled+"/cancelar",400,"POST",{version:1});
    assert.equal((await admin.ask(endpoint+"/"+rescheduled,200)).status,"Realizada");

    const elapsed = new Date(Date.now()-3*86400000).toISOString().slice(0,10);
    const lateTime = await climateFreeSlot(admin, api, elapsed, person);
    const {id:pastVisit} = await admin.ask(endpoint,201,"POST",{...visit,operation:randomUUID(),orderId:null,day:elapsed,time:lateTime});
    const late = (await admin.ask(endpoint+"/"+pastVisit,200)).visit.orderId;
    const lateFilter = `inicio=${elapsed}&fim=${elapsed}&equipamento=CL-${stamp}`;
    const reportPage=web+"/relatorio-pmoc", report=api+"/relatorio-pmoc";
    const beforeLate=await admin.ask(`${report}?${lateFilter}`,200);
    assert.equal(beforeLate.rows.find(row=>row.orderId===late)?.status,"Atrasada");
    await next(late,"locais"); await next(late,"equipamentos");
    await next(late,"contratos",{contrato:"Avulsa",frequencia:"30"});
    await next(late,"pmoc",{responsavel:"Equipe QA",atividade:"Verificação",revisao:operation.due});
    await next(late,"agenda"); await next(late,"ordens",{servico:"Executado após prazo",temperatura:"20"});
    const lateView=await admin.ask(`${report}?${lateFilter}&status=${encodeURIComponent("Executada com atraso")}`,200);
    assert.equal(lateView.total,1);
    assert.equal(lateView.rows[0].orderId,late);
    assert.equal(lateView.months[0].lateCompleted,1);

    const period=`inicio=${year}-01-01&fim=${year}-04-30&equipamento=CL-${stamp}&local=Local%20QA`;
    const planning=await admin.ask(`${report}?${period}`,200);
    assert.equal(planning.equipmentCount,1);
    const done=planning.rows.find(row=>row.orderId===first);
    assert.deepEqual([done.due,done.status,done.result,done.temperature],[jan,"Executada no prazo",result,"21.5"]);
    assert.equal(planning.rows.find(row=>row.due===feb).status,"Prevista");
    assert.equal(planning.rows.find(row=>row.due===`${year}-03-31`).orderId,null);
    assert.ok(!planning.rows.some(row=>row.due===`${year}-04-30`),"A previsão respeita o fim do contrato.");
    assert.equal((await admin.ask(`${report}?${period}`,200,"GET",undefined,otherScope)).total,0);
    assert.equal((await tech.ask(`${report}?${period}`,200)).total,0);
    const html=await admin.ask(`${reportPage}?${period}`,200);
    assert.ok(html.includes("Conformidade por m") && html.includes("Sem ordem") && html.includes("21,5"));
    const csv=await admin.ask(`${reportPage}?${period}&formato=csv`,200);
    assert.equal(csv.trim().split(/\r?\n/).length,planning.total+1);
    assert.ok(csv.includes(result) && csv.includes("21,5"));
    const preview=await admin.ask(`${reportPage}?${period}&formato=pdf`,200);
    assert.ok(preview.startsWith("%PDF") && preview.includes("31/01/") && preview.includes("Sem ordem") && preview.includes("21,5"));
    const portfolio=await admin.ask(`${report}?modo=carteira&inicio=${visit.day}&fim=${visit.day}&equipamento=CL-${stamp}`,200);
    assert.ok(portfolio.rows.some(row=>row.orderId===first),"A carteira usa o prazo reagendado da ordem.");
    assert.ok((await admin.ask(web+"/auditoria?formato=csv",200)).includes("Exportar conformidade do PMOC"));
    console.log("climatizacao · agenda, reenvio, conflito, edição, cancelamento, execução, carteira e PMOC por ciclo conferidos");
}

async function waitForClimateCycles(actor, path, count) {
    let observed;
    for (let index=0;index<40;index++) {
        const rows = await actor.ask(path+"/ciclos",200);
        if (rows.length>=count) return rows;
        observed=await actor.ask(path,200);
        if (observed.automaticFailed) break;
        await new Promise(resolve=>setTimeout(resolve,300));
    }
    assert.fail("Geração automática sem resultado · "+JSON.stringify(observed));
}

async function checkClimateAftercare(admin, web, api, stamp, assets, plan) {
    const {first,tech} = plan;
    const visit = web+"/visitas/"+first, history = web+"/historico/"+first;
    const source = await admin.ask(api+"/visitas/"+first,200);
    assert.deepEqual([source.orderId,source.equipmentId,source.kind,source.conclusion],
        [first,assets.equipmentId,"Preventiva","Histórico da manutenção"]);
    assert.equal(source.service,"Limpeza concluída QA "+stamp);
    const date = new Date(Date.parse(source.performed)-3*3600000).toISOString().slice(0,10);
    assert.deepEqual((await admin.ask(api+"/visitas?q="+source.number+"&inicio="+date+"&fim="+date,200)).map(row=>row.orderId),[first]);
    assert.ok((await admin.ask(api+"/visitas?equipamento="+assets.equipmentId,200)).some(row=>row.orderId===first));
    assert.equal((await admin.ask(api+"/visitas?equipamento="+randomUUID(),200)).length,0);
    assert.ok((await admin.ask(web+"/historico?equipamento="+assets.equipmentId,200)).includes("Consultar todos os equipamentos"));
    assert.ok((await admin.ask(visit,200)).includes("Nova garantia"));
    assert.ok((await admin.ask(history,200)).includes(`/operacao/historico/${first}/documentos`));
    assert.ok((await admin.ask(web+`/ordens/${first}`,200)).includes(visit));
    await admin.ask(api+"/visitas/"+first,404,"GET",undefined,assets.otherScope);
    const original = (await admin.ask(api+"/contexto",200)).current;
    const select = (company, branch) => admin.form(web+"/contexto?handler=Selecionar",{empresa:company,filial:branch},302,web+"/contexto");
    await select(assets.otherScope["X-Tonni-Empresa"],assets.otherScope["X-Tonni-Filial"]);
    try { await admin.ask(visit,404); }
    finally { await select(original.companyId,original.branchId); }
    await tech.ask(api+"/visitas/"+first,404);

    const entry = web+"/garantias/nova?ordem="+first;
    const filteredHistory = history+"?q="+source.number+"&p=2";
    const fromHistory = entry+"&voltar="+encodeURIComponent(filteredHistory);
    const form = await admin.ask(fromHistory,200);
    assert.ok(form.includes(`href="${filteredHistory.replaceAll("&","&amp;")}">Cancelar</a>`));
    const unsafe = await admin.ask(entry+"&voltar="+encodeURIComponent("//outro.origem"),200);
    assert.ok(unsafe.includes(`href="${visit}">Cancelar</a>`));
    const endpoint = api+"/garantias";
    const input = {operation:randomUUID(),order:first,service:"Garantia QA "+stamp,startsOn:date,days:90,conditions:"Cobertura do serviço executado"};
    await admin.ask(endpoint,400,"POST",{...input,days:0});
    await admin.form(fromHistory,{"Input.Operation":input.operation,"Input.Service":input.service,"Input.StartsOn":date,
        "Input.Days":90,"Input.Conditions":input.conditions});
    const id=input.operation, path=endpoint+"/"+id, page=web+"/garantias/"+id;
    assert.deepEqual(editableFields(form),editableFields(await admin.ask(page+"/editar",200)));
    assert.equal((await admin.ask(endpoint,201,"POST",input)).id,id);
    await admin.ask(endpoint,409,"POST",{...input,operation:randomUUID()});
    const created = await admin.ask(path,200);
    assert.equal(created.state,"Rascunho");
    assert.match(created.number,/^[A-Z]{2}\d{3}$/);
    assert.equal(created.endsOn,new Date(Date.parse(date)+89*86400000).toISOString().slice(0,10));
    assert.ok((await admin.ask(page+"?formato=pdf",200)).startsWith("%PDF"));
    assert.ok((await admin.ask(visit,200)).includes(page));
    await tech.ask(path,404);
    await tech.ask(path+"/emitir",403,"POST",{version:1});
    await admin.ask(path+"/pdf",404,"GET",undefined,assets.otherScope);
    await admin.form(page+"/editar",{"Input.Operation":input.operation,"Input.Version":1,"Input.Service":input.service,
        "Input.StartsOn":date,"Input.Days":90,"Input.Conditions":"Cobertura revisada"});
    assert.equal((await admin.ask(path,200)).conditions,"Cobertura revisada");
    await admin.ask(path,409,"PUT",{...input,version:1});
    await admin.ask(path+"/emitir",409,"POST",{version:1});
    await admin.form(page+"?handler=Emitir",{version:2},302,page);
    await admin.ask(path+"/emitir",204,"POST",{version:2});
    const issued=await admin.ask(path,200);
    assert.ok(issued.issued && issued.issuer);
    assert.equal(issued.state,"Vigente");
    await admin.ask(path,409,"PUT",{...input,version:issued.version});
    const pdf=await admin.ask(path+"/pdf",200);
    assert.ok(pdf.startsWith("%PDF") && pdf.includes("Cobertura revisada"));
    await admin.form(page+"?handler=Situacao",{version:issued.version,arquivar:true,motivo:"Conferência QA"},302,page);
    assert.ok((await admin.ask(endpoint+"?situacao=Arquivada&q="+created.number,200)).some(row=>row.id===id));
    assert.equal(await admin.ask(path+"/pdf",200),pdf);
    await admin.ask(path+"/situacao",204,"POST",{version:issued.version+1,archived:false});
    assert.equal((await admin.ask(path,200)).state,"Vigente");
    assert.equal(await admin.ask(path+"/pdf",200),pdf);
    const log=await admin.ask(web+"/auditoria?formato=csv",200);
    for (const action of ["Emitir termo de garantia","Baixar termo de garantia","Restaurar garantia de serviço"])
        assert.ok(log.includes(action), "A auditoria deve exibir a ação em português: "+action);
    console.log("climatizacao · visita realizada, histórico, criação e edição de garantia, emissão, PDF imutável, arquivo e isolamento conferidos");
}

async function prepareClimateStock(admin, web, api, operation, stamp, assets, plan) {
    const path = api+"/estoque", page = web+"/estoque", client = operation.clientUnit;
    const equipment = await admin.ask(api+"/ativos/equipamentos/"+assets.equipmentId,200);
    const draft = {operation:randomUUID(),name:"Peca QA "+stamp,location:"Almoxarifado QA",unit:"un",
        client,model:equipment.form.modelId,supplier:"Fornecedor de teste",unitCost:14.25,opening:5};
    const form = page+"/novo?cliente="+client;
    const initial = await admin.ask(form,200);
    assert.ok(initial.includes("Cadastrar peça") || initial.includes("Cadastrar pe&#xE7;a"));
    await admin.form(form,{"Input.Operation":draft.operation,"Input.Name":draft.name,"Input.Location":draft.location,
        "Input.Unit":draft.unit,"Input.Client":client,"Input.Model":draft.model,"Input.Supplier":draft.supplier,
        "Input.UnitCost":"14,25","Input.Opening":"5"});
    const part = path+"/"+draft.operation;
    const row = await admin.ask(part,200);
    assert.match(row.code,/^[A-Z]{2}\d{3}$/);
    assert.equal(row.clientId,client);
    assert.equal(row.unitCost,14.25);
    assert.equal(row.balance,5);
    assert.equal((await admin.ask(path,201,"POST",draft)).id,row.id);
    assert.ok((await admin.ask(page+"?cliente="+client+"&q="+stamp,200)).includes(draft.name));
    await admin.ask(part,404,"GET",undefined,assets.otherScope);
    await admin.ask(path,400,"POST",{...draft,operation:randomUUID(),client:assets.otherClient});
    await plan.tech.ask(path,403,"POST",draft);
    const editable = await admin.ask(page+"/"+row.id+"/editar",200);
    assert.ok(editable.includes(draft.name) && editable.includes("Input.UnitCost"));
    await admin.form(page+"/"+row.id+"/editar",{"Input.Operation":draft.operation,"Input.Version":1,"Input.Client":client,
        "Input.Model":draft.model,"Input.Unit":"un","Input.Name":draft.name,"Input.Location":draft.location,
        "Input.Supplier":draft.supplier,"Input.UnitCost":"17,35"});
    assert.equal((await admin.ask(part,200)).unitCost,17.35);
    await admin.ask(part,409,"PUT",{...draft,opening:null,version:1});
    const arrival={operation:randomUUID(),kind:"Entrada",quantity:1,reason:"Entrada de reposição QA",version:2};
    await admin.ask(part+"/movimentos",200,"POST",arrival);
    await admin.ask(part+"/movimentos",200,"POST",arrival);
    assert.equal((await admin.ask(part,200)).balance,6);
    await admin.ask(part+"/situacao",400,"POST",{version:3,active:false});
    const {id:sparse}=await admin.ask(path,201,"POST",{...draft,operation:randomUUID(),name:"Peça em falta "+stamp,opening:1,model:null,client:null});
    const limited = await admin.ask(path+"/"+sparse,200);
    const spare = (await admin.ask(path,201,"POST",{...draft,operation:randomUUID(),name:"Peca arquivada "+stamp,opening:0})).id;
    await admin.ask(path+"/"+spare+"/situacao",204,"POST",{version:1,active:false});
    assert.ok((await admin.ask(path+"?arquivados=true&q="+stamp,200)).some(item=>item.id===spare));
    await admin.ask(path+"/"+spare+"/situacao",204,"POST",{version:2,active:true});
    return {row,part,limited,sparsePath:path+"/"+sparse,draft,path,page};
}

async function checkClimateStockApproval(admin, tech, api, client, equipment, model, due, stamp) {
    const stock = api+"/estoque";
    const record = {operation:randomUUID(),name:"Peça com aprovação "+stamp,unit:"un",location:"Estoque QA da filial",client,model,unitCost:19.50,opening:2};
    const {id:partId} = await admin.ask(stock,201,"POST",record);
    const part = stock+"/"+partId;
    const initial = await tech.ask(part,200);
    assert.equal(initial.unitCost,null);
    assert.equal(initial.balance,2);
    const rules = api+"/configuracao/aprovacoes";
    const original = await admin.ask(rules,200);
    const service = "Confirmar consumo QA "+stamp;
    const {id:rule} = await admin.ask(rules,201,"POST",{name:"Aprovar uso de peças "+stamp,stage:"ordens",
        approver:"Administrador da filial",condition:"Valor igual",field:"servico",value:service,version:original.version});
    try {
        const {id} = await tech.ask(api+"/ordens",201,"POST",{title:service,clientUnit:client,climateEquipmentId:equipment,due});
        const order = api+"/ordens/"+id;
        for (const stage of ["locais","equipamentos","contratos","pmoc","agenda"]) {
            const state = await tech.ask(order,200);
            assert.equal(state.next.key,stage);
            const values = stage==="contratos" ? {contrato:"Avulsa",frequencia:"0"} : stage==="pmoc"
                ? {responsavel:"Equipe QA",atividade:"Manutenção de teste",revisao:due}
                : stage==="agenda" ? {visita:due,janela:"Manhã"} : {};
            await tech.ask(order+"/eventos",200,"POST",{operationId:randomUUID(),stage,version:state.order.version,values});
        }
        const state = await tech.ask(order,200);
        const action = {operationId:randomUUID(),stage:"ordens",version:state.order.version,values:{
            servico:service,temperatura:"22",pecas_estoque:initial.code+": 1"}};
        const response = await tech.ask(order+"/eventos",200,"POST",action);
        assert.equal(response.awaitingApproval,true);
        assert.equal((await tech.ask(part,200)).balance,2);
        assert.equal((await tech.ask(stock+"/movimentos?ordem="+id,200)).length,0);
        const approval = (await tech.ask(order,200)).approvals.find(row=>row.pending);
        const command = {version:response.version,approve:true,note:"Consumo conferido"};
        const decision = order+"/aprovacoes/"+approval.id+"/decisao";
        await admin.ask(decision,200,"POST",command);
        assert.equal((await admin.ask(decision,200,"POST",command)).repeated,true);
        assert.equal((await tech.ask(part,200)).balance,1);
        const [movement] = await tech.ask(stock+"/movimentos?ordem="+id,200);
        assert.deepEqual([movement.kind,movement.unitCost,movement.quantity],["Baixa em ordem",null,-1]);
    } finally {
        const current = await admin.ask(rules,200);
        await admin.ask(rules+"/"+rule+"/situacao",204,"POST",{active:false,version:current.version});
    }
}

async function checkRecordedClimateVisit(admin, web, api, operation, stamp, assets, plan) {
    const {equipmentId, otherScope, otherClient} = assets;
    const performed = new Date(Date.now()-10*86400000).toISOString().slice(0,10);
    const endpoint = api+"/visitas";
    const list = web+"/visitas?equipamento="+equipmentId;
    const form = web+"/visitas/nova?equipamento="+equipmentId+"&voltar="+encodeURIComponent(list);
    const html = await admin.ask(form,200);
    assert.ok(html.includes("Registrar visita realizada") && html.includes("Imagem da assinatura") && html.includes(`href="${list}">Cancelar`));
    const csrf = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/)[1];
    const visit = {operation:randomUUID(),client:operation.clientUnit,equipment:equipmentId,day:performed,kind:"Preventiva",
        externalPerformer:"Prestador QA "+stamp,service:"Limpeza histórica "+stamp,cleaningProduct:"Detergente de teste",
        parts:"Filtro trocado",note:"Registro em visita já executada",temperature:"23,5"};
    const photo = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/Xv0AAAAASUVORK5CYII=";
    const files = [{name:"filtro.png",content:photo},{name:"assinatura.png",content:photo,signature:true}];
    await admin.ask(endpoint,400,"POST",{visit:{...visit,day:new Date(Date.now()+3*86400000).toISOString().slice(0,10)}});
    await admin.ask(endpoint,400,"POST",{visit:{...visit,client:otherClient}});
    await admin.ask(endpoint,400,"POST",{visit,files:[{name:"inválido.png",content:Buffer.from("conteúdo fictício").toString("base64")}]});
    const created = await Promise.all([1,2].map(()=>admin.ask(endpoint,201,"POST",{visit,files})));
    const [{id}] = created;
    assert.equal(created[1].id,id);
    const read = endpoint+"/"+id;
    const info = await admin.ask(read,200);
    assert.equal(info.performed.slice(0,10),performed);
    assert.equal(info.timeKnown,false);
    assert.equal(info.confirmed,false);
    assert.equal(info.technician,visit.externalPerformer);
    assert.equal((await admin.ask(endpoint+`?inicio=${performed}&fim=${performed}&equipamento=${equipmentId}`,200))
        .filter(row=>row.orderId===id).length,1);
    const capture = await admin.ask(read+"/registro",200);
    assert.equal(capture.visit.parts,visit.parts);
    assert.equal(capture.files.length,2);
    const file = read+"/arquivos/"+capture.files.find(item=>item.signature).id;
    assert.ok((await admin.ask(file,200)).includes("PNG"));
    await admin.ask(file,404,"GET",undefined,otherScope);
    await plan.tech.ask(read,404);
    await plan.tech.ask(file,404);
    await admin.ask(api+"/garantias",400,"POST",{operation:randomUUID(),order:id,service:"Teste",startsOn:performed,days:3,conditions:"Teste"});
    assert.equal((await admin.ask(read+"/registro",200)).mayEdit,true);
    const edit = web+"/visitas/"+id+"/editar?voltar="+encodeURIComponent(list);
    assert.ok((await admin.ask(edit,200)).includes(visit.parts));
    const formData = new FormData();
    const fields = {Operation:visit.operation,Version:1,Client:visit.client,Equipment:visit.equipment,Day:performed,Time:"15:15",
        Kind:visit.kind,ExternalPerformer:visit.externalPerformer,Service:visit.service,CleaningProduct:visit.cleaningProduct,
        Parts:visit.parts,Note:"Conclusão técnica do registro",Temperature:"23,5"};
    Object.entries(fields).forEach(([key,value])=>formData.set("Input."+key,value));
    formData.set("__RequestVerificationToken",csrf);
    formData.set("voltar",list);
    await admin.ask(edit,302,"POST",formData);
    assert.match((await admin.ask(read+"/registro",200)).visit.time,/^15:15/);
    await admin.ask(read+"/registro",409,"PUT",{visit:{...visit,version:1}});
    const order = api+"/ordens/"+id;
    await admin.ask(api+"/agenda",400,"POST",{operation:randomUUID(),clientId:visit.client,orderId:id,equipmentId,
        technicianId:capture.assignedId,kind:"Preventiva",day:performed,time:"19:00",minutes:30});
    const reportUrl = api+`/relatorio-pmoc?inicio=${performed}&fim=${performed}&equipamento=CL-${stamp}`;
    assert.equal((await admin.ask(reportUrl,200)).rows.find(row=>row.orderId===id)?.performed,null);
    const stock = await prepareClimateStock(admin,web,api,operation,stamp,assets,plan);
    for (const stage of ["locais","equipamentos","contratos","pmoc","agenda","ordens","historico"]) {
        const state = await admin.ask(order,200);
        assert.equal(state.next.key,stage);
        const values = stage==="contratos" ? {contrato:"Atendimento avulso",frequencia:"0"} :
            stage==="pmoc" ? {responsavel:"Equipe QA",atividade:"Manutenção retrospectiva",revisao:performed} : {};
        if (stage==="agenda")
            assert.ok((await admin.ask(web+"/operacao/agenda/"+id,200)).includes("15:15"));
        if (stage==="ordens") {
            const stagePage = web+"/operacao/ordens/"+id;
            const rejected = `${stock.row.code}: 2\n${stock.limited.code}: 2`;
            const preview = await admin.form(stagePage+"?handler=Prever",{operation:randomUUID(),
                "field_pecas_estoque":rejected},200,stagePage);
            assert.ok(preview.includes("Saldo insuficiente") && preview.includes(stock.limited.code));
            assert.ok(preview.includes(`action="${stagePage}"`),"A confirmação deve sair da prévia e registrar a execução.");
            await admin.ask(order+"/eventos",400,"POST",{operationId:randomUUID(),version:state.order.version,stage,values:{pecas_estoque:rejected}});
            assert.equal((await admin.ask(stock.part,200)).balance,6);
            assert.equal((await admin.ask(stock.sparsePath,200)).balance,1);
            assert.equal((await admin.ask(order,200)).order.version,state.order.version);
            const sync = api+"/campo/"+id+"/sincronizar";
            const command = {operationId:randomUUID(),version:state.order.version,stage,values:{
                pecas_estoque:`${stock.row.code}: 2\n${stock.limited.code}: 1`}};
            await admin.ask(sync,200,"POST",command);
            assert.equal((await admin.ask(sync,200,"POST",command)).repeated,true);
            continue;
        }
        const result = await admin.ask(order+"/eventos",200,"POST",{operationId:randomUUID(),version:state.order.version,stage,values});
        assert.equal(result.awaitingApproval,false);
    }
    assert.equal((await admin.ask(read,200)).confirmed,true);
    assert.equal((await admin.ask(reportUrl,200)).rows.find(row=>row.orderId===id)?.performed,performed);
    const completed = await admin.ask(order,200);
    assert.equal(completed.next.key,"recebimentos");
    const used = await admin.ask(stock.path+"/movimentos?ordem="+id,200);
    assert.equal(used.length,2);
    const receipt = used.find(row=>row.partId===stock.row.id);
    assert.equal(receipt.quantity,-2);
    assert.equal(receipt.unitCost,17.35);
    assert.equal((await admin.ask(stock.part,200)).balance,4);
    await plan.tech.ask(stock.path+"/movimentos?ordem="+id,404);
    assert.ok((await admin.ask(stock.page+"?ordem="+id,200)).includes("Peças compatíveis com a ordem") ||
        (await admin.ask(stock.page+"?ordem="+id,200)).includes("Pe&#xE7;as compat"));
    const current = await admin.ask(stock.part,200);
    await admin.ask(stock.part,204,"PUT",{...stock.draft,opening:null,unitCost:21.95,version:current.version});
    const returned = {operation:randomUUID(),kind:"Devolução da ordem",quantity:1,reason:"Sobrou uma peça",returnOf:receipt.id,version:current.version+1};
    await admin.ask(stock.part+"/movimentos",200,"POST",returned);
    await admin.ask(stock.part+"/movimentos",200,"POST",returned);
    await admin.ask(stock.part+"/movimentos",400,"POST",{...returned,operation:randomUUID(),quantity:2,version:current.version+2});
    assert.equal((await admin.ask(stock.part,200)).balance,5);
    const refund = (await admin.ask(stock.path+"/movimentos?ordem="+id,200)).find(row=>row.returnOf===receipt.id);
    assert.equal(refund.unitCost,17.35);
    const source = completed.history.find(event=>event.stage==="historico").id;
    const pdf = await admin.ask(order+`/documentos/previa?kind=relatorio-manutencao&source=${source}`,200);
    assert.ok(pdf.includes("15:15") && pdf.includes(visit.externalPerformer) && pdf.includes("Detergente de teste") && pdf.includes(stock.row.code));
    await admin.ask(read+"/registro",409,"PUT",{visit:{...visit,version:2}});
    assert.ok((await admin.ask(list,200)).includes(id));
    console.log("climatizacao · visita retrospectiva, estoque, prévia, consumo atômico offline, devolução, custo histórico, PDF e PMOC conferidos");
    return {order:id, code:stock.row.code};
}

async function checkClimateCosts(admin, web, api, stamp, assets, plan, executed) {
    const endpoint=api+"/custos", page=web+"/custos", rates=endpoint+"/tarifas";
    const today=new Date(Date.now()-3*3600000).toISOString().slice(0,10);
    const yesterday=new Date(Date.now()-27*3600000).toISOString().slice(0,10);
    const during=`inicio=${yesterday}&fim=${today}`;
    const byOrder=`?${during}&ordem=${executed.order}`;
    const previous=await admin.ask(rates,200);
    const originallyBilled=await admin.ask(api+"/recebimentos?ordem="+executed.order,200);
    await plan.tech.ask(endpoint,403);
    await plan.tech.ask(page+"?formato=csv",403);
    await plan.tech.ask(rates,403);
    await admin.form(page+"/tarifas",{Version:previous.version,Hourly:"80,00",Kilometer:"2,40"});
    try {
        const setup=await admin.ask(rates,200);
        assert.deepEqual([setup.hourly,setup.kilometer],[80,2.4]);
        const labor={operation:randomUUID(),order:executed.order,day:today,category:"Mão de obra",hours:2.5,description:"Horas QA "+stamp,center:"Oficina "+stamp};
        const oldPreview=await admin.ask(endpoint+"/previa",200,"POST",labor);
        assert.equal(oldPreview.amount,200);
        await admin.ask(rates,204,"PUT",{hourly:90,kilometer:2.4,version:setup.version});
        await admin.ask(endpoint,409,"POST",{...labor,ratesVersion:oldPreview.ratesVersion});
        await admin.ask(endpoint,404,"POST",{...labor,operation:randomUUID()},assets.otherScope);
        const create=page+"/novo"+byOrder;
        const baseFields={"Input.Operation":labor.operation,"Input.Order":labor.order,"Input.Day":today,"Input.Category":labor.category,
            "Input.Description":labor.description,"Input.Hours":"2,5","Input.Center":labor.center};
        const initial=await admin.ask(create,200);
        const preview=await admin.form(create+"&handler=Prever",baseFields,200,create);
        assert.ok(preview.includes("225,00") && preview.includes("Valor calculado"));
        assert.ok(preview.includes("/custos/novo?") && !preview.match(/<form[^>]+action="[^"]*handler=Prever/));
        const currentPreview=await admin.ask(endpoint+"/previa",200,"POST",labor);
        await admin.form(create,{...baseFields,"Input.RatesVersion":currentPreview.ratesVersion});
        const target=endpoint+"/"+labor.operation;
        assert.equal((await admin.ask(target,200)).line.amount,225);
        const created=await admin.ask(endpoint,201,"POST",{...labor,ratesVersion:currentPreview.ratesVersion});
        assert.equal(created.id,labor.operation);
        const formPage=page+"/"+labor.operation+"/editar";
        // An order opened from context is read-only on create, while edit can pick a new one.
        const dataFields = html => editableFields(html).filter(name=>name!=="Input.Order");
        assert.deepEqual(dataFields(initial),dataFields(await admin.ask(formPage,200)));
        const original=(await admin.ask(target,200)).line;
        assert.match(original.code,/^[A-Z]{2}\d{3}$/);
        await admin.ask(target,404,"GET",undefined,assets.otherScope);
        await admin.ask(target,409,"PUT",{...labor,rate:90,version:0});
        await admin.ask(target,204,"PUT",{...labor,rate:90,version:1,description:original.description+" - conferidas"});
        await admin.ask(endpoint,201,"POST",{...labor,operation:randomUUID(),category:"Deslocamento",hours:null,distance:12.5,description:"Deslocamento QA "+stamp,center:null});
        const commission={...labor,operation:randomUUID(),category:"Comissão",description:"Comissao QA "+stamp,hours:null,center:null,amount:37.5};
        await admin.ask(endpoint,400,"POST",commission);
        await admin.ask(endpoint,201,"POST",{...commission,beneficiary:"Beneficiário QA"});
        await admin.ask(endpoint,201,"POST",{...labor,operation:randomUUID(),category:"Centro de custo",description:"Centro de custo QA "+stamp,hours:null,amount:12.5});
        let report=await admin.ask(endpoint+byOrder,200);
        assert.equal(report.count,7);
        assert.equal(report.total,336.6);
        assert.equal(report.categories.find(row=>row.category==="Peças").amount,31.6);
        const movements=report.lines.filter(row=>row.code===executed.code);
        assert.deepEqual(movements.map(row=>row.amount).sort((a,b)=>a-b),[-17.35,34.7]);
        const selected=await admin.ask(endpoint+byOrder+"&centro="+encodeURIComponent(labor.center),200);
        assert.equal(selected.total,237.5);
        const csv=await admin.ask(page+byOrder+"&formato=csv",200);
        assert.equal(csv.split(/\r?\n/).filter(Boolean).length,8);
        assert.ok(csv.includes("225,00") && csv.includes("21,95")===false);
        const pdf=await admin.ask(page+byOrder+"&formato=pdf",200);
        assert.ok(pdf.startsWith("%PDF") && pdf.includes("336,60") && pdf.includes("Horas QA "));
        await admin.ask(target+"/situacao",204,"POST",{archived:true,version:2,reason:"Ajuste de teste"});
        assert.equal((await admin.ask(endpoint+byOrder,200)).total,111.6);
        assert.equal((await admin.ask(endpoint+byOrder+"&arquivados=true",200)).total,225);
        await admin.ask(target+"/situacao",204,"POST",{archived:false,version:3});
        const newest=await admin.ask(rates,200);
        await admin.ask(rates,204,"PUT",{hourly:120,kilometer:3,version:newest.version});
        assert.equal((await admin.ask(target,200)).line.amount,225);
        const stock=api+"/estoque";
        const piece=await admin.ask(stock,201,"POST",{operation:randomUUID(),name:"Material sem preco "+stamp,location:"Almoxarifado QA",unit:"un",opening:1});
        await admin.ask(stock+"/"+piece.id+"/movimentos",200,"POST",{operation:randomUUID(),kind:"Saída avulsa",quantity:1,reason:"Ensaio sem custo",version:1});
        report=await admin.ask(endpoint+`?${during}&q=Material+sem+preco+${stamp}`,200);
        assert.equal(report.missing,1);
        assert.equal(report.lines[0].amount,null);
        assert.deepEqual(await admin.ask(api+"/recebimentos?ordem="+executed.order,200),originallyBilled);
        console.log("climatizacao · tarifas, prévia, comissão, custo histórico de estoque, exportações, arquivamento e isolamento financeiro conferidos");
    } finally {
        const current=await admin.ask(rates,200);
        await admin.ask(rates,204,"PUT",{hourly:previous.hourly,kilometer:previous.kilometer,version:current.version});
    }
}

async function checkClimateAutomation(admin, web, api, operation, stamp, assets, plan) {
    const date = new Date(Date.now()-40*86400000).toISOString().slice(0,10);
    const contract = {operation:randomUUID(),client:operation.clientUnit,name:"Contrato automático QA "+stamp,scope:"Rotina de ensaio",
        startsOn:date,endsOn:date,months:1,equipment:[assets.equipmentId]};
    const {id:contractId}=await admin.ask(api+"/contratos",201,"POST",contract);
    const draft={operation:randomUUID(),equipment:assets.equipmentId,contract:contractId,technician:plan.person,name:"Rotina automática QA "+stamp,
        procedure:"Medição da pressão de ensaio",months:1,nextDay:date,automatic:true};
    const form=web+`/rotinas/novo?contrato=${contractId}&origem=contrato`;
    await admin.form(form,{origem:"contrato",contrato:contractId,"Input.Operation":draft.operation,"Input.Asset":draft.equipment,
        "Input.Contract":contractId,"Input.Technician":draft.technician,"Input.Name":draft.name,"Input.Instructions":draft.procedure,
        "Input.NextDay":draft.nextDay,"Input.Months":1,"Input.Automatic":"true"});
    const routine=api+"/rotinas/"+draft.operation;
    const first=await waitForClimateCycles(admin,routine,1);
    assert.equal(first.length,1);
    assert.equal(first[0].plannedDay,date);
    assert.equal(first[0].automatic,true);
    assert.equal((await admin.ask(api+"/rotinas",201,"POST",draft)).id,draft.operation,"Reenviar o cadastro após a execução deve recuperar a rotina original.");
    const previous=await admin.ask(routine,200);
    assert.equal(previous.automaticState,"Fora da vigência");
    assert.equal(previous.automaticAvailable,null);
    const order=await admin.ask(api+"/ordens/"+first[0].orderId,200);
    assert.equal(order.climateRoutine.procedure,draft.procedure);
    assert.equal(order.climateRoutine.automatic,true);
    assert.equal(order.order.assignedId,plan.person);
    assert.ok((await admin.ask(web+"/ordens?id="+first[0].orderId,200)).includes("Ordem gerada automaticamente"));
    await admin.ask(routine+"/gerar",400,"POST",{operation:randomUUID(),version:previous.version});

    await admin.ask(api+"/contratos/"+contractId,204,"PUT",{...contract,endsOn:previous.nextDay,version:1});
    const [second,unchanged]=await waitForClimateCycles(admin,routine,2);
    assert.equal(second.plannedDay,previous.nextDay);
    assert.equal(second.automatic,true);
    assert.equal(unchanged.orderId,first[0].orderId);
    assert.notEqual(second.orderId,first[0].orderId);
    const after=await admin.ask(routine,200);
    assert.equal(after.automaticState,"Fora da vigência");
    await admin.ask(routine,204,"PUT",{...draft,nextDay:after.nextDay,version:after.version,automatic:false});
    assert.equal((await admin.ask(routine,200)).automaticState,"Manual");
    const future=new Date(Date.now()+7*86400000).toISOString().slice(0,10);
    const standalone={...draft,name:"Automação futura QA "+stamp,operation:randomUUID(),contract:null,nextDay:future};
    const {id:futureId}=await admin.ask(api+"/rotinas",201,"POST",standalone);
    const futureRoutine=api+"/rotinas/"+futureId;
    assert.equal((await admin.ask(futureRoutine,200)).automaticState,"Agendada");
    assert.equal((await admin.ask(futureRoutine+"/ciclos",200)).length,0);
    await admin.ask(futureRoutine,204,"PUT",{...standalone,version:1,automatic:false});
    assert.equal((await admin.ask(futureRoutine,200)).automaticState,"Manual");
    assert.equal((await admin.ask(routine+"/ciclos",200)).length,2);
    await admin.ask(routine,404,"GET",undefined,assets.otherScope);
    assert.ok((await admin.ask(web+"/auditoria?formato=csv",200)).includes("Gerar ordem automaticamente"));
    if (process.env.TONNI_QA_CLIMATE_SCHEMA) await checkClimateWorkerRecovery(admin, api, {...draft,contract:null,nextDay:future}, stamp);
    console.log("climatizacao · worker da rotina, ordem sem duplicidade, reativação por vigência e histórico automático conferidos");
}

async function checkClimateWorkerRecovery(admin, api, source, stamp) {
    const schema=process.env.TONNI_QA_CLIMATE_SCHEMA;
    assert.match(schema,/^tonni_qa_[a-z0-9_]+$/);
    const mysql=process.env.TONNI_QA_CLIMATE_MYSQL ?? "mysql";
    const query = sql => execFileSync(mysql,["--host=127.0.0.1","--user=root","--default-character-set=utf8mb4","--batch","--skip-column-names",schema],
        {input:sql,encoding:"utf8",windowsHide:true}).trim();
    const endpoint=api+"/rotinas";
    const due=new Date(Date.now()-3*86400000).toISOString().slice(0,10);
    const recover={...source,operation:randomUUID(),nextDay:due,name:"Retentativa QA "+stamp};
    const trigger="qa_clima_falha_"+stamp;
    query(`DELIMITER $$\nCREATE TRIGGER ${trigger} BEFORE INSERT ON climatizacao_rotina_clima_execucao FOR EACH ROW
        BEGIN IF NEW.routine_id='${recover.operation}' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Falha controlada de QA'; END IF; END$$\nDELIMITER ;\n`);
    const path=endpoint+"/"+recover.operation;
    try {
        await admin.ask(endpoint,201,"POST",recover);
        let state;
        for(let i=0;i<40;i++) {
            state=await admin.ask(path,200);
            if (state.automaticAttempts>0) break;
            await new Promise(resolve=>setTimeout(resolve,300));
        }
        assert.equal(state.automaticState,"Nova tentativa programada");
        assert.equal(state.nextDay,due);
        assert.equal((await admin.ask(path+"/ciclos",200)).length,0);
        assert.equal((await admin.ask(api+"/ordens?q="+encodeURIComponent(recover.name),200)).length,0,"A primeira tentativa precisa reverter a ordem parcialmente gravada.");
    } finally { query(`DROP TRIGGER ${trigger};`); }
    const expedite = id => query(`UPDATE climatizacao_fila AS f JOIN climatizacao_rotina_clima AS r ON f.id=r.automation_job_id
        SET f.available=UTC_TIMESTAMP(6) WHERE r.id='${id}' AND f.kind='clima.gerar_ordem' AND f.done IS NULL AND f.failed IS NULL;`);
    expedite(recover.operation);
    const after=await waitForClimateCycles(admin,path,1);
    assert.equal(after.length,1);
    assert.equal((await admin.ask(api+"/ordens?q="+encodeURIComponent(recover.name),200)).length,1);

    const revoked={...source,operation:randomUUID(),nextDay:due,name:"Revogação QA "+stamp};
    const gate="qa_clima_atraso_"+stamp;
    const defer = id => query(`DELIMITER $$\nCREATE TRIGGER ${gate} BEFORE INSERT ON climatizacao_fila FOR EACH ROW
        BEGIN IF NEW.kind='clima.gerar_ordem' AND JSON_UNQUOTE(JSON_EXTRACT(NEW.payload,'$.routine'))='${id}'
        THEN SET NEW.available=UTC_TIMESTAMP(6)+INTERVAL 1 HOUR; END IF; END$$\nDELIMITER ;\n`);
    defer(revoked.operation);
    let membership;
    try {
        await admin.ask(endpoint,201,"POST",revoked);
        membership=query(`SELECT v.id FROM climatizacao_vinculo AS v JOIN climatizacao_rotina_clima AS r
            ON v.branch_id=r.branch_id AND v.company_id=r.company_id AND v.account_id=r.automation_owner_id
            WHERE r.id='${revoked.operation}' AND v.active=TRUE;`);
        assert.match(membership,/^[a-f0-9-]{36}$/i);
        query(`UPDATE climatizacao_vinculo SET active=FALSE WHERE id='${membership}';`);
        expedite(revoked.operation);
        let outcome;
        for(let i=0;i<40;i++) {
            outcome=query(`SELECT f.last_error FROM climatizacao_fila AS f JOIN climatizacao_rotina_clima AS r ON f.id=r.automation_job_id
                WHERE r.id='${revoked.operation}' AND f.failed IS NOT NULL;`);
            if(outcome) break;
            await new Promise(resolve=>setTimeout(resolve,300));
        }
        assert.equal(outcome,"clima.permissao");
    } finally {
        if (membership && /^[a-f0-9-]{36}$/i.test(membership)) query(`UPDATE climatizacao_vinculo SET active=TRUE WHERE id='${membership}';`);
        query(`DROP TRIGGER ${gate};`);
    }
    const revokedPath=endpoint+"/"+revoked.operation;
    assert.equal((await admin.ask(revokedPath+"/ciclos",200)).length,0);
    assert.equal((await admin.ask(revokedPath,200)).automaticState,"Requer revisão");
    await admin.ask(revokedPath,204,"PUT",{...revoked,version:1});
    assert.equal((await waitForClimateCycles(admin,revokedPath,1))[0].automatic,true);

    const competing={...source,operation:randomUUID(),nextDay:due,name:"Ciclo concorrente QA "+stamp};
    defer(competing.operation);
    try { await admin.ask(endpoint,201,"POST",competing); }
    finally { query(`DROP TRIGGER ${gate};`); }
    const job=query(`SELECT automation_job_id FROM climatizacao_rotina_clima WHERE id='${competing.operation}';`);
    assert.match(job,/^[a-f0-9-]{36}$/i);
    expedite(competing.operation);
    const competingPath=endpoint+"/"+competing.operation;
    const manual=await admin.ask(competingPath+"/gerar",[200,409],"POST",{operation:randomUUID(),version:1});
    const concurrentResult=await waitForClimateCycles(admin,competingPath,1);
    let state;
    for(let i=0;i<40;i++) {
        state=query(`SELECT JSON_UNQUOTE(JSON_EXTRACT(payload,'$.outcome')) FROM climatizacao_fila WHERE id='${job}' AND done IS NOT NULL;`);
        if(state) break;
        await new Promise(resolve=>setTimeout(resolve,300));
    }
    assert.equal(state,concurrentResult[0].automatic?"Gerada":"Substituída");
    if (manual.status===409) assert.equal(concurrentResult[0].automatic,true);
    else assert.equal(manual.order,concurrentResult[0].orderId);
    assert.equal((await admin.ask(competingPath+"/ciclos",200)).length,1);
    console.log("climatizacao · transação revertida, retentativa, revogação, nova autorização e geração concorrente conferidas");
}

async function checkClimateBilling(admin, web, api, operation, stamp, assets, plan) {
    const endpoint=api+"/recebimentos", page=web+"/recebimentos";
    const {tech,first,year}=plan;
    const contract={operation:randomUUID(),client:operation.clientUnit,name:"Mensalidade QA "+stamp,scope:"Manutenção fictícia",months:1,
        startsOn:`${year}-01-10`,endsOn:`${year}-03-31`,monthlyValue:135.25,billingDay:31,equipment:[assets.equipmentId]};
    await admin.ask(api+"/contratos",201,"POST",contract);
    const monthApi=api+`/contratos/${contract.operation}/mensalidade`, firstDay=`${year}-01-31`;
    const report=async(from,to)=> (await admin.ask(`${api}/relatorios?from=${from}&to=${to}`,200))[0].revenue;
    const baseRevenue=await report(`${year}-01-01`,`${year}-03-31`);
    assert.equal((await admin.ask(monthApi,200)).next,firstDay);
    const proposals=await Promise.all([1,2].map(()=>admin.ask(monthApi,200,"POST",{due:firstDay})));
    assert.equal(proposals[0].id,proposals[1].id);
    const monthly=proposals[0].id, path=endpoint+"/"+monthly;
    assert.equal((await admin.ask(path,200)).bill.amount,135.25);
    const next=(await admin.ask(monthApi,200)).next;
    assert.equal(next,`${year}-02-${new Date(Date.UTC(year,2,0)).getUTCDate()}`);
    await admin.ask(api+`/contratos/${contract.operation}`,204,"PUT",{...contract,monthlyValue:200.85,version:1});
    await admin.ask(monthApi,200,"POST",{due:next});
    const rows=await admin.ask(`${endpoint}?contrato=${contract.operation}&tipo=Mensalidade`,200);
    assert.deepEqual(rows.map(row=>row.amount),[135.25,200.85]);
    assert.equal(Math.round((await report(`${year}-01-01`,`${year}-03-31`)-baseRevenue)*100),33610);
    assert.equal((await admin.ask(monthApi,200)).next,`${year}-03-31`);
    await admin.ask(path,404,"GET",undefined,assets.otherScope);
    await tech.ask(path,403);
    await tech.ask(page,403);
    await tech.ask(page+`/${monthly}?formato=pdf`,403);

    const done=async stage=>{
        const route=api+"/ordens/"+first, detail=await admin.ask(route,200);
        assert.equal(detail.next.key,stage);
        return admin.ask(route+"/eventos",200,"POST",{operationId:randomUUID(),version:detail.order.version,stage,
            values:stage==="historico"?{conclusao:"Histórico da manutenção"}:{valor:"207,25",vencimento:operation.due}});
    };
    const today=new Date(Date.now()-3*3600000).toISOString().slice(0,10);
    const revenueBeforeOrder=await report(today,today);
    await done("historico"); await done("recebimentos");
    assert.equal(Math.round((await report(today,today)-revenueBeforeOrder)*100),20725,"A cobrança da ordem deve aparecer uma vez no faturamento.");
    const [charged]=await admin.ask(`${endpoint}?ordem=${first}`,200);
    assert.equal(charged.amount,207.25);
    assert.equal(charged.kind,"Recebimento");
    assert.equal((await admin.ask(`${endpoint}/ordem/${first}`,200,"POST",{})).id,charged.id);
    assert.ok((await admin.ask(web+`/ordens?id=${first}`,200)).includes("Abrir cobrança vinculada"));

    const manual={operation:randomUUID(),clientId:operation.clientUnit,orderId:first,kind:"Despesa",description:"Despesa QA "+stamp,
        dueOn:operation.due,amount:79.25};
    const newExpense=page+`/novo?ordem=${first}`;
    await admin.form(newExpense,{ordem:first,"Input.OrderId":first,"Input.Operation":manual.operation,"Input.ClientId":manual.clientId,
        "Input.Kind":manual.kind,"Input.Description":manual.description,"Input.DueOn":manual.dueOn,"Input.Amount":"79,25"});
    const expensePath=endpoint+"/"+manual.operation;
    const expensePage=page+"/"+manual.operation;
    assert.equal((await admin.ask(expensePath,200)).bill.amount,79.25);
    assert.deepEqual(editableFields(await admin.ask(newExpense,200)),editableFields(await admin.ask(expensePage+"/editar",200)));
    await admin.ask(expensePath,204,"PUT",{...manual,amount:80,version:1});
    assert.equal((await admin.ask(expensePath,200)).bill.amount,80);

    const pay={operation:randomUUID(),version:1,date:today,amount:35.25,method:"Pix",note:"Transação fictícia"};
    const {id:payment}=await admin.ask(path+"/baixas",200,"POST",pay);
    assert.equal((await admin.ask(path+"/baixas",200,"POST",pay)).id,payment);
    let state=(await admin.ask(path,200));
    assert.equal(state.bill.status,"Parcial");
    assert.equal(state.bill.balance,100);
    assert.match(state.payments[0].number,/^[A-Z]{2}\d{3}$/);
    const pdf=await admin.ask(`${page}/${monthly}?formato=pdf&baixa=${payment}`,200);
    assert.ok(pdf.startsWith("%PDF") && pdf.includes(state.payments[0].number));
    await admin.ask(path+"/situacao",400,"POST",{version:2,cancel:true,reason:"QA"});
    const reversing={operation:randomUUID(),version:2,reason:"Reversão de teste"};
    await admin.ask(`${path}/baixas/${payment}/estornar`,200,"POST",reversing);
    await admin.ask(`${path}/baixas/${payment}/estornar`,200,"POST",reversing);
    state=await admin.ask(path,200);
    assert.equal(state.payments.length,2);
    assert.equal(state.bill.balance,135.25);
    await admin.ask(path+"/situacao",204,"POST",{version:3,cancel:true,reason:"Ajuste de teste"});
    assert.equal((await admin.ask(path,200)).bill.status,"Cancelado");
    assert.equal((await admin.ask(monthApi,200,"POST",{due:firstDay})).id,monthly);
    await admin.ask(path+"/situacao",204,"POST",{version:4,cancel:false});
    const csv=await admin.ask(`${page}?contrato=${contract.operation}&formato=csv`,200);
    assert.ok(csv.includes("135,25") && csv.includes("200,85") && csv.trim().split(/\r?\n/).length===3);

    const past=new Date(Date.now()-12*86400000).toISOString().slice(0,10);
    const auto={...contract,operation:randomUUID(),name:"Mensalidade automática QA "+stamp,startsOn:past,endsOn:past,
        billingDay:Number(past.slice(-2)),automaticBilling:true};
    await admin.ask(api+"/contratos",201,"POST",auto);
    let generated=[];
    for (let index=0;index<40;index++) {
        generated=await admin.ask(`${endpoint}?contrato=${auto.operation}`,200);
        if (generated.length) break;
        await new Promise(resolve=>setTimeout(resolve,300));
    }
    assert.equal(generated.length,1,JSON.stringify(await admin.ask(`${api}/contratos/${auto.operation}/mensalidade`,200)));
    assert.equal(generated[0].automatic,true);
    assert.equal(generated[0].dueOn,past);
    assert.equal((await admin.ask(`${api}/contratos/${auto.operation}/mensalidade`,200)).state,"Fora da vigência");
    console.log("climatizacao · mensalidades manual e automática, vigência, cobrança da ordem, despesa, baixa, estorno, PDF e isolamento conferidos");
}

const directoryExamples = new Map();
function pestDate(offset = 0) {
    return new Intl.DateTimeFormat("sv",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"})
        .format(new Date(Date.now()+offset*86400000));
}

async function seedPestMaterial(admin, api, client, stamp, opening = 3.5, expiresOn = pestDate(15)) {
    const catalog = await admin.ask(api+"/cadastros",201,"POST",{code:"PROD-"+stamp,name:"Produto fictício "+stamp,detail:"Referência de teste"});
    const stock = api+"/produtos/lotes";
    const input = {product:catalog.id,batch:"REF-"+stamp,depot:"Depósito QA",unit:"L",supplier:"Fornecedor fictício",expiresOn,
        opening,operation:randomUUID()};
    const {id} = await admin.ask(stock,201,"POST",input);
    const path = stock+"/"+id;
    const {item:lot} = await admin.ask(path,200);
    const assets = api+"/areas-pragas";
    const {id:area} = await admin.ask(assets,201,"POST",{client,category:"Área atendida",name:"Setor "+stamp,reference:"A-"+stamp});
    const {id:point} = await admin.ask(assets,201,"POST",{client,category:"Ponto de monitoramento",name:"Ponto "+stamp,reference:"P-"+stamp,area});
    const {item} = await admin.ask(assets+"/"+point,200);
    return {catalog,stock,input,id,path,lot,point:item};
}

function pestApplicationValues(source, quantity = "1,25") {
    return {lote:source.lot.code,ponto_manejo:source.point.code,quantidade:quantity,data_aplicacao:pestDate(),
        metodo_registrado:"Método de teste",observacoes_aplicacao:"Observação fictícia"};
}

async function advanceToPestApplication(admin, api, customer, assigned, due, stamp) {
    const {id} = await admin.ask(api+"/ordens",201,"POST",{title:"Aplicação "+stamp,clientUnit:customer,assigned,due});
    const path = api+"/ordens/"+id;
    for (const [stage,values] of [
        ["oportunidades",{local:"Edifício de teste",alvo:"Praga de exemplo"}],
        ["orcamentos",{valor:"10",aceito:"true"}],
        ["contratos",{contrato:"Contrato fictício",frequencia:"10"}],
        ["visitas",{visita:due,parada:"1"}],
        ["ordens",{area:"Setor de teste",metodo:"Registro de teste"}]
    ]) {
        const state = await admin.ask(path,200);
        assert.equal(state.next.key,stage);
        await admin.ask(path+"/eventos",200,"POST",{operationId:randomUUID(),version:state.order.version,stage,values});
    }
    const view = await admin.ask(path,200);
    assert.equal(view.next.key,"aplicacoes");
    return {id,path,view};
}

async function checkPestStock(web, api, stamp, due) {
    const tech = new Client();
    const field = await tech.authenticate("dedetizacao","tecnico","Tonni-Demo!2026");
    const admin = new Client();
    const context = await admin.authenticate("dedetizacao");
    const branch = field.current;
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const outside = context.units.find(unit=>unit.companyId!==branch.companyId);
    const other = context.units.find(unit=>unit.companyId===branch.companyId && unit.branchId!==branch.branchId);
    const scope = unit => ({"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    const customer = (await admin.ask(api+"/clientes",200))[0].localId;
    const {id:otherClient} = await admin.ask(api+"/clientes",201,"POST",{name:"Outro cliente estoque "+stamp,address:"Endereço fictício",contact:"QA"});
    const assigned = (await admin.ask(web+"/ordens/novo",200)).match(/<option value="([0-9a-f-]{36})">Marina Souza<\/option>/i)?.[1];
    assert.ok(assigned);
    const stock = await seedPestMaterial(admin,api,customer,stamp);
    const expired = await seedPestMaterial(admin,api,otherClient,stamp+"-venc",1,pestDate(-1));
    const {path,id,lot,input,catalog} = stock;
    const page = web+"/produtos/"+id;
    assert.match(lot.code,/^[A-Z]{2}\d{3}$/);
    assert.equal((await admin.ask(stock.stock,201,"POST",input)).id,id);
    await admin.ask(stock.stock,400,"POST",{...input,operation:randomUUID()});
    await tech.ask(stock.stock,403,"POST",{...input,operation:randomUUID()});
    assert.ok((await admin.ask(web+"/cadastros?id="+catalog.id,200)).includes(web+"/produtos/novo?produto="+catalog.id));
    const form = await admin.ask(web+"/produtos/novo?produto="+catalog.id,200);
    const edit = await admin.ask(page+"/editar",200);
    assert.deepEqual(editableFields(form).filter(name=>name!=="OpeningText"),editableFields(edit));
    const {opening,...fields} = input;
    await admin.ask(path,204,"PUT",{...fields,supplier:"Fornecedor revisado",version:lot.record.version});
    await admin.ask(path,409,"PUT",{...fields,version:lot.record.version});
    await admin.ask(path+"/situacao",400,"POST",{active:false,version:lot.record.version+1});
    const product = await admin.ask(api+"/cadastros/"+catalog.id,200);
    await admin.ask(api+"/cadastros/"+catalog.id+"?version="+product.version,400,"DELETE");
    const initial = (await admin.ask(path,200)).item.record;
    const entry = {kind:"Entrada",quantity:0.5,reason:"Reposição fictícia",operation:randomUUID(),version:initial.version};
    assert.deepEqual(await admin.ask(path+"/movimentos/previa",200,"POST",entry),{before:3.5,change:0.5,after:4});
    const move = await admin.ask(path+"/movimentos",200,"POST",entry);
    assert.deepEqual(await admin.ask(path+"/movimentos",200,"POST",entry),move);
    await admin.ask(path+"/movimentos",409,"POST",{...entry,quantity:1});
    assert.equal((await admin.ask(path,200)).item.record.balance,4);

    const upload = new FormData();
    const pdf = "%PDF-1.4\nFicha de referência fictícia\n%%EOF\n";
    upload.set("arquivo",new Blob([pdf],{type:"application/pdf"}),"referencia-qa.pdf");
    const filePath = path+"/arquivos?version="+(await admin.ask(path,200)).item.record.version+"&operation="+randomUUID();
    const bad = new FormData();
    bad.set("arquivo",new Blob(["Formato inválido"]),"referencia-qa.pdf");
    await admin.ask(filePath,400,"POST",bad);
    const file = await admin.ask(filePath,201,"POST",upload);
    assert.equal((await admin.ask(filePath,201,"POST",upload)).id,file.id);
    assert.equal(await tech.ask(path+"/arquivos/"+file.id,200),pdf);
    for (const unit of [outside,other]) {
        await admin.ask(path,404,"GET",undefined,scope(unit));
        await admin.ask(path+"/arquivos/"+file.id,404,"GET",undefined,scope(unit));
    }
    assert.ok((await admin.ask(stock.stock+"?q="+expired.lot.code+"&vencidos=true",200)).rows.some(row=>row.record.id===expired.id));

    const first = await advanceToPestApplication(admin,api,customer,assigned,due,stamp+"-a");
    const second = await advanceToPestApplication(admin,api,customer,assigned,due,stamp+"-b");
    const previewRoute = stock.stock+"/previa-aplicacao";
    const previewInput = {order:first.id,lot:lot.code,point:stock.point.code,quantity:"2,5",day:pestDate()};
    const preview = await tech.ask(previewRoute,200,"POST",previewInput);
    assert.deepEqual([preview.batch,preview.balance,preview.quantity,preview.problem],[input.batch,4,2.5,null]);
    const expiredPreview = await tech.ask(previewRoute,200,"POST",{...previewInput,lot:expired.lot.code,quantity:"1"});
    assert.match(expiredPreview.problem,/vencido/);
    await tech.ask(previewRoute,400,"POST",{...previewInput,point:expired.point.code});
    const formValues = Object.fromEntries(Object.entries(pestApplicationValues(stock,"2.5")).map(([key,value])=>["field_"+key,value]));
    const stagePage = web+"/operacao/aplicacoes/"+first.id;
    assert.match(await tech.form(stagePage+"?handler=Prever",{...formValues,operation:randomUUID()},200,stagePage),/Lote e saldo conferidos/);
    const send = order => api+"/campo/"+order.id+"/sincronizar";
    const command = order => ({stage:"aplicacoes",operationId:randomUUID(),version:order.view.order.version,values:pestApplicationValues(stock,"2,5"),
        files:{evidencia_aplicacao:{name:"registro-qa.pdf",content:Buffer.from(pdf).toString("base64")}}});
    const rejected = command(first);
    await tech.ask(send(first),400,"POST",{...rejected,values:{...rejected.values,lote:expired.lot.code}});
    await tech.ask(send(first),400,"POST",{...rejected,values:{...rejected.values,evidencia_aplicacao:"texto.jpg"}});
    const requests = [first,second].map(order=>({order,operation:command(order)}));
    const results = await Promise.all(requests.map(({order,operation})=>tech.ask(send(order),[200,400],"POST",operation)));
    const accepted = results.findIndex(result=>result.order);
    assert.equal(results.filter(result=>result.order).length,1);
    const winner = requests[accepted];
    assert.equal((await tech.ask(send(winner.order),200,"POST",winner.operation)).repeated,true);
    await tech.ask(send(winner.order),409,"POST",{...winner.operation,values:{...winner.operation.values,quantidade:"1"}});
    const loser = requests[1-accepted].order;
    assert.equal((await tech.ask(loser.path,200)).order.version,loser.view.order.version);
    const ledger = await tech.ask(path,200);
    assert.equal(ledger.item.record.balance,1.5);
    assert.equal(ledger.history.length,1);
    assert.equal(ledger.history[0].movement.orderId,winner.order.id);
    assert.equal(ledger.history[0].movement.quantity,-2.5);
    assert.equal(ledger.history[0].movement.pointId,stock.point.record.id);
    const saved = await tech.ask(winner.order.path,200);
    const application = saved.history.find(row=>row.stage==="aplicacoes");
    const snapshot = JSON.parse(application.values);
    assert.equal(snapshot.lote_fornecedor,input.batch);
    assert.equal(snapshot.produto,stock.lot.product);
    assert.equal(snapshot.tecnico_aplicacao,"Marina Souza");
    assert.equal(await tech.ask(winner.order.path+"/arquivos/"+application.id+"/evidencia_aplicacao",200),pdf);
    await admin.ask(winner.order.path+"/arquivos/"+application.id+"/evidencia_aplicacao",404,"GET",undefined,scope(outside));
    assert.match(await tech.ask(web+"/operacao/aplicacoes/"+winner.order.id,200),/Consultar lote utilizado/);

    const rules = api+"/configuracao/aprovacoes";
    const original = await admin.ask(rules,200);
    const {id:rule} = await admin.ask(rules,201,"POST",{name:"Aprovar lote "+stamp,stage:"aplicacoes",approver:"Administrador da filial",
        condition:"Valor igual",field:"lote",value:lot.code,version:original.version});
    try {
        const pending = await advanceToPestApplication(admin,api,customer,assigned,due,stamp+"-rev");
        const expected = {...command(pending),values:pestApplicationValues(stock,"1")};
        const requested = await tech.ask(send(pending),200,"POST",expected);
        assert.equal(requested.awaitingApproval,true);
        assert.equal((await admin.ask(path,200)).item.record.balance,1.5);
        const review = (await admin.ask(pending.path,200)).approvals.find(item=>item.pending);
        const decision = pending.path+"/aprovacoes/"+review.id+"/decisao";
        const approve = {approve:true,version:requested.version,note:"Conferência QA"};
        await admin.ask(decision,200,"POST",approve);
        assert.equal((await admin.ask(decision,200,"POST",approve)).repeated,true);
        const synchronized = await tech.ask(send(pending),200,"POST",expected);
        assert.equal(synchronized.repeated,true);
        assert.equal(synchronized.awaitingApproval,false);
        assert.equal((await admin.ask(path,200)).item.record.balance,0.5);
    } finally {
        const current = await admin.ask(rules,200);
        await admin.ask(rules+"/"+rule+"/situacao",204,"POST",{active:false,version:current.version});
    }
    console.log("dedetizacao · estoque por lote, prévias, arquivo, aplicação offline, concorrência, aprovação e histórico");
    return { order: winner.order.id, lot: id, batch: input.batch, unit: input.unit };
}

async function checkPestVisits(web, api, stamp, due) {
    const tech = new Client();
    const technician = await tech.authenticate("dedetizacao","tecnico","Tonni-Demo!2026");
    const admin = new Client();
    const context = await admin.authenticate("dedetizacao");
    const branch = technician.current;
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const outside = context.units.find(unit=>unit.companyId!==branch.companyId);
    const differentBranch = context.units.find(unit=>unit.companyId===branch.companyId && unit.branchId!==branch.branchId);
    const headers = unit => ({"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    const customer = (await admin.ask(api+"/clientes",200))[0].localId;
    const assigned = (await admin.ask(web+"/ordens/novo",200)).match(/<option value="([0-9a-f-]{36})">Marina Souza<\/option>/i)?.[1];
    assert.ok(assigned && outside && differentBranch);
    const agenda = api+"/visitas", today = pestDate();
    const local = new Intl.DateTimeFormat("sv",{timeZone:"America/Sao_Paulo",hour:"2-digit",minute:"2-digit",hourCycle:"h23"});
    const minute = value => { const [h,m] = value.split(":").map(Number); return h*60 + m; };
    const freeFor = async day => {
        const planned = await admin.ask(agenda+"?de="+day+"&ate="+day+"&tecnico="+assigned,200);
        const blocked = planned.rows.filter(row=>!row.visit.cancelled).map(row=>[minute(local.format(new Date(row.visit.starts))),minute(local.format(new Date(row.visit.ends)))]);
        return Array.from({length:70},(_,index)=>index*20).filter(start=>blocked.every(([a,b])=>start+15<=a || start>=b));
    };
    const free = await freeFor(today);
    assert.ok(free.length>=3,"A agenda de teste precisa de três horários disponíveis.");
    const time = value => String(Math.floor(value/60)).padStart(2,"0")+":"+String(value%60).padStart(2,"0");
    const input = {operation:randomUUID(),kind:"Atendimento",client:customer,technician:assigned,site:"Recepção visita "+stamp,
        day:today,time:time(free[0]),minutes:15,reason:"Vistoria fictícia"};
    const {id} = await admin.ask(agenda,201,"POST",input);
    assert.equal((await admin.ask(agenda,201,"POST",input)).id,id);
    await admin.ask(agenda,409,"POST",{...input,operation:randomUUID()});
    await tech.ask(agenda,403,"POST",{...input,operation:randomUUID()});
    const path = agenda+"/"+id;
    let detail = await tech.ask(path,200);
    const source = detail.item.visit;
    const order = source.orderId;
    const orderPath = api+"/ordens/"+order;
    assert.match(detail.item.code,/^[A-Z]{2}\d{3}$/);
    const orderInfo = (await admin.ask(orderPath,200)).order;
    assert.equal(orderInfo.assignedId,assigned);
    await admin.ask(orderPath+"?version="+orderInfo.version,400,"DELETE");
    await admin.ask(orderPath,400,"PUT",{title:orderInfo.title,clientUnit:customer,assigned,due,version:orderInfo.version});
    for (const unit of [outside,differentBranch]) {
        await admin.ask(path,404,"GET",undefined,headers(unit));
        assert.equal((await admin.ask(agenda+"?ordem="+order,200,"GET",undefined,headers(unit))).rows.length,0);
    }
    const editInput = {...input,order,time:time(free[1]),version:source.version};
    await admin.ask(path,204,"PUT",editInput);
    await admin.ask(path,409,"PUT",editInput);
    const agendaPage = web+"/visitas?data="+today;
    const detailPage = web+"/visitas/"+id;
    for (const mode of ["Dia","Semana","Mês","Lista","Por situação"]) {
        assert.ok((await admin.ask(agendaPage+"&modo="+encodeURIComponent(mode)+"&ordem="+order,200)).includes(detail.item.code));
    }
    assert.deepEqual(editableFields(await admin.ask(web+"/visitas/novo?ordem="+order,200)),
        editableFields(await admin.ask(detailPage+"/editar",200)));
    const material = await seedPestMaterial(admin,api,customer,stamp+"-visit");
    for (const [stage,values] of [
        ["oportunidades",{local:input.site,alvo:"Inspeção fictícia"}],["orcamentos",{valor:"10",aceito:"true"}],
        ["contratos",{contrato:"QA-"+stamp,frequencia:"10"}],["visitas",{parada:"1"}],["ordens",{area:"Recepção",metodo:"Visita"}],
        ["aplicacoes",pestApplicationValues(material)],["certificados",{responsavel:"Responsável fictício",validade:due}]
    ]) {
        const state = await admin.ask(orderPath,200);
        const command = {operationId:randomUUID(),version:state.order.version,stage,values};
        if (stage==="visitas") {
            const stagePage = web+"/operacao/visitas/"+order;
            assert.ok((await admin.ask(stagePage,200)).includes(detailPage));
            await admin.ask(orderPath+"/eventos",400,"POST",{...command,values:{...values,visita:pestDate(5)}});
        }
        await admin.ask(orderPath+"/eventos",200,"POST",command);
    }
    const returnForm = web+"/retornos/novo?ordem="+order;
    assert.ok((await admin.ask(web+"/ordens/"+order,200)).includes(returnForm));
    const origin = await admin.ask(agenda+"/origem/"+order,200);
    assert.equal(origin.interval,10);
    assert.equal(origin.canBookReturn,true);
    const inspection = await tech.ask(api+"/mip",201,"POST",{point:material.point.record.id,order,observed:"Registro fictício",inspectedOn:today,
        evidence:"Baixo",action:"Resultado preservado "+stamp,operation:randomUUID()});
    const record = (await tech.ask(api+"/mip/"+inspection.id,200)).record;
    await tech.ask(api+"/mip/"+inspection.id+"/situacao",204,"POST",{version:record.version,status:"Registrada"});
    const revisit = {...input,kind:"Retorno",order,operation:randomUUID(),time:time(free[2]),inspection:inspection.id,reason:"Conferência da intervenção"};
    const {id:visit} = await admin.ask(agenda,201,"POST",revisit);
    const revisitPath = agenda+"/"+visit, revisitPage = web+"/retornos/"+visit;
    detail = await tech.ask(revisitPath,200);
    assert.equal(detail.item.visit.previousResult,"Resultado preservado "+stamp);
    assert.ok((await admin.ask(web+"/retornos?ordem="+order,200)).includes(revisitPage));
    const state = await admin.ask(orderPath,200);
    const command = {operationId:randomUUID(),version:state.order.version,stage:"retornos",values:{}};
    await admin.ask(orderPath+"/eventos",200,"POST",command);
    const result = (await admin.ask(orderPath,200)).history.find(entry=>entry.stage==="retornos");
    assert.equal(JSON.parse(result.values).data,today);
    await tech.ask(revisitPath+"/cancelar",403,"POST",{version:detail.item.visit.version,note:"Teste"});
    const start = new Date(detail.item.visit.starts);
    if (start < new Date()) {
        await tech.ask(revisitPath+"/concluir",204,"POST",{version:detail.item.visit.version,note:"Resultado da revisita "+stamp});
        detail = await tech.ask(revisitPath,200);
        assert.equal(detail.item.status,"Realizada");
        assert.equal(detail.item.visit.result,"Resultado da revisita "+stamp);
        const nextForm = web+"/retornos/novo?ordem="+order+"&anterior="+visit;
        assert.ok((await admin.ask(revisitPage,200)).includes("Agendar próxima pelo contrato"));
        assert.ok((await admin.ask(nextForm,200)).includes(pestDate(10)));
        const nextDay = pestDate(10);
        const [available] = await freeFor(nextDay);
        assert.notEqual(available,undefined,"A próxima visita precisa de um horário disponível.");
        const proposed = {...revisit,kind:"Visita recorrente",day:nextDay,time:time(available),operation:randomUUID(),previous:visit};
        const next = await admin.ask(agenda,201,"POST",proposed);
        assert.equal((await admin.ask(agenda+"/"+next.id,200)).item.visit.previousId,visit);
        await admin.ask(agenda,409,"POST",{...proposed,day:pestDate(11),operation:randomUUID()});
    } else {
        await tech.ask(revisitPath+"/concluir",400,"POST",{version:detail.item.visit.version,note:"Visita futura"});
    }
    const chosen = (await admin.ask(path,200)).item.visit;
    await admin.ask(path+"/cancelar",204,"POST",{version:chosen.version,note:"Solicitação do cliente"});
    assert.equal((await admin.ask(path,200)).item.status,"Cancelada");
    console.log("dedetizacao · agenda, conflito de horário, ordem, retorno com MIP e histórico");
    return {admin,tech,order,customer,assigned,visit,revisit,freeFor,time,scope:headers(outside),otherBranch:headers(differentBranch)};
}

async function checkPestReceivables(web, api, fixture, stamp) {
    const {admin,tech,order,customer,assigned,visit,revisit,freeFor,time,scope,otherBranch} = fixture;
    const today = pestDate(), overdue = pestDate(-45), directory = api+"/contas-a-receber", orderPath = api+"/ordens/"+order;
    const report = async () => (await admin.ask(api+"/relatorios?from="+today+"&to="+today,200))[0].revenue;
    const before = await report();
    const schema = process.env.TONNI_QA_PEST_SCHEMA;
    let month = today.slice(0,7)+"-01", query;
    if (schema) {
        assert.match(schema,/^tonni_qa_[a-z0-9_]+$/);
        assert.ok(new RegExp("(?:^|;)Database="+schema+"(?:;|$)","i").test(process.env.TONNI_QA_AUTH_DATABASE ?? ""));
        const mysql=process.env.TONNI_QA_PEST_MYSQL ?? "mysql";
        query = sql => execFileSync(mysql,["--host=127.0.0.1","--user=root","--batch","--skip-column-names",schema],
            {input:sql,encoding:"utf8",windowsHide:true}).trim();
        const [year,index]=today.split("-").map(Number);
        month=new Date(Date.UTC(year,index-2,1)).toISOString().slice(0,10);
        const initialMonth=new Date(Date.UTC(year,index-3,1)).toISOString().slice(0,7);
        for (const id of [order,visit]) assert.match(id,/^[0-9a-f-]{36}$/);
        query(`UPDATE dedetizacao_ordem_evento SET created='${initialMonth}-05 14:00:00' WHERE order_id='${order}' AND stage='certificados';
            UPDATE dedetizacao_manejo_visita SET starts='${initialMonth}-06 14:00:00',ends='${initialMonth}-06 14:15:00' WHERE id='${visit}' AND order_id='${order}';`);
    }
    const state = await admin.ask(orderPath,200);
    const action = {operationId:randomUUID(),version:state.order.version,stage:"recebiveis",values:{valor:"75.25",vencimento:overdue,meio:"Pix"}};
    await tech.ask(orderPath+"/eventos",403,"POST",action);
    const completed = await admin.ask(orderPath+"/eventos",200,"POST",action);
    assert.equal(completed.completed,true);
    assert.equal((await admin.ask(orderPath+"/eventos",200,"POST",action)).repeated,true);
    const items = await admin.ask(directory+"?q="+stamp,200);
    assert.equal(items.length,1);
    const title = items[0], path = directory+"/"+title.id;
    assert.match(title.number,/^[A-Z]{2}\d{3}$/);
    assert.equal(title.orderId,order);
    assert.equal(title.origin.contract,"QA-"+stamp);
    assert.equal(title.origin.period,title.origin.servedOn.slice(0,7)+"-01");
    assert.equal(title.daysLate,45);
    assert.equal(title.expectedMethod,"Pix");
    assert.equal(await report(),before+75.25);
    await tech.ask(path,403);
    for (const headers of [scope,otherBranch]) {
        await admin.ask(path,404,"GET",undefined,headers);
        assert.equal((await admin.ask(directory+"/inadimplencia?q="+stamp,200,"GET",undefined,headers)).items.length,0);
    }
    assert.ok((await admin.ask(web+"/operacao/recebiveis/"+order,200)).includes("/contas-a-receber/"+title.id));
    assert.equal((await admin.ask(directory+"/ordem/"+order,200,"POST",{})).id,title.id);
    const agingPath = directory+"/inadimplencia?q="+stamp+"&inicio="+overdue+"&fim="+overdue+"&categoria="+encodeURIComponent("Contrato recorrente");
    const aging = await admin.ask(agingPath,200);
    assert.deepEqual(aging.items.map(item=>[item.id,item.daysLate,item.balance]),[[title.id,45,75.25]]);
    assert.deepEqual(aging.bands[1],{name:"31 a 60 dias",count:1,balance:75.25});
    assert.match(await admin.ask(web+"/inadimplencia?q="+stamp,200),/31 a 60 dias/);
    const csv = await admin.ask(web+"/inadimplencia?formato=csv&q="+stamp,200);
    assert.ok(csv.includes(title.number) && csv.includes("Dias em atraso") && csv.includes("75,25"));
    const pay = {operation:randomUUID(),version:title.version,receivedOn:today,amount:25.25,method:"Pix",reference:"Teste de baixa"};
    const preview = await admin.ask(path+"/baixas/previa",200,"POST",pay);
    assert.equal(preview.remainingBalance,50);
    assert.equal((await admin.ask(path,200)).payments.length,0);
    await admin.ask(path+"/baixas/previa",400,"POST",{...pay,amount:76});
    const paid = await admin.ask(path+"/baixas",201,"POST",pay);
    assert.equal((await admin.ask(path+"/baixas",200,"POST",pay)).repeated,true);
    assert.equal((await admin.ask(agingPath,200)).bands[1].balance,50);
    const receiptPath = path+"/baixas/"+paid.id+"/recibo";
    assert.match(await admin.ask(receiptPath,200),/^%PDF/);
    await admin.ask(receiptPath,404,"GET",undefined,otherBranch);
    let current = (await admin.ask(path,200)).header;
    await admin.ask(path+"/cancelar",400,"POST",{version:current.version,reason:"Atendimento encerrado"});
    await admin.ask(path+"/baixas/"+paid.id+"/estornar",201,"POST",{operation:randomUUID(),version:current.version,reason:"Estorno de teste"});
    assert.equal((await admin.ask(agingPath,200)).bands[1].balance,75.25);
    current=(await admin.ask(path,200)).header;
    await admin.ask(path+"/cancelar",204,"POST",{version:current.version,reason:"Faturamento suspenso"});
    assert.equal((await admin.ask(agingPath,200)).items.length,0);
    assert.equal(await report(),before);
    current=(await admin.ask(path,200)).header;
    await admin.ask(path+"/restaurar",204,"POST",{version:current.version});
    assert.equal(await report(),before+75.25);

    const input = {clientUnitId:customer,contractOrder:order,period:month,operation:randomUUID(),description:"Recorrência QA "+stamp,
        reference:"Competência fictícia",expectedMethod:"Pix",issuedOn:today,dueOn:pestDate(5),amount:120.5};
    if (query) {
        let prior = (await admin.ask(api+"/visitas/"+visit,200)).item.visit;
        if (!prior.completed) {
            await admin.ask(api+"/visitas/"+visit+"/concluir",204,"POST",{version:prior.version,note:"Retorno histórico fictício"});
            prior=(await admin.ask(api+"/visitas/"+visit,200)).item.visit;
        }
        assert.ok(prior.completed);
        let related = (await admin.ask(api+"/visitas/"+visit,200)).related.find(entry=>entry.visit.previousId===visit);
        if (!related) {
            const day = pestDate(20);
            const [available] = await freeFor(day);
            assert.notEqual(available,undefined,"A recorrência de teste precisa de horário disponível.");
            const plan={...revisit,order,client:customer,technician:assigned,inspection:null,kind:"Visita recorrente",previous:visit,
                day,time:time(available),operation:randomUUID(),reason:"Recorrência fictícia"};
            const created=await admin.ask(api+"/visitas",201,"POST",plan);
            related=(await admin.ask(api+"/visitas/"+created.id,200)).item;
        }
        const recurrence=related.visit.id;
        assert.match(recurrence,/^[0-9a-f-]{36}$/);
        const appointment=month.slice(0,7)+"-10";
        query(`UPDATE dedetizacao_manejo_visita SET starts='${appointment} 14:00:00',ends='${appointment} 14:15:00' WHERE id='${recurrence}' AND order_id='${order}';`);
        await admin.ask(directory,400,"POST",input);
        await admin.ask(api+"/visitas/"+recurrence+"/concluir",204,"POST",{version:related.visit.version,note:"Serviço recorrente demonstrado"});
        const visitPage=web+"/visitas/"+recurrence;
        const form=web+"/contas-a-receber/nova?visita="+recurrence;
        assert.ok((await admin.ask(visitPage,200)).includes(form));
        assert.ok((await admin.ask(directory+"/contratos",200)).some(row=>row.id===order));
        const formHtml=await admin.ask(form,200);
        assert.ok(formHtml.includes(month.slice(0,7)) && formHtml.includes("QA-"+stamp));
        const formOp = formHtml.match(/name="Operation"[^>]*value="([0-9a-f-]{36})"/)?.[1];
        assert.ok(formOp);
        await admin.form(form,{Operation:formOp,ClientUnitId:customer,ContractOrder:order,Period:month.slice(0,7),Description:input.description,
            Reference:input.reference,ExpectedMethod:input.expectedMethod,IssuedOn:input.issuedOn,DueOn:input.dueOn,Amount:"120,50"});
        const [{id}] = await admin.ask(directory+"?q="+encodeURIComponent(input.description),200);
        assert.equal((await admin.ask(directory,201,"POST",{...input,visit:recurrence,operation:formOp})).id,id);
        await admin.ask(directory,409,"POST",input);
        const saved=(await admin.ask(directory+"/"+id,200)).header;
        assert.equal(saved.origin.period,month);
        assert.equal(saved.origin.visit,recurrence);
        assert.equal(saved.orderId,null);
        assert.ok((await admin.ask(visitPage,200)).includes("/contas-a-receber/"+id));
        assert.equal(await report(),before+195.75);
        const edit=web+"/contas-a-receber/"+id+"/editar";
        assert.deepEqual(editableFields(formHtml),editableFields(await admin.ask(edit,200)));
        await admin.ask(directory+"/"+id,204,"PUT",{...input,amount:130,version:saved.version});
        assert.equal(await report(),before+205.25);
    } else await admin.ask(directory,409,"POST",input);
    console.log("dedetizacao · título da ordem, competência, autorização, prévia, baixa, recibo, estorno, inadimplência e relatório conferidos");
    return title.id;
}

async function checkPestExpenses(web, api, fixture, receipt, stamp) {
    const {admin,tech,order,scope,otherBranch} = fixture;
    const base = api+"/financeiro", page = web+"/financeiro", today = pestDate();
    const origin = page+"/novo?ordem="+order+"&voltar=ordem";
    assert.ok((await admin.ask(web+"/ordens/"+order,200)).includes("Nova despesa da ordem"));
    const form = await admin.ask(origin,200);
    assert.ok(form.includes("Ordem de origem") && form.includes("Comprovante"));
    const marker = "Despesa QA "+stamp;
    const input = {operation:randomUUID(),kind:"Reembolso",payee:"Equipe da filial",description:marker,
        reference:"Despesa fictícia",issuedOn:today,dueOn:pestDate(2),amount:190.25,orderId:order};
    const attach = (data, contents, name) => {
        const body = new FormData();
        body.set("dados",JSON.stringify(data));
        body.set("comprovante",new Blob([contents],{type:"application/pdf"}),name);
        return body;
    };
    const payload = "%PDF-1.4\nComprovante ficticio de reembolso\n%%EOF\n";
    await admin.ask(base,400,"POST",attach(input,"Arquivo inválido","comprovante.pdf"));
    await tech.ask(base,403,"POST",input);
    await admin.ask(base,400,"POST",{...input,issuedOn:pestDate(1)});
    const {id} = await admin.ask(base,201,"POST",attach(input,payload,"comprovante-qa.pdf"));
    assert.equal((await admin.ask(base,201,"POST",attach(input,payload,"comprovante-qa.pdf"))).id,id);
    const detail = base+"/"+id, detailPage = page+"/"+id;
    let saved = await admin.ask(detail,200);
    assert.match(saved.row.code,/^[A-Z]{2}\d{3}$/);
    assert.equal(saved.source.orderId,order);
    assert.equal(saved.row.balance,190.25);
    assert.equal(saved.files.length,1);
    const filePath = detail+"/comprovantes/"+saved.files[0].id;
    assert.equal(await admin.ask(filePath,200),payload);
    assert.deepEqual(editableFields(form),editableFields(await admin.ask(detailPage+"/editar",200)));
    await tech.ask(filePath,403);
    await new Client().ask(filePath,401);
    for (const other of [scope,otherBranch]) {
        await admin.ask(detail,404,"GET",undefined,other);
        await admin.ask(filePath,404,"GET",undefined,other);
        assert.equal((await admin.ask(base+"?q="+stamp,200,"GET",undefined,other)).rows.length,0);
        await admin.ask(base,404,"POST",{...input,operation:randomUUID()},other);
    }
    const revised = {...input,amount:200.25,reference:"Versão conferida",version:saved.row.version};
    const updated = "%PDF-1.4\nComprovante ficticio revisado\n%%EOF\n";
    await admin.ask(detail,204,"PUT",attach(revised,updated,"comprovante-revisado-qa.pdf"));
    await admin.ask(detail,409,"PUT",revised);
    saved=await admin.ask(detail,200);
    assert.deepEqual(saved.files.map(file=>file.name),["comprovante-revisado-qa.pdf","comprovante-qa.pdf"]);
    assert.equal(await admin.ask(filePath,200),payload);
    assert.equal(saved.row.amount,200.25);
    const partial = {operation:randomUUID(),version:saved.row.version,paidOn:today,amount:50.25,method:"Pix",reference:"Baixa QA"};
    await admin.ask(detail+"/pagamentos",400,"POST",{...partial,amount:200.26});
    const duplicate = await Promise.all([admin.ask(detail+"/pagamentos",200,"POST",partial),
        admin.ask(detail+"/pagamentos",200,"POST",partial)]);
    assert.equal(duplicate[0].id,duplicate[1].id);
    await admin.ask(detail+"/pagamentos",409,"POST",{...partial,operation:randomUUID()});
    saved=await admin.ask(detail,200);
    assert.equal(saved.row.balance,150);
    assert.equal(saved.row.status,"Parcial");
    assert.equal(saved.payments.length,1);
    const filter = "?q="+stamp+"&tipo=Reembolso&situacao=Parcial&inicio="+input.dueOn+"&fim="+input.dueOn;
    const list = await admin.ask(base+filter,200);
    assert.deepEqual([list.rows.length,list.amount,list.paid,list.balance],[1,200.25,50.25,150]);
    const csv = await admin.ask(page+filter+"&formato=csv",200);
    assert.ok(csv.includes(marker) && csv.includes('"200,25";"50,25";"150,00";"Parcial"'));
    const xlsx = await admin.ask(page+filter+"&formato=xlsx",200);
    const sheet = officeEntry(xlsx,"xl/worksheets/sheet1.xml");
    assert.ok(sheet.includes(marker) && sheet.includes("<v>200.25</v>") && sheet.includes("<v>50.25</v>")
        && sheet.includes("<v>150.00</v>") && sheet.includes("<t xml:space=\"preserve\">1/1</t>"));
    await tech.ask(page+filter+"&formato=xlsx",403);
    await admin.ask(detail+"/situacao",400,"POST",{cancel:true,version:saved.row.version,reason:"Teste de cancelamento"});
    await admin.ask(detail+"/pagamentos/"+duplicate[0].id+"/estorno",200,"POST",
        {operation:randomUUID(),version:saved.row.version,reason:"Conferência fictícia de estorno"});
    saved=await admin.ask(detail,200);
    assert.equal(saved.row.balance,200.25);
    assert.equal(saved.payments.filter(item=>item.reversed).length,1);
    assert.equal(saved.payments.find(item=>item.reversesId).amount,-50.25);
    await admin.ask(detail+"/situacao",204,"POST",{cancel:true,version:saved.row.version,reason:"Despesa duplicada no teste"});
    saved=await admin.ask(detail,200);
    assert.equal(saved.row.status,"Cancelada");
    assert.equal(saved.row.balance,0);
    assert.equal(saved.cancelReason,"Despesa duplicada no teste");
    await admin.ask(detail+"/situacao",204,"POST",{cancel:false,version:saved.row.version});
    assert.equal((await admin.ask(detail,200)).canEdit,false);

    const receiptPath = api+"/contas-a-receber/"+receipt;
    const receiptPage = web+"/contas-a-receber/"+receipt;
    const receiptHtml = await admin.ask(receiptPage,200);
    assert.ok(receiptHtml.includes("Lançar comissão desta cobrança") && receiptHtml.includes("Comissões desta cobrança"));
    const commissionInput = {...input,kind:"Comissão",description:"Comissão QA "+stamp,amount:25,operation:randomUUID(),receivableId:receipt};
    await admin.ask(base,400,"POST",{...commissionInput,kind:"Conta a pagar"});
    const commissionPage = page+"/novo?cobranca="+receipt+"&voltar=cobranca";
    const commissionForm = await admin.ask(commissionPage,200);
    assert.match(commissionForm,/<h1>Nova comiss(?:ã|&#xE3;)o<\/h1>/i);
    assert.ok(commissionForm.includes("liberado após a quitação"));
    await admin.form(commissionPage,{Operation:commissionInput.operation,Type:"Comissão",Payee:input.payee,Description:commissionInput.description,
        IssuedOn:input.issuedOn,DueOn:input.dueOn,Amount:"25,00"});
    const commissionList = await admin.ask(base+"?cobranca="+receipt,200);
    assert.equal(commissionList.rows.length,1);
    const commission = commissionList.rows[0].id, commissionPath = base+"/"+commission;
    const linkedPage = await admin.ask(page+"?cobranca="+receipt+"&voltar=cobranca",200);
    assert.ok(linkedPage.includes("Comiss") && linkedPage.includes(stamp) && !linkedPage.includes(marker));
    for (const other of [scope,otherBranch]) await admin.ask(base+"?cobranca="+receipt,404,"GET",undefined,other);
    const pending = await admin.ask(commissionPath,200);
    assert.equal(pending.row.status,"Aguardando recebimento");
    assert.equal(pending.source.receivableId,receipt);
    assert.equal((await admin.ask(base+"?q="+stamp+"&situacao="+encodeURIComponent("Aguardando recebimento"),200)).rows[0].id,commission);
    const commissionPay = {...partial,amount:25,version:pending.row.version,operation:randomUUID()};
    await admin.ask(commissionPath+"/pagamentos",400,"POST",commissionPay);
    const title = (await admin.ask(receiptPath,200)).header;
    await admin.ask(receiptPath+"/baixas",201,"POST",{operation:randomUUID(),version:title.version,receivedOn:today,amount:title.balance,method:"Pix"});
    await admin.ask(commissionPath+"/pagamentos",200,"POST",commissionPay);
    assert.equal((await admin.ask(commissionPath,200)).row.status,"Quitada");
    for (const kind of ["Conta a pagar","Custo de produto"]) {
        const item = (await admin.ask(base,201,"POST",{...input,kind,operation:randomUUID()})).id;
        assert.equal((await admin.ask(base+"/"+item,200)).row.kind,kind);
    }
    assert.match(await admin.ask(web+"/auditoria?formato=csv",200),/Baixar comprovante de Dedetiza/);
    console.log("dedetizacao · despesas, comprovantes privados, baixa concorrente, estorno, comissão vinculada, CSV e escopo conferidos");
}

async function checkPestDocuments(web, api, fixture, stamp) {
    const {admin,tech,order,assigned,scope,otherBranch} = fixture;
    const base = api+"/laudos", page = web+"/laudos", native = api+"/ordens/"+order+"/documentos";
    assert.ok((await admin.ask(web+"/ordens/"+order,200)).includes(page+"?ordem="+order));
    const origins = await admin.ask(base+"/origens/"+order,200);
    const inspection = origins.inspections[0];
    assert.ok(inspection && origins.contractReady);
    assert.ok((await admin.ask(web+"/mip/"+inspection.id,200)).includes("Gerar laudo ou termo"));
    const options = (await admin.ask(native,200)).options;
    const stageIds = [];
    for (const kind of ["contrato-servico","certificado-servico"]) {
        const source=options.find(option=>option.definition.key===kind).source;
        stageIds.push((await admin.ask(native,201,"POST",{kind,source})).id);
    }
    const currentLibrary = base+"?ordem="+order;
    const issued = (await admin.ask(currentLibrary,200)).items;
    assert.deepEqual(new Set(issued.map(row=>row.id)),new Set(stageIds));
    assert.ok(issued.every(row=>row.origin==="Emissão da ordem"));
    assert.equal((await tech.ask(currentLibrary,200)).items.some(row=>row.kind==="Contrato"),false);

    const models = api+"/modelos";
    const template = {name:"Laudo QA "+stamp.split("").join("-"),kind:"Relatório",heading:"Laudo {{protocolo}}",body:"Parecer ficticio QA para {{cliente}}."};
    const {id:templateId}=await admin.ask(models+"?publicar=true",201,"POST",template);
    const saved = await admin.ask(models+"/"+templateId+"?revisao=1",200);
    const revision = saved.revision.id;
    const input = {operation:randomUUID(),order,kind:"Laudo",mode:"Gerado no Tonni",responsible:assigned,title:"LAUDO QA "+stamp,
        inspection:inspection.id,revision,notes:"Laudo ficticio de teste"};
    await admin.ask(base,400,"POST",{...input,inspection:randomUUID()});
    const {id} = await admin.ask(base,201,"POST",input);
    const path=base+"/"+id, detailPage=page+"/"+id;
    assert.equal((await admin.ask(base,201,"POST",input)).id,id);
    const entry = await admin.ask(path,200);
    assert.match(entry.code,/^[A-Z]{2}\d{3}$/);
    assert.equal(entry.status,"Rascunho");
    const createForm=await admin.ask(page+"/novo?ordem="+order+"&inspecao="+inspection.id,200);
    assert.deepEqual(editableFields(createForm).filter(name=>name!=="Input.Kind"),editableFields(await admin.ask(detailPage+"/editar",200)));
    const preview=await admin.ask(path+"/previa",200);
    assert.match(preview,/^%PDF-1\.4/);
    assert.match(preview,/Parecer ficticio QA/);
    await admin.ask(path+"/arquivos",404);
    const sourcePath=api+"/mip/"+inspection.id;
    const current=(await admin.ask(sourcePath,200)).record;
    await admin.ask(sourcePath+"/situacao",204,"POST",{version:current.version,status:"Revisada",note:"Parecer revisado antes do registro"});
    await admin.ask(path+"/previa",409);
    await admin.ask(path+"/registrar",409,"POST",{version:1});
    await admin.ask(path,204,"PUT",{...input,version:1});
    await admin.ask(path,409,"PUT",{...input,version:1});
    assert.equal((await admin.ask(path+"/registrar",200,"POST",{version:2})).id,id);
    assert.equal((await admin.ask(path+"/registrar",200,"POST",{version:2})).id,id);
    const final = await admin.ask(path,200);
    assert.equal(final.status,"Registrado");
    assert.equal(final.files.length,1);
    const official=await admin.ask(path+"/arquivos",200);
    assert.match(official,/Parecer revisado antes do registro/);
    assert.ok(!official.includes("para confer"));
    await admin.ask(models+"/"+templateId+"?publicar=true",204,"PUT",{...template,body:"Novo modelo ficticio.",version:saved.template.version});
    assert.equal(await admin.ask(path+"/previa",200),official);
    await admin.ask(path,400,"PUT",{...input,version:final.record.version});
    for (const headers of [scope,otherBranch]) {
        await admin.ask(path,404,"GET",undefined,headers);
        await admin.ask(path+"/arquivos/"+final.files[0].id,404,"GET",undefined,headers);
        assert.equal((await admin.ask(base+"?q="+stamp,200,"GET",undefined,headers)).items.length,0);
    }
    await admin.ask(path+"/situacao",204,"POST",{version:final.record.version,active:false});
    assert.equal((await admin.ask(base+"?q="+encodeURIComponent(entry.code)+"&situacao=Arquivado",200)).items[0].status,"Arquivado");
    assert.equal((await admin.ask(base+"?q="+encodeURIComponent(entry.code),200)).items.length,0);
    assert.equal(await admin.ask(path+"/arquivos",200),official);
    await admin.ask(path+"/situacao",204,"POST",{version:final.record.version+1,active:true});

    const imported={...input,operation:randomUUID(),kind:"Contrato",mode:"Arquivo recebido",title:"Contrato recebido QA "+stamp,
        inspection:null,revision:null,revisionLabel:"Via recebida"};
    await tech.ask(base,403,"POST",imported);
    await admin.ask(base,400,"POST",{...imported,mode:"Gerado no Tonni"});
    const receipt = (await admin.ask(base,201,"POST",imported)).id;
    const receiptPath=base+"/"+receipt;
    await tech.ask(receiptPath,404);
    await admin.ask(receiptPath+"/registrar",400,"POST",{version:1});
    const attach = (version,operation= randomUUID()) => receiptPath+"/arquivos?version="+version+"&operation="+operation;
    const file = (content,name) => {
        const data=new FormData();
        data.set("arquivo",new Blob([content],{type:"application/pdf"}),name);
        return data;
    };
    await admin.ask(attach(1),400,"POST",file("Arquivo inválido","documento.pdf"));
    const first="%PDF-1.4\nVersao um do contrato ficticio\n%%EOF\n", second="%PDF-1.4\nVersao dois do contrato ficticio\n%%EOF\n";
    const upload=attach(1);
    const file1=(await admin.ask(upload,201,"POST",file(first,"contrato-qa.pdf"))).id;
    assert.equal((await admin.ask(upload,201,"POST",file(first,"contrato-qa.pdf"))).id,file1);
    await admin.ask(attach(1),409,"POST",file(second,"contrato-revisto.pdf"));
    await admin.ask(attach(2),201,"POST",file(second,"contrato-revisto.pdf"));
    assert.equal(await admin.ask(receiptPath+"/previa",200),second);
    await admin.ask(receiptPath+"/registrar",200,"POST",{version:3});
    await admin.ask(attach(4),400,"POST",file(second,"contrato-editado.pdf"));
    assert.equal(await admin.ask(receiptPath+"/arquivos/"+file1,200),first);
    await tech.ask(receiptPath+"/arquivos/"+file1,404);
    const day=pestDate();
    const library=(await admin.ask(currentLibrary+"&inicio="+day+"&fim="+day,200)).items;
    assert.deepEqual(new Set(library.map(row=>row.id)),new Set([...stageIds,id,receipt]));
    assert.ok((await admin.ask(page+"?ordem="+order,200)).includes("Contrato recebido QA "+stamp));
    assert.match(await admin.ask(web+"/auditoria?formato=csv",200),/Baixar arquivo de Dedetiza/);
    console.log("dedetizacao · biblioteca, prévia, revisão de origem, emissão, arquivo versionado e permissões conferidos");
}

async function checkPestEquipment(web, api, stamp, due) {
    const admin = new Client();
    const context = await admin.authenticate("dedetizacao");
    const tech = new Client();
    const branch = (await tech.authenticate("dedetizacao","tecnico","Tonni-Demo!2026")).current;
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const customer = (await admin.ask(api+"/clientes",200))[0].localId;
    const orderForm = await admin.ask(web+"/ordens/novo",200);
    const technician = orderForm.match(/<option value="([0-9a-f-]{36})">Marina Souza<\/option>/i)?.[1];
    const other = orderForm.match(/<option value="([0-9a-f-]{36})">Patr.cia Melo<\/option>/i)?.[1]
        ?? orderForm.match(/<option value="([0-9a-f-]{36})">Patr(?:&#237;|&#xED;)cia Melo<\/option>/i)?.[1];
    assert.ok(technician && other);
    const path = api+"/equipamentos", webPath = web+"/equipamentos";
    const asset = {operation:randomUUID(),identification:"Pulverizador QA "+stamp,kind:"Equipamento",responsible:technician,nextReview:pestDate(-1),notes:"Item fictício"};
    const {id} = await admin.ask(path,201,"POST",asset);
    assert.equal((await admin.ask(path,201,"POST",asset)).id,id);
    await admin.ask(path,400,"POST",{...asset,operation:randomUUID()});
    await tech.ask(path,403,"POST",{...asset,operation:randomUUID()});
    const own = await tech.ask(path+"/"+id,200);
    assert.match(own.item.code,/^EQ\d{3}$/);
    assert.equal(own.item.status,"Revisão vencida");
    await admin.ask(path+"/"+id,400,"PUT",{...asset,nextReview:pestDate(10),version:1});
    const ppe = (await admin.ask(path,201,"POST",{...asset,operation:randomUUID(),responsible:other,kind:"EPI",identification:"Proteção QA "+stamp,nextReview:null})).id;
    await tech.ask(path+"/"+ppe,404);
    assert.deepEqual((await admin.ask(path+"?q="+stamp+"&tipo=EPI",200)).items.map(item=>item.record.id),[ppe]);
    const newForm = await admin.ask(webPath+"/novo",200), editForm = await admin.ask(webPath+"/"+id+"/editar",200);
    assert.deepEqual(editableFields(newForm).filter(field=>field!=="Input.Kind"),editableFields(editForm));
    const ids = [];
    for (const [label,assigned] of [["Primeira",technician],["Segunda",technician],["Terceira",other],["Sem técnico",null]]) {
        ids.push((await admin.ask(api+"/ordens",201,"POST",{title:label+" ordem QA "+stamp,clientUnit:customer,assigned,due})).id);
    }
    const forOrder = order => path+"/ordem/"+order;
    const issue = {operation:randomUUID(),equipment:id};
    await tech.ask(forOrder(ids[2]),404);
    await admin.ask(forOrder(ids[3])+"/retiradas",400,"POST",issue);
    await tech.ask(forOrder(ids[0])+"/retiradas",400,"POST",issue);
    const reviewPath = path+"/"+id+"/revisoes";
    const review = {operation:randomUUID(),version:1,day:pestDate(),nextReview:pestDate(20),ready:true,notes:"Funcionamento conferido"};
    await tech.ask(reviewPath,403,"POST",review);
    await admin.ask(reviewPath,400,"POST",{...review,day:pestDate(1)});
    assert.equal((await admin.ask(reviewPath,200,"POST",review)).id,review.operation);
    assert.equal((await admin.ask(reviewPath,200,"POST",review)).id,review.operation);
    await admin.ask(reviewPath,409,"POST",{...review,operation:randomUUID()});
    const attacks = [{...issue,operation:randomUUID()},{...issue,operation:randomUUID()}];
    const concurrent = await Promise.all(ids.slice(0,2).map((order,index)=>tech.ask(forOrder(order)+"/retiradas",[200,409],"POST",attacks[index])));
    assert.equal(concurrent.filter(row=>row.id).length,1);
    const winner = concurrent.findIndex(row=>row.id);
    const order = ids[winner], otherOrder = ids[1-winner], use = concurrent[winner].id;
    const usePath = forOrder(order)+"/retiradas/"+use+"/devolver";
    assert.equal((await tech.ask(forOrder(order)+"/retiradas",200,"POST",attacks[winner])).id,use);
    assert.ok((await admin.ask(web+"/ordens/"+order,200)).includes("/equipamentos/ordem/"+order));
    assert.equal((await admin.ask(path+"/"+id,200)).item.status,"Em uso");
    let state = (await admin.ask(path+"/"+id,200)).item.record;
    await admin.ask(path+"/"+id+"/situacao",400,"POST",{version:state.version,active:false});
    await admin.ask(path+"/"+id,400,"PUT",{...asset,responsible:other,version:state.version,nextReview:state.nextReview});
    const orderState = (await admin.ask(api+"/ordens/"+order,200)).order;
    await admin.ask(api+"/ordens/"+order+"?version="+orderState.version,400,"DELETE");
    await admin.ask(api+"/ordens/"+order,400,"PUT",{title:orderState.title,clientUnit:customer,assigned:other,due,version:orderState.version});
    await tech.ask(forOrder(otherOrder)+"/retiradas/"+use+"/devolver",404,"POST",{operation:randomUUID()});
    const blocked = {operation:randomUUID(),block:true,notes:"Vedação danificada"};
    await tech.ask(usePath,400,"POST",{...blocked,notes:""});
    await tech.ask(usePath,204,"POST",blocked);
    await tech.ask(usePath,204,"POST",blocked);
    await tech.ask(usePath,409,"POST",{...blocked,operation:randomUUID()});
    const history = await tech.ask(forOrder(order),200);
    assert.equal(history.uses[0].returnBlocked,true);
    assert.match(history.uses[0].returnNotes,/danificada/);
    assert.equal(history.uses[0].technician,"Marina Souza");
    assert.equal((await admin.ask(path+"/"+id,200)).item.status,"Bloqueado");
    await tech.ask(forOrder(otherOrder)+"/retiradas",400,"POST",{...issue,operation:randomUUID()});
    state=(await admin.ask(path+"/"+id,200)).item.record;
    await admin.ask(reviewPath,200,"POST",{...review,operation:randomUUID(),version:state.version,notes:"Vedação substituída"});
    assert.equal((await admin.ask(path+"/"+id,200)).item.status,"Disponível");
    assert.match(await admin.ask(webPath+"/"+id,200),/substitu/);
    const foreign = context.units.filter(unit=>unit.branchId!==branch.branchId);
    for (const unit of [foreign.find(unit=>unit.companyId!==branch.companyId), foreign.find(unit=>unit.companyId===branch.companyId)]) {
        assert.ok(unit);
        const scope={"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(path+"/"+id,404,"GET",undefined,scope);
        await admin.ask(forOrder(order),404,"GET",undefined,scope);
        assert.equal((await admin.ask(path+"?q="+stamp,200,"GET",undefined,scope)).items.length,0);
    }
    const fromOrder = webPath+"/novo?ordem="+otherOrder;
    assert.ok((await admin.ask(webPath+"/ordem/"+otherOrder,200)).includes(fromOrder));
    const operation = randomUUID();
    await admin.form(fromOrder,{"Input.Operation":operation,"Input.Identification":"Máscara QA vinculada "+stamp,"Input.Kind":"EPI",
        "Input.Responsible":technician,"Input.NextReview":pestDate(25),"Input.Notes":"Fictício"});
    const linked=(await tech.ask(forOrder(otherOrder),200)).uses.find(row=>row.id===operation);
    assert.ok(linked && linked.equipment.includes(stamp));
    await tech.ask(forOrder(otherOrder)+"/retiradas/"+operation+"/devolver",204,"POST",{operation:randomUUID()});
    state=(await admin.ask(path+"/"+id,200)).item.record;
    await admin.ask(path+"/"+id+"/situacao",204,"POST",{version:state.version,active:false});
    const archived=await admin.ask(path+"?q="+stamp+"&situacao=Arquivado",200);
    assert.deepEqual(archived.items.map(item=>item.record.id),[id]);
    await admin.ask(path+"/"+id+"/situacao",204,"POST",{version:archived.items[0].record.version,active:true});
    assert.match(await admin.ask(web+"/auditoria?formato=csv",200),/Devolver equipamento ou EPI/);
    console.log("dedetizacao · equipamentos e EPIs, revisões, retirada concorrente, devolução e escopo conferidos");
}

async function checkPestCommercial(web, api, stamp) {
    const admin = new Client();
    const context = await admin.authenticate("dedetizacao");
    const tech = new Client();
    const branch = (await tech.authenticate("dedetizacao", "tecnico", "Tonni-Demo!2026")).current;
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const [customer, another] = await admin.ask(api+"/clientes",200);
    const technician = (await admin.ask(web+"/ordens/novo",200)).match(/<option value="([0-9a-f-]{36})">Marina Souza<\/option>/i)?.[1];
    const opportunities = api+"/oportunidades", quotes = api+"/orcamentos";
    const input = {operation:randomUUID(),client:customer.localId,contact:"Responsável fictício",origin:"Telefone",site:"Recepção "+stamp,
        target:"Formigas",demand:"Inspeção e manejo trimestral "+stamp,followUp:pestDate(1)};
    const {id} = await admin.ask(opportunities,201,"POST",input);
    const opportunityPath = opportunities+"/"+id, opportunityPage = web+"/oportunidades/"+id;
    assert.equal((await admin.ask(opportunities,201,"POST",input)).id,id);
    assert.match((await admin.ask(opportunityPath,200)).code,/^[A-Z]{2}\d{3}$/);
    assert.match(await admin.ask(opportunityPage,200),new RegExp(stamp));
    await admin.ask(opportunityPath,204,"PUT",{...input,contact:"Contato atualizado",version:1});
    await admin.ask(opportunityPath,409,"PUT",{...input,version:1});
    const source = await admin.ask(opportunityPath,200);
    assert.equal(source.record.contact,"Contato atualizado");
    assert.equal((await admin.ask(opportunities+"?origem=Telefone&q="+stamp+"&situacao=Novo%20contato",200)).items[0].record.id,id);
    const draftForm = await admin.ask(web+"/orcamentos/novo?oportunidade="+id,200);
    assert.match(draftForm,new RegExp(stamp));
    const proposal = {operation:randomUUID(),client:customer.localId,opportunity:id,site:input.site,services:input.demand,
        frequency:"Trimestral",amount:321.45,validUntil:pestDate(9)};
    if (another) await admin.ask(quotes,400,"POST",{...proposal,client:another.localId});
    const {id:quote} = await admin.ask(quotes,201,"POST",proposal);
    const quotePath = quotes+"/"+quote, quotePage = web+"/orcamentos/"+quote;
    assert.equal((await admin.ask(quotes,201,"POST",proposal)).id,quote);
    await admin.ask(quotes,400,"POST",{...proposal,operation:randomUUID()});
    const before = await admin.ask(quotePath,200);
    assert.equal(before.opportunityCode,source.code);
    assert.equal(before.record.contact,"Contato atualizado");
    assert.equal((await admin.ask(opportunityPath,200)).status,"Em proposta");
    await admin.ask(opportunityPath+"/situacao?perdida=true",400,"POST",{version:source.record.version,reason:"Perda fictícia"});
    assert.deepEqual(editableFields(draftForm),editableFields(await admin.ask(quotePage+"/editar",200)));
    assert.match(await admin.ask(quotePath+"/pdf",200),/^%PDF/);
    const updated = {...proposal,amount:399.15,version:before.record.version};
    await admin.ask(quotePath,204,"PUT",updated);
    const pending = await admin.ask(quotePath,200);
    const convert = {operation:randomUUID(),version:pending.record.version,due:pestDate(1),technician};
    await admin.ask(quotePath+"/previa-conversao",400,"POST",convert);
    await admin.ask(quotePath+"/decisao?situacao=Aprovado",204,"POST",{version:pending.record.version,reason:"Aceite fictício"});
    const accepted = await admin.ask(quotePath,200);
    await admin.ask(quotePath,409,"PUT",{...updated,version:accepted.record.version});
    for (const unit of [context.units.find(unit=>unit.companyId!==branch.companyId),
        context.units.find(unit=>unit.companyId===branch.companyId && unit.branchId!==branch.branchId)]) {
        assert.ok(unit);
        const headers={"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(quotePath+"/pdf",404,"GET",undefined,headers);
        await admin.ask(opportunityPath,404,"GET",undefined,headers);
        assert.equal((await admin.ask(quotes+"?q="+stamp,200,"GET",undefined,headers)).items.length,0);
    }
    await tech.ask(quotePath+"/pdf",403);
    await tech.ask(opportunityPage,403);
    convert.version = accepted.record.version;
    const preview = await admin.ask(quotePath+"/previa-conversao",200,"POST",convert);
    assert.equal(preview.interval,90);
    assert.equal(preview.quote.record.amount,399.15);
    assert.equal((await admin.ask(quotePath,200)).record.orderId,null);
    const [{order},replay] = await Promise.all([admin.ask(quotePath+"/converter",200,"POST",convert),admin.ask(quotePath+"/converter",200,"POST",convert)]);
    assert.equal(replay.order,order);
    await admin.ask(quotePath+"/converter",409,"POST",{...convert,operation:randomUUID()});
    assert.equal((await admin.ask(opportunityPath,200)).status,"Em contratação");
    const orderPath = api+"/ordens/"+order;
    const linked = await admin.ask(orderPath,200);
    assert.equal(linked.order.clientUnitId,customer.localId);
    assert.equal(linked.order.assignedId,technician);
    for (const [stage,values,forged] of [
        ["oportunidades",{},{local:"Outro local"}],
        ["orcamentos",{},{valor:"2.00"}],
        ["contratos",{contrato:"Contrato QA "+stamp},{contrato:"Contrato QA "+stamp,frequencia:"30"}]
    ]) {
        const view = await admin.ask(orderPath,200);
        const action = {operationId:randomUUID(),version:view.order.version,stage,values};
        await admin.ask(orderPath+"/eventos",400,"POST",{...action,values:forged});
        await admin.ask(orderPath+"/eventos",200,"POST",action);
    }
    const completed = await admin.ask(orderPath,200);
    const values = stage => JSON.parse(completed.history.find(row=>row.stage===stage).values);
    assert.equal(values("oportunidades").local,input.site);
    assert.equal(values("orcamentos").valor,"399.15");
    assert.equal(values("contratos").frequencia,"90");
    assert.equal(values("contratos").servicos,proposal.services);
    assert.equal(completed.next.key,"visitas");
    assert.equal((await admin.ask(opportunityPath,200)).status,"Contratada");
    assert.match(await admin.ask(web+"/operacao/contratos/"+order,200),new RegExp(accepted.code));
    const inactive = (await admin.ask(opportunities,201,"POST",{...input,operation:randomUUID()})).id;
    const inactivePath = opportunities+"/"+inactive;
    await admin.ask(inactivePath+"/situacao?perdida=true",204,"POST",{version:1,reason:"Sem retorno"});
    assert.equal((await admin.ask(inactivePath,200)).status,"Perdida");
    await admin.ask(inactivePath+"/situacao?perdida=false",204,"POST",{version:2});
    assert.equal((await admin.ask(inactivePath,200)).status,"Novo contato");
    const expired = (await admin.ask(quotes,201,"POST",{...proposal,opportunity:null,operation:randomUUID(),validUntil:pestDate(-1)})).id;
    await admin.ask(quotes+"/"+expired+"/decisao?situacao=Aprovado",400,"POST",{version:1,reason:"Validade vencida"});
    const audit = await admin.ask(web+"/auditoria?formato=csv",200);
    assert.match(audit,/Converter orçamento em contratação/);
    assert.ok(!audit.includes("Aceite fictício"),"A justificativa financeira fica na ficha protegida do orçamento.");
    console.log("dedetizacao · oportunidade, proposta, autorização financeira, aprovação, conversão concorrente e contrato verificados");
    return {opportunity:id,quote,order,services:proposal.services};
}

async function checkPestReports(web, api, fixture, receipt, stock, commercial, stamp, due) {
    const {admin,tech,order,customer,scope,otherBranch} = fixture;
    const endpoint = api+"/relatorios/atendimento", page = web+"/relatorios/atendimento", day = pestDate();
    const filter = (view, extra = {}) => "?" + new URLSearchParams({visao:view,inicio:day,fim:day,...extra});
    const reportFor = (view, params, actor = admin) => actor.ask(endpoint+filter(view, params),200);
    const metric = (report, label) => report.metrics.find(row=>row.label===label)?.value;
    const visitPath = filter("atendimento",{ordem:order,inicio:pestDate(-105)});
    const operations = await admin.ask(endpoint+visitPath,200);
    assert.equal(metric(operations,"Inspeções confirmadas"),1);
    assert.ok(operations.rows.every(row=>row.order===order));
    const visit = operations.rows.find(row=>row.id===fixture.visit);
    const performed = operations.rows.filter(row=>row.kind==="Visita" && row.status==="Realizada");
    const returns = performed.filter(row=>row.return).length;
    assert.ok(visit?.return);
    assert.equal(metric(operations,"Retornos realizados"),returns);
    assert.equal(metric(operations,"Visitas realizadas"),performed.length);
    assert.equal(metric(operations,"Taxa de retorno"),performed.length ? Math.round(10000*returns/performed.length)/100 : null);
    assert.deepEqual((await tech.ask(endpoint+visitPath,200)).rows,operations.rows);
    const dashboard = await admin.ask(page+visitPath+"&formato=previa",200);
    assert.ok(dashboard.includes("Taxa de retorno") && dashboard.includes("/retornos/"+fixture.visit));
    assert.ok((await admin.ask(web+"/relatorios",200)).includes(page));
    assert.ok((await admin.ask(web+"/indicadores",200)).includes("Indicadores da empresa"));
    assert.ok((await admin.ask(web+"/ordens/"+order,200)).includes(page+"?ordem="+order));
    const exported = await admin.ask(endpoint+visitPath+"&formato=csv",200);
    assert.equal(exported,await admin.ask(page+visitPath+"&formato=csv",200));
    assert.ok(!exported.includes('"Valor"'));
    assert.equal(exported.trimEnd().split("\r\n").length,operations.count+1);
    assert.match(await admin.ask(page+visitPath+"&formato=pdf",200),/^%PDF/);

    const financial = await reportFor("financeiro",{ordem:order});
    const title = (await admin.ask(api+"/contas-a-receber/"+receipt,200)).header;
    const row = financial.rows.find(row=>row.id===receipt);
    assert.deepEqual([row.amount,row.paid,row.balance],[title.amount,title.received,title.balance]);
    assert.equal(financial.rows.filter(row=>row.id===receipt).length,1);
    assert.ok(financial.rows.some(row=>row.item==="Comissão" && row.paid===25 && row.status==="Quitada"));
    const expenses = financial.rows.filter(row=>row.kind==="Despesa" && row.status!=="Cancelada");
    assert.equal(expenses.length,4);
    assert.equal(metric(financial,"Despesas lançadas"),605.75);
    assert.equal(metric(financial,"Pago dessas despesas"),25);
    assert.equal(metric(financial,"Saldo a pagar"),580.75);
    assert.equal(metric(financial,"Receita faturada"),financial.rows.filter(row=>row.kind==="Receita faturada" && row.status!=="Cancelada").reduce((total,row)=>total+row.amount,0));
    const stockCosts = await reportFor("produtos",{ordem:order});
    assert.equal(stockCosts.rows.filter(row=>row.kind==="Custo de produto").reduce((total,row)=>total+row.amount,0),190.25);
    const moneyCsv = await admin.ask(page+filter("financeiro",{ordem:order})+"&formato=csv",200);
    assert.equal(moneyCsv.trimEnd().split("\r\n").length,financial.count+1);
    assert.ok(moneyCsv.includes('"' + row.code + '"') && moneyCsv.includes('"75,25";"75,25";"0,00"'));

    const applied = await reportFor("produtos",{ordem:stock.order});
    assert.equal(metric(applied,"Baixas em aplicações"),1);
    assert.deepEqual(applied.rows.map(row=>[row.kind,row.lot,row.batch,row.quantity,row.unit,row.amount]),
        [["Baixa em aplicação",stock.lot,stock.batch,2.5,stock.unit,null]]);
    assert.ok(applied.groups.some(row=>row.quantity===2.5 && row.unit===stock.unit));
    assert.deepEqual((await reportFor("produtos",{ordem:stock.order},tech)).rows,applied.rows);
    const unassigned = (await admin.ask(api+"/ordens",201,"POST",{title:"Relatório reservado QA "+stamp,clientUnit:customer,due})).id;
    await tech.ask(endpoint+filter("atendimento",{ordem:unassigned}),404);
    for (let index=0; index<26; index++) {
        await admin.ask(api+"/financeiro",201,"POST",{operation:randomUUID(),kind:"Conta a pagar",payee:"Equipe fictícia",
            description:"Item "+index,issuedOn:day,dueOn:day,amount:1,orderId:unassigned});
    }
    const paged = endpoint+filter("financeiro",{ordem:unassigned});
    const [firstPage,lastPage] = await Promise.all([admin.ask(paged,200),admin.ask(paged+"&page=2",200)]);
    assert.deepEqual([firstPage.count,firstPage.rows.length,firstPage.hasNext,lastPage.count,lastPage.rows.length,lastPage.hasNext],
        [26,25,true,26,1,false]);
    assert.deepEqual(firstPage.metrics,lastPage.metrics);
    assert.equal((await admin.ask(paged+"&formato=csv",200)).trimEnd().split("\r\n").length,27);
    for (const other of [scope,otherBranch]) {
        await admin.ask(endpoint+visitPath,404,"GET",undefined,other);
        await admin.ask(endpoint+filter("financeiro",{ordem:order})+"&formato=csv",404,"GET",undefined,other);
    }
    await new Client().ask(endpoint,401);
    await tech.ask(endpoint+filter("financeiro"),403);
    await tech.ask(page+filter("financeiro")+"&formato=pdf",403);
    await tech.ask(endpoint+filter("comercial"),403);
    assert.deepEqual((await tech.ask(endpoint+"/visoes",200)).map(tab=>tab.key),["atendimento","produtos"]);

    const attribution = await reportFor("comercial",{origem:"telefone",servico:commercial.services.replace("Inspeção","inspecao"),ordem:commercial.order});
    assert.deepEqual(new Set(attribution.rows.map(row=>row.id)),new Set([commercial.opportunity,commercial.quote]));
    assert.equal(metric(attribution,"Taxa de contratação"),100);
    assert.equal(attribution.rows.find(row=>row.id===commercial.quote)?.amount,399.15);
    assert.ok(attribution.groups.some(row=>row.group==="Orçamentos por responsável pelo cadastro" && row.name && row.amount===399.15));
    assert.equal((await reportFor("comercial",{cliente:"Cliente inexistente QA "+stamp})).count,0);
    await admin.ask(endpoint+"?inicio=2021-01-01&fim=2022-01-03",400);
    await admin.ask(page+"?inicio=2026-12-23&fim=2026-12-01",400);
    assert.match(await admin.ask(web+"/auditoria?formato=csv",200),/Exportar indicadores de Dedetiza/);
    console.log("dedetizacao · relatórios de atendimento, funil, receita e custos, consumo, filtros, exportações e isolamento conferidos");
}

async function checkPestRoutes(web, api, stamp) {
    const tech = new Client();
    const field = await tech.authenticate("dedetizacao","tecnico","Tonni-Demo!2026");
    const admin = new Client();
    const context = await admin.authenticate("dedetizacao");
    const branch = field.current;
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const others = context.units.filter(unit=>unit.branchId!==branch.branchId);
    const foreignCompany = others.find(unit=>unit.companyId!==branch.companyId);
    const foreignBranch = others.find(unit=>unit.companyId===branch.companyId);
    const headers = unit => ({"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    const customer = (await admin.ask(api+"/clientes",200))[0].localId;
    const options = await admin.ask(web+"/ordens/novo",200);
    const assigned = options.match(/<option value="([0-9a-f-]{36})">Marina Souza<\/option>/i)?.[1];
    const leader = options.match(/<option value="([0-9a-f-]{36})">Patr.cia Melo<\/option>/i)?.[1]
        ?? options.match(/<option value="([0-9a-f-]{36})">Patr(?:&#237;|&#xED;)cia Melo<\/option>/i)?.[1];
    assert.ok(assigned && leader && foreignCompany && foreignBranch,"A filial tem dois técnicos e escopos de teste distintos.");
    const resources = api+"/veiculos", routes = api+"/rotas", visits = api+"/visitas";
    const teamInput = {identification:"Equipe QA "+stamp,kind:"Equipe",responsible:leader,members:[assigned],
        available:true,notes:"Equipe de demonstração",operation:randomUUID()};
    const {id:team} = await admin.ask(resources,201,"POST",teamInput);
    assert.equal((await admin.ask(resources,201,"POST",teamInput)).id,team);
    await admin.ask(resources,400,"POST",{...teamInput,operation:randomUUID()});
    await tech.ask(resources,403,"POST",{...teamInput,identification:"Acesso indevido",operation:randomUUID()});
    const vehicleInput = {...teamInput,identification:"Veículo QA "+stamp,kind:"Veículo",members:[],operation:randomUUID()};
    const {id:vehicle} = await admin.ask(resources,201,"POST",vehicleInput);
    const teamPath = resources+"/"+team;
    let teamState = await admin.ask(teamPath,200);
    assert.deepEqual(teamState.members.map(row=>row.id),[assigned]);
    assert.match(teamState.item.code,/^[A-Z]{2}\d{3}$/);
    assert.deepEqual(editableFields(await admin.ask(web+"/veiculos/novo",200)),editableFields(await admin.ask(web+"/veiculos/"+team+"/editar",200)));
    await admin.ask(teamPath,204,"PUT",{...teamInput,notes:"Ficha revisada",version:teamState.item.record.version});
    await admin.ask(teamPath,409,"PUT",{...teamInput,version:teamState.item.record.version});
    for (const unit of [foreignCompany,foreignBranch]) await admin.ask(teamPath,404,"GET",undefined,headers(unit));
    assert.ok((await admin.ask(resources+"?q="+stamp+"&disponiveis=true",200)).rows.some(row=>row.record.id===vehicle));

    const day = pestDate();
    const scheduled = await admin.ask(visits+"?de="+day+"&ate="+day,200);
    const timeText = new Intl.DateTimeFormat("sv",{timeZone:"America/Sao_Paulo",hour:"2-digit",minute:"2-digit",hourCycle:"h23"});
    const minute = instant => {const [h,m]=timeText.format(instant).split(":").map(Number);return h*60+m;};
    const occupied = scheduled.rows.filter(row=>!row.visit.cancelled && [assigned,leader].includes(row.visit.technicianId))
        .map(row=>[minute(new Date(row.visit.starts)),minute(new Date(row.visit.ends))]);
    const available = Array.from({length:70},(_,index)=>index*20).filter(start=>occupied.every(([a,b])=>start+15<=a||start>=b));
    assert.ok(available.length>=3);
    const time = value => String(Math.floor(value/60)).padStart(2,"0")+":"+String(value%60).padStart(2,"0");
    const makeVisit = async (technician, position, label) => {
        const input = {operation:randomUUID(),kind:"Atendimento",client:customer,technician,site:label+" "+stamp,
            day,time:time(available[position]),minutes:15,reason:"Visita da rota de teste"};
        const {id} = await admin.ask(visits,201,"POST",input);
        return {id,input,detail:(await admin.ask(visits+"/"+id,200)).item};
    };
    const first = await makeVisit(leader,0,"Primeira parada");
    const second = await makeVisit(assigned,1,"Segunda parada");
    const extra = await makeVisit(assigned,2,"Parada reserva");
    const sequence = first.detail.code+"\n"+second.detail.code;
    const input = {day,team,vehicle,sequence,operation:randomUUID()};
    const preview = await admin.ask(routes+"/previa",200,"POST",input);
    assert.deepEqual(preview.stops.map(item=>item.stop.visitId),[first.id,second.id]);
    assert.equal((await admin.ask(routes+"?q="+stamp,200)).rows.length,0);
    await admin.ask(routes+"/previa",400,"POST",{...input,sequence:second.detail.code+"\n"+first.detail.code});
    await admin.ask(routes+"/previa",400,"POST",{...input,team:vehicle});
    await tech.ask(routes+"/previa",403,"POST",input);
    const responses = await Promise.all([input,{...input,operation:randomUUID()}].map(candidate=>admin.ask(routes,[201,409],"POST",candidate)));
    assert.equal(responses.filter(result=>result.id).length,1);
    const routeId = responses.find(result=>result.id).id;
    const routePath = routes+"/"+routeId, routePage = web+"/rotas/"+routeId;
    const alternate = await admin.ask(resources,201,"POST",{...teamInput,identification:"Equipe reserva "+stamp,operation:randomUUID()});
    await admin.ask(routes,409,"POST",{...input,team:alternate.id,sequence:extra.detail.code,operation:randomUUID()});
    let plan = await admin.ask(routePath,200);
    assert.deepEqual(plan.stops.map(row=>row.stop.position),[1,2]);
    assert.match(plan.item.code,/^[A-Z]{2}\d{3}$/);
    const fieldPlan = await tech.ask(routePath,200);
    assert.deepEqual(fieldPlan.stops.map(row=>row.stop.visitId),[second.id]);
    assert.equal(fieldPlan.history.length,0);
    await tech.ask(visits+"/"+first.id,404);
    for (const unit of [foreignCompany,foreignBranch]) {
        await admin.ask(routePath,404,"GET",undefined,headers(unit));
        assert.equal((await admin.ask(routes+"?data="+day+"&q="+stamp,200,"GET",undefined,headers(unit))).rows.length,0);
    }
    assert.ok((await tech.ask(web+"/visitas/"+second.id,200)).includes(routePage));
    assert.ok((await admin.ask(web+"/rotas/novo?data="+day,200)).includes(extra.detail.code));
    assert.deepEqual(editableFields(await admin.ask(web+"/rotas/novo?data="+day,200)),
        editableFields(await admin.ask(routePage+"/editar",200)));
    teamState = await admin.ask(teamPath,200);
    await admin.ask(teamPath,400,"PUT",{...teamInput,available:false,version:teamState.item.record.version});
    await admin.ask(teamPath+"/situacao",400,"POST",{active:false,version:teamState.item.record.version});
    await admin.ask(visits+"/"+second.id+"/cancelar",400,"POST",{version:second.detail.visit.version,note:"Visita no roteiro"});
    await admin.ask(visits+"/"+second.id,400,"PUT",{...second.input,order:second.detail.visit.orderId,version:second.detail.visit.version});
    await admin.ask(routePath+"/concluir",400,"POST",{version:plan.item.record.version});
    const altered = {...input,sequence:sequence+"\n"+extra.detail.code,version:plan.item.record.version};
    await admin.ask(routePath,204,"PUT",altered);
    await admin.ask(routePath,409,"PUT",altered);
    plan = await admin.ask(routePath,200);
    assert.deepEqual(plan.stops.map(row=>row.stop.visitId),[first.id,second.id,extra.id]);
    assert.ok(plan.history.some(entry=>entry.action==="dedet.roteiro_sequencia" && entry.detail.includes(first.detail.code)));

    const orderId = second.detail.visit.orderId;
    const orderPath = api+"/ordens/"+orderId;
    for (const [stage,values] of [["oportunidades",{local:"Local fictício",alvo:"Visita"}],
        ["orcamentos",{valor:"20",aceito:"true"}],["contratos",{contrato:"Ref "+stamp,frequencia:"5"}],["visitas",{}]]) {
        const state = await admin.ask(orderPath,200);
        const action = {operationId:randomUUID(),version:state.order.version,stage,values};
        if (stage==="visitas") {
            const stagePage = web+"/operacao/visitas/"+orderId;
            assert.match(await tech.ask(stagePage,200),/name="field_parada"[^>]*value="2"/);
            await admin.ask(orderPath+"/eventos",400,"POST",{...action,values:{parada:"1"}});
        }
        await admin.ask(orderPath+"/eventos",200,"POST",action);
    }
    const history = (await admin.ask(orderPath,200)).history.find(entry=>entry.stage==="visitas");
    assert.equal(JSON.parse(history.values).parada,"2");
    assert.equal((await tech.ask(routes+"?situacao=Programado&q="+stamp,200)).rows[0].record.id,routeId);
    if ([first,second,extra].every(item=>new Date(item.detail.visit.starts)<new Date())) {
        for (const item of [first,second,extra])
            await (item===first ? admin : tech).ask(visits+"/"+item.id+"/concluir",204,"POST",{version:item.detail.visit.version,note:"Atendimento demonstrado"});
        await admin.ask(routePath+"/concluir",204,"POST",{version:plan.item.record.version});
        assert.equal((await admin.ask(routePath,200)).item.record.status,"Concluído");
    } else {
        await admin.ask(routePath+"/cancelar",204,"POST",{version:plan.item.record.version,reason:"Encerramento do cenário fictício"});
        assert.equal((await admin.ask(routePath,200)).item.record.status,"Cancelado");
    }
    await admin.ask(teamPath+"/situacao",204,"POST",{active:false,version:teamState.item.record.version});
    assert.equal((await admin.ask(teamPath,200)).item.record.active,false);
    const retained = (await admin.ask(routePath,200)).stops;
    assert.equal(retained[0].stop.site,first.input.site);
    console.log("dedetizacao · equipes, veículos, roteiro, conflitos, ordem das paradas e visibilidade por técnico");
}

async function checkPestPointFromInspection(admin, technician, web, api, order, client, otherClient, suffix, day) {
    const inspection = web + "/mip/novo?ordem=" + order;
    const input = {"Input.Order":order,"Input.Operation":randomUUID(),"Input.InspectedOn":day,
        "Input.Observed":"Relato de campo "+suffix,"Input.Evidence":"Moderado","Input.Action":"Orientar retorno "+suffix};
    const action = inspection + "&handler=NovaArea";
    const techView = await technician.ask(inspection,200);
    assert.ok(!techView.includes("Cadastrar área e ponto"), "O técnico conserva o acesso à inspeção.");
    await technician.form(action,input,403,inspection);
    const areaForm = await admin.form(action,input,302,inspection);
    assert.equal(new URL(areaForm,origin).pathname,web+"/areas-pragas/novo");
    const form = await admin.ask(areaForm,200);
    const cancel = form.match(/href="([^"]+)"[^>]*>Cancelar<\/a>/)?.[1]?.replaceAll("&amp;","&");
    const resumed = await admin.ask(cancel,200);
    assert.ok(resumed.includes(input["Input.Observed"]) && resumed.includes(input["Input.Action"]));
    const area = {"Input.Client":client,"Input.Category":"Área atendida","Input.Name":"Área MIP "+suffix,"Input.Reference":"AR-"+suffix};
    await admin.form(areaForm,{...area,"Input.Client":otherClient},400);
    const pointForm = await admin.form(areaForm,area);
    const pointPage = await admin.ask(pointForm,200);
    const parent = pointPage.match(/<input type="hidden" name="Input.Area" value="([0-9a-f-]+)"/)?.[1];
    assert.ok(parent);
    const point = {"Input.Client":client,"Input.Area":parent,"Input.Category":"Ponto de monitoramento",
        "Input.Name":"Ponto MIP "+suffix,"Input.Reference":"PT-"+suffix};
    await admin.form(pointForm,{...point,"Input.Category":"Praga-alvo"},400);
    const returned = await admin.form(pointForm,point);
    const after = new URL(returned,origin);
    assert.equal(after.pathname,web+"/mip/novo");
    assert.equal(after.searchParams.get("ordem"),order);
    const selected = after.searchParams.get("pontoCriado");
    assert.match(selected,/^[0-9a-f-]{36}$/);
    assert.equal(new URL(await admin.form(pointForm,point),origin).searchParams.get("pontoCriado"),selected);
    const restored = await admin.ask(returned,200);
    assert.ok(restored.includes(`value="${selected}" selected="selected"`));
    assert.ok(restored.includes(input["Input.Observed"]) && restored.includes(input["Input.Action"]));
    assert.equal(await admin.form(inspection,{...input,"Input.Point":selected}),web+"/ordens/"+order);
    const rows = (await admin.ask(api+"/mip?ordem="+order,200)).rows;
    assert.equal(rows.length,1);
    assert.equal(rows[0].pointId,selected);
    assert.equal(rows[0].areaId,parent);
    assert.equal(rows[0].pest,input["Input.Observed"]);
    assert.equal(rows[0].action,input["Input.Action"]);
}

async function checkPestMonitoring(web, api, suffix, due) {
    const technician = new Client();
    const tech = await technician.authenticate("dedetizacao","tecnico","Tonni-Demo!2026");
    const admin = new Client();
    const context = await admin.authenticate("dedetizacao");
    const branch = tech.current;
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:branch.companyId,filial:branch.branchId},302,web+"/contexto");
    const outside = context.units.find(unit=>unit.companyId===branch.companyId && unit.branchId!==branch.branchId);
    const outsideCompany = context.units.find(unit=>unit.companyId!==branch.companyId);
    assert.ok(outside && outsideCompany);
    const scope = unit => ({"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    const [customer] = await admin.ask(api+"/clientes",200);
    const {id:otherClient} = await admin.ask(api+"/clientes",201,"POST",{name:"Outro cliente MIP "+suffix,address:"Endereço fictício",contact:"QA"});
    const addressRecord = (await admin.ask(api+"/enderecos?cliente="+customer.localId,200))[0].entry;
    const [assigned] = [...(await admin.ask(web+"/ordens/novo",200)).matchAll(/<option value="([0-9a-f-]{36})">Marina Souza<\/option>/gi)].map(match=>match[1]);
    assert.ok(assigned,"Técnica fictícia da filial nas opções da ordem");
    const assets = api+"/areas-pragas", inspections = api+"/mip";
    const areaInput = {client:customer.localId,address:addressRecord.id,category:"Área atendida",name:"Almoxarifado "+suffix,
        reference:"AL-"+suffix,notes:"Área de teste",operation:randomUUID()};
    const {id:area} = await admin.ask(assets,201,"POST",areaInput);
    assert.equal((await admin.ask(assets,201,"POST",areaInput)).id,area);
    await technician.ask(assets,403,"POST",{...areaInput,operation:randomUUID()});
    const pointInput = {client:customer.localId,area,category:"Ponto de monitoramento",name:"Porta "+suffix,reference:"PO-"+suffix};
    await admin.ask(assets,400,"POST",{...pointInput,client:otherClient});
    await admin.ask(assets,400,"POST",{...areaInput,client:otherClient,operation:randomUUID()});
    const {id:point} = await admin.ask(assets,201,"POST",pointInput);
    const {id:pest} = await admin.ask(assets,201,"POST",{...pointInput,category:"Praga-alvo",name:"Alvo fictício "+suffix,reference:"PA-"+suffix});
    const assetPath = assets+"/"+point, assetPage = web+"/areas-pragas";
    let pointEntry = (await admin.ask(assetPath,200)).item;
    assert.equal(pointEntry.record.addressId,addressRecord.id);
    assert.match(pointEntry.code,/^MP\d{3}$/);
    assert.equal((await admin.ask(assets+"/"+area,200)).children.length,2);
    assert.equal((await admin.ask(assets+"?q="+pointEntry.code,200)).rows[0].record.id,point);
    assert.equal((await admin.ask(assets+"?area="+area+"&categoria="+encodeURIComponent("Ponto de monitoramento"),200)).rows.length,1);
    await admin.ask(assetPath,404,"GET",undefined,scope(outside));
    await admin.ask(assets+"/"+area+"/situacao",400,"POST",{active:false,version:(await admin.ask(assets+"/"+area,200)).item.record.version});
    await admin.ask(api+"/enderecos/"+addressRecord.id+"/situacao",400,"POST",{active:false,version:addressRecord.version});
    const newAsset = await admin.ask(assetPage+"/novo?area="+area,200);
    const editAsset = await admin.ask(assetPage+"/"+point+"/editar",200);
    assert.deepEqual(editableFields(newAsset),editableFields(editAsset));
    assert.ok((await admin.ask(assetPage+"/"+point,200)).includes(web+"/mip?ponto="+point));

    const orderInput = {clientUnit:customer.localId,title:"Ordem MIP "+suffix,assigned,due};
    const {id:order} = await admin.ask(api+"/ordens",201,"POST",orderInput);
    const {id:unassigned} = await admin.ask(api+"/ordens",201,"POST",{...orderInput,assigned:null});
    const newInspection = web+"/mip/novo?ordem="+order;
    assert.ok((await technician.ask(web+"/ordens/"+order,200)).includes(newInspection));
    for (const stage of ["aplicacoes","retornos"]) {
        assert.ok((await technician.ask(web+"/operacao/"+stage+"/"+order,200)).includes(web+"/mip?ordem="+order));
    }
    const fields = await technician.ask(newInspection,200);
    const day = new Intl.DateTimeFormat("sv",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format();
    const {id:differentOrder} = await admin.ask(api+"/ordens",201,"POST",{...orderInput,clientUnit:otherClient});
    await checkPestPointFromInspection(admin,technician,web,api,differentOrder,otherClient,customer.localId,suffix,day);
    const inspectionInput = {point,pest,order,inspectedOn:day,evidence:"Moderado",action:"Providência fictícia "+suffix,operation:randomUUID()};
    await technician.ask(inspections,404,"POST",{...inspectionInput,order:unassigned,operation:randomUUID()});
    await technician.ask(inspections,400,"POST",{...inspectionInput,observed:"Relato duplicado"});
    const {id:inspection} = await technician.ask(inspections,201,"POST",inspectionInput);
    assert.equal((await technician.ask(inspections,201,"POST",inspectionInput)).id,inspection);
    const resource = inspections+"/"+inspection;
    const detail = web+"/mip/"+inspection;
    const {record:draft,code} = await technician.ask(resource,200);
    assert.match(code,/^MI\d{3}$/);
    assert.equal(draft.status,"Rascunho");
    assert.equal(draft.site,addressRecord.name);
    assert.deepEqual(editableFields(await technician.ask(detail+"/editar",200)),editableFields(fields));
    await admin.ask(assetPath+"/situacao",400,"POST",{active:false,version:pointEntry.record.version});
    const originalOrder = (await admin.ask(api+"/ordens/"+order,200)).order;
    await admin.ask(api+"/ordens/"+order,400,"PUT",{...orderInput,clientUnit:otherClient,version:originalOrder.version});
    const transition = {version:draft.version,status:"Registrada"};
    const confirmations = await Promise.all([technician,technician].map(client=>client.ask(resource+"/situacao",[204,409],"POST",transition)));
    assert.equal(confirmations.filter(response=>response==="").length,1);
    let after = (await admin.ask(resource,200)).record;
    assert.equal(after.status,"Registrada");
    const review = {version:after.version,status:"Revisada",note:"Providência conferida em "+suffix};
    await technician.ask(resource+"/situacao",403,"POST",review);
    await admin.ask(resource+"/situacao",204,"POST",review);
    await admin.ask(assetPath,204,"PUT",{...pointInput,name:"Ponto renomeado "+suffix,version:pointEntry.record.version});
    await admin.ask(assetPath,409,"PUT",{...pointInput,version:pointEntry.record.version});
    after = (await admin.ask(resource,200)).record;
    assert.equal(after.status,"Revisada");
    assert.equal(after.point,draft.point);
    assert.equal(after.review,review.note);
    assert.equal(after.orderId,order);
    for (const unit of [outside,outsideCompany]) {
        await admin.ask(resource,404,"GET",undefined,scope(unit));
        await admin.ask(resource+"/pdf",404,"GET",undefined,scope(unit));
        assert.equal((await admin.ask(inspections+"?q="+code,200,"GET",undefined,scope(unit))).rows.some(row=>row.id===inspection),false);
    }
    const timeline = await admin.ask(inspections+"?ponto="+point+"&ordem="+order+"&situacao=Revisada&evidencia=Moderado&de="+day+"&ate="+day,200);
    assert.deepEqual(timeline.rows.map(row=>row.id),[inspection]);
    assert.ok((await admin.ask(web+"/mip?ponto="+point,200)).includes("Evolução do ponto"));
    assert.match(await admin.ask(detail,200),new RegExp("conferida em "+suffix+"</p>"));
    assert.match(await admin.ask(resource+"/pdf",200),/^%PDF-/);
    await admin.ask(resource+"/situacao",400,"POST",{version:after.version,status:"Cancelada"});
    const cancel = {version:after.version,status:"Cancelada",note:"Reabertura fora deste registro QA"};
    await technician.ask(resource+"/situacao",403,"POST",cancel);
    await admin.ask(resource+"/situacao",204,"POST",cancel);
    const canceled = (await admin.ask(resource,200)).record;
    assert.equal(canceled.cancellationReason,cancel.note);
    assert.equal(canceled.status,"Cancelada");
    assert.equal(canceled.review,review.note);
    await admin.ask(api+"/ordens/"+order,204,"PUT",{...orderInput,assigned:null,version:originalOrder.version});
    await technician.ask(resource,404);
    await technician.ask(resource+"/pdf",404);
    assert.equal((await technician.ask(inspections+"?ponto="+point,200)).rows.length,0);
    pointEntry = (await admin.ask(assetPath,200)).item;
    await admin.ask(assetPath+"/situacao",204,"POST",{active:false,version:pointEntry.record.version});
    assert.ok((await admin.ask(web+"/mip?ponto="+point,200)).includes(code));
    await admin.ask(assetPath+"/situacao",204,"POST",{active:true,version:pointEntry.record.version+1});
    console.log("dedetizacao · áreas, pontos, inspeção por ordem, confirmação concorrente, revisão, histórico e PDF");
}

async function waitForIntegration(client, path, predicate) {
    let result;
    for (let attempt=0; attempt<120; attempt++) {
        result = await client.ask(path,200);
        if (predicate(result)) return result;
        await new Promise(resolve=>setTimeout(resolve,250));
    }
    assert.fail("A verificação permaneceu em "+result?.check?.result+" após "+result?.attempts?.length+" tentativas.");
}

async function checkCompanyIntegrations(web, api, client, context, stamp) {
    const endpoint = api+"/integracoes", directory = web+"/integracoes";
    const slug = web.slice(1);
    const rows = await client.ask(endpoint,200);
    const specific = {extintores:["fiscal"],sst:["esocial"],climatizacao:["sensores"],seguranca:["central"],dedetizacao:["whatsapp"],
        "agua-e-gas":["mapas","fiscal"],"energia-solar":["pvgis"],locacao:[]};
    assert.deepEqual(rows.catalog.map(item=>item.key),["identidade","arquivos",...specific[slug]]);
    assert.equal(rows.unit.branchId,context.current.branchId);
    const html = await client.ask(directory,200);
    assert.ok(html.includes("Integrações da empresa") && html.includes("Unidade autorizada"));
    const tech = new Client();
    await tech.authenticate(slug,"tecnico","Tonni-Demo!2026");
    await tech.ask(endpoint,403);
    await tech.ask(directory+"/novo",403);
    await new Client().ask(endpoint,401);
    const otherCompany = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const otherBranch = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
    assert.ok(otherCompany && otherBranch,"A matriz de teste fornece dois contextos de isolamento.");
    const headers = unit => ({"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    await client.ask(endpoint+"?filial="+otherCompany.branchId,404);
    assert.equal((await client.ask(endpoint+"?filial="+otherBranch.branchId,200)).unit.branchId,otherBranch.branchId);
    const input = {operation:randomUUID(),connector:"identidade",environment:"Demonstração",reference:"ref-qa-"+stamp};
    const existing = rows.rows.find(row=>row.connector.key===input.connector);
    const currentPath = existing ? endpoint+"/"+existing.record.id : endpoint;
    const data = existing ? {...input,version:existing.record.version} : input;
    await client.ask(currentPath+"/previa",400,"POST",{...data,connector:"conector-de-fora"});
    await client.ask(currentPath+"/previa",400,"POST",{...data,reference:"https://exemplo.test/a"});
    const preview = await client.ask(currentPath+"/previa",200,"POST",data);
    assert.deepEqual([preview.connector.key,preview.environment,preview.reference],["identidade","Demonstração",input.reference]);
    assert.deepEqual((await client.ask(endpoint,200)).rows,rows.rows);
    const id = existing?.record.id ?? (await client.ask(endpoint,201,"POST",input)).id;
    if (existing) await client.ask(endpoint+"/"+id,204,"PUT",data);
    else assert.equal((await client.ask(endpoint,201,"POST",input)).id,id);
    await client.ask(endpoint,409,"POST",{...input,operation:randomUUID()});
    const record = endpoint+"/"+id, page = directory+"/"+id;
    const before = (await client.ask(record,200)).item.record;
    await client.ask(record,404,"GET",undefined,headers(otherCompany));
    await client.ask(record+"?filial="+otherBranch.branchId,404);
    await client.ask(record,409,"PUT",{...input,version:before.version-1});
    const command = {operation:randomUUID(),version:before.version};
    const [queued,replay] = await Promise.all([client.ask(record+"/verificacoes",202,"POST",command),
        client.ask(record+"/verificacoes",202,"POST",command)]);
    assert.equal(queued.id,replay.id);
    const path = record+"/verificacoes/"+queued.id;
    await tech.ask(path,403);
    await client.ask(path+"?filial="+otherBranch.branchId,404);
    const demonstration = await waitForIntegration(client,path,view=>view.check.finished);
    assert.equal(demonstration.check.result,"Demonstração concluída");
    assert.equal(demonstration.check.version,before.version);
    assert.equal(demonstration.attempts.length,1);
    assert.equal(demonstration.attempts[0].checkId,queued.id);
    assert.ok((await client.ask(page+"?verificacao="+queued.id,200)).includes("Tentativa 1"));
    assert.equal((await client.ask(endpoint,200)).rows.find(row=>row.record.id===id).latest.id,queued.id);

    if (slug==="extintores") {
        await client.ask(record,204,"PUT",{...input,environment:"Produção",version:before.version});
        const version = before.version+1;
        const request = data => client.ask(record+"/verificacoes",202,"POST",data);
        const original = await request({operation:randomUUID(),version});
        const restrictions = await waitForIntegration(client,record+"/verificacoes/"+original.id,view=>view.check.finished);
        assert.equal(restrictions.check.result,"Ambiente indisponível");
        const manual = await request({operation:randomUUID(),version,previous:original.id});
        const manualHistory = await waitForIntegration(client,record+"/verificacoes/"+manual.id,view=>view.check.finished);
        assert.equal(manualHistory.check.previousId,original.id);
        await client.ask(record+"/situacao",204,"POST",{active:false,version});
        await client.ask(record+"/verificacoes",400,"POST",{operation:randomUUID(),version:version+1});
        assert.equal((await client.ask(record,200)).item.status,"Arquivada");
        await client.ask(record+"/situacao",204,"POST",{active:true,version:version+1});
        assert.ok((await client.ask(record,200)).checks.some(check=>check.id===demonstration.check.id));
        assert.match(await client.ask(web+"/auditoria?formato=csv",200),/Solicitar retentativa de integra/);
    }
    if (slug==="locacao") {
        const files = {operation:randomUUID(),connector:"arquivos",environment:"Homologação",reference:"ref-qa-prova"};
        const savedFiles = rows.rows.find(row=>row.connector.key===files.connector);
        const filesId = savedFiles?.record.id ?? (await client.ask(endpoint,201,"POST",files)).id;
        const filesPath = endpoint+"/"+filesId;
        if (savedFiles) await client.ask(filesPath,204,"PUT",{...files,version:savedFiles.record.version});
        const outage = process.env.TONNI_QA_INTEGRATION_TRANSIENT==="1";
        let filesVersion = (await client.ask(filesPath,200)).item.record.version;
        const start = async () => filesPath+"/verificacoes/"+(await client.ask(filesPath+"/verificacoes",202,"POST",{operation:randomUUID(),version:filesVersion})).id;
        if (outage) {
            const stale = await start();
            const delayed = await waitForIntegration(client,stale,view=>view.check.result==="Retentativa agendada");
            assert.ok(delayed.check.nextAttempt && !delayed.check.finished);
            assert.equal(delayed.attempts[0].result,"Falha na verificação");
            await client.ask(filesPath,204,"PUT",{...files,reference:"ref-qa-revisada",version:filesVersion});
            filesVersion++;
            const superseded = await waitForIntegration(client,stale,view=>view.check.finished);
            assert.equal(superseded.check.result,"Configuração substituída");
            assert.equal((await client.ask(filesPath,200)).item.latest,null);
        }
        const checked = await waitForIntegration(client,await start(),view=>view.check.finished);
        assert.equal(checked.check.result,"Conexão verificada");
        assert.equal(checked.attempts.length,outage ? 2 : 1);
        assert.equal(checked.attempts.at(-1).result,"Conexão verificada");
        assert.match(checked.attempts.at(-1).message,/PDF sintético/);
    }
    console.log(slug+" · catálogo e cadastro de integrações, escopo, histórico e verificação pela fila conferidos");
}

async function checkWaterPricing(browser, web, api, context, orderInput, stock, suffix) {
    const page = web+"/precos", pricing = api+"/precos";
    const district = "Área QA "+suffix;
    const input = {productId:stock.id,district,startsOn:"2024-01-01",exchange:"18,00",withoutExchange:"23.50",singleSale:"25.50",deliveryFee:"5"};
    const htmlInput = Object.fromEntries(Object.entries(input).map(([key,value])=>["Input."+key[0].toUpperCase()+key.slice(1),value]));
    const start = page+"/novo?produto="+stock.id+"&q="+suffix+"&p=2";
    const startHtml = await browser.ask(start,200);
    assert.ok(startHtml.includes("Nova tabela de pre") && !startHtml.includes("<dialog id=\"cadastrar-preco"));
    assert.ok((await browser.form(start+"&handler=Previa",{...htmlInput,Mode:"Sem troca",Quantity:"2"},200)).includes("52,00"));
    const invalid = await browser.form(start,{...htmlInput,"Input.Exchange":"19.009",Mode:"Com troca",Quantity:"1"},400);
    assert.match(invalid,/role="alert"/);
    assert.ok(invalid.includes("19.009"));
    assert.equal((await browser.ask(pricing+"?q="+suffix,200)).rows.length,0);
    await browser.form(start,{...htmlInput,Mode:"Com troca",Quantity:"1"});
    const rates = await browser.ask(pricing+"?q="+encodeURIComponent("area qa "+suffix)+"&produto="+stock.id,200);
    const current = rates.rows[0].price;
    const detail = page+"/"+current.id;
    const editor = detail+"/editar?produto="+stock.id+"&q="+suffix+"&p=2";
    assert.ok((await browser.ask(editor,200)).includes("Editar tabela de pre"));
    assert.match(await browser.ask(editor,200),/href="[^"]*q=[^"]*p=2"/);
    await browser.ask(pricing,409,"POST",{...input,district:district.replace("Á","a").toLowerCase()});
    const scheduled = {...input,startsOn:"2099-01-01",exchange:"60",deliveryFee:"15"};
    const attempts = await Promise.all([browser.ask(pricing,[201,409],"POST",scheduled),browser.ask(pricing,[201,409],"POST",scheduled)]);
    assert.equal(attempts.filter(row=>row.id).length,1,"Duas gravações simultâneas criam uma única vigência.");
    const past = await browser.ask(pricing,201,"POST",{...input,startsOn:"2023-01-01",exchange:"15",deliveryFee:"2"});
    const scope = unit=>({"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    for (const unit of [context.units.find(row=>row.companyId!==context.current.companyId),
        context.units.find(row=>row.companyId===context.current.companyId && row.branchId!==context.current.branchId)]) {
        assert.ok(unit);
        await browser.ask(pricing+"/"+current.id,404,"GET",undefined,scope(unit));
        await browser.ask(pricing,400,"POST",input,scope(unit));
        assert.equal((await browser.ask(pricing+"?produto="+stock.id,200,"GET",undefined,scope(unit))).rows.length,0);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(page+"/novo",403);
    await tech.ask(pricing+"/"+current.id,403,"PUT",{...input,version:current.version});
    await new Client().ask(pricing,401);

    const addressInput = {clientId:orderInput.clientUnit,name:"Portaria "+suffix,postalCode:"30140071",street:"Rua da entrega",
        number:"21",district:district.replace("Á","A").toLowerCase(),city:"Belo Horizonte",state:"MG"};
    const {id:address} = await browser.ask(api+"/enderecos",201,"POST",addressInput);
    const uncovered = await browser.ask(api+"/enderecos",201,"POST",{...addressInput,name:"Segundo endereço "+suffix,district:"Outro bairro"});
    const created = await browser.ask(api+"/ordens",201,"POST",{...orderInput,title:"Pedido tarifado "+suffix});
    const order = api+"/ordens/"+created.id, stage = web+"/operacao/pedidos/"+created.id;
    const get = () => browser.ask(order,200);
    const advance = async (key,values,status=200) => browser.ask(order+"/eventos",status,"POST",{
        operationId:randomUUID(),version:(await get()).order.version,stage:key,values
    });
    await advance("produtos",{produto:stock.code,preco:"0",disponivel:"0"});
    assert.ok((await browser.ask(stage,200)).includes("Calcular pr") && !(await browser.ask(stage,200)).includes('name="field_taxa"'));
    assert.ok((await browser.ask(pricing+"/pedido/"+created.id,200)).addresses.some(row=>row.id===address));
    const values = {quantidade:"3",endereco_pedido:address,modalidade:"Com troca",canal:"Telefone",pagamento_previsto:"Pix"};
    const version = (await get()).order.version;
    const previewPath = pricing+"/pedido/"+created.id+"/previa";
    const preview = (selected=values,status=200) => browser.ask(previewPath,status,"POST",{version,values:selected});
    await preview({...values,endereco_pedido:uncovered.id},400);
    await preview({...values,endereco_pedido:randomUUID()},400);
    await preview({...values,quantidade:"0"},400);
    await advance("pedidos",{quantidade:"3",taxa:"0"},400);
    const initial = await preview();
    assert.deepEqual(initial.amounts,{unitPrice:18,fee:5,subtotal:54,total:59});
    assert.equal(initial.startsOn,input.startsOn);
    const revise = (changes,previous,status=204) => browser.ask(pricing+"/"+current.id,status,"PUT",{...input,...changes,version:previous});
    await revise({exchange:"20",deliveryFee:"6"},current.version);
    await revise({exchange:"21"},current.version,409);
    const confirm = {operationId:randomUUID(),version,stage:"pedidos",values,pricingQuote:initial.token};
    await browser.ask(order+"/eventos",409,"POST",confirm);
    const quote = await preview();
    assert.deepEqual(quote.amounts,{unitPrice:20,fee:6,subtotal:60,total:66});
    confirm.pricingQuote = quote.token;
    await browser.ask(order+"/eventos",400,"POST",{...confirm,values:{...values,taxa:"1"}});
    await browser.ask(order+"/eventos",400,"POST",{...confirm,values:{...values,preco_unitario:"1"}});
    await browser.ask(order+"/eventos",200,"POST",confirm);
    assert.equal((await browser.ask(order+"/eventos",200,"POST",confirm)).repeated,true);
    await browser.ask(order+"/eventos",409,"POST",{...confirm,values:{...values,quantidade:"4"}});
    const recorded = JSON.parse((await get()).history.find(event=>event.stage==="pedidos").values);
    assert.equal(recorded.destino_pedido,"Rua da entrega, 21 · Belo Horizonte/MG");
    assert.equal(recorded.preco_unitario,"20.00");
    assert.equal(recorded.total_pedido,"66.00");
    assert.ok(!(await browser.ask(stage,200)).includes(quote.token));
    await revise({exchange:"41",deliveryFee:"16"},current.version+1);
    await advance("separacao",{quantidade:"3",separador:"Separação QA"});
    await advance("rotas",{parada:"1",endereco:"Outro destino"},400);
    await advance("rotas",{parada:"1"});
    const route = JSON.parse((await get()).history.find(event=>event.stage==="rotas").values);
    assert.equal(route.endereco,recorded.destino_pedido);
    await advance("entregas",{entregue:"2",cascos:"2",recebedor:"Cliente QA"});
    assert.equal((await get()).order.amount,46);
    await advance("receber",{valor:"46.01",meio:"Pix"},400);
    await advance("receber",{valor:"46",meio:"Pix"});
    const day = new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(new Date());
    const report = async () => (await browser.ask(api+"/relatorios?from="+day+"&to="+day,200))[0].revenue;
    const revenue = await report();
    await advance("fechamento",{saldo:"Entrega parcial conferida",conferido:"true"});
    assert.equal((await get()).order.amount,46);
    assert.equal(await report(),revenue+46);
    assert.equal((await browser.ask(api+"/cadastros/"+stock.id,200)).balance,stock.balance-2);
    const orderStock = api+"/estoque?ordem="+created.id;
    const orderMoves = (await browser.ask(orderStock,200)).items.reverse();
    assert.deepEqual(orderMoves.map(row=>[row.movement.kind,row.movement.quantity,row.movement.delta,row.movement.before,row.movement.after]),[
        ["Separação",3,-3,stock.balance,stock.balance-3],["Entrega",2,0,stock.balance-3,stock.balance-3],
        ["Devolução",1,1,stock.balance-3,stock.balance-2]]);
    assert.ok(orderMoves.every(row=>row.orderCode && /^\w{2}\d{3}$/.test(row.code) && !!row.movement.eventId));
    assert.ok((await browser.ask(web+"/ordens/"+created.id,200)).includes(web+"/estoque?ordem="+created.id));
    await tech.ask(orderStock,404);
    const status = pricing+"/"+current.id+"/situacao";
    await browser.ask(status,204,"POST",{active:false,version:current.version+2});
    assert.equal((await browser.ask(pricing+"?situacao=arquivada&produto="+stock.id,200)).rows[0].price.id,current.id);
    const next = await browser.ask(api+"/ordens",201,"POST",{...orderInput,title:"Vigência de retorno "+suffix});
    const nextOrder = api+"/ordens/"+next.id, draft = await browser.ask(nextOrder,200);
    const step = await browser.ask(nextOrder+"/eventos",200,"POST",{operationId:randomUUID(),version:draft.order.version,
        stage:"produtos",values:{produto:stock.code,preco:"0",disponivel:"0"}});
    assert.equal((await browser.ask(pricing+"/pedido/"+next.id+"/previa",200,"POST",{version:step.version,values})).startsOn,"2023-01-01");
    await browser.ask(status,204,"POST",{active:true,version:current.version+3});
    assert.equal((await browser.ask(pricing+"/pedido/"+next.id+"/previa",200,"POST",{version:step.version,values})).amounts.total,139);
    assert.ok(past.id);
    console.log("agua-e-gas · tarifas por vigência e filial, prévia, pedido, entrega parcial e recebimento conferidos");
}

async function checkWaterInventory(admin, web, api, context, stock, suffix) {
    const home = api+"/estoque", buying = api+"/compras", suppliers = buying+"/fornecedores", buyPage = web+"/compras";
    const product = api+"/cadastros/"+stock.id;
    const balance = async () => (await admin.ask(product,200)).balance;
    const initial = await balance();
    const starting = (await admin.ask(home+"?produto="+stock.id,200)).items;
    assert.equal(starting.reduce((total,row)=>total+row.movement.delta,0),initial);
    assert.ok(starting.some(row=>row.movement.kind==="Saldo inicial"));
    assert.ok(starting.some(row=>row.movement.kind==="Ajuste" && row.movement.note.includes("ficha do produto")));
    assert.equal((await admin.ask(home+"/saldos",200)).find(row=>row.id===stock.id).balance,initial);
    const date = new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(new Date());
    const search = "Fornecedor QA "+suffix;
    const newSupplier = buyPage+"/fornecedores/novo?q="+suffix;
    const supplierForm = await admin.ask(newSupplier,200);
    await admin.form(newSupplier,{"Input.Name":search,"Input.Phone":"31 3333-0000"});
    const [supplier] = (await admin.ask(suppliers+"?q="+suffix,200)).items;
    const supplierPage = buyPage+"/fornecedores/"+supplier.id, supplierApi = suppliers+"/"+supplier.id;
    const editSupplier = supplierPage+"/editar?q="+suffix;
    assert.deepEqual(editableFields(await admin.ask(editSupplier,200)),editableFields(supplierForm));
    await admin.form(editSupplier,{"Input.Name":search,"Input.Phone":"31 3333-1100","Input.Version":supplier.version});
    const supplierVersion = (await admin.ask(supplierApi,200)).version;
    await admin.form(editSupplier,{"Input.Name":search,"Input.Phone":"31 3333-2200","Input.Version":supplier.version},409);
    assert.ok((await admin.ask(supplierPage,200)).includes("Cadastrar compra deste fornecedor"));

    const createdInput = {operation:randomUUID(),supplierId:supplier.id,productId:stock.id,quantity:4,value:"45,00",expected:"2030-01-01"};
    const purchaseResult = await Promise.all([admin.ask(buying,201,"POST",createdInput),admin.ask(buying,201,"POST",createdInput)]);
    assert.equal(purchaseResult[0].id,purchaseResult[1].id,"Dois envios da compra criam uma única ficha.");
    await admin.ask(buying,409,"POST",{...createdInput,quantity:3});
    const purchase = purchaseResult[0].id, purchaseUrl = buying+"/"+purchase, purchasePage = buyPage+"/"+purchase;
    const old = await admin.ask(purchaseUrl,200);
    assert.equal(old.status,"A receber");
    assert.equal(await balance(),initial);
    const newPage = await admin.ask(buyPage+"/novo?fornecedor="+supplier.id,200);
    const editPage = purchasePage+"/editar?fornecedor="+supplier.id;
    assert.deepEqual(editableFields(await admin.ask(editPage,200)),editableFields(newPage));
    await admin.form(editPage,{"Input.Operation":randomUUID(),"Input.SupplierId":supplier.id,"Input.ProductId":stock.id,
        "Input.Quantity":"5","Input.Value":"51,25","Input.Expected":"2030-01-02","Input.Version":old.purchase.version});
    const current = await admin.ask(purchaseUrl,200);
    assert.equal(current.purchase.quantity,5);
    assert.equal(current.purchase.value,51.25);
    assert.equal(current.purchase.expected,"2030-01-02");
    assert.equal(current.code,old.code);
    await admin.ask(supplierApi+"/situacao",400,"POST",{active:false,version:supplierVersion});
    await admin.ask(purchaseUrl+"/receber",400,"POST",{operation:randomUUID(),version:current.purchase.version,day:date});

    const receipt = {operation:randomUUID(),version:current.purchase.version,day:date};
    const firstPreview = await admin.ask(purchaseUrl+"/receber/previa",200,"POST",receipt);
    assert.deepEqual([firstPreview.before,firstPreview.after],[initial,initial+5]);
    const adjustment = {operation:randomUUID(),productId:stock.id,direction:"Saída",quantity:1,day:date,reason:"Conferência QA "+suffix};
    await admin.ask(home+"/ajustes/previa",400,"POST",{...adjustment,quantity:initial+1});
    await admin.ask(home+"/ajustes/previa",400,"POST",{...adjustment,day:"2099-01-01"});
    const correction = await admin.ask(home+"/ajustes/previa",200,"POST",adjustment);
    const adjustInput = {...adjustment,confirmation:correction.signature};
    const changed = await admin.ask(home+"/ajustes",201,"POST",adjustInput);
    assert.deepEqual(await admin.ask(home+"/ajustes",201,"POST",adjustInput),changed);
    await admin.ask(home+"/ajustes",409,"POST",{...adjustInput,quantity:2});
    assert.equal(await balance(),initial-1);
    const detail = await admin.ask(web+"/estoque/"+changed.id,200);
    const renderedNote = detail.match(/<dt>Motivo<\/dt><dd>([^<]+)<\/dd>/)?.[1];
    assert.equal(renderedNote?.replace(/&#x([a-f0-9]+);/gi,(_,hex)=>String.fromCodePoint(parseInt(hex,16))),adjustment.reason);
    await admin.ask(purchaseUrl+"/receber",409,"POST",{...receipt,confirmation:firstPreview.signature});
    const preview = await admin.ask(purchaseUrl+"/receber/previa",200,"POST",receipt);
    const receive = {...receipt,confirmation:preview.signature};
    const accepted = await admin.ask(purchaseUrl+"/receber",200,"POST",receive);
    assert.deepEqual(await admin.ask(purchaseUrl+"/receber",200,"POST",receive),accepted);
    await admin.ask(purchaseUrl+"/receber",409,"POST",{...receive,operation:randomUUID()});
    assert.equal(await balance(),initial+4);
    const saved = await admin.ask(purchaseUrl,200);
    assert.equal(saved.status,"Recebida");
    assert.equal(saved.purchase.received,date);
    assert.equal(saved.movementId,accepted.movement);
    assert.ok((await admin.ask(purchasePage,200)).includes(web+"/estoque/"+saved.movementId));
    const [entry] = (await admin.ask(home+"?compra="+purchase+"&tipo=Compra&inicio="+date+"&fim="+date,200)).items;
    assert.deepEqual([entry.movement.kind,entry.movement.purchaseId,entry.movement.quantity,entry.movement.delta,entry.movement.after],
        ["Compra",purchase,5,5,initial+4]);
    assert.equal(entry.purchaseCode,saved.code);
    assert.equal((await admin.ask(home+"?q="+saved.code,200)).items[0].movement.id,entry.movement.id);
    await admin.ask(purchaseUrl,409,"PUT",{...createdInput,version:current.purchase.version});
    await admin.ask(purchaseUrl+"/cancelar",400,"POST",{version:saved.purchase.version,reason:"Já recebida"});
    const pending = await admin.ask(buying,201,"POST",{...createdInput,operation:randomUUID(),quantity:2});
    const waiting = (await admin.ask(buying+"/"+pending.id,200)).purchase;
    await admin.form(buyPage+"/"+pending.id+"?handler=Cancelar",{version:waiting.version,reason:"Recebimento descartado no teste"},302,
        buyPage+"/"+pending.id);
    assert.equal((await admin.ask(buying+"/"+pending.id,200)).status,"Cancelada");
    assert.equal(await balance(),initial+4);
    await admin.ask(supplierApi+"/situacao",204,"POST",{active:false,version:supplierVersion});
    await admin.ask(buying,400,"POST",{...createdInput,operation:randomUUID()});
    assert.equal((await admin.ask(suppliers+"?arquivados=true&q="+suffix,200)).items[0].id,supplier.id);
    await admin.ask(supplierApi+"/situacao",204,"POST",{active:true,version:supplierVersion+1});
    for (const unit of [context.units.find(row=>row.companyId!==context.current.companyId),
        context.units.find(row=>row.companyId===context.current.companyId && row.branchId!==context.current.branchId)]) {
        assert.ok(unit);
        const scope = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        for (const endpoint of [supplierApi,purchaseUrl,home+"/"+entry.movement.id]) await admin.ask(endpoint,404,"GET",undefined,scope);
        await admin.ask(buying,400,"POST",{...createdInput,operation:randomUUID()},scope);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(web+"/estoque",200);
    await tech.ask(web+"/estoque/ajustar",403);
    await tech.ask(buyPage,403);
    await tech.ask(home+"/ajustes/previa",403,"POST",adjustment);
    console.log("agua-e-gas · fornecedor, compras, prévia, ajuste, entrada única, saldo e isolamento do estoque conferidos");
    return saved.purchase;
}

async function checkWaterVessels(admin, web, api, context, operation, stock, suffix) {
    const ledger = api+"/vasilhames", types = ledger+"/tipos", loans = api+"/comodato";
    const typePage = web+"/vasilhames/tipos";
    const label = "Galao 20 L QA "+suffix;
    const form = await admin.ask(typePage+"/novo",200);
    await admin.form(typePage+"/novo",{"Input.Name":label,"Input.Products":stock.id});
    const type = (await admin.ask(types,200)).find(item=>item.name===label);
    assert.ok(type);
    const typeUrl = types+"/"+type.id;
    const editingType = await admin.ask(typePage+"/"+type.id+"/editar",200);
    assert.deepEqual(editableFields(editingType),editableFields(form));
    assert.deepEqual((await admin.ask(typeUrl,200)).products,[stock.id]);
    await admin.ask(types,400,"POST",{name:"Duplicar vínculo "+suffix,products:[stock.id]});
    const [ownMembership] = (await admin.ask(api+"/equipe?unidade="+context.current.branchId+"&q="+encodeURIComponent(context.user),200))
        .filter(row=>row.name===context.user);
    assert.ok(ownMembership?.account);
    const made = await admin.ask(api+"/ordens",201,"POST",{...operation,assigned:ownMembership.account,title:"Troca QA "+suffix});
    const order = api+"/ordens/"+made.id, stage = web+"/operacao/pedidos/"+made.id;
    const get = () => admin.ask(order,200);
    const advance = async (key,values,status=200) => admin.ask(order+"/eventos",status,"POST",{
        operationId:randomUUID(),version:(await get()).order.version,stage:key,values
    });
    // Keep the order free of price tables while exercising the physical container workflow.
    const localProduct = await admin.ask(api+"/cadastros",201,"POST",{code:"TR"+suffix,name:"Produto de troca QA "+suffix,balance:9,price:18});
    const revision = (await admin.ask(typeUrl,200)).type.version;
    await admin.ask(typeUrl,204,"PUT",{name:label,products:[stock.id,localProduct.id],version:revision});
    await advance("produtos",{produto:"TR"+suffix,preco:"18",disponivel:"9"});
    assert.ok((await admin.ask(stage,200)).includes('name="field_modalidade"'));
    assert.equal(JSON.parse((await get()).history.find(row=>row.stage==="produtos").values).tipo_vasilhame,label);
    await advance("pedidos",{quantidade:"3",taxa:"5"},400);
    await advance("pedidos",{quantidade:"3",taxa:"5",modalidade:"Com troca"});
    await admin.ask(typeUrl,204,"PUT",{name:label,products:[stock.id],version:revision+1});
    const newer = await admin.ask(types,201,"POST",{name:"Outro tipo "+suffix,products:[localProduct.id]});
    await advance("separacao",{quantidade:"3",separador:"Separação QA"});
    await advance("rotas",{parada:"1",endereco:"Rua de teste"});
    const delivery = {operationId:randomUUID(),version:(await get()).order.version,stage:"entregas",
        values:{entregue:"2",cascos:"1",recebedor:"Pessoa de teste"}};
    const sync = api+"/campo/"+made.id+"/sincronizar";
    await admin.ask(sync,400,"POST",{...delivery,values:{...delivery.values,cascos:"3"}});
    assert.equal((await admin.ask(ledger+"?ordem="+made.id,200)).items.length,0);
    await admin.ask(sync,200,"POST",delivery);
    assert.equal((await admin.ask(sync,200,"POST",delivery)).repeated,true);
    const entries = (await admin.ask(ledger+"?ordem="+made.id,200)).items;
    assert.equal(entries.length,2);
    assert.ok(entries.every(item=>item.movement.typeId===type.id && item.orderCode && /^\w{2}\d{3}$/.test(item.code)));
    assert.deepEqual(Object.fromEntries(entries.map(item=>[item.movement.kind,item.movement.pendingDelta])),{"Troca":0,"Casco pendente":1});
    const balance = async () => (await admin.ask(ledger+"/saldos?cliente="+operation.clientUnit+"&vasilhame="+type.id,200))[0];
    assert.equal((await balance()).pending,1);
    const movement = {operation:randomUUID(),client:operation.clientUnit,type:type.id,order:made.id,kind:"Retorno",quantity:1,condition:"Em bom estado"};
    await admin.ask(ledger+"/previa",400,"POST",{...movement,type:newer.id});
    await admin.ask(ledger+"/previa",400,"POST",{...movement,kind:"Casco pendente"});
    await admin.ask(ledger+"/previa",400,"POST",{...movement,quantity:2});
    const html = await admin.ask(web+"/vasilhames/novo?ordem="+made.id,200);
    assert.match(html,/Pedido de origem/);
    const movementPreview = await admin.ask(ledger+"/previa",200,"POST",movement);
    assert.deepEqual([movementPreview.before,movementPreview.after],[1,0]);
    await admin.ask(ledger,400,"POST",movement);
    const confirmed = await admin.ask(ledger,201,"POST",{...movement,confirmation:movementPreview.signature});
    assert.deepEqual(await admin.ask(ledger,201,"POST",{...movement,confirmation:movementPreview.signature}),confirmed);
    assert.equal(await balance(),undefined);
    const noExchange = await admin.ask(api+"/ordens",201,"POST",{...operation,title:"Sem troca QA "+suffix});
    const sale = api+"/ordens/"+noExchange.id;
    const saleStage = async (key,values,status=200) => admin.ask(sale+"/eventos",status,"POST",{
        operationId:randomUUID(),version:(await admin.ask(sale,200)).order.version,stage:key,values
    });
    await saleStage("produtos",{produto:"TR"+suffix,preco:"18",disponivel:"0"});
    await saleStage("pedidos",{quantidade:"1",taxa:"5",modalidade:"Sem troca"});
    await saleStage("separacao",{quantidade:"1",separador:"Equipe QA"});
    await saleStage("rotas",{parada:"1",endereco:"Rua de teste"});
    await saleStage("entregas",{entregue:"1",cascos:"1",recebedor:"Pessoa de teste"},400);
    await saleStage("entregas",{entregue:"1",cascos:"0",recebedor:"Pessoa de teste"});
    assert.equal((await admin.ask(ledger+"?ordem="+noExchange.id,200)).items.length,0);
    await admin.ask(ledger+"/previa",400,"POST",{...movement,order:noExchange.id,type:newer.id,kind:"Casco pendente"});

    const draft = {operation:randomUUID(),client:operation.clientUnit,type:type.id,quantity:4,deliveryDay:"2025-12-01",due:"2025-12-02",
        responsible:"Responsavel QA",replacementValue:"88,90",terms:"Termo de teste "+suffix};
    const newLoan = web+"/comodato/novo?cliente="+operation.clientUnit+"&vasilhame="+type.id;
    const register = await admin.ask(newLoan,200);
    await admin.ask(loans+"/previa",400,"POST",{...draft,due:"2025-11-30"});
    assert.equal((await admin.ask(loans+"/previa",200,"POST",draft)).replacementValue,88.9);
    const created = await admin.ask(loans,201,"POST",draft);
    assert.deepEqual(await admin.ask(loans,201,"POST",draft),created);
    const path = loans+"/"+created.id;
    const ui = web+"/comodato/"+created.id;
    const edit = ui+"/editar";
    assert.deepEqual(editableFields(await admin.ask(edit,200)),editableFields(register));
    const item = (await admin.ask(path,200)).item;
    await admin.ask(path+"/termo",400);
    await admin.form(edit,{"Input.Operation":randomUUID(),"Input.Client":operation.clientUnit,"Input.Type":type.id,
        "Input.Quantity":"5","Input.DeliveryDay":draft.deliveryDay,"Input.Due":draft.due,"Input.Responsible":draft.responsible,
        "Input.ReplacementValue":draft.replacementValue,"Input.Terms":draft.terms,"Input.Version":item.version});
    const saved = await admin.ask(path,200);
    assert.equal(saved.item.quantity,5);
    assert.equal(saved.status,"Rascunho");
    assert.equal(await balance(),undefined);
    const issue = {operation:randomUUID(),version:saved.item.version};
    const issuePreview = await admin.ask(path+"/entrega/previa",200,"POST",issue);
    assert.equal(issuePreview.after,5);
    const delivered = await admin.ask(path+"/entrega",200,"POST",{...issue,confirmation:issuePreview.signature});
    assert.deepEqual(await admin.ask(path+"/entrega",200,"POST",{...issue,confirmation:issuePreview.signature}),delivered);
    assert.equal((await balance()).loaned,5);
    assert.equal((await admin.ask(path,200)).status,"Vencido");
    assert.equal((await admin.ask(loans+"?situacao=Vencido&cliente="+operation.clientUnit,200)).items[0].item.id,created.id);
    const pdf = await admin.ask(path+"/termo",200);
    assert.ok(pdf.startsWith("%PDF") && pdf.includes(draft.terms));
    const returned = async quantity => {
        const input = {operation:randomUUID(),version:(await admin.ask(path,200)).item.version,quantity,condition:"Conferido"};
        const preview = await admin.ask(path+"/devolucao/previa",200,"POST",input);
        const action = {...input,confirmation:preview.signature};
        const result = await admin.ask(path+"/devolucao",200,"POST",action);
        assert.deepEqual(await admin.ask(path+"/devolucao",200,"POST",action),result);
        return preview.after;
    };
    const returnVersion = (await admin.ask(path,200)).item.version;
    const alternatives = await Promise.all([1,2].map(async () => {
        const input = {operation:randomUUID(),version:returnVersion,quantity:2,condition:"Conferido"};
        const preview = await admin.ask(path+"/devolucao/previa",200,"POST",input);
        return {...input,confirmation:preview.signature};
    }));
    const responses = await Promise.all(alternatives.map(action=>admin.ask(path+"/devolucao",[200,409],"POST",action)));
    assert.equal(responses.filter(result=>result.movement).length,1,"Uma devolução com a revisão atual é registrada.");
    assert.equal((await balance()).loaned,3);
    await admin.ask(path+"/devolucao/previa",400,"POST",{operation:randomUUID(),version:(await admin.ask(path,200)).item.version,quantity:4});
    assert.equal(await returned(3),0);
    assert.equal(await balance(),undefined);
    assert.equal((await admin.ask(path,200)).status,"Devolvido");
    assert.equal((await admin.ask(ledger+"?comodato="+created.id,200)).items.length,3);
    assert.equal(await admin.ask(path+"/termo",200),pdf,"O termo inicial é preservado depois da devolução.");
    const cancelled = await admin.ask(loans,201,"POST",{...draft,operation:randomUUID()});
    await admin.form(web+"/comodato/"+cancelled.id+"?handler=Cancelar",{version:1,reason:"Cliente desistiu"},302,web+"/comodato/"+cancelled.id);
    assert.equal((await admin.ask(loans+"/"+cancelled.id,200)).status,"Cancelado");
    const other = context.units.find(item=>item.companyId!==context.current.companyId);
    const branch = context.units.find(item=>item.companyId===context.current.companyId && item.branchId!==context.current.branchId);
    for (const unit of [other,branch]) {
        const scope = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        for (const endpoint of [path,path+"/termo",typeUrl,ledger+"/"+confirmed.id])
            await admin.ask(endpoint,404,"GET",undefined,scope);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(web+"/vasilhames",200);
    await tech.ask(web+"/vasilhames/novo",403);
    await tech.ask(web+"/comodato",403);
    await tech.ask(ledger+"?ordem="+made.id,404);
    console.log("agua-e-gas · tipos de vasilhame, troca offline, retorno, comodato, termo, concorrência e isolamento conferidos");
    return created.id;
}

async function checkWaterSupplyBilling(admin, web, api, context, suffix) {
    const day = offset => new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"})
        .format(new Date(Date.now()+offset*86400000));
    const [first,today,next,ends] = [-7,0,7,15].map(day);
    const [client] = await admin.ask(api+"/clientes",200);
    const {id:product} = await admin.ask(api+"/cadastros",201,"POST",{code:"RF"+suffix.toUpperCase(),name:"Produto da recorrência QA "+suffix,balance:4,price:15});
    const base = api+"/contratos", receivables = api+"/contas-a-receber";
    const {id} = await admin.ask(base,201,"POST",{operation:randomUUID(),client:client.localId,product,quantity:1,unitPrice:"15",
        deliveryFee:"2",periodAmount:"123,40",billingPeriod:"Semanal",firstBilling:first,startsOn:first,endsOn:ends,terms:"Serviço periódico fictício"});
    const contract = base+"/"+id, charges = contract+"/cobrancas", settings = charges+"/configuracao", screen = web+"/contratos/"+id;
    const read = () => admin.ask(charges,200);
    const version = async () => (await admin.ask(contract,200)).item.version;
    const report = async () => (await admin.ask(api+`/relatorios?from=${today}&to=${today}`,200)).find(row=>row.branchId===context.current.branchId).revenue;
    await admin.ask(settings,400,"POST",{version:await version(),from:first,automatic:false});
    await admin.ask(contract+"/ativar",204,"POST",{version:await version()});
    assert.equal((await read()).from,null);
    await admin.ask(charges,400,"POST",{period:first});
    const before = await report();
    const original = await version();
    await admin.ask(settings,400,"POST",{version:original,from:day(-6),automatic:false});
    await admin.form(screen+"?handler=ConfigurarCobranca",{version:original,from:first,automatic:false},302,screen);
    assert.deepEqual([(await read()).next,(await read()).canIssue],[first,true]);
    await admin.ask(settings,409,"POST",{version:original,from:first,automatic:true});
    await admin.ask(charges,400,"POST",{period:today});
    const repeated = await Promise.all([1,2].map(()=>admin.ask(charges,200,"POST",{period:first})));
    assert.equal(repeated[0].id,repeated[1].id);
    const title = receivables+"/"+repeated[0].id;
    const record = await admin.ask(title,200);
    assert.deepEqual([record.header.orderId,record.header.issuedOn,record.header.dueOn,record.header.amount,record.header.received,
        record.header.supplyCharge.contract,record.header.supplyCharge.period,record.header.supplyCharge.automatic,record.parts.length],
        [null,today,first,123.40,0,id,first,false,1]);
    await admin.ask(title,400,"PUT",{version:record.header.version,clientUnitId:client.localId,issuedOn:today,dueOn:today,amount:100,description:"Valor alterado"});
    await admin.ask(title+"/parcelas",400,"PUT",{version:record.header.version,parts:[{dueOn:today,amount:123.40}]});
    await admin.ask(settings,400,"POST",{version:await version(),from:today,automatic:true});
    await admin.ask(settings,204,"POST",{version:await version(),from:first,automatic:true});
    let billing = await read();
    for (let attempt=0; billing.items.length<2 && attempt<45; attempt++) {
        await new Promise(resolve=>setTimeout(resolve,500));
        billing = await read();
    }
    assert.deepEqual(billing.items.map(row=>[row.period,row.amount,row.automatic]),[[today,123.40,true],[first,123.40,false]],billing.automation);
    assert.equal(billing.next,next);
    assert.equal((await admin.ask(charges,200,"POST",{period:today})).id,billing.items[0].id);
    await admin.ask(charges,400,"POST",{period:next});
    const cash = (await admin.ask(api+`/caixa?inicio=${today}&fim=${today}`,200)).lines;
    assert.ok(!cash.some(line=>billing.items.some(charge=>charge.id===line.source)));
    assert.ok(Math.abs((await report())-before-246.80)<0.005,"Cada competência entra uma vez no faturamento da filial.");
    const automatic = receivables+"/"+billing.items[0].id;
    await admin.ask(automatic+"/cancelar",204,"POST",{version:(await admin.ask(automatic,200)).header.version,reason:"Cancelamento fictício"});
    const cancelled = (await read()).items.find(row=>row.period===today);
    assert.deepEqual([cancelled.id,cancelled.cancelled,cancelled.balance],[billing.items[0].id,true,0]);
    assert.equal((await admin.ask(charges,200,"POST",{period:today})).id,cancelled.id);
    assert.ok(Math.abs((await report())-before-123.40)<0.005,"A competência cancelada sai do faturamento da filial.");
    await admin.ask(automatic+"/restaurar",204,"POST",{version:(await admin.ask(automatic,200)).header.version});
    assert.ok(Math.abs((await report())-before-246.80)<0.005,"A restauração mantém o mesmo título e repõe o valor no faturamento.");
    const {id:payment} = await admin.ask(title+"/baixas",201,"POST",{operation:randomUUID(),version:record.header.version,
        receivedOn:today,amount:20,method:"Pix",reference:"Baixa fictícia"});
    assert.ok(payment);
    const registered = (await admin.ask(api+`/caixa?inicio=${today}&fim=${today}`,200)).lines.find(line=>line.source===record.header.id);
    assert.deepEqual([registered.kind,registered.amount,registered.method],["Recebimento",20,"Pix"]);
    await admin.ask(settings,204,"POST",{version:await version(),from:first,automatic:false});
    assert.equal((await read()).automation,"Desativada");
    await admin.ask(contract+"/encerrar",204,"POST",{version:await version(),reason:"Encerramento fictício"});
    assert.equal((await read()).next,null);
    assert.equal((await read()).items.length,2);
    for (const unit of context.units.filter(unit=>unit.branchId!==context.current.branchId)) {
        const scope={"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(charges,404,"GET",undefined,scope);
        await admin.ask(title,404,"GET",undefined,scope);
        await admin.ask(charges,404,"POST",{period:first},scope);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(charges,403);
    console.log("agua-e-gas · geração manual e automática, competência única, saldo, caixa, relatório e isolamento do faturamento por contrato conferidos");
    return record.header.id;
}

async function checkWaterFiscal(admin, web, api, context, order, receivable, suffix) {
    const base = api+"/fiscal", page = web+"/fiscal";
    const operation = await admin.ask(api+"/ordens/"+order,200);
    const drafts = await admin.ask(base+"/origens?q="+operation.order.number,200);
    assert.ok(drafts.some(row=>row.key==="pedido:"+order));
    assert.ok((await admin.ask(web+"/ordens/"+order,200)).includes(page+"/novo?origem=pedido:"+order));
    const input = {operation:randomUUID(),kind:"NF-e de produto",source:"pedido:"+order,environment:"Homologação"};
    await admin.ask(base,400,"POST",input);
    await admin.ask(base+"/previa",400,"POST",{...input,kind:"NFS-e"});
    const preview = await admin.ask(base+"/previa",200,"POST",input);
    assert.deepEqual([preview.snapshot.item.quantity,preview.snapshot.item.unitPrice,preview.snapshot.item.deliveryFee,preview.snapshot.item.total],
        [2,13.25,2.50,29]);
    await admin.ask(base,409,"POST",{...input,fingerprint:"desatualizada"});
    const saved = {...input,fingerprint:preview.fingerprint};
    const repeated = await Promise.all([1,2].map(()=>admin.ask(base,201,"POST",saved)));
    assert.deepEqual(repeated[0],repeated[1]);
    const {id} = repeated[0], detail = base+"/"+id, screen = page+"/"+id;
    assert.ok((await admin.ask(page+"/novo?origem=pedido:"+order,200)).includes('value="pedido:'+order+'"'));
    assert.ok((await admin.ask(screen+"/editar",200)).includes("Gerar pr"));
    const productionEdit = {...input,operation:randomUUID(),environment:"Produção",version:1};
    const editedPreview = await admin.ask(detail+"/previa",200,"POST",productionEdit);
    await admin.ask(detail,204,"PUT",{...productionEdit,fingerprint:editedPreview.fingerprint});
    const edited = await admin.ask(detail,200);
    assert.deepEqual([edited.header.id,edited.header.environment,edited.snapshot.item.source],[id,"Produção",input.source]);
    assert.deepEqual(await admin.ask(base,201,"POST",saved),repeated[0]);
    await admin.ask(detail,409,"PUT",{...productionEdit,fingerprint:editedPreview.fingerprint});
    const sandboxEdit = {...input,operation:randomUUID(),version:edited.header.version};
    const sandboxPreview = await admin.ask(detail+"/previa",200,"POST",sandboxEdit);
    await admin.ask(detail,204,"PUT",{...sandboxEdit,fingerprint:sandboxPreview.fingerprint});
    const record = await admin.ask(detail,200);
    assert.match(record.header.code,/^DF\d{3,}$/);
    const originalPdf = await admin.ask(detail+"/pdf",200);
    assert.ok(originalPdf.startsWith("%PDF") && originalPdf.includes("SEM VALOR FISCAL") && originalPdf.includes(operation.order.number));
    await admin.ask(base,409,"POST",{...saved,operation:randomUUID()});
    const attempt = {operation:randomUUID(),version:record.header.version};
    const attempts = await Promise.all([1,2].map(()=>admin.ask(detail+"/simular",200,"POST",attempt)));
    assert.deepEqual(attempts[0],attempts[1]);
    assert.equal(attempts[0].status,"Conferido no teste");
    await admin.ask(detail+"/simular",409,"POST",{...attempt,operation:randomUUID()});
    assert.equal((await admin.ask(detail,200)).attempts.length,1);
    assert.equal(await admin.ask(detail+"/pdf?tentativa=1",200),originalPdf);
    const archived = {version:(await admin.ask(detail,200)).header.version,archived:true,reason:"Revisão interna de teste"};
    await admin.ask(detail+"/situacao",204,"POST",archived);
    assert.equal((await admin.ask(detail,200)).header.status,"Arquivado");
    await admin.ask(detail+"/situacao",204,"POST",{version:archived.version+1,archived:false});

    const contract = {operation:randomUUID(),kind:"NFS-e",source:"contrato:"+receivable,environment:"Produção"};
    const contractPreview = await admin.ask(base+"/previa",200,"POST",contract);
    assert.ok(contractPreview.snapshot.item.period);
    assert.equal(contractPreview.snapshot.item.total,123.4);
    const production = await admin.ask(base,201,"POST",{...contract,fingerprint:contractPreview.fingerprint});
    await admin.ask(base+"/"+production.id+"/simular",400,"POST",{operation:randomUUID(),version:1});
    assert.equal((await admin.ask(base+"/"+production.id,200)).attempts.length,0);
    assert.ok((await admin.ask(web+"/contas-a-receber/"+receivable,200)).includes(page+"/novo?origem=contrato:"+receivable));

    const stock = await admin.ask(api+"/cadastros",201,"POST",{code:"DF"+suffix,name:"Produto fiscal QA "+suffix,balance:5,price:20});
    const saleInput = {operation:randomUUID(),product:stock.id,quantity:2,method:"Pix"};
    const saleQuote = await admin.ask(api+"/balcao/previa",200,"POST",saleInput);
    const sale = await admin.ask(api+"/balcao",201,"POST",{...saleInput,confirmation:saleQuote.signature});
    const saleDraft = {...input,operation:randomUUID(),source:"balcao:"+sale.id};
    const salePreview = await admin.ask(base+"/previa",200,"POST",saleDraft);
    assert.equal(salePreview.snapshot.item.total,40);
    const draftSale = await admin.ask(base,201,"POST",{...saleDraft,fingerprint:salePreview.fingerprint});
    const salePath = base+"/"+draftSale.id;
    assert.ok((await admin.ask(web+"/balcao/"+sale.id,200)).includes(page+"/novo?origem=balcao:"+sale.id));
    const saleVersion = (await admin.ask(api+"/balcao/"+sale.id,200)).version;
    await admin.ask(api+"/balcao/"+sale.id+"/cancelar",204,"POST",{version:saleVersion,reason:"Cancelamento da venda fictícia"});
    const rejected = await admin.ask(salePath+"/simular",200,"POST",{operation:randomUUID(),version:1});
    assert.ok(rejected.status==="Rejeitado no teste" && rejected.message.includes("cancelada"));
    assert.equal((await admin.ask(salePath,200)).snapshot.item.total,40);
    assert.ok((await admin.ask(base+"?situacao="+encodeURIComponent("Rejeitado no teste"),200)).items.some(row=>row.id===draftSale.id));

    for (const unit of context.units.filter(unit=>unit.branchId!==context.current.branchId)) {
        const scope = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(detail,404,"GET",undefined,scope);
        await admin.ask(detail+"/pdf",404,"GET",undefined,scope);
        await admin.ask(base+"/previa",404,"POST",input,scope);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(page,403);
    await tech.ask(base+"/origens",403);
    console.log("agua-e-gas · carteira fiscal, três origens, prévia preservada, simulação, rejeição, reenvio e isolamento conferidos");
}

async function checkWaterSupply(admin, web, api, context, operation, stock, loan, suffix) {
    const page = web+"/contratos", contracts = api+"/contratos";
    const day = date => new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(date);
    const today = day(new Date()), future = day(new Date(Date.now()+40*86400000)), after = day(new Date(Date.now()+41*86400000));
    const address = await admin.ask(api+"/enderecos",201,"POST",{clientId:operation.clientUnit,name:"Contrato "+suffix,
        postalCode:"30140071",street:"Rua do contrato",number:"7",district:"Bairro contratual",city:"Belo Horizonte",state:"MG"});
    const draft = {operation:randomUUID(),client:operation.clientUnit,product:stock.id,loan,quantity:3,unitPrice:"12,50",deliveryFee:"2,50",
        periodAmount:"150",billingPeriod:"Mensal",firstBilling:today,startsOn:today,endsOn:future,terms:"Acordo ficticio "+suffix};
    const rate = await admin.ask(api+"/precos",201,"POST",{productId:stock.id,district:"Bairro contratual",startsOn:today,
        exchange:"77",withoutExchange:"79",singleSale:"81",deliveryFee:"9"});
    const form = web+"/contratos/novo?comodato="+loan;
    const initial = await admin.ask(form,200);
    assert.ok(initial.includes(web+"/comodato/"+loan));
    const formData = Object.fromEntries(Object.entries(draft).map(([key,value])=>["Input."+key[0].toUpperCase()+key.slice(1),value]));
    const invalid = await admin.form(form+"&handler=Previa",{...formData,"Input.UnitPrice":"0"},400);
    assert.ok(invalid.includes("role=\"alert\"") && invalid.includes("combinado por unidade maior que zero"));
    assert.ok((await admin.form(form+"&handler=Previa",formData,200)).includes("40,00"));
    assert.equal((await admin.ask(contracts+"?cliente="+operation.clientUnit,200)).items.filter(row=>row.item.terms===draft.terms).length,0);
    await admin.ask(contracts+"/previa",400,"POST",{...draft,loan:randomUUID()});
    await admin.ask(contracts+"/previa",400,"POST",{...draft,firstBilling:after});
    await admin.form(form,formData);
    const {id} = await admin.ask(contracts,201,"POST",draft);
    await admin.ask(contracts,409,"POST",{...draft,quantity:4});
    const path = contracts+"/"+id, detail = page+"/"+id, editor = detail+"/editar";
    let item = await admin.ask(path,200);
    assert.match(item.code,/^CF\d{3}$/);
    assert.equal(item.status,"Rascunho");
    assert.equal(item.item.loanId,loan);
    assert.deepEqual(editableFields(await admin.ask(editor,200)),editableFields(initial));
    await admin.ask(path+"/documento",400);
    const orderInput = {...operation,title:"Fornecimento QA "+suffix,due:today,waterSupplyContractId:id};
    await admin.ask(api+"/ordens",400,"POST",orderInput);
    await admin.form(editor,{...formData,"Input.Version":item.item.version,"Input.UnitPrice":"13,25"});
    await admin.ask(path,409,"PUT",{...draft,version:item.item.version});
    item = await admin.ask(path,200);
    assert.equal(item.item.unitPrice,13.25);
    await admin.form(detail+"?handler=Ativar",{version:item.item.version},302,detail);
    item = await admin.ask(path,200);
    assert.equal(item.status,"Vigente");
    assert.equal(item.nextBilling,today);
    assert.ok((await admin.ask(contracts+"?q="+item.code+"&situacao=Vigente",200)).items.some(row=>row.item.id===id));
    await admin.ask(path,400,"PUT",{...draft,version:item.item.version});
    const pdf = await admin.ask(path+"/documento",200);
    assert.ok(pdf.startsWith("%PDF") && pdf.includes(draft.terms));
    await admin.ask(api+"/ordens",400,"POST",{...orderInput,due:after});
    const open = await admin.ask(web+"/ordens/novo?contrato="+id,200);
    assert.ok(open.includes(detail) && open.includes(item.code));
    const pair = await Promise.all([1,2].map(()=>admin.ask(api+"/ordens",201,"POST",orderInput)));
    assert.deepEqual(pair[0],pair[1]);
    const created = pair[0];
    await admin.ask(api+"/ordens",409,"POST",{...orderInput,title:"Duplicado "+suffix});
    const order = api+"/ordens/"+created.id, get = () => admin.ask(order,200);
    await admin.ask(order,400,"PUT",{...orderInput,version:(await get()).order.version,due:future});
    assert.equal((await get()).waterSupply.code,item.code);
    assert.equal((await admin.ask(path+"/pedidos",200)).items[0].contractVersion,item.item.version);
    const advance = async (key,values,status=200) => admin.ask(order+"/eventos",status,"POST",{
        operationId:randomUUID(),version:(await get()).order.version,stage:key,values
    });
    await advance("produtos",{produto:"OUTRO",preco:"0",disponivel:"0"},400);
    await advance("produtos",{produto:stock.code,preco:"0",disponivel:"0"});
    assert.ok(/Condições do contrato CF\d{3}/.test(await admin.ask(web+"/operacao/pedidos/"+created.id,200)));
    const values = {quantidade:"3",endereco_pedido:address.id,modalidade:"Com troca",canal:"Telefone",pagamento_previsto:"Pix"};
    const previewPath = api+"/precos/pedido/"+created.id+"/previa", version = (await get()).order.version;
    await admin.ask(previewPath,400,"POST",{version,values:{...values,quantidade:"2"}});
    const quote = await admin.ask(previewPath,200,"POST",{version,values});
    assert.deepEqual(quote.amounts,{unitPrice:13.25,fee:2.5,subtotal:39.75,total:42.25});
    await admin.ask(path+"/encerrar",204,"POST",{version:item.item.version,reason:"Fim do acordo"});
    assert.equal((await admin.ask(path,200)).status,"Encerrado");
    assert.equal(await admin.ask(path+"/documento",200),pdf);
    await admin.ask(api+"/ordens",400,"POST",{...orderInput,due:future});
    const confirm = {operationId:randomUUID(),version,stage:"pedidos",values,pricingQuote:quote.token};
    await admin.ask(order+"/eventos",200,"POST",confirm);
    assert.equal((await admin.ask(order+"/eventos",200,"POST",confirm)).repeated,true);
    const planned = await admin.ask(api+"/simulador/pedidos/"+created.id,200);
    assert.deepEqual([planned.units,planned.revenue,planned.delivered],[3,42.25,false]);
    await advance("separacao",{quantidade:"3",separador:"Separação QA"});
    await advance("rotas",{parada:"1"});
    await advance("entregas",{entregue:"2",cascos:"2",recebedor:"Cliente QA"});
    assert.equal((await get()).order.amount,29);
    await advance("receber",{valor:"29.01",meio:"Pix"},400);
    await advance("receber",{valor:"29",meio:"Pix"});
    const immediate = (await admin.ask(api+"/contas-a-receber?cliente="+operation.clientUnit,200)).find(entry=>entry.orderId===created.id);
    assert.deepEqual([immediate.amount,immediate.received,immediate.balance],[29,29,0]);
    const paidNow = (await admin.ask(api+"/caixa?inicio="+today+"&fim="+today,200)).lines.filter(line=>line.source===immediate.id);
    assert.deepEqual(paidNow.map(line=>[line.kind,line.amount,line.method]),[["Recebimento",29,"Pix"]]);
    await advance("fechamento",{saldo:"Contrato conferido",conferido:"true"});
    assert.ok((await admin.ask(path+"/pedidos",200)).items[0].closed);
    assert.ok((await admin.ask(web+"/ordens/"+created.id,200)).includes(detail));
    const {price} = (await admin.ask(api+"/precos?produto="+stock.id+"&q="+encodeURIComponent("Bairro contratual"),200)).rows.find(row=>row.price.id===rate.id);
    assert.equal(price.exchange,77);
    const other = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const branch = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
    for (const unit of [other,branch]) {
        const scope = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        for (const url of [path,path+"/pedidos",path+"/documento"]) await admin.ask(url,404,"GET",undefined,scope);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(page,403);
    await tech.ask(path+"/documento",403);
    await tech.ask(api+"/ordens",403,"POST",{...orderInput,assigned:null});
    console.log("agua-e-gas · contrato, comodato, PDF, vigência, pedido sem duplicidade, entrega, cobrança e isolamento conferidos");
    return created.id;
}

async function checkWaterRouteCost(admin, web, api, context, order) {
    const page = web+"/simulador", calculator = api+"/simulador", linked = page+"?pedido="+order;
    const data = {distance:28,stops:18,diesel:6.2,consumption:6,revenue:2160,units:36,unitCost:46,otherCosts:0};
    const preview = await admin.ask(calculator+"/previa",200,"POST",{data});
    assert.deepEqual([preview.litres,preview.base.totalCost,preview.base.profit,preview.base.margin,preview.base.costPerStop],
        [4.667,1684.93,475.07,21.99,93.61]);
    assert.deepEqual([preview.alternative.diesel,preview.alternative.totalCost,preview.alternative.profit,preview.profitDifference],
        [7.2,1689.6,470.4,-4.67]);
    for (const fields of [{consumption:0},{diesel:0.0001},{stops:0},{revenue:null},{units:null}])
        await admin.ask(calculator+"/previa",400,"POST",{data:{...data,...fields}});
    const emptyRevenue = await admin.ask(calculator+"/previa",200,"POST",{data:{...data,revenue:null,unitPrice:0}});
    assert.equal(emptyRevenue.revenue,0);
    assert.equal(emptyRevenue.base.margin,null);
    assert.equal(emptyRevenue.base.profit,-1684.93);
    await admin.ask(calculator+"/resumo",400,"POST",{data:{...data,stops:3},confirmation:preview.confirmation});
    const pdf = await admin.ask(calculator+"/resumo",200,"POST",{data,confirmation:preview.confirmation});
    assert.ok(pdf.startsWith("%PDF") && pdf.includes("1.684,93") && pdf.includes("470,40"));

    const source = await admin.ask(calculator+"/pedidos/"+order,200);
    assert.deepEqual([source.id,source.units,source.revenue,source.delivered],[order,2,29,true]);
    const orderInput = {data:{...data,units:source.units,revenue:source.revenue},order,version:source.version};
    const snapshot = await admin.ask(calculator+"/previa",200,"POST",orderInput);
    assert.equal(snapshot.source.id,order);
    await admin.ask(calculator+"/previa",409,"POST",{...orderInput,version:source.version-1});
    const detail = await admin.ask(web+"/operacao/fechamento/"+order,200);
    assert.ok(detail.includes(linked));
    const fromDistance = await admin.ask(page+"?quilometragem=28.5&paradas=3",200);
    assert.match(fromDistance,/<input\b[^>]*name="Input\.Distance"[^>]*value="28,5"/);
    assert.match(fromDistance,/<input\b[^>]*name="Input\.Stops"[^>]*value="3"/);
    const formData = {pedido:order,SourceVersion:source.version,"Input.Distance":"28","Input.Stops":"1","Input.Diesel":"6,20",
        "Input.Consumption":"6","Input.Revenue":"29,00","Input.Units":"2","Input.UnitCost":"5","Input.AlternativeDiesel":"7,20"};
    const form = await admin.ask(linked,200);
    assert.ok(form.includes("Entrega confirmada") && form.includes(source.number));
    assert.match(form,/<input\b[^>]*name="Input\.Revenue"[^>]*value="29"/);
    assert.ok((await admin.form(linked,{...formData,"Input.Consumption":"0"},400)).includes('role="alert"'));
    const review = await admin.form(linked,formData,200);
    assert.ok(review.includes("Comparativo da rota") && review.includes("Baixar resumo em PDF"));
    const token = review.match(/name="Confirmation"[^>]*value="([^"]+)"/)?.[1];
    assert.ok(token);
    const selectedPdf = await admin.form(page+"?handler=Resumo",{...formData,Confirmation:token},200,linked);
    assert.ok(selectedPdf.startsWith("%PDF") && selectedPdf.includes(source.number) && selectedPdf.includes("29,00"));

    const otherCompany = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const otherBranch = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
    for (const unit of [otherCompany,otherBranch]) {
        const headers = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(calculator+"/pedidos/"+order,404,"GET",undefined,headers);
        await admin.ask(calculator+"/resumo",404,"POST",{...orderInput,confirmation:snapshot.confirmation},headers);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(page,403);
    await tech.ask(calculator+"/previa",403,"POST",{data});
    console.log("agua-e-gas · custo e margem da rota, valores do pedido, validações, PDF e isolamento conferidos");
}

async function checkWaterPublicOrders(admin, web, api, context, client, suffix) {
    const apiPath = api+"/link-pedido", page = web+"/link-pedido", prices = api+"/precos";
    const today = new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(new Date());
    const product = await admin.ask(api+"/cadastros",201,"POST",{code:"LP"+suffix,name:"Produto publicado "+suffix,balance:15,price:19});
    const hidden = await admin.ask(api+"/cadastros",201,"POST",{code:"OC"+suffix,name:"Produto interno "+suffix,balance:15,price:94});
    const district = "Bairro do portal "+suffix;
    const tariff = {productId:product.id,district,startsOn:today,exchange:"20",withoutExchange:"27",singleSale:"25",deliveryFee:"5"};
    const rate = await admin.ask(prices,201,"POST",tariff);
    await admin.ask(prices,201,"POST",{...tariff,productId:hidden.id});
    const input = {reference:"Pedidos do portal "+suffix,placement:"Cartaz fictício",client,products:[product.id]};
    const createPage = await admin.ask(page+"/novo",200);
    await admin.form(page+"/novo",{"Input.Reference":input.reference,"Input.Client":client},400);
    const {id} = await admin.ask(apiPath,201,"POST",input);
    const editor = await admin.ask(page+"/"+id+"/editar",200);
    assert.deepEqual(editableFields(editor),editableFields(createPage));
    let record = await admin.ask(apiPath+"/"+id,200);
    assert.match(record.link.code,/^LP\d{3}$/);
    assert.deepEqual(record.products,[product.id]);
    const link = web+"/pedir/"+record.link.key;
    const detail = await admin.ask(page+"/"+id,200);
    assert.ok(detail.includes(link));
    assert.ok(detail.replace(/&#x2b;/gi,"+").includes('data:image/svg+xml;base64,'));
    assert.ok(detail.includes('mailto:?subject='));
    const visitor = new Client();
    const storefront = await visitor.ask(link,200);
    assert.ok(storefront.includes(product.id) && storefront.includes("Produto publicado"));
    assert.ok(!storefront.includes(hidden.id) && !storefront.includes("Produto interno") && !storefront.includes(client));
    await visitor.ask(apiPath+"/solicitacoes",401);
    await visitor.ask(web+"/pedir/"+"f".repeat(32),404);
    const fields = {"Input.Operation":randomUUID(),"Input.Product":product.id,"Input.Quantity":"2","Input.Mode":"Com troca",
        "Input.Payment":"Pix","Input.Customer":"Compra ficticia "+suffix,"Input.Phone":"31 90000-0000","Input.PostalCode":"30140071",
        "Input.Street":"Rua ficticia do portal","Input.Number":"10","Input.District":district,"Input.City":"Belo Horizonte","Input.State":"MG"};
    const preview = async (data, status=200) => {
        const html = await visitor.form(link+"?handler=Previa",data,status,link);
        if (status!==200) { assert.ok(html.includes('role="alert"')); return null; }
        const confirmation = html.match(/name="Confirmation"[^>]*value="([^\"]+)"/)?.[1];
        assert.ok(confirmation, "Prévia pública possui confirmação temporária");
        return {html,confirmation};
    };
    await preview({...fields,"Input.Product":hidden.id},400);
    await preview({...fields,"Input.District":"Fora da área"},400);
    await preview({...fields,"Input.Quantity":"16"},400);
    await visitor.form(link,fields,400);
    const past = await preview(fields);
    assert.ok(past.html.includes("45,00"));
    const activePrice = (await admin.ask(prices+"?produto="+product.id,200)).rows.find(row=>row.price.id===rate.id).price;
    await admin.ask(prices+"/"+rate.id,204,"PUT",{...tariff,exchange:"22",version:activePrice.version});
    await visitor.form(link,{...fields,Confirmation:past.confirmation},409);
    const current = await preview(fields);
    assert.ok(current.html.includes("49,00"));
    await visitor.form(link,{...fields,"Input.Quantity":"1",Confirmation:current.confirmation},409);
    const formToken = current.html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/)?.[1];
    const send = () => visitor.ask(link,200,"POST",new URLSearchParams({...fields,Confirmation:current.confirmation,__RequestVerificationToken:formToken}));
    const confirmations = await Promise.all([send(),send()]);
    const protocols = confirmations.map(html=>html.match(/Protocolo <strong>(PP\d{3})<\/strong>/)?.[1]);
    assert.ok(protocols[0]);
    assert.equal(protocols[1],protocols[0]);
    assert.ok(confirmations.every(html=>html.includes("Solicitação recebida")));

    const collection = apiPath+"/solicitacoes";
    const queue = await admin.ask(collection+"?situacao=pendentes&vinculo="+id+"&q="+protocols[0],200);
    assert.equal(queue.items.length,1);
    const request = queue.items[0], itemPath = collection+"/"+request.id, requestPage = page+"/solicitacoes/"+request.id;
    const item = await admin.ask(itemPath,200);
    assert.deepEqual([item.clientId,item.unitPrice,item.fee,item.row.total,item.district,item.mode],[client,22,5,49,district,"Com troca"]);
    assert.ok((await admin.ask(requestPage,200)).includes("Rua ficticia do portal"));
    record = await admin.ask(apiPath+"/"+id,200);
    assert.ok(record.link.visits>0);
    await admin.ask(apiPath+"/"+id,204,"PUT",{...input,placement:"Vitrine",version:record.link.version});
    await admin.ask(apiPath+"/"+id,409,"PUT",{...input,version:record.link.version});
    record = await admin.ask(apiPath+"/"+id,200);
    await admin.ask(apiPath+"/"+id+"/disponibilidade",204,"POST",{version:record.link.version,active:false});
    await visitor.ask(link,404);
    assert.ok((await admin.ask(apiPath+"?arquivados=true",200)).items.some(row=>row.id===id));
    await admin.ask(prices+"/"+rate.id,204,"PUT",{...tariff,exchange:"30",deliveryFee:"6",version:activePrice.version+1});

    const other = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const branch = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
    const decision = {version:item.version,client,delivery:today};
    for (const unit of [other,branch]) {
        const headers = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(itemPath,404,"GET",undefined,headers);
        await admin.ask(itemPath+"/aceitar",404,"POST",decision,headers);
        await admin.ask(apiPath+"/"+id,404,"GET",undefined,headers);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(page,403);
    await tech.ask(itemPath,403);
    await admin.ask(itemPath+"/aceitar",400,"POST",{...decision,client:randomUUID()});
    const accepted = await Promise.all([1,2].map(()=>admin.ask(itemPath+"/aceitar",200,"POST",decision)));
    assert.deepEqual(accepted[0],accepted[1]);
    const order = accepted[0].id, orderPath=api+"/ordens/"+order;
    const get = () => admin.ask(orderPath,200);
    const view = await get();
    assert.equal(view.waterPublicOrder.id,request.id);
    assert.equal(view.waterPublicOrder.quantity,2);
    assert.equal((await admin.ask(itemPath,200)).row.orderId,order);
    assert.ok((await admin.ask(web+"/ordens/"+order,200)).includes(requestPage));
    const advance = async (stage,values,status=200,pricingQuote) => admin.ask(orderPath+"/eventos",status,"POST",{
        operationId:randomUUID(),version:(await get()).order.version,stage,values,pricingQuote
    });
    await advance("produtos",{produto:("OC"+suffix).toUpperCase(),preco:"0",disponivel:"0"},400);
    await advance("produtos",{produto:("LP"+suffix).toUpperCase(),preco:"0",disponivel:"0"});
    const form = await admin.ask(web+"/operacao/pedidos/"+order,200);
    assert.ok(form.includes("Condições confirmadas no pedido público "+protocols[0]) && form.includes("Rua ficticia do portal"));
    const amountsPath = prices+"/pedido/"+order+"/previa";
    const values = {quantidade:"2",endereco_pedido:view.waterPublicOrder.address,modalidade:"Com troca",canal:"Link de pedido",pagamento_previsto:"Pix"};
    const version = (await get()).order.version;
    await admin.ask(amountsPath,400,"POST",{version,values:{...values,canal:"Telefone"}});
    const preserved = await admin.ask(amountsPath,200,"POST",{version,values});
    assert.deepEqual(preserved.amounts,{unitPrice:22,fee:5,subtotal:44,total:49});
    await advance("pedidos",values,200,preserved.token);
    await advance("separacao",{quantidade:"2",separador:"Expedição fictícia"});
    await advance("rotas",{parada:"1"});
    await advance("entregas",{entregue:"1",cascos:"0",recebedor:"Pessoa fictícia"});
    assert.equal((await get()).order.amount,27);
    await advance("receber",{valor:"27",meio:"Pix"});
    await advance("fechamento",{saldo:"Conferido",conferido:"true"});
    assert.ok((await get()).order.closed);

    const archived = await admin.ask(apiPath+"/"+id,200);
    await admin.ask(apiPath+"/"+id+"/disponibilidade",204,"POST",{version:archived.link.version,active:true});
    const second = {...fields,"Input.Operation":randomUUID(),"Input.Quantity":"1"};
    const priced = await preview(second);
    const rejectedClaim = await visitor.form(link,{...second,Confirmation:priced.confirmation},200);
    const rejectedCode = rejectedClaim.match(/Protocolo <strong>(PP\d{3})<\/strong>/)?.[1];
    assert.ok(rejectedCode && rejectedCode!==protocols[0]);
    const rejected = (await admin.ask(collection+"?q="+rejectedCode,200)).items[0];
    const rejectedPath = collection+"/"+rejected.id;
    const toReject = await admin.ask(rejectedPath,200);
    await admin.ask(rejectedPath+"/recusar",204,"POST",{version:toReject.version,reason:"Pedido fictício de teste"});
    assert.equal((await admin.ask(rejectedPath,200)).row.status,"Recusado");
    await admin.ask(rejectedPath+"/aceitar",409,"POST",{...decision,version:toReject.version+1});
    console.log("agua-e-gas · link e QR, pedido público, concorrência, preço preservado, entrega parcial e isolamento conferidos");
}

async function checkWaterCounter(admin, web, api, context, client, suffix) {
    const counter = api+"/balcao", page = web+"/balcao", accounts = api+"/contas-a-receber";
    const date = new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"});
    const today = date.format(new Date()), due = date.format(new Date(Date.now()+14*86400000));
    const stock = await admin.ask(api+"/cadastros",201,"POST",{code:"VB"+suffix,name:"Produto de balcão "+suffix,balance:7,price:17.25});
    const stockPath = api+"/cadastros/"+stock.id, balance = async () => (await admin.ask(stockPath,200)).balance;
    const cash = async () => (await admin.ask(api+"/caixa?inicio="+today+"&fim="+today,200)).lines;
    const revenue = async () => (await admin.ask(api+"/relatorios?from="+today+"&to="+today,200))[0].revenue;
    const starting = await revenue();
    const form = page+"/novo?produto="+stock.id;
    const newPage = await admin.ask(form,200);
    assert.ok(newPage.includes("Nova venda de balc") && newPage.includes(web+"/cadastros?id="+stock.id));
    assert.ok((await admin.ask(web+"/cadastros?id="+stock.id,200)).includes(form));
    await admin.ask(page+"/novo?produto="+randomUUID(),404);
    const draft = {operation:randomUUID(),product:stock.id,client:null,quantity:2,unitPrice:null,method:"Pix",dueOn:null};
    const preview = () => admin.ask(counter+"/previa",200,"POST",draft);
    await admin.ask(counter,400,"POST",draft);
    await admin.ask(counter+"/previa",400,"POST",{...draft,quantity:8});
    await admin.ask(counter+"/previa",400,"POST",{...draft,method:"A prazo",dueOn:due});
    await admin.ask(counter+"/previa",400,"POST",{...draft,method:"A prazo",client});
    await admin.ask(counter+"/previa",400,"POST",{...draft,method:"A prazo",client:randomUUID(),dueOn:due});
    await admin.ask(counter+"/previa",400,"POST",{...draft,unitPrice:"0"});
    const quote = await preview();
    assert.deepEqual([quote.unitPrice,quote.total,quote.before,quote.after],[17.25,34.5,7,5]);
    assert.equal(await balance(),7);
    await admin.ask(counter,409,"POST",{...draft,unitPrice:"13",confirmation:quote.signature});
    const competing = {...draft,operation:randomUUID()};
    const stale = await admin.ask(counter+"/previa",200,"POST",competing);
    const submit = {...draft,confirmation:quote.signature};
    const posted = await Promise.all([admin.ask(counter,201,"POST",submit),admin.ask(counter,201,"POST",submit)]);
    assert.deepEqual(posted[0],posted[1]);
    const sale = posted[0].id, path = counter+"/"+sale, webSale = page+"/"+sale;
    await admin.ask(counter,409,"POST",{...competing,confirmation:stale.signature});
    const atCounter = await admin.ask(path,200);
    assert.match(atCounter.code,/^VB\d{3}$/);
    assert.equal(atCounter.client,"Consumidor sem cadastro");
    assert.equal(atCounter.total,34.5);
    assert.equal(await balance(),5);
    assert.equal(await revenue(),starting+34.5);
    assert.ok((await admin.ask(webSale,200)).includes("Consultar no caixa"));
    assert.ok((await admin.ask(path+"/comprovante",200)).startsWith("%PDF"));
    const movement = await admin.ask(api+"/estoque/"+atCounter.movementId,200);
    assert.deepEqual([movement.counterSale.id,movement.movement.delta,movement.movement.after],[sale,-2,5]);
    assert.deepEqual((await cash()).filter(row=>row.source===sale).map(row=>[row.kind,row.amount]),[["Venda de balcão",34.5]]);

    const credit = {...draft,operation:randomUUID(),client,quantity:1,unitPrice:"16,50",method:"A prazo",dueOn:due};
    const previewHtml = await admin.form(form+"&handler=Previa",{"Input.Operation":credit.operation,"Input.Product":stock.id,
        "Input.Client":client,"Input.Quantity":"1","Input.UnitPrice":"16,50","Input.Method":"A prazo","Input.DueOn":due},200,form);
    assert.ok(previewHtml.includes("Saldo a receber") && previewHtml.includes("16,50"));
    const confirmation = (await admin.ask(counter+"/previa",200,"POST",credit)).signature;
    const {id:creditId} = await admin.ask(counter,201,"POST",{...credit,confirmation});
    const creditPath = counter+"/"+creditId, signed = await admin.ask(creditPath,200);
    const title = accounts+"/"+signed.receivableId;
    const account = (await admin.ask(title,200)).header;
    assert.deepEqual([account.amount,account.received,account.balance,account.dueOn],[16.5,0,16.5,due]);
    assert.equal(account.counterSale.id,creditId);
    assert.equal((await admin.ask(accounts+"?q="+signed.code,200))[0].id,signed.receivableId);
    assert.equal((await cash()).filter(row=>row.source===creditId || row.source===signed.receivableId).length,0);
    await admin.ask(title+"/cancelar",400,"POST",{version:account.version,reason:"Origem de balcão"});
    const payment = {operation:randomUUID(),version:account.version,receivedOn:today,amount:8,method:"Dinheiro",reference:"Baixa balcão "+suffix};
    await admin.ask(title+"/baixas",201,"POST",payment);
    await admin.ask(creditPath+"/cancelar",400,"POST",{version:signed.version,reason:"Retorno do produto"});
    assert.equal(await balance(),4);
    assert.deepEqual((await cash()).filter(row=>row.source===signed.receivableId).map(row=>row.amount),[8]);
    await admin.ask(title+"/baixas/"+payment.operation+"/estornar",201,"POST",{operation:randomUUID(),version:account.version+1,reason:"Estorno QA"});
    await admin.ask(creditPath+"/cancelar",204,"POST",{version:signed.version,reason:"Retorno do produto"});
    assert.ok((await admin.ask(title,200)).header.cancelled);
    assert.deepEqual((await cash()).filter(row=>row.source===signed.receivableId).map(row=>row.amount),[8,-8]);
    const cancel = {version:atCounter.version,reason:"Produto devolvido"};
    await admin.ask(path+"/cancelar",204,"POST",cancel);
    await admin.ask(path+"/cancelar",204,"POST",cancel);
    const cancelled = await admin.ask(path,200);
    assert.ok(cancelled.cancelled && cancelled.returnMovementId);
    assert.equal((await admin.ask(counter+"?situacao=Cancelada&q="+atCounter.code,200)).items[0].id,sale);
    const returned = await admin.ask(api+"/estoque/"+cancelled.returnMovementId,200);
    assert.equal(returned.movement.delta,2);
    assert.equal(await balance(),7);
    assert.equal(await revenue(),starting);
    assert.deepEqual((await cash()).filter(row=>row.source===sale).map(row=>row.amount),[34.5,-34.5]);

    for (const unit of [context.units.find(item=>item.companyId!==context.current.companyId),
        context.units.find(item=>item.companyId===context.current.companyId && item.branchId!==context.current.branchId)]) {
        const scope = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(path,404,"GET",undefined,scope);
        await admin.ask(path+"/comprovante",404,"GET",undefined,scope);
        await admin.ask(counter+"/previa",400,"POST",draft,scope);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await tech.ask(page,403);
    await tech.ask(path+"/comprovante",403);
    console.log("agua-e-gas · balcão, prévia, concorrência, caixa, recebível, estorno, estoque, PDF e isolamento conferidos");
}

async function checkWaterDispatch(web, api, suffix) {
    const admin = new Client(), tech = new Client();
    await admin.authenticate("agua-e-gas");
    const techContext = await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    await admin.form(web+"/contexto?handler=Selecionar",{empresa:techContext.current.companyId,filial:techContext.current.branchId},302,web+"/contexto");
    const context = await admin.ask(api+"/contexto",200);
    admin.csrf = context.csrf;
    const {id:client} = await admin.ask(api+"/clientes",201,"POST",{name:"Cliente do despacho "+suffix,address:"Rua da expedição, 18"});
    const directory = api+"/rotas", routes = web+"/rotas", board = api+"/separacao";
    const day = new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(new Date());
    const code = ("DS"+suffix).toUpperCase(), district = "Expedicao "+suffix;
    const stock = await admin.ask(api+"/cadastros",201,"POST",{code,name:"Item de expedição "+suffix,balance:12,price:18});
    await admin.ask(api+"/precos",201,"POST",{productId:stock.id,district,startsOn:day,exchange:"18",withoutExchange:"24",singleSale:"21",deliveryFee:"5"});
    const balance = async () => (await admin.ask(api+"/cadastros/"+stock.id,200)).balance;
    const [member] = (await admin.ask(api+"/equipe?unidade="+context.current.branchId+"&q="+encodeURIComponent(techContext.user),200))
        .filter(row=>row.name===techContext.user && row.active);
    assert.ok(member);
    const collection = api+"/ordens";
    const read = async (id, user=admin) => user.ask(collection+"/"+id,200);
    const advance = async (id,stage,values,status=200,user=admin,quote=null) => user.ask(collection+"/"+id+"/eventos",status,"POST",{
        operationId:randomUUID(),version:(await read(id,user)).order.version,stage,values,pricingQuote:quote
    });
    const pendingOrder = async (label, units, number) => {
        const {id} = await admin.ask(collection,201,"POST",{title:label,clientUnit:client,due:day});
        const address = await admin.ask(api+"/enderecos",201,"POST",{clientId:client,name:label,street:"Rua da expedição",number,district,city:"Belo Horizonte",state:"MG"});
        await advance(id,"produtos",{produto:code,preco:"0",disponivel:"0"});
        const values = {quantidade:String(units),endereco_pedido:address.id,modalidade:"Com troca",canal:"Telefone",pagamento_previsto:"Pix"};
        const data = await read(id);
        const quote = await admin.ask(api+"/precos/pedido/"+id+"/previa",200,"POST",{version:data.order.version,values});
        await advance(id,"pedidos",values,200,admin,quote.token);
        return {id,code:data.order.number};
    };
    const first = await pendingOrder("Primeira parada "+suffix,2,"18"), second = await pendingOrder("Segunda parada "+suffix,1,"42");
    const pending = (await admin.ask(board+"?q="+first.code,200)).items[0];
    assert.deepEqual([pending.order.id,pending.item,pending.quantity,pending.separationEvent],[first.id,code,2,null]);
    assert.ok((await admin.ask(web+"/separacao?q="+first.code,200)).includes(first.code));
    await tech.ask(collection+"/"+first.id,404);
    const firstPath = web+"/operacao/separacao/"+first.id;
    const stage = await admin.ask(firstPath,200);
    assert.match(stage,/<input\b[^>]*name="field_quantidade"[^>]*value="2"/);
    const preInput = {version:(await read(first.id)).order.version,quantity:2,separator:"Separador QA"};
    await admin.ask(board+"/"+first.id+"/previa",400,"POST",{...preInput,quantity:3});
    const ready = await admin.ask(board+"/"+first.id+"/previa",200,"POST",preInput);
    assert.deepEqual([ready.quantity,ready.available,ready.remaining],[2,12,10]);
    assert.ok((await admin.form(firstPath+"?handler=Prever",{version:preInput.version,operation:randomUUID(),
        field_quantidade:"2",field_separador:preInput.separator},200,firstPath)).includes("Saldo após a separação 10 un."));
    assert.equal(await balance(),12);
    await advance(first.id,"separacao",{quantidade:"2",separador:"Separador QA"});
    await advance(second.id,"separacao",{quantidade:"1",separador:"Separador QA"});
    const separated = await admin.ask(board+"?situacao=Separado&q="+first.code,200);
    assert.equal(separated.items[0].separator,"Separador QA");
    assert.equal(await balance(),9);

    const input = {operation:randomUUID(),day,courier:member.account,vehicle:"Veículo de teste",distance:"12,5",stops:first.code+" | 09:00-10:00\n"+second.code};
    const newForm = await admin.ask(routes+"/novo",200);
    await admin.ask(directory+"/previa",400,"POST",{...input,stops:first.code+"\n"+first.code});
    await admin.ask(directory+"/previa",400,"POST",{...input,stops:first.code+" | 10:00-09:00"});
    const preview = await admin.ask(directory+"/previa",200,"POST",input);
    assert.deepEqual(preview.stops.map(row=>[row.orderId,row.position,row.window,row.quantity]),[[first.id,1,"09:00-10:00",2],[second.id,2,"",1]]);
    const old = await admin.ask(directory,201,"POST",{...input,operation:randomUUID(),stops:first.code});
    const oldRow = await admin.ask(directory+"/"+old.id,200);
    await admin.ask(directory+"/previa",400,"POST",input);
    await admin.ask(directory+"/"+old.id+"/cancelar",204,"POST",{version:oldRow.route.version,reason:"Reprogramação fictícia"});
    assert.equal((await admin.ask(directory+"/"+old.id,200)).stops[0].orderId,first.id);

    const saved = await Promise.all([1,2].map(()=>admin.ask(directory,201,"POST",input)));
    assert.deepEqual(saved[0],saved[1]);
    const {id}=saved[0], path=directory+"/"+id, page=routes+"/"+id;
    let detail = await admin.ask(path,200);
    assert.match(detail.route.code,/^RT\d{3}$/);
    assert.equal(detail.route.status,"Programada");
    assert.equal(detail.route.distance,12.5);
    assert.deepEqual(editableFields(await admin.ask(page+"/editar",200)),editableFields(newForm));
    await admin.ask(directory,409,"POST",{...input,vehicle:"Envio diferente"});
    await tech.ask(path,404);
    await tech.ask(routes+"/novo",403);
    await advance(first.id,"rotas",{parada:"1"},400);
    await admin.ask(path+"/concluir",400,"POST",{version:detail.route.version});
    const version = detail.route.version;
    await admin.ask(path,204,"PUT",{...input,version,stops:second.code+" | 08:00-09:00\n"+first.code});
    await admin.ask(path,409,"PUT",{...input,version});
    detail = await admin.ask(path,200);
    assert.deepEqual(detail.stops.map(row=>row.orderId),[second.id,first.id]);
    assert.match(await admin.ask(page,200),/\/simulador\?quilometragem=12\.5(?:0)*&amp;paradas=2/);

    const otherCompany = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const otherBranch = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
    for (const unit of [otherCompany,otherBranch]) {
        const headers = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(path,404,"GET",undefined,headers);
        await admin.ask(path+"/previa-despacho",404,"POST",{version:detail.route.version},headers);
        assert.equal((await admin.ask(board+"?situacao=Separado&q="+first.code,200,"GET",undefined,headers)).items.length,0);
    }
    const current = {version:detail.route.version};
    const outdated = await admin.ask(path+"/previa-despacho",200,"POST",current);
    const firstVersion = (await read(first.id)).order.version;
    await admin.ask(collection+"/"+first.id,204,"PUT",{title:"Primeira parada revisada "+suffix,clientUnit:client,assigned:null,due:day,version:firstVersion});
    await admin.ask(path+"/despachar",409,"POST",{...current,confirmation:outdated.token});
    assert.equal((await read(second.id)).order.assignedId,null);
    await admin.ask(path+"/despachar",400,"POST",current);
    const dispatch = await admin.ask(path+"/previa-despacho",200,"POST",current);
    await Promise.all([1,2].map(()=>admin.ask(path+"/despachar",204,"POST",{...current,confirmation:dispatch.token})));
    const sent = await tech.ask(path,200);
    assert.equal(sent.route.status,"Despachada");
    assert.equal(sent.stops.length,2);
    assert.equal((await read(first.id,tech)).order.assignedId,member.account);
    assert.equal((await tech.ask(board+"?situacao=Despachado&q="+first.code,200)).items[0].route.position,2);
    await tech.ask(path+"/concluir",403,"POST",{version:sent.route.version});
    await admin.ask(path+"/concluir",400,"POST",{version:sent.route.version});
    await admin.ask(path+"/cancelar",400,"POST",{version:sent.route.version,reason:"Depois do despacho"});
    await advance(first.id,"rotas",{parada:"1"},400,tech);
    await advance(first.id,"rotas",{},200,tech);
    await advance(second.id,"rotas",{},200,tech);
    await advance(first.id,"entregas",{entregue:"1",cascos:"0",recebedor:"Pessoa A"},200,tech);
    await admin.ask(path+"/concluir",400,"POST",{version:sent.route.version});
    await advance(second.id,"entregas",{entregue:"1",cascos:"0",recebedor:"Pessoa B"},200,tech);
    assert.equal(await balance(),10);
    await admin.ask(path+"/concluir",204,"POST",{version:sent.route.version});
    assert.equal((await tech.ask(path,200)).route.status,"Concluída");
    assert.deepEqual((await tech.ask(path,200)).stops.map(row=>row.delivered),[true,true]);
    console.log("agua-e-gas · fila, prévia de estoque, rota, despacho, atribuição, entregas e isolamento conferidos");
    await checkWaterRouteSettlement({admin,tech,web,api,path,page,first,second,day,client,advance,context});
}

async function checkWaterRouteSettlement({admin,tech,web,api,path,page,first,second,day,client,advance,context}) {
    const reconciliation = path+"/fechamento", screen = page+"/fechamento", accounts = api+"/contas-a-receber";
    const state = () => admin.ask(reconciliation,200), preview = input => admin.ask(reconciliation+"/previa",200,"POST",input);
    const close = (status,data,fingerprint) => admin.ask(reconciliation+"/fechar",status,"POST",{data,fingerprint});
    const start = {operation:randomUUID(),cutoff:day,cash:"0",pix:"0",card:"0",onAccount:"0"};
    const pending = await preview(start);
    assert.deepEqual([pending.report.pendingBilling,pending.report.delivered,pending.report.billed,pending.canConfirm],[2,46,0,false]);
    await close(400,start,pending.fingerprint);
    await admin.ask(reconciliation+"/previa",400,"POST",{...start,cutoff:"2000-01-01"});
    await admin.ask(reconciliation+"/previa",400,"POST",{...start,pix:"2,001"});
    await tech.ask(reconciliation,403);
    await tech.ask(reconciliation+"/1/pdf",403);

    const due = new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(new Date(Date.now()+10*86400000));
    await advance(first.id,"receber",{valor:"10",meio:"Pix"});
    await advance(second.id,"receber",{valor:"0",meio:"A prazo",vencimento:due});
    const item = (await admin.ask(accounts+"?cliente="+client,200)).find(row=>row.orderId===second.id);
    assert.ok(item);
    const account = accounts+"/"+item.id;
    const receive = async (amount,method) => {
        const operation = randomUUID();
        const version = (await admin.ask(account,200)).header.version;
        await admin.ask(account+"/baixas",201,"POST",{operation,version,receivedOn:day,amount,method,reference:"Conferência da rota QA"});
        return operation;
    };
    await receive(5,"Dinheiro");
    const duplicatePix = await receive(3,"Pix");
    await receive(4,"Cartão");
    await admin.ask(api+"/caixa",201,"POST",{operation:randomUUID(),day,kind:"Entrada avulsa",description:"Outro caixa da filial",amount:71});
    const beforeInput = {...start,cash:"5",pix:"13",card:"4",onAccount:"24"};
    const before = await preview(beforeInput);
    assert.deepEqual([before.report.delivered,before.report.billed,before.report.received,before.report.outstanding,before.report.pendingBilling,before.canConfirm],
        [46,46,22,24,0,true]);
    await admin.ask(account+"/baixas/"+duplicatePix+"/estornar",201,"POST",{
        operation:randomUUID(),version:(await admin.ask(account,200)).header.version,reason:"Recebimento registrado em duplicidade"
    });
    await close(409,beforeInput,before.fingerprint);
    const live = (await state()).live;
    assert.deepEqual([live.received,live.outstanding,live.movements.length],[19,27,5]);
    assert.deepEqual(live.orders.map(row=>[row.delivered,row.outstanding]),[[23,14],[23,13]]);
    const withoutNote = {...start,operation:randomUUID(),cash:"4",pix:"10",card:"4",onAccount:"27"};
    const different = await preview(withoutNote);
    assert.equal(different.canConfirm,false);
    assert.deepEqual(different.report.methods.map(row=>[row.method,row.receipts,row.reversals,row.expected,row.difference]),
        [["Dinheiro",5,0,5,-1],["Pix",13,3,10,0],["Cartão",4,0,4,0],["Outros meios",0,0,0,0],["A prazo",0,0,27,0]]);
    await close(400,withoutNote,different.fingerprint);
    const input = {...withoutNote,note:"Diferença de numerário confirmada"};
    const confirmed = await preview(input);
    assert.ok(confirmed.canConfirm);
    const fields = Object.fromEntries(Object.entries(input).map(([key,value])=>["Input."+key[0].toUpperCase()+key.slice(1),value]));
    const html = await admin.form(screen+"?handler=Previa",fields,200,screen);
    assert.ok(html.includes("Confirmar conciliação") && html.includes("27,00"));
    assert.ok((await admin.ask(page,200)).includes(screen));
    assert.ok((await admin.ask(web+"/operacao/fechamento/"+first.id,200)).includes(screen));

    const unrelatedCompany = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const unrelatedBranch = context.units.find(unit=>unit.companyId===context.current.companyId && unit.branchId!==context.current.branchId);
    for (const unit of [unrelatedCompany,unrelatedBranch]) {
        const headers = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        await admin.ask(reconciliation,404,"GET",undefined,headers);
        await admin.ask(reconciliation+"/fechar",404,"POST",{data:input,fingerprint:confirmed.fingerprint},headers);
    }
    const cashPath = api+"/caixa?inicio="+day+"&fim="+day;
    const beforeClose = (await admin.ask(cashPath,200)).lines;
    const outcomes = await Promise.all([close(201,input,confirmed.fingerprint),close(201,input,confirmed.fingerprint)]);
    assert.deepEqual(outcomes,[{revision:1},{revision:1}]);
    await close(409,{...input,cash:"7"},confirmed.fingerprint);
    assert.deepEqual((await admin.ask(cashPath,200)).lines,beforeClose);
    assert.deepEqual((await state()).history.map(row=>row.revision),[1]);
    const csv = await admin.ask(reconciliation+"/1/csv",200), pdf = await admin.ask(reconciliation+"/1/pdf",200);
    assert.ok(csv.includes('"Dinheiro";5,00;0,00;5,00;4,00;-1,00') && csv.includes("Estorno") && csv.includes(first.code));
    assert.ok(pdf.startsWith("%PDF") && pdf.includes("27,00") && pdf.includes(first.code));
    await tech.ask(reconciliation+"/1/csv",403);
    for (const unit of [unrelatedCompany,unrelatedBranch]) await admin.ask(reconciliation+"/1/pdf",404,"GET",undefined,
        {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId});
    await receive(2,"Transferência");
    assert.equal((await state()).document.report.received,19);
    await admin.ask(reconciliation+"/1/reabrir",400,"POST",{});
    await admin.form(screen+"?revisao=1&handler=Reabrir",{reason:"Recebimento posterior à primeira conferência"},302,screen+"?revisao=1");
    const reopened = await state();
    assert.equal(reopened.document,null);
    assert.equal(reopened.live.received,21);
    assert.ok(reopened.history[0].reopenedAt);
    assert.equal(await admin.ask(reconciliation+"/1/csv",200),csv);
    assert.equal(await admin.ask(reconciliation+"/1/pdf",200),pdf);
    const secondInput = {...input,operation:randomUUID(),cash:"5",other:"2",onAccount:"25",note:""};
    await close(409,secondInput,confirmed.fingerprint);
    const secondPreview = await preview(secondInput);
    assert.equal(secondPreview.revision,2);
    assert.ok(secondPreview.canConfirm);
    assert.deepEqual(await close(201,secondInput,secondPreview.fingerprint),{revision:2});
    assert.deepEqual((await state()).history.map(row=>row.revision),[2,1]);
    assert.equal((await state()).document.report.outstanding,25);
    console.log("agua-e-gas · conciliação por meio, saldos, estorno, diferenças, concorrência, revisões, PDF e CSV conferidos");
}

async function checkWaterFinance(admin, web, api, context, operation, purchase, suffix) {
    const accounts = api+"/contas-a-receber", payables = api+"/contas-a-pagar", cashPath = api+"/caixa", closings = api+"/fechamentos";
    const day = date => new Intl.DateTimeFormat("sv-SE",{timeZone:"America/Sao_Paulo",year:"numeric",month:"2-digit",day:"2-digit"}).format(date);
    const today = day(new Date()), due = day(new Date(Date.now()+10*86400000));
    const cash = (date=today) => admin.ask(cashPath+"?inicio="+date+"&fim="+date,200);
    const client = () => admin.ask(accounts+"/clientes/"+operation.clientUnit,200);
    const before = await client();
    const product = {code:"FI"+suffix,name:"Produto financeiro "+suffix,balance:6,price:18};
    await admin.ask(api+"/cadastros",201,"POST",product);
    const created = await admin.ask(api+"/ordens",201,"POST",{...operation,title:"Venda a prazo "+suffix});
    const order = api+"/ordens/"+created.id, stage = web+"/operacao/receber/"+created.id;
    const get = () => admin.ask(order,200);
    const advance = async (key,values,status=200) => admin.ask(order+"/eventos",status,"POST",{
        operationId:randomUUID(),version:(await get()).order.version,stage:key,values
    });
    await advance("produtos",{produto:product.code,preco:"0",disponivel:"0"});
    await advance("pedidos",{quantidade:"2",taxa:"0"});
    await advance("separacao",{quantidade:"2",separador:"Conferência QA"});
    await advance("rotas",{parada:"1",endereco:"Rua fictícia, 55"});
    await advance("entregas",{entregue:"2",cascos:"0",recebedor:"Cliente QA"});
    const version = (await get()).order.version, values = {valor:"0",meio:"A prazo",vencimento:due};
    const confirm = {operationId:randomUUID(),version,stage:"receber",values};
    await advance("receber",{valor:"0",meio:"A prazo"},400);
    await advance("receber",{valor:"1",meio:"A prazo",vencimento:due},400);
    assert.equal((await admin.ask(accounts+"/ordem/"+created.id+"/previa",200,"POST",{version,values:{valor:"10",meio:"Pix"}})).dueOn,today);
    assert.deepEqual(await admin.ask(accounts+"/ordem/"+created.id+"/previa",200,"POST",{version,values}),
        {total:36,received:0,balance:36,method:"A prazo",dueOn:due});
    const htmlPreview = await admin.form(stage+"?handler=Prever",{operation:confirm.operationId,version,
        field_valor:"0",field_meio:"A prazo",field_vencimento:due},200);
    assert.ok(htmlPreview.includes("Saldo a receber") && htmlPreview.includes("36,00"));
    await admin.ask(order+"/eventos",200,"POST",confirm);
    assert.equal((await admin.ask(order+"/eventos",200,"POST",confirm)).repeated,true);
    await admin.ask(order+"/eventos",409,"POST",{...confirm,values:{...values,vencimento:today}});
    await advance("fechamento",{saldo:"Venda a prazo conferida",conferido:"true"});
    const {id} = (await admin.ask(accounts+"?cliente="+operation.clientUnit+"&q="+encodeURIComponent(suffix),200)).find(item=>item.orderId===created.id);
    const title = accounts+"/"+id, titlePage = web+"/contas-a-receber/"+id;
    assert.ok((await admin.ask(stage,200)).includes(titlePage));
    const current = await admin.ask(title,200);
    assert.deepEqual([current.header.amount,current.header.received,current.header.balance,current.header.dueOn],[36,0,36,due]);
    assert.equal((await client()).open,before.open+36);
    assert.equal((await cash()).lines.filter(row=>row.source===id).length,0);
    assert.deepEqual(await admin.ask(accounts+"/ordem/"+created.id,200,"POST",{}),{id});
    const payment = {operation:randomUUID(),version:current.header.version,receivedOn:today,amount:10,method:"Pix",reference:"PIX de teste "+suffix};
    const preview = await admin.ask(title+"/baixas/previa",200,"POST",payment);
    assert.deepEqual([preview.currentBalance,preview.remainingBalance],[36,26]);
    await admin.ask(title+"/baixas/previa",400,"POST",{...payment,amount:37});
    await admin.ask(title+"/baixas",201,"POST",payment);
    assert.equal((await admin.ask(title+"/baixas",200,"POST",payment)).repeated,true);
    assert.equal((await admin.ask(title,200)).header.balance,26);
    assert.equal((await client()).open,before.open+26);
    const receipt = title+"/baixas/"+payment.operation+"/recibo";
    assert.ok((await admin.ask(receipt,200)).startsWith("%PDF"));
    const balanceCsv = await admin.ask(web+"/contas-a-receber?formato=csv&cliente="+operation.clientUnit,200);
    assert.ok(balanceCsv.includes("26,00") && balanceCsv.includes(suffix));
    assert.ok((await admin.ask(titlePage,200)).includes("Ver saldo do cliente"));
    assert.ok((await admin.ask(web+"/contas-a-receber?cliente="+operation.clientUnit,200)).includes("Saldo de"));
    const reverse = {operation:randomUUID(),version:(await admin.ask(title,200)).header.version,reason:"Estorno fictício"};
    await admin.ask(title+"/baixas/"+payment.operation+"/estornar",201,"POST",reverse);
    assert.deepEqual((await cash()).lines.filter(row=>row.source===id).map(row=>row.amount),[10,-10]);
    assert.equal((await client()).open,before.open+36);

    const manual = {operation:randomUUID(),clientUnitId:operation.clientUnit,description:"Cobrança manual "+suffix,
        expectedMethod:"A prazo",reference:suffix,issuedOn:today,dueOn:due,amount:9};
    const {id:manualId} = await admin.ask(accounts,201,"POST",manual);
    assert.deepEqual(await admin.ask(accounts,201,"POST",manual),{id:manualId});
    await admin.ask(accounts,409,"POST",{...manual,amount:8});
    assert.deepEqual(editableFields(await admin.ask(web+"/contas-a-receber/nova",200)),
        editableFields(await admin.ask(web+"/contas-a-receber/"+manualId+"/editar",200)));
    await admin.ask(accounts+"/"+manualId,204,"PUT",{...manual,version:1,amount:12});
    await admin.ask(accounts+"/"+manualId+"/cancelar",204,"POST",{version:2,reason:"Registro duplicado de teste"});
    assert.equal((await client()).open,before.open+36);

    const payableForm = web+"/contas-a-pagar/nova?compra="+purchase.id;
    assert.ok((await admin.ask(web+"/compras/"+purchase.id,200)).includes(payableForm));
    const fromPurchase = await admin.ask(payables+"/compra/"+purchase.id,200);
    assert.equal(fromPurchase.amount,purchase.value);
    const payableInput = {purchaseId:purchase.id,supplierId:purchase.supplierId,description:"Conta da compra "+suffix,
        reference:fromPurchase.number,issuedOn:today,parts:[{dueOn:due,amount:purchase.value}]};
    await admin.ask(payables,400,"POST",{...payableInput,parts:[{dueOn:due,amount:1}]});
    const {id:payable} = await admin.ask(payables,201,"POST",payableInput);
    await admin.ask(payables,409,"POST",payableInput);
    assert.ok((await admin.ask(payables+"?q="+suffix,200)).some(row=>row.header.id===payable && row.header.purchaseNumber===fromPurchase.number));
    const payableVersion = (await admin.ask(payables+"/"+payable,200)).header.version;
    const outgoing = {operation:randomUUID(),version:payableVersion,paidOn:today,amount:15,method:"Pix",reference:"Pagamento de teste"};
    const payPath = payables+"/"+payable+"/parcelas/1/pagamentos";
    await admin.ask(payPath,201,"POST",outgoing);
    assert.equal((await admin.ask(payPath,200,"POST",outgoing)).repeated,true);
    assert.deepEqual((await cash()).lines.filter(row=>row.source===payable).map(row=>[row.kind,row.amount]),[["Pagamento",-15]]);

    const [year,month] = today.split("-").map(Number);
    const previous = new Date(Date.UTC(year,month-2,1,12)).toISOString().slice(0,10);
    const entry = {operation:randomUUID(),day:previous,kind:"Saída avulsa",amount:8,description:"Despesa fictícia "+suffix,reference:suffix};
    assert.equal((await admin.ask(cashPath+"/previa",200,"POST",entry)).amount,-8);
    const {id:expense} = await admin.ask(cashPath,201,"POST",entry);
    assert.deepEqual(await admin.ask(cashPath,201,"POST",entry),{id:expense});
    assert.equal((await cash(previous)).lines.find(row=>row.id===expense).amount,-8);
    const previewMonth = await admin.ask(closings+"/previa",200,"POST",{month:previous});
    const {id:closed} = await admin.ask(closings,201,"POST",{operation:randomUUID(),month:previous,fingerprint:previewMonth.fingerprint});
    assert.ok((await admin.ask(closings+"/"+closed,200)).report.lines.some(row=>row.id===expense));
    await admin.ask(cashPath+"/"+expense,400,"PUT",{...entry,version:1,amount:9});
    await admin.ask(closings+"/"+closed+"/reabrir",204,"POST",{reason:"Ajuste de teste"});
    await admin.ask(cashPath+"/"+expense,204,"PUT",{...entry,version:1,amount:9});
    assert.equal((await cash(previous)).lines.find(row=>row.id===expense).amount,-9);
    assert.ok((await admin.ask(web+"/financeiro?inicio="+today+"&fim="+today,200)).includes("Caixa, despesas e pagamentos"));

    for (const unit of [context.units.find(item=>item.companyId!==context.current.companyId),
        context.units.find(item=>item.companyId===context.current.companyId && item.branchId!==context.current.branchId)]) {
        const scope = {"X-Tonni-Empresa":unit.companyId,"X-Tonni-Filial":unit.branchId};
        for (const endpoint of [title,receipt,payables+"/"+payable,cashPath+"/"+expense]) await admin.ask(endpoint,404,"GET",undefined,scope);
    }
    const tech = new Client();
    await tech.authenticate("agua-e-gas","tecnico","Tonni-Demo!2026");
    for (const endpoint of [title,receipt,payables+"/"+payable,cashPath+"/"+expense]) await tech.ask(endpoint,403);
    console.log("agua-e-gas · venda a prazo, saldo do cliente, baixa, estorno, compra a pagar, caixa, fechamento mensal e isolamento conferidos");
}

async function checkOrderClientDraft(browser, web, api, context, tag) {
    const parseUrl = value => value.replaceAll("&amp;", "&");
    const start = web + "/ordens/novo?" + new URLSearchParams({q:tag,p:"2"});
    const first = await browser.ask(start,200);
    const add = parseUrl(first.match(/formaction="([^"]+handler=NovoCliente)"/)?.[1] ?? "");
    assert.ok(add.startsWith(web+"/ordens/novo?"), "Atalho de cliente no formulário da operação");
    assert.match(first,/<button[^>]*formnovalidate>Cadastrar cliente/);
    assert.match(first,/<button[^>]*type="submit">Salvar<\/button>[\s\S]+<button[^>]*formnovalidate>Cadastrar cliente/);
    const [initial] = await browser.ask(api+"/clientes?size=1",200);
    const assigned = first.match(/<select name="assigned"[^>]*>[\s\S]*?<option value="([0-9a-f-]{36})"/i)?.[1];
    assert.ok(initial && assigned, "A filial de teste tem um cliente anterior e um responsável.");
    const due = new Date(Date.now() + 86400000 * 3).toISOString().slice(0,10);
    const title = tag+" ordem";
    const orderFields = {title,due,client:initial.localId,assigned};
    await browser.ask(add,400,"POST",new URLSearchParams(orderFields),{"X-Tonni-CSRF":""});
    const clientForm = await browser.form(add,orderFields,302,start);
    assert.match(clientForm,/\/clientes\/novo\?rascunhoOrdem=[0-9a-f-]{36}$/);
    const form = await browser.ask(clientForm,200);
    const back = parseUrl(form.match(/href="([^"]+rascunhoOrdem=[^"]+)"[^>]*>Cancelar<\/a>/)?.[1] ?? "");
    assert.ok(back.startsWith(start+"&rascunhoOrdem="), "Cancelar preserva filtro e página original.");
    const canceled = await browser.ask(back,200);
    assert.match(canceled,new RegExp('name="title"[^>]*value="'+title+'"'));
    assert.match(canceled,new RegExp('name="due"[^>]*value="'+due+'"'));
    for (const id of [initial.localId, assigned])
        assert.match(canceled,new RegExp('<option value="'+id+'" selected='));

    const alternate = context.units.find(unit => unit.companyId === context.current.companyId && unit.branchId !== context.current.branchId);
    assert.ok(alternate, "O cenário usa uma segunda filial.");
    const changeBranch = unit => browser.form(web+"/contexto?handler=Selecionar",{empresa:unit.companyId,filial:unit.branchId},302,web+"/contexto");
    await changeBranch(alternate);
    await browser.ask(clientForm,404);
    await browser.ask(back,404);
    await changeBranch(context.current);
    assert.equal((await browser.ask(api+"/ordens?q="+encodeURIComponent(title),200)).length,0);

    const name = tag+" cliente";
    const input = {name,address:"Rua fictícia 42",contact:"Contato de teste",email:"ordem@example.invalid"};
    const invalid = await browser.form(clientForm,{...input,address:""},400);
    assert.match(invalid,/role="alert"/);
    assert.match(invalid,new RegExp('name="name"[^>]*value="'+name+'"'));
    const restored = await browser.form(clientForm,input);
    const clientId = new URL(restored,origin).searchParams.get("clienteCriado");
    assert.ok(clientId);
    assert.equal(await browser.form(clientForm,input),restored,"Reenvio mantém o mesmo cliente.");
    const completed = await browser.ask(restored,200);
    assert.match(completed,new RegExp('<option value="'+clientId+'" selected='));
    assert.match(completed,new RegExp('<option value="'+assigned+'" selected='));
    assert.match(completed,new RegExp('name="title"[^>]*value="'+title+'"'));
    assert.match(completed,new RegExp('name="due"[^>]*value="'+due+'"'));
    assert.equal((await browser.ask(api+"/clientes?q="+encodeURIComponent(name),200)).length,1);
    const clientEdit = await browser.ask(web+"/clientes/"+clientId+"/editar",200);
    assert.deepEqual(editableFields(form),editableFields(clientEdit));
    const orderPath = await browser.form(restored,{...orderFields,client:clientId,version:0});
    assert.match(orderPath,new RegExp("^"+web+"/ordens/[0-9a-f-]{36}"));
    const orderId = new URL(orderPath,origin).pathname.split("/").at(-1);
    const order = (await browser.ask(api+"/ordens/"+orderId,200)).order;
    assert.equal(order.clientUnitId,clientId);
    assert.equal(order.assignedId,assigned);
    assert.match(order.number,/^[A-Z]{2}[0-9]{3}$/);
    assert.equal(new URL(orderPath,origin).searchParams.get("q"),tag);
    assert.equal(new URL(orderPath,origin).searchParams.get("p"),"2");
    console.log(web.slice(1)+" · cadastro reutilizado, cancelamento, preservação, isolamento e ordem vinculada conferidos");
}

if (process.env.TONNI_QA_ORDER_CLIENT_TAG) {
    const tag = process.env.TONNI_QA_ORDER_CLIENT_TAG;
    assert.match(tag,/^[A-Za-z0-9-]{6,44}$/);
    for (const slug of targets) {
        const browser = new Client();
        const context = await browser.authenticate(slug);
        await checkOrderClientDraft(browser,"/"+slug,"/"+slug+"/api/v1",context,tag);
    }
    process.exit(0);
}

for (const slug of targets) {
    const web = "/" + slug;
    const api = web + "/api/v1";
    const browser = new Client();
    const context = await browser.authenticate(slug);
    const stamp = randomUUID().slice(0,8);
    await checkCompanyIntegrations(web,api,browser,context,stamp);
    const marker = "Cadastro QA " + stamp;
    await checkAppearance(browser,web,api,context,stamp);
    const due = new Date(Date.now() + 86400000 * 3).toISOString().slice(0,10);
    for (const path of ["/","/contexto","/conta","/ordens","/campo","/clientes","/relatorios","/administracao","/configuracao","/chamados","/cadastros","/esqueci-a-senha","/ativar"])
        assert.match(await browser.ask(web+path,200), /<h1\b[^>]*>/i, web+path);
    if (["energia-solar","agua-e-gas"].includes(slug)) await browser.ask(web+"/ferramentas",200);
    if (slug !== "sst") {
        for (const route of ["/atestados","/SstCertificateDirectory","/SstCertificateForm","/SstAbsenceDashboard","/SstEncounterDirectory",
            "/SstExamDirectory","/SstPcmsoDirectory","/api/v1/atestados"])
            await browser.ask(web+route,404);
    }
    if (slug !== "dedetizacao") {
        for (const route of ["/areas-pragas","/mip","/PestAssetDirectory","/PestInspectionDirectory","/PestStockDirectory","/PestVisitDirectory",
            "/PestRoutes","/PestResources","/PestOpportunities","/PestQuoteForm","/PestEquipmentDirectory","/PestOrderEquipment","/PestDocumentLibrary","/api/v1/laudos","/api/v1/mip","/api/v1/produtos/lotes","/api/v1/veiculos",
            "/PestExpenseDirectory","/PestExpenseForm","/api/v1/financeiro","/relatorios/atendimento","/api/v1/relatorios/atendimento"])
            await browser.ask(web+route,404);
    } else {
        await checkPestMonitoring(web,api,stamp,due);
        const stock = await checkPestStock(web,api,stamp,due);
        const visitBilling = await checkPestVisits(web,api,stamp,due);
        const receipt = await checkPestReceivables(web,api,visitBilling,stamp);
        await checkPestExpenses(web,api,visitBilling,receipt,stamp);
        await checkPestDocuments(web,api,visitBilling,stamp);
        await checkPestRoutes(web,api,stamp);
        await checkPestEquipment(web,api,stamp,due);
        const commercial = await checkPestCommercial(web,api,stamp);
        await checkPestReports(web,api,visitBilling,receipt,stock,commercial,stamp,due);
    }

    const company = await browser.ask(api+"/empresa",200);
    await browser.ask(api+"/empresa",204,"PUT",{name:company.name+" QA",document:company.taxId,version:company.version});
    const companyEdited = await browser.ask(api+"/empresa",200);
    assert.equal(companyEdited.name,company.name+" QA");
    await browser.ask(api+"/empresa",204,"PUT",{name:company.name,document:company.taxId,version:companyEdited.version});

    const inviteEmail = "equipe-" + stamp + "@tonni.test";
    const team = web+"/equipe";
    const profiles = web+"/perfis";
    const grants = web+"/permissoes";
    const inviteForm = team+"/convites/novo";
    assert.match(await browser.ask(team,200),/Equipe e convites/);
    assert.match(await browser.ask(profiles,200),/Perfis de acesso/);
    assert.match(await browser.ask(grants,200),/<h1>Permiss/);
    assert.match(await browser.ask(inviteForm,200),/Cadastrar convite/);
    const inviteBranch = context.current.branchId;
    const otherUnit = context.units.find(unit=>unit.branchId!==inviteBranch && unit.companyId===context.current.companyId && unit.role==="Administrador" && unit.active);
    const foreignCompany = context.units.find(unit=>unit.companyId!==context.current.companyId);
    const profile = api+"/perfis/"+inviteBranch+"/"+encodeURIComponent("Técnico");
    const previous = await browser.ask(profile,200);
    const otherProfile = api+"/perfis/"+otherUnit.branchId+"/"+encodeURIComponent("Técnico");
    const priorOther = await browser.ask(otherProfile,200);
    const considered = {unidade:inviteBranch,perfil:"Técnico","Input.Permissions":"chamados","Input.Version":previous.version,"Input.Note":"Perfil editado QA "+stamp};
    assert.match(await browser.form(grants+"?handler=Revisar",considered,200,grants),/Permiss.*propostas.*Chamados/);
    await browser.form(grants,considered);
    await browser.form(grants,considered,409);
    const changedProfile = await browser.ask(profile,200);
    assert.deepEqual(changedProfile.permissions,["chamados"]);
    assert.deepEqual(await browser.ask(otherProfile,200),priorOther);
    const inviteInput = {"Input.Email":inviteEmail,"Input.Name":"Convite de equipe QA "+stamp,"Input.Role":"Técnico","Input.Permissions":"operacao",
        "Input.Branches":inviteBranch,"Input.Message":"Mensagem fictícia do convite.","Input.Operation":randomUUID()};
    const preset = await browser.form(inviteForm+"?handler=Perfil",inviteInput,200,inviteForm);
    assert.match(preset,/name="Input\.Permissions" value="chamados" checked/);
    await browser.form(inviteForm,{...inviteInput,"Input.Email":"e-mail inválido"},400);
    await browser.form(inviteForm,{...inviteInput,"Input.Branches":foreignCompany.branchId},403);
    if (slug==="sst") await browser.form(inviteForm,{...inviteInput,"Input.Permissions":"clinico"},403);
    await browser.form(inviteForm,inviteInput);
    const pending = team+"?aba=convites&q="+inviteEmail;
    const invitations = await browser.ask(pending,200);
    const inviteRow = [...invitations.matchAll(/<tr>([\s\S]*?)<\/tr>/g)].find(([,html])=>html.includes(inviteEmail))?.[1];
    const inviteId = inviteRow?.match(/name="id" value="([0-9a-f-]{36})"/i)?.[1];
    assert.ok(inviteId);
    const inviteForeignScope = {"X-Tonni-Empresa":foreignCompany.companyId,"X-Tonni-Filial":foreignCompany.branchId};
    await browser.ask(api+"/equipe/convites/"+inviteId+"/revogar",404,"POST",undefined,inviteForeignScope);
    await browser.form(team+"?handler=Revogar",{id:inviteId},302,pending);
    const updatedInvites = await browser.ask(pending,200);
    assert.match([...updatedInvites.matchAll(/<tr>([\s\S]*?)<\/tr>/g)].find(([,html])=>html.includes(inviteEmail))?.[1] ?? "",/Revogado/);
    assert.match(await browser.ask(web+"/auditoria?formato=csv",200),new RegExp(considered["Input.Note"]));
    await browser.ask(profile,204,"PUT",{permissions:previous.permissions,version:changedProfile.version,note:"Restaurar padrão inicial de teste"});

    const newCustomer = web+"/clientes/novo?q=Cliente+QA&p=2";
    const createCustomerView = await browser.ask(newCustomer,200);
    assert.match(createCustomerView, /\/clientes\?q=Cliente%20QA&amp;p=2/);
    assert.doesNotMatch(await browser.ask(web+"/clientes",200), /data-dialog="criar-cliente"/);
    const invalidCustomer = await browser.form(newCustomer,{name:marker,address:""},400);
    assert.match(invalidCustomer, /role="alert"/);
    assert.ok(invalidCustomer.includes(`value="${marker}"`));
    await browser.form(newCustomer, {name:marker,address:"Endereço original",contact:"Contato QA",email:stamp+"@tonni.test"});
    let customer = (await browser.ask(api+"/clientes?q="+stamp,200))[0];
    assert.equal(customer.name, marker);
    const customerUrl = api+"/clientes/"+customer.localId;
    const editCustomer = web+"/clientes/"+customer.localId+"/editar";
    assert.deepEqual(editableFields(await browser.ask(editCustomer,200)),editableFields(createCustomerView));
    await browser.form(editCustomer, {version:customer.version,companyVersion:customer.companyVersion,
        name:marker+" editado",address:"Endereço revisado",contact:"Contato revisado",email:stamp+"@tonni.test"});
    await browser.ask(customerUrl,409,"PUT",{client:{name:marker,document:null,address:"Desatualizado",contact:"",email:""},
        version:customer.version,companyVersion:customer.companyVersion});
    customer = await browser.ask(customerUrl,200);
    assert.equal(customer.address,"Endereço revisado");
    await checkDocumentTemplates(browser,web,api,context,customer,stamp);

    const branch = context.units.find(unit => unit.companyId === context.current.companyId && unit.branchId !== context.current.branchId);
    if (branch) await browser.ask(customerUrl,404,"GET",undefined,{"X-Tonni-Empresa":branch.companyId,"X-Tonni-Filial":branch.branchId});
    assert.ok(branch,"Uma segunda filial é necessária para conferir o isolamento do diretório.");
    const directory = await checkClientDirectory(browser,web,api,customer,branch,stamp);
    directoryExamples.set(slug,directory);
    const newBranch = web+"/filiais/novo";
    const createBranchView = await browser.ask(newBranch,200);
    await browser.form(newBranch,{name:marker,city:"Belo Horizonte"});
    const findBranch = async () => (await browser.ask(api+"/filiais",200)).find(row => row.name === marker);
    let unit = await findBranch();
    assert.ok(unit);
    const editBranch = web+"/filiais/"+unit.id+"/editar";
    assert.deepEqual(editableFields(await browser.ask(editBranch,200)),editableFields(createBranchView));
    await browser.form(editBranch,{name:marker,city:"Contagem",version:unit.version});
    unit = await findBranch();
    assert.equal(unit.city,"Contagem");
    await browser.ask(api+"/filiais/"+unit.id+"?version="+unit.version,204,"DELETE");
    unit = await findBranch();
    assert.equal(unit.active,false);
    await browser.form(web+"/contexto?handler=Selecionar",{empresa:unit.companyId,filial:unit.id},403,web+"/contexto");
    await browser.ask(api+"/filiais/"+unit.id+"/restaurar?version="+unit.version,204,"POST");

    const stock = slug === "agua-e-gas";
    const newCatalog = web+"/cadastros/novo";
    const createCatalogView = await browser.ask(newCatalog,200);
    await browser.form(newCatalog,{code:stamp,name:marker,detail:"Referência QA",
        ...(stock ? {balance:"12",price:"18,50",ProductCategory:"Água",Packaging:"Galão",ProductCapacity:"20 L",MinimumStock:"10"} : {})});
    const [{id:catalogId}] = await browser.ask(api+"/cadastros?q="+stamp,200);
    const catalogUrl = api+"/cadastros/"+catalogId;
    let row = await browser.ask(catalogUrl,200);
    const editCatalog = web+"/cadastros/"+row.id+"/editar";
    const editCatalogView = await browser.ask(editCatalog,200);
    assert.deepEqual(editableFields(editCatalogView),editableFields(createCatalogView));
    assert.match(editCatalogView, /name="code"[^>]*\breadonly/);
    await browser.form(editCatalog,{version:row.version,code:"OUTRO",name:marker+" atualizado",detail:"Referência atualizada",
        ...(stock ? {balance:"14",price:"19,50",ProductCategory:"Água",Packaging:"Galão retornável",ProductCapacity:"20 L",MinimumStock:"15"} : {})});
    row = await browser.ask(catalogUrl,200);
    assert.equal(row.name,marker+" atualizado");
    assert.equal(row.code,stamp.toUpperCase());
    if (stock) {
        assert.equal(row.balance,14);
        assert.equal(row.price,19.5);
        assert.equal(row.packaging,"Galão retornável");
        assert.equal(row.minimumStock,15);
        const below = await browser.ask(web+"/cadastros?q="+stamp+"&abaixoDoMinimo=true",200);
        assert.match(below,/Abaixo do m[ií]nimo|Abaixo do m&#xED;nimo/i);
    }
    await browser.ask(catalogUrl+"?version="+row.version,204,"DELETE");
    row = await browser.ask(catalogUrl,200);
    assert.equal(row.active,false);
    assert.equal((await browser.ask(api+"/cadastros?arquivados=true&q="+stamp,200))[0].id,row.id);
    await browser.ask(catalogUrl+"/restaurar?version="+row.version,204,"POST");

    const operation = {title:marker,clientUnit:customer.localId,assigned:null,due};
    const newOrder = web+"/ordens/novo";
    const createOrderView = await browser.ask(newOrder,200);
    await browser.form(newOrder,{title:marker,client:customer.localId,assigned:"",due});
    const [{id:orderId}] = await browser.ask(api+"/ordens?q="+stamp,200);
    const orderUrl = api+"/ordens/"+orderId;
    let order = (await browser.ask(orderUrl,200)).order;
    const originalWorkflow = order.workflowVersion;
    const editOrder = web+"/ordens/"+orderId+"/editar";
    assert.deepEqual(editableFields(await browser.ask(editOrder,200)),editableFields(createOrderView));
    await browser.form(editOrder,{title:marker+" revisado",client:customer.localId,assigned:"",due,version:order.version});
    order = (await browser.ask(orderUrl,200)).order;
    assert.equal(order.title,marker+" revisado");
    await browser.ask(orderUrl+"?version="+order.version,204,"DELETE");
    order = (await browser.ask(orderUrl,200)).order;
    assert.equal(order.archived,true);
    const archivedOrder = await browser.ask(web+"/ordens/"+orderId,200);
    assert.match(archivedOrder,/Operação arquivada/);
    await browser.ask(orderUrl+"/restaurar?version="+order.version,204,"POST");
    await browser.ask(customerUrl+"?version="+customer.version,204,"DELETE");
    customer = await browser.ask(customerUrl,200);
    assert.equal(customer.active,false);
    for (const {path,url} of directory) {
        assert.deepEqual(await browser.ask(path+"?q="+stamp,200),[]);
        const [linked] = await browser.ask(path+"?arquivados=true&q="+stamp,200);
        assert.equal(linked.clientActive,false);
        assert.equal((await browser.ask(url,200)).entry.active,true);
    }
    await browser.ask(api+"/ordens",400,"POST",operation);
    await browser.ask(orderUrl,200);
    await browser.ask(customerUrl+"/restaurar?version="+customer.version,204,"POST");
    for (const {path} of directory) assert.equal((await browser.ask(path+"?q="+stamp,200)).length,1);

    const work = await browser.ask(orderUrl,200);
    await checkApprovalRules(browser,web,api,context,work,stamp);
    await checkStageTransitions(browser,web,api,context,work,stamp);
    await checkCustomStage(browser,web,api,context,work,operation);
    await checkWorkflowFields(browser,web,api,context,work,operation,stamp);
    await checkStageDocuments(browser,web,api,context,operation,stamp);
    if (stock) {
        await checkWaterPricing(browser,web,api,context,operation,row,stamp);
        const purchase = await checkWaterInventory(browser,web,api,context,row,stamp);
        const loan = await checkWaterVessels(browser,web,api,context,operation,row,stamp);
        const supplyOrder = await checkWaterSupply(browser,web,api,context,operation,row,loan,stamp);
        const supplyCharge = await checkWaterSupplyBilling(browser,web,api,context,stamp);
        await checkWaterFiscal(browser,web,api,context,supplyOrder,supplyCharge,stamp);
        await checkWaterRouteCost(browser,web,api,context,supplyOrder);
        await checkWaterFinance(browser,web,api,context,operation,purchase,stamp);
        await checkWaterCounter(browser,web,api,context,operation.clientUnit,stamp);
        await checkWaterPublicOrders(browser,web,api,context,operation.clientUnit,stamp);
        await checkWaterDispatch(web,api,stamp);
    }
    if (slug === "climatizacao") {
        const climate = await checkClimateAssets(browser,web,api,context,operation,stamp,row);
        const plan = await checkClimatePlans(browser,web,api,operation,stamp,climate);
        await checkClimateAgendaPmoc(browser,web,api,operation,stamp,climate,plan);
        await checkClimateAutomation(browser,web,api,operation,stamp,climate,plan);
        await checkClimateBilling(browser,web,api,operation,stamp,climate,plan);
        await checkClimateAftercare(browser,web,api,stamp,climate,plan);
        const executed=await checkRecordedClimateVisit(browser,web,api,operation,stamp,climate,plan);
        await checkClimateCosts(browser,web,api,stamp,climate,plan,executed);
    }
    const stage = work.next;
    const stageUrl = web+"/operacao/"+stage.key;
    assert.match(await browser.ask(web+"/fluxo",200), /Fluxo guiado/);
    assert.ok((await browser.ask(web+"/mapa",200)).includes(stageUrl));
    assert.ok((await browser.ask(stageUrl+"?q="+stamp,200)).includes(marker));
    assert.equal((await browser.ask(api+"/operacao/"+stage.key+"?q="+encodeURIComponent(work.order.number),200))[0].id,orderId);
    const stageDetail = stageUrl+"/"+orderId;
    assert.match(await browser.ask(stageDetail,200), /Registrar etapa/);
    const stageValues = Object.fromEntries(stage.fields.filter(field=>field.required).map(field => ["field_"+field.key,
        field.kind === "date" ? due : ["integer","money","decimal"].includes(field.kind) ? "1" : stamp]));
    if (slug === "extintores") {
        Object.assign(stageValues,{field_equipamentos:row.code,field_origem:"Balcão",field_responsavel_entrada:"Pessoa de teste"});
        await checkExtinguisherWorkshop(web,api,operation,stamp);
    }
    const stageChange = {version:work.order.version,operation:randomUUID(),...stageValues};
    await browser.form(stageDetail,stageChange);
    await browser.form(stageDetail,stageChange);
    const registered = await browser.ask(orderUrl,200);
    assert.equal(registered.history.filter(event=>event.stage===stage.key).length,1);
    assert.ok((await browser.ask(stageUrl+"?registradas=true&q="+stamp,200)).includes(marker));

    const dashboard = await browser.ask(web+"/indicadores",200);
    assert.match(dashboard,/Indicadores da empresa/);
    assert.ok(dashboard.includes(unit.city) || dashboard.includes(marker));
    const exportView = await browser.ask(web+"/exportacoes",200);
    assert.match(exportView,/<h1>Exporta/);
    assert.match(await browser.ask(web+"/exportacoes?formato=pdf",200),/^%PDF/);
    assert.match(await browser.ask(web+"/exportacoes?formato=csv",200),/Filial;Ordens;No prazo/);
    assert.match(await browser.ask(web+"/auditoria",200),/<h1>Auditoria<\/h1>/);
    assert.match(await browser.ask(web+"/auditoria?formato=csv",200),/Data;Ação;Resultado;Usuário/);

    const ticketData = new FormData();
    for(const [name,value] of Object.entries({subject:marker,category:"Dúvida de uso",priority:"Normal",text:"Registro de teste."})) ticketData.append(name,value);
    const {id:ticketId} = await browser.ask(api+"/chamados",201,"POST",ticketData);
    const ticketUrl = api+"/chamados/"+ticketId;
    let ticket = (await browser.ask(ticketUrl,200)).header.ticket;
    await browser.ask(ticketUrl,204,"PUT",{subject:marker+" revisado",category:"Sugestão",priority:"Alta",version:ticket.version});
    ticket = (await browser.ask(ticketUrl,200)).header.ticket;
    await browser.ask(ticketUrl+"?version="+ticket.version,204,"DELETE");
    const conversation = await browser.ask(ticketUrl,200);
    assert.equal(conversation.header.ticket.status,"Cancelado");
    assert.equal(conversation.messages[0].message.text,"Registro de teste.");
    await browser.ask(ticketUrl+"/reabrir?version="+conversation.header.ticket.version,204,"POST");
    assert.equal((await browser.ask(ticketUrl,200)).header.ticket.status,"Aberto");
    const support = new Client();
    await support.authenticate(slug,"suporte","Tonni-Demo!2026");
    await support.ask(web+"/atendimento",200);
    await support.ask(web+"/atendimento/"+ticketId,200);
    await browser.ask(web+"/atendimento",403);

    const config = await browser.ask(web+"/configuracao",200);
    const version = config.match(/name="version" value="(\d+)"/)?.[1];
    assert.ok(version);
    await browser.form(web+"/configuracao",{title:marker,version});
    const revisions = await browser.ask(web+"/configuracao/versoes",200);
    assert.match(revisions,/<h1>Vers/);
    assert.ok(revisions.includes(marker));
    const selected = await browser.ask(web+"/configuracao?versao=1",200);
    assert.match(selected,/Republicar esta versão/);
    await browser.form(web+"/configuracao?handler=Restaurar",{selection:"1",version:Number(version)+1},302,web+"/configuracao?versao=1");
    assert.equal((await browser.ask(orderUrl,200)).order.workflowVersion,originalWorkflow);
    if (slug === "sst") {
        await checkSstStructure(browser,web,api,context,operation,stamp,row);
        const clinician = new Client();
        await clinician.authenticate(slug,"clinico","Tonni-Demo!2026");
        for (const path of ["contatos","enderecos"]) {
            await clinician.ask(web+"/"+path,403);
            await clinician.ask(api+"/"+path,403);
        }
        const list = await clinician.ask(web+"/ordens/novo",200);
        const choices = list.match(/<select name="client"[^>]*>([\s\S]*?)<\/select>/i)?.[1];
        const localId = choices?.match(/<option value="([0-9a-f-]{36})"/i)?.[1];
        assert.ok(localId,"O fluxo clínico pode consultar opções de cliente com permissão operacional.");
        const {id} = await clinician.ask(api+"/ordens",201,"POST",{title:"eSocial QA "+stamp,clientUnit:localId,assigned:null,due});
        for(let step = 0; step < 7; step++) {
            const current = await clinician.ask(api+"/ordens/"+id,200);
            const stage = current.next;
            const values = Object.fromEntries(stage.fields.filter(field => !field.calculated)
                .map(field => [field.key, field.kind === "date" ? due : "Informação fictícia"]));
            await clinician.ask(api+"/ordens/"+id+"/eventos",200,"POST",{operationId:randomUUID(),version:current.order.version,stage:stage.key,values});
        }
        await clinician.ask(web+"/esocial/"+id,200);
        await browser.ask(web+"/esocial/"+id,403);
        for (const clinical of ["clinica","aso"]) {
            await clinician.ask(web+"/operacao/"+clinical,200);
            await clinician.ask(web+"/operacao/"+clinical+"/"+id,200);
            await browser.ask(web+"/operacao/"+clinical+"/"+id,403);
        }
        await checkCustomClinical(clinician,web,api,due);
        await checkSstClinicalAuthorizations(web,api,clinician,stamp);
        console.log("sst · tela eSocial disponível ao perfil clínico com o fluxo pronto");
    }
    console.log(slug+" · leitura, criação, edição, arquivamento, restauração e histórico conferidos");
    console.log(slug+" · contatos e endereços persistidos e auditados no contexto da filial");
    console.log(slug+" · configuração do segmento, logotipo e isolamento por empresa conferidos");
    console.log(slug+" · rascunho, prévia, publicação, histórico e vínculo do modelo conferidos");
}

if (directoryExamples.has("extintores") && directoryExamples.has("seguranca")) {
    const isolated = new Client();
    await isolated.authenticate("seguranca");
    for (const {url} of directoryExamples.get("extintores")) await isolated.ask(url.replace("/extintores/","/seguranca/"),404);
}
if (targets.includes("seguranca")) await securityPilot();
