import {randomInt} from "node:crypto";

// Uma raiz fictícia nova a cada execução evita reaproveitar um emitente já usado no navegador.
export function officeDocument(){
    let number=String(randomInt(10000000,100000000))+"0001";
    while(number.length<14){
        const remainder=[...number].reverse().reduce((sum,value,i)=>sum+Number(value)*(2+i%8),0)%11;
        number+=remainder<2?0:11-remainder;
    }
    return number;
}

export async function officeCrud(check,cliente,cnpj,empresa){
    const origin=empresa?{empresa}:{};
    const emitente=await check("emitentes-notas",{...origin,cnpj,municipio:"3106200",modo:"Homologação",
        ambiente:"Homologação",regime:"Simples Nacional",item:"14.01",codigoServico:"140101",iss:"2",municipal:"12345"});
    await check("notas-escritorio",{...origin,emitente,cliente,tipo:"NFS-e",data:"2026-12-12",valor:"32.15",
        descricao:"Conferência do cadastro de notas"});
}
