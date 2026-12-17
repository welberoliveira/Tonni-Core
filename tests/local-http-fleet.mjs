import assert from "node:assert/strict";
import { verifyLocalForms } from "./local-http-forms.mjs";

export async function verifyFleetCrud(session,catalog) {
    assert.equal(session.base,"/logistica");
    const data="2026-12-14",hora="10:00",km="120",valor="34",vencimento="2027-01-10";
    const count=await verifyLocalForms(session,async ({check,mark,created})=>{
        const veiculo=await check("frota",{placa:mark.slice(-7),km,status:"Disponível",tanque:"120"});
        const condutor=await check("motoristas",{cnh:mark,categoria:"C",validade:vencimento,status:"Ativo",veiculo});
        await check("acessos-motorista",{condutor,validade:"2099-12-31",status:"Ativo"});
        await check("rastreadores-gps",{veiculo,validade:"2099-12-31",status:"Ativo"});
        await check("preferencias-entrega",{status:"Inativo",velocidade:"30",parada:"8",fator:"1.30",raio:"500"});
        const trip={veiculo,condutor,data,hora,fim:data,ate:"12:30",destino:"Centro"};
        const reserva=await check("reservas-frota",{...trip,solicitante:"Equipe",motivo:"Entrega"});
        const viagem=await check("viagens",{...trip,reserva,origem:"Matriz"});
        await check("modelos-rota",{origem:"Contagem",destino:"Uberaba",estimativa:"430",hora,duracao:"360",
            status:"Ativo","g.paradas.0.local":"Posto de apoio"});
        const modelo=await check("tipos-checklist",{tipo:"Saída",descricao:"Luzes e freios"});
        await check("checklists",{veiculo,condutor,viagem,modelo,data,hora,km,resultado:"Aprovado"});
        const posto=await check("postos",{convenio:"true",percentual:"5"});
        const combustivel=await check("combustiveis",{descricao:"Diesel"});
        await check("abastecimentos",{veiculo,condutor,posto,combustivel,data,hora,km,litros:"30",preco:"6.39"});
        await check("leituras",{veiculo,data,hora,km},"Leitura "+mark);
        const categoria=await check("categorias-frota",{tipo:"Despesa"});
        await check("caixa-frota",{categoria,veiculo,data,hora,valor});
        await check("manutencoes",{veiculo,data,valor,proxima:"1000"});
        await check("pneus",{veiculo,serie:mark,posicao:"D1",data,km,sulco:"10"});
        await check("multas",{veiculo,condutor,data,valor,vencimento,percentual:"20"});
        await check("documentos-frota",{veiculo,tipo:"Taxa",ano:"2026",vencimento,valor});
        const seguro=await check("seguros",{veiculo,seguradora:"Teste",apolice:mark,data,vencimento,valor});
        await check("sinistros",{veiculo,condutor,seguro,data,hora});
        await check("lembretes-frota",{veiculo,vencimento,km});
        const expected=catalog.groups.filter(g=>["Transporte e frota","Uso e manutenção","Controle da frota","Rastreamento de entregas"].includes(g.label))
            .flatMap(g=>g.keys).filter(key=>key!=="ocorrencias" && catalog.resources.find(r=>r.key===key).create);
        assert.deepEqual(created.map(r=>r.key).sort(),expected.sort());
        assert.equal(created.length,23);
    });
    console.log("Frota · "+count+" cadastros editáveis com criação, consulta, edição e exclusão, incluindo anexo de leitura.");
}
