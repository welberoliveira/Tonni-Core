import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readForm } from "./local-http-session.mjs";

// Somente nos bancos locais de homologação. Cada exclusão exige o marcador exclusivo do ensaio.
export async function verifyLocalForms(session, run) {
    assert.ok(["/contabilidade","/logistica","/advocacia","/recarga","/oticas"].includes(session.base));
    const mark = "QA " + randomUUID().slice(0,12);
    const root = session.base + "/gestao/";
    const created = [];
    const api = async path => {
        const response = await session.request(path.replace("/gestao/","/api/v1/gestao/"));
        assert.equal(response.status,200,path);
        return JSON.parse(response.html);
    };
    async function save(path, values, attachment) {
        const page = await session.request(path);
        assert.equal(page.status,200,path);
        const form = readForm(page.html,'name="company"');
        const fields = {...form.hidden};
        for (const [key,value] of Object.entries(values)) {
            if (key.startsWith("g.")) {
                if (key==="g.pedidosOnda.0.pedido") assert.ok(form.markup.includes("data-wave-picker"));
                else assert.ok(form.names.includes(key.replace(/\.\d+\./,".INDEX.")),path+" · "+key);
                fields[key]=value;
                continue;
            }
            assert.ok(form.names.includes("f."+key),path+" · "+key);
            fields["f."+key]=value;
        }
        if (!attachment) return session.request(path,fields);
        const data = new FormData();
        for (const [key,value] of Object.entries(fields)) data.set(key,value);
        const carteira=path.includes("/importar-carteira/");
        data.set("f.arquivo",new Blob([attachment],{type:carteira?"text/csv":"text/plain"}),carteira?"clientes.csv":"exemplo.txt");
        const response = await fetch(session.origin+path, {
            method:"POST",body:data,headers:{cookie:[...session.cookies.values()].join("; ")},
            redirect:"manual",signal:AbortSignal.timeout(30000)
        });
        await response.arrayBuffer();
        return {status:response.status,location:response.headers.get("location")};
    }
    async function check(key,values,attachment) {
        const occurrence=key==="ocorrencias";
        const name = occurrence?"Atraso":mark+" "+key;
        const editedName = occurrence?"Avaria":name+" revisado";
        if (occurrence) assert.equal(values.obs,mark);
        const inserted = await save(root+key+"/novo",{...values,nome:name},attachment);
        assert.equal(inserted.status,302,"Cadastrar "+key);
        const path = inserted.location;
        assert.ok(path.startsWith(root+key+"/"));
        const first = await api(path);
        assert.equal(first.record.name,name);
        created.push({key,path});
        const detail = await session.request(path);
        assert.ok(detail.html.includes('href="'+path+'/editar"'),"Editar na ficha de "+key);
        assert.ok(detail.html.includes('href="#excluir"'),"Excluir na ficha de "+key);
        const saved = await save(path+"/editar",{...values,nome:editedName});
        assert.equal(saved.status,302,"Editar "+key);
        assert.equal(saved.location,path);
        const edited = await api(path);
        assert.equal(edited.record.name,editedName);
        assert.equal(edited.record.version,first.record.version+1);
        if (attachment) {
            assert.equal(edited.attachments.length,1);
            const file = await session.request(path.replace("/gestao/","/api/v1/gestao/")+"/anexos/"+edited.attachments[0].id);
            assert.equal(file.status,200,"Conferir anexo de "+key);
            assert.equal(file.html,attachment);
        }
        const list = await session.request(root+key+"?q="+encodeURIComponent(occurrence?editedName:mark));
        assert.equal(list.status,200);
        assert.ok(list.html.includes(editedName),"Listar "+key);
        assert.ok(list.html.includes(path+"/editar") && list.html.includes("#excluir"),"Ações na lista de "+key);
        return first.record.id;
    }

    try {
        await run({check,mark,created,save,api});
    } finally {
        for (const {key,path} of [...created].reverse()) {
            const detail = await session.request(path);
            assert.ok(detail.html.includes(mark) && path.startsWith(root+key+"/"));
            const form=readForm(detail.html,">Confirmar exclusão</button>");
            const url=form.markup.match(/<form\b[^>]*\baction="([^"]+)"/i)?.[1]?.replaceAll("&amp;","&");
            assert.ok(url?.startsWith(path+"?") && url.includes("arquivar"));
            assert.equal((await session.request(url,form.hidden)).status,302,"Excluir "+key);
            const archived=await api(path);
            assert.equal(archived.record.archived,true);
            if (key==="recebimento") {
                assert.equal(archived.fields.fisico,"0");
                assert.equal(archived.fields.saldo,"0");
            }
            const filter=key==="ocorrencias"?"Avaria":mark;
            const active=await session.request(root+key+"?q="+encodeURIComponent(filter));
            assert.equal(active.status,200);
            assert.ok(!active.html.includes(path+"/editar") && !active.html.includes('href="'+path+'?'),"Remoção da lista de "+key);
        }
    }
    console.log("CRUD "+session.base.slice(1)+" · "+created.map(item=>item.key).join(","));
    return created.length;
}
