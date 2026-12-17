import assert from "node:assert/strict";
import {officeDocument,officeCrud} from "./local-http-office-invoices.mjs";
import { Session, readForm } from "./local-http-session.mjs";
import { verifyLocalForms } from "./local-http-forms.mjs";

export async function verifyAccountingCrud(session, catalog) {
    assert.equal(session.base,"/contabilidade");
    const day = "2026-12-14", competencia = "2026-12";
    const count = await verifyLocalForms(session,async ({check,mark,created,save})=>{
        const cnpj=officeDocument();
        const empresa=await check("empresas",{cnpj,regime:"Simples Nacional"});
        const terceiro=await check("terceiros",{empresa,pessoa:"Física",tipo:"Ambos",uf:"MG",telefone:"0000-0000"});
        await officeCrud(check,terceiro,cnpj,empresa);
        await check("centros",{empresa,codigo:mark});
        const debito=await check("contas",{codigo:mark,natureza:"Despesa",tipoConta:"Analítica"});
        const contaBancaria=await check("contas-bancarias",{empresa,tipo:"Corrente",numero:mark,inicial:"10"});
        await check("financeiro",{empresa,terceiro,data:day,valor:"30",tipo:"A pagar"});
        await check("conciliacao",{empresa,contaBancaria,data:day,valor:"5",tipo:"Débito",identificador:mark});
        await check("importacoes",{empresa,contaBancaria},"data;tipo;descricao;valor\n14/12/2026;C;Exemplo;10,45");
        await check("provisoes",{empresa,data:day,valor:"15",tipo:"Férias",debito});
        await check("impostos",{empresa,competencia,base:"150",aliquota:"1.5",vencimento:day});
        await check("fiscal",{empresa,documento:mark,tipo:"Entrada",data:day,valor:"40"});
        await check("obrigacoes",{empresa,competencia,data:day});
        await check("documentos",{empresa,tipo:"Demonstrativo"},"Documento "+mark);
        await check("folha",{empresa,cargo:"Auxiliar",competencia,admissao:day,valor:"2000"});
        await check("patrimonio",{empresa,codigo:mark,data:day,valor:"1000",vidaUtil:"24"});
        await check("sped",{empresa,competencia,tipo:"ECD"});
        await check("fechamentos",{empresa,competencia});
        await check("convites-contabeis",{empresa,destino:"Contador",email:"qa@tonni.test",validade:"2099-01-01",consulta:"true"});
        const doc=String(Date.now())+String(Math.floor(Math.random()*10));
        await check("importar-carteira",{validade:"2099-01-01"},"nome;cnpj;email;regime\n"+mark+";"+doc+";carteira@tonni.test;Lucro Real");
        await check("preferencias-contabeis",{status:"Inativo",dataPadrao:"AAAA-MM-DD",regime:"Lucro Real",casas:"4",itens:"25"});
        await check("catalogo-contabil",{empresa,tipo:"Produto",perfil:"Comércio",preco:"35",codigo:mark,categoria:"Exemplo",
            ncm:"12345678",status:"Aguardando revisão"});
        const fixture=async(key,values)=>{
            const result=await save(session.base+"/gestao/"+key+"/novo",{nome:mark+" base "+key,...values});
            assert.equal(result.status,302,key);
            return result.location;
        };
        const trigger=async(path,operation,fields={})=>{
            const form=readForm((await session.request(path)).html,"action="+operation);
            const url=form.markup.match(/<form\b[^>]*\baction="([^"]+)"/i)?.[1].replaceAll("&amp;","&");
            assert.ok(url?.startsWith(path+"?"));
            assert.equal((await session.request(url,{...form.hidden,...fields})).status,302,operation);
        };
        const linkCompany=(await fixture("empresas",{cnpj:doc,regime:"Lucro Real"})).split("/").at(-1);
        const link=await fixture("convites-contabeis",{empresa:linkCompany,destino:"Empresa cliente",email:"cliente@tonni.test",validade:"2099-01-01"});
        await trigger(link,"emitir-convite");
        try {
            const invitation=await session.request(link);
            const token=invitation.html.match(/portal-contabil#([a-fA-F0-9.]{81})/)?.[1];
            assert.ok(token);
            const external=new Session(session.origin,"contabilidade",60000);
            const portal=external.base+"/portal-contabil";
            const entered=await external.request(portal,{__RequestVerificationToken:external.token((await external.request(portal)).html,portal),
                acesso:token,acao:"aceitar",nome:mark});
            assert.ok(entered.status===200 && entered.html.includes("data-office-inbox"));
            await check("mensagens-contabeis",{empresa:linkCompany,convite:link.split("/").at(-1),texto:mark});
        } finally {
            await trigger(link,"revogar-convite",{"f.motivo":"Fim do teste local"});
        }
        const title=async tipo=>(await fixture("financeiro",{empresa:linkCompany,tipo,data:day,valor:"30"})).split("/").at(-1);
        await check("encontros",{empresa:linkCompany,data:day,"g.titulos.0.titulo":await title("A receber"),"g.titulos.0.valor":"30",
            "g.titulos.1.titulo":await title("A pagar"),"g.titulos.1.valor":"30"});
        assert.deepEqual(created.map(item=>item.key).sort(),catalog.resources
            .filter(item=>item.create && item.key!=="lancamentos").map(item=>item.key).sort());
    });
    console.log("Contabilidade · "+count+" cadastros editáveis com criação, consulta, edição e exclusão, incluindo arquivo de extrato e documento conferidos.");
}
