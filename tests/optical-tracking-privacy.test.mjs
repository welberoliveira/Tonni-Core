import { test } from "node:test";
import assert from "node:assert/strict";
import { checkTrackingPrivacy } from "./local-browser-tracking.mjs";

const code="7D188AE6C4";
const title="Pedido "+code;
const key="abcdf654";
const body=title+"\nOlá, Ana!\nPronto para retirar";

test("uma coincidência numérica no código confirmado é aceita",()=>{
    checkTrackingPrivacy(body,key,code,title);
    const rendered=title.toUpperCase(); // text-transform: uppercase no título da consulta
    checkTrackingPrivacy(body.replace(title,rendered),key,code,rendered);
    assert.throws(()=>checkTrackingPrivacy(body.replace(title,rendered)+"\n188",key,code,rendered),/dado interno/);
});
test("o mesmo custo fora do código continua protegido",()=>{
    for(const line of ["188","Custo R$ 188,00",title,"Laboratório interno",key,"Saldo 35,00"])
        assert.throws(()=>checkTrackingPrivacy(body+"\n"+line,key,code,title),/dado interno/);
});
test("a ficha deve corresponder ao título público completo",()=>{
    assert.throws(()=>checkTrackingPrivacy(body,key,"7D199AE6C4",title),/divergente/);
    assert.throws(()=>checkTrackingPrivacy(body,key,code,title+" 188"),/divergente/);
});
test("um link revogado não tem título autorizado",()=>{
    checkTrackingPrivacy("Consulta indisponível",key,null,null);
    assert.throws(()=>checkTrackingPrivacy(body,key,null,title),/dado interno/);
});
