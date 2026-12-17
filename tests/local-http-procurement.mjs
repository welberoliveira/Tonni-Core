import assert from "node:assert/strict";

export async function verifyPublicProcurement(session,home,online) {
    const sessionPath=home+"/consulta/ata-sessao", search=home+"/consulta/oportunidades";
    const initial=await session.request(sessionPath);
    assert.equal(initial.status,200);
    assert.equal([...initial.html.matchAll(/name="parte[1-5]"/g)].length,5);
    const opportunity=await session.request(search);
    assert.equal(opportunity.status,200);
    for(const key of ["grupo","objeto","processo","orgao","uf","municipio","ordem"])
        assert.ok(opportunity.html.includes('name="'+key+'"'));
    for(const path of [sessionPath+"?buscar=true&parte1=invalid0",search+"?grupo=falso&buscar=true",search+"?grupo=me&municipio=100131067&buscar=true",
        search+"?grupo=baixa&ordem=x&buscar=true",search+"?handler=Municipios&uf=ZZ",search+"?p=0&buscar=true"]) {
        const invalid=await session.request(path);
        assert.equal(invalid.status,400,path);
    }
    console.log("Consultas públicas · cinco partes da ata, sete campos de oportunidades e seis entradas inválidas conferidas.");
    if(!online)return;
    const queryId=code=>sessionPath+"?buscar=true&"+code.split(".").map((part,index)=>"parte"+(index+1)+"="+part).join("&");
    const known="E51B7ADE.18C3EF87.A2DA32A3.C6C64077.D4663DF9";
    const found=await session.request(queryId(known));
    assert.equal(found.status,200,"Retorno do SIASGnet");
    assert.ok(found.html.includes(known) && found.html.includes("method=visualizarAta&amp;codigoAta=15242"));
    assert.doesNotMatch(found.html,/jsessionid/i);
    const none=await session.request(queryId("00000000.00000000.00000000.00000000.00000000"));
    assert.equal(none.status,200);
    assert.match(none.html,/role="alert"/);
    assert.doesNotMatch(none.html,/data-minutes/);
    console.log("SIASGnet real · identificador confirmado no documento publicado, ata ausente sem link e sessão da origem omitida.");
    const cities=await session.request(search+"?handler=Municipios&uf=MG");
    assert.equal(cities.status,200);
    assert.ok(JSON.parse(cities.html).some(c=>c.value==="100131067" && c.label==="Belo Horizonte"));
    for(const [group,code] of [["baixa",4],["me",5]]){
        const query="?grupo="+group+"&ordem=recentes"+(group==="me"?"&uf=MG&municipio=100131067":"");
        const page=await session.request(search+query+"&buscar=true");
        assert.equal(page.status,200,"Fonte pública "+group);
        assert.ok(page.html.includes("filtroEspecial="+code));
        const links=[...page.html.matchAll(/href="(https:\/\/www\.portaldecompraspublicas\.com\.br\/processos\/[^"]+)"/g)].map(m=>m[1]);
        assert.ok(links.length>0);
        assert.equal(new Set(links).size,links.length);
        const csv=await session.request(search+query+"&csv=true");
        assert.equal(csv.status,200);
        assert.match(csv.type,/^text\/csv/);
        const rows=csv.html.trim().split(/\r?\n/).slice(1);
        assert.equal(rows.length,links.length);
        rows.forEach((row,index)=>{
            assert.ok(row.endsWith('"'+links[index]+'"'));
            if(group==="me")assert.ok(row.includes('"MG";"Belo Horizonte";"Sim"'));
        });
    }
    console.log("Portal público real · baixa concorrência e exclusivo ME por município, links da fonte e CSV conferidos.");
}
