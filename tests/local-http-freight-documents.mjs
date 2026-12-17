import assert from "node:assert/strict";
import {verifyLocalForms} from "./local-http-forms.mjs";
import {officeDocument} from "./local-http-office-invoices.mjs";

export function freightKey(model,number,tax,series=7) {
    const base="312610"+tax+model+String(series).padStart(3,"0")+String(number).padStart(9,"0")+"112345678";
    assert.equal(base.length,43);
    const sum=[...base].reverse().reduce((n,v,i)=>n+Number(v)*(i%8+2),0);
    return base+String(sum%11<2?0:11-sum%11);
}

export const fiscalProfile={ambiente:"Homologação",serie:"7",ultimo:"5",modal:"Rodoviário",rntrc:"12345678"};
export const freightProfile={...fiscalProfile,cst:"00",aliquota:"12",cfopLocal:"5353",cfopFora:"6353",natureza:"Transporte de carga",servico:"Normal"};
export const manifestProfile={...fiscalProfile,operacao:"Frete para terceiros",transportador:"ETC",unidade:"kg"};
export const freightData={data:"2026-10-11",ufOrigem:"MG",ibgeOrigem:"3106200",municipioOrigem:"Belo Horizonte",
    ufDestino:"MG",ibgeDestino:"3118601",municipioDestino:"Contagem",peso:"330",carga:"380.15",modal:"Rodoviário"};
export const freightValues={modelo:"57",tipo:"Normal",servico:"Normal",tomador:"Remetente",produto:"Caixas",volumes:"2",
    frete:"55.2",pedagio:"5.3",outros:"1.15",cfop:"5353",natureza:"Transporte de carga",cst:"00",aliquota:"12",base:"100",icms:"12"};

export async function verifyFreightCrud(session,client){
    assert.equal(session.base,"/logistica");
    const count=await verifyLocalForms(session,async ({check,api})=>{
        const cnpj=officeDocument();
        const cte=await check("perfil-cte",{...freightProfile,cnpj});
        const manifest=await check("perfil-mdfe",{...manifestProfile,cnpj});
        assert.ok(client);
        const cargo={"g.documentosCarga.0.chaveDocumento":freightKey("55",20,cnpj)};
        const id=await check("conhecimentos",{...freightData,...freightValues,...cargo,perfilFiscal:cte,remetente:client,destinatario:client});
        assert.equal(Number((await api("/logistica/gestao/conhecimentos/"+id)).fields.totalFrete),61.65);
        await check("manifestos",{...freightData,...cargo,perfilFiscal:manifest,operacao:"Carga própria",unidade:"kg"});
        await check("faixas-cte",{perfilFiscal:cte,ano:"2026",inicio:"84",fim:"91",justificativa:"Numeração reservada em teste"});
    });
    assert.equal(count,5);
    console.log("Documentos de transporte · cinco cadastros com criação, consulta, edição e exclusão. Frete de 61,65 conferido.");
}
