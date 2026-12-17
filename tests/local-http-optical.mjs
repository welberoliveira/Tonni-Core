import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { readForm } from "./local-http-session.mjs";
import { verifyLocalForms } from "./local-http-forms.mjs";

export async function verifyOpticalCrud(admin,clinical) {
    assert.equal(admin.base,"/oticas");
    assert.equal(clinical.base,admin.base);
    const catalog=JSON.parse(await readFile(new URL("../src/Tonni.Modules/ExpansionCatalog.json",import.meta.url),"utf8"));
    const pages=catalog.find(m=>m.slug==="oticas").resources.filter(r=>r.create);
    const ids=new Map();
    const data="2026-12-14";
    const staffOnly="Somente gestão "+randomUUID();
    const root=admin.base+"/gestao/";
    const main=await verifyLocalForms(admin,async ({check,created})=>{
        const cliente=await check("clientes",{tipo:"Física",status:"Ativo"});
        const responsavel=await check("equipe",{cargo:"Profissional",status:"Ativo",documento:staffOnly,salario:"1000"});
        ids.set("clientes",cliente);
        ids.set("equipe",responsavel);
        assert.equal((await clinical.request(root+"equipe/"+responsavel)).status,403);
        assert.equal((await clinical.request("/oticas/api/v1/gestao/equipe/"+responsavel)).status,403);
        const exam=await clinical.request(root+"exames/novo");
        assert.equal(exam.status,200);
        assert.ok(!exam.html.includes(staffOnly));
        const options=exam.html.match(/<select[^>]*name="f.responsavel"[^>]*>([\s\S]*?)<\/select>/)?.[1];
        assert.ok(options?.includes(responsavel),"O técnico autorizado precisa conseguir selecionar o profissional no exame");
        assert.ok(exam.html.match(/<select[^>]*name="f.cliente"[^>]*>([\s\S]*?)<\/select>/)?.[1]?.includes(cliente));
        assert.equal(await verifyLocalForms(clinical,async ({check})=>{
            ids.set("receitas",await check("receitas",{cliente,data,status:"Rascunho"}));
            ids.set("exames",await check("exames",{cliente,responsavel,tipo:"Óculos",data,status:"Rascunho"}));
        }),2);

        async function destination() {
            const path=root+"transferencias/novo";
            const options=async()=> (await admin.request(path)).html
                .match(/<select[^>]*name="f.destino"[^>]*>([\s\S]*?)<\/select>/)?.[1]?.match(/<option value="([a-f0-9-]{36})"/i)?.[1];
            if (!(await options())) {
                const setup=admin.base+"/filiais/novo";
                const form=readForm((await admin.request(setup)).html,'name="formCompany"');
                const saved=await admin.request(setup,{...form.hidden,name:"Destino QA "+randomUUID(),city:"Contagem"});
                assert.equal(saved.status,302);
            }
            const chosen=await options();
            assert.ok(chosen,"Filial de destino da transferência de Óticas");
            return chosen;
        }
        async function register(key) {
            if (ids.has(key)) return ids.get(key);
            const page=pages.find(r=>r.key===key);
            assert.ok(page,key);
            const values={};
            for (const f of page.fields.filter(f=>f.required && !f.calculated && f.key!=="nome")) {
                if (f.options?.length) values[f.key]=f.options[0].value;
                else if (f.kind==="reference") values[f.key]=await register(f.source);
                else if (f.kind==="branch-destination") values[f.key]=await destination();
                else if (f.kind==="number") values[f.key]=String(Math.max(f.min??0,1));
                else if (f.kind==="date") values[f.key]=["validade","prazo"].includes(f.key)?"2027-12-14":data;
                else if (f.kind==="datetime-local") values[f.key]=data+"T10:00";
                else if (f.kind==="month") values[f.key]="2026-12";
                else if (f.kind==="email") values[f.key]=randomUUID()+"@example.test";
                else if (["text","textarea"].includes(f.kind)) values[f.key]="Teste "+f.label;
                else assert.fail("Preparar campo "+page.key+"/"+f.key);
            }
            if (key==="acompanhamento") {
                const now=new Date();
                values.validade=new Date(now.getFullYear(),now.getMonth(),now.getDate()+30,12).toISOString().slice(0,10);
            }
            if (key==="orcamentos" || key==="agenda") values.cliente=cliente;
            const id=await check(key,values);
            ids.set(key,id);
            return id;
        }
        for (const {key} of pages) await register(key);
        assert.deepEqual([...ids.keys()].sort(),pages.map(p=>p.key).sort());
        assert.equal(created.length,pages.length-2);
    });
    console.log("oticas · "+(main+2)+" cadastros editáveis com criação, consulta, edição e exclusão, incluindo receita e exame com profissional selecionado.");
}
