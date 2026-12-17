import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readForm } from "./local-http-session.mjs";
import { verifyLocalForms } from "./local-http-forms.mjs";

async function verifyWarehouseSheets(session,api,mark,templates,code,documento) {
    const root=session.base+"/gestao/";
    const samples={
        produtos:{sku:code,unidade:"CX",ordem:"fefo"},
        depositantes:{},
        fornecedores:{documento,cidade:"Contagem"},
        transportadoras:{documento,logradouro:"Rua QA",cidade:"Contagem",uf:"mg"},
        armazens:{codigo:code},
        enderecos:{armazem:code,zona:"Expedição"}
    };
    const inserted=new Map();
    try {
        for (const [kind,fields] of Object.entries(samples)) {
            const url=root+"importar-planilha?tipo="+kind;
            const {hidden}=readForm((await session.request(url)).html,"data-preview-import");
            const name=mark+" planilha "+kind;
            const values={...fields,nome:name};
            const headers=templates.get(kind);
            const csv=headers.join(";")+"\r\n"+headers.map(key=>values[key]??"").join(";");
            const body=new FormData();
            for(const [k,v] of Object.entries(hidden)) body.set(k,v);
            body.set("arquivo",new Blob([csv],{type:"text/csv"}),kind+".csv");
            const post=url+"&handler=Planilha";
            const preview=await fetch(session.origin+post,{method:"POST",body,redirect:"manual",
                headers:{cookie:[...session.cookies.values()].join("; ")},signal:AbortSignal.timeout(30000)});
            assert.equal(preview.status,200,"Prévia de "+kind);
            const html=await preview.text();
            assert.ok(html.includes("data-confirm-import"),"Conferir a linha de "+kind);
            const confirm=readForm(html,"data-confirm-import").hidden;
            assert.ok(confirm.ticket);
            const list=root+kind+"?q="+encodeURIComponent(name);
            assert.equal((await api(list)).items.length,0,"Prévia sem gravação de "+kind);
            const done=await session.request(post,confirm);
            assert.equal(done.status,302,"Confirmar "+kind);
            assert.equal(done.location,root+kind);
            const rows=(await api(list)).items;
            assert.equal(rows.length,1,kind);
            assert.equal(rows[0].name,name);
            inserted.set(kind,rows[0].id);
            const saved=(await api(root+kind+"/"+rows[0].id)).fields;
            if(kind==="produtos") assert.equal(saved.ordem,"FEFO");
            if(kind==="transportadoras") assert.equal(saved.uf,"MG");
            if(kind==="enderecos") assert.equal(saved.armazem,inserted.get("armazens"));
            const repeated=await session.request(post,confirm);
            assert.equal(repeated.status,200);
            assert.ok(repeated.html.includes('role="alert"') && !repeated.html.includes("data-confirm-import"));
            assert.equal((await api(list)).items.length,1,"Reenvio sem duplicação de "+kind);
        }
    } finally {
        for (const [kind,id] of [...inserted].reverse()) {
            const path=root+kind+"/"+id;
            const detail=await session.request(path);
            assert.ok(detail.html.includes(mark+" planilha "+kind));
            const form=readForm(detail.html,">Confirmar exclusão</button>");
            const post=form.markup.match(/<form\b[^>]*\baction="([^"]+)"/i)?.[1]?.replaceAll("&amp;","&");
            assert.ok(post?.startsWith(path+"?") && post.includes("action=arquivar"));
            assert.equal((await session.request(post,form.hidden)).status,302,"Excluir linha importada de "+kind);
            assert.equal((await api(path)).record.archived,true);
        }
    }
    console.log("Planilhas do armazém · seis cadastros confirmados via CSV, reenvio sem duplicação e arquivamento. Sete modelos CSV e XLSX conferidos.");
}

// A entrega concluída e a mudança de endereço ficam na base fictícia com o histórico de movimentações.
export async function verifyWarehouseCrud(session) {
    assert.equal(session.base,"/logistica");
    const root=session.base+"/gestao/";
    const data="2026-12-14";
    const count=await verifyLocalForms(session,async ({check,save,api,mark,created})=>{
        async function insert(key,fields) {
            const response=await save(root+key+"/novo",{nome:mark+" base "+key,...fields});
            assert.equal(response.status,302,"Cadastrar "+key);
            assert.ok(response.location.startsWith(root+key+"/"));
            const row=await api(response.location);
            assert.ok(row.record.name.includes(mark));
            return row.record.id;
        }
        async function act(key,id,name,fields={}) {
            const path=root+key+"/"+id;
            const form=readForm((await session.request(path)).html,"action="+name);
            const url=form.markup.match(/<form\b[^>]*\baction="([^"]+)"/i)?.[1]?.replaceAll("&amp;","&");
            assert.ok(url?.startsWith(path+"?") && url.includes("action="+name));
            const response=await session.request(url,{...form.hidden,...Object.fromEntries(Object.entries(fields).map(([k,v])=>["f."+k,v]))});
            assert.equal(response.status,302,name);
        }
        const depositante=await insert("depositantes",{});
        const ref=randomUUID().replaceAll("-","").slice(0,10);
        const doc=[...ref].map(c=>parseInt(c,16)%10).join("")+"0";
        const produto=await check("produtos",{sku:ref,unidade:"UN",ordem:"FIFO",minimo:"1",maximo:"100",status:"Ativo"});
        const fornecedor=await check("fornecedores",{documento:doc,cidade:"Contagem"});
        const carrier=await check("transportadoras",{documento:doc,logradouro:"Rua QA",cidade:"Contagem",uf:"MG",ibge:"3118601"});
        const armazem=await check("armazens",{codigo:ref,capacidade:"30"});
        await check("enderecos",{armazem,zona:ref,capacidade:"10"});
        for(const [kind,key,id] of [["produtos",ref,produto],["transportadoras",doc,carrier]]){
            const found=await api(root+kind+"?q="+key);
            assert.ok(found.items.some(item=>item.id===id),kind+" · pesquisar por identificador");
        }
        const templates=new Map();
        for(const kind of ["produtos","depositantes","fornecedores","transportadoras","armazens","enderecos","pedidos"]) {
            const path=root+"importar-planilha?tipo="+kind+"&modelo=";
            const excel=await session.request(path+"xlsx");
            assert.equal(excel.status,200,kind);
            assert.match(excel.type,/spreadsheetml/);
            assert.ok(excel.html.startsWith("PK"));
            const csv=await session.request(path+"csv");
            assert.equal(csv.status,200,kind);
            assert.match(csv.type,/text\/csv/);
            assert.ok(csv.html.includes("nome"));
            templates.set(kind,csv.html.trim().split(";"));
        }
        await verifyWarehouseSheets(session,api,mark,templates,"IMP-"+ref,doc+"002");
        const map=root+"mapa-armazem?armazem="+armazem+"&situacao=Livre";
        assert.ok((await session.request(map)).html.includes("data-warehouse-map"));
        const exported=await session.request(map+"&csv=1");
        assert.equal(exported.status,200);
        assert.match(exported.type,/text\/csv/);
        assert.ok(exported.html.includes(mark+" enderecos revisado"));
        await check("portal-depositante",{depositante,validade:"2099-12-31",status:"Ativo"});
        await check("preferencias-frota",{unidade:"Galão imperial",media:"Unidades por 100 km",dias:"12",distancia:"200",status:"Inativo"});
        await check("cadastro-fiscal",{razao:mark,cnpj:"12345678000195",regime:"Lucro Real",email:"financeiro@tonni.test",status:"Inativo"});
        const batch={data,depositante,quantidade:"15",lote:mark,local:"A-10"};
        const lote=await check("recebimento",{...batch,fornecedor,transportadora:carrier},"Arquivo "+mark);
        const links=(await api(root+"recebimento/"+lote)).fields;
        assert.deepEqual([links.fornecedor,links.transportadora],[fornecedor,carrier]);
        const pedido=await check("pedidos",{lote,data,quantidade:"4"});
        await check("ondas",{data,"g.pedidosOnda.0.pedido":pedido});
        await check("conferencia-cega",{depositante,data,"g.itensEntrada.0.nome":"Produto "+mark,
            "g.itensEntrada.0.lote":mark,"g.itensEntrada.0.quantidade":"4","g.itensEntrada.0.local":"A-10"});
        await check("docas",{data,depositante,placa:"TESTE",tipo:"Recebimento",transportadora:carrier});
        await check("inventarios",{data,lote,quantidade:"15"});
        await check("paletes",{lote,local:"A-10",status:"Disponível"});
        const tabela=await check("tabelas-frete",{depositante,inicio:"2026-01-01",tarifa:"3.50",status:"Ativo"});
        const regra=await check("regras-armazenagem",{depositante,inicio:"2026-01-01",modo:"Diária",custo:"18",status:"Ativo"});
        const cotacao=await check("cotacoes",{depositante,tabela,data:"2026-12-14",origem:"Contagem",destino:"Uberaba",distancia:"430",peso:"2.5"});
        assert.equal(Number((await api(root+"cotacoes/"+cotacao)).fields.valor),1505);
        await check("faturamento",{depositante,regra,competencia:"2026-12",quantidade:"1"});
        await check("metas-frota",{competencia:"2026-12",valor:"1000"});
        await act("cotacoes",cotacao,"aprovar-servico");
        try {
            const bill=await check("faturas-transporte",{depositante,competencia:"2026-12",vencimento:"2027-01-10"});
            assert.equal(Number((await api(root+"faturas-transporte/"+bill)).fields.valor),1505);
        } finally { await act("cotacoes",cotacao,"reabrir-servico",{motivo:"Revisão da simulação"}); }
        const destination=async()=>{
            const page=await session.request(root+"transferencias-filiais/novo");
            const options=page.html.match(/<select[^>]*name="f.destino"[^>]*>([\s\S]*?)<\/select>/)?.[1];
            assert.ok(options);
            return options.match(/<option value="([a-f0-9-]{36})"/i)?.[1];
        };
        if (!(await destination())) {
            const path=session.base+"/filiais/novo";
            const form=readForm((await session.request(path)).html,'name="formCompany"');
            assert.equal((await session.request(path,{...form.hidden,name:"Destino QA "+mark,city:"Contagem"})).status,302);
        }
        const destino=await destination();
        assert.ok(destino,"Destino para o rascunho de transferência");
        await check("transferencias-filiais",{destino,lote,data,quantidade:"2"});
        const source=await insert("recebimento",{...batch,lote:mark+" expedido"});
        const moved=await insert("transferencias",{lote:source,data});
        const movePath=root+"transferencias/"+moved;
        assert.equal((await api(movePath)).record.state,"Transferida");
        const movement=await session.request(movePath);
        assert.ok(!movement.html.includes('href="'+movePath+'/editar"') && !movement.html.includes('href="#excluir"'));
        assert.equal((await api(root+"estoque/"+source)).fields.local,mark+" base transferencias");
        const order=await insert("pedidos",{lote:source,data,quantidade:"5"});
        const veiculo=await insert("frota",{placa:randomUUID().slice(0,10),status:"Disponível",km:"5"});
        await act("pedidos",order,"separar");
        const transportadora=await insert("transportadoras",{documento:doc+"001",logradouro:"Rua QA",cidade:"Contagem",uf:"MG"});
        await act("pedidos",order,"romaneio",{veiculo,destino:"Contagem",transportadora});
        const deliveries=await api(root+"entregas?q="+encodeURIComponent(mark));
        assert.equal(deliveries.items.length,1);
        const entrega=deliveries.items[0].id;
        assert.equal((await api(root+"entregas/"+entrega)).fields.transportadora,transportadora);
        await check("ocorrencias",{entrega,data,obs:mark});
        await check("transporte",{entrega,tipo:"CT-e",data,serie:"1"});
        await act("entregas",entrega,"entregar",{recebedor:"Recepção "+mark});
        await check("devolucoes",{lote:source,entrega,quantidade:"2",data});
        assert.equal((await api(root+"estoque/"+source)).fields.saldo,"10");
        const profile={codigo:ref,admissao:"2025-01-01",papel:"Motorista",status:"Ativo"};
        const colaborador=await check("colaboradores-frota",profile);
        await check("locais-frota",{endereco:mark,status:"Ativo"});
        await check("motivos-frota",{status:"Ativo"});
        const servico=await check("servicos-oficina",{codigo:ref,area:"Ambas",unidade:"Hora",preco:"50",status:"Ativo"});
        const os={depositante,entrada:data+"T10:00",tipo:"Particular",operacao:"Serviço",prioridade:"Normal",
            pagamento:"Fatura mensal",tecnico:colaborador,"g.servicosOS.0.servico":servico,"g.servicosOS.0.quantidade":"2"};
        await check("ordens-oficina",os,"Documento de teste "+mark);
        await check("ordens-transporte",{...os,origem:"A",destino:"B"});
        // O servidor grava a data efetiva ao concluir a entrega, inclusive em execuções após a meia-noite.
        const entregueEm=(await api(root+"entregas/"+entrega)).fields.entregueEm;
        assert.match(entregueEm,/^\d{4}-\d{2}-\d{2}$/,"Data efetiva da entrega");
        const anterior=new Date(entregueEm+"T00:00:00Z");
        anterior.setUTCDate(anterior.getUTCDate()-1);
        const avaliacao={colaborador,nota:"9",entrega};
        const precoce=await save(root+"avaliacoes-equipe/novo",{
            ...avaliacao,nome:mark+" antecipada",data:anterior.toISOString().slice(0,10)
        });
        assert.equal(precoce.status,400,"Recusar avaliação antes da entrega");
        assert.match(precoce.html,/posterior .*entrega ou do mesmo dia/i,"Motivo da recusa da avaliação");
        const revisao=await check("avaliacoes-equipe",{...avaliacao,data:entregueEm});
        assert.equal((await api(root+"avaliacoes-equipe/"+revisao)).fields.data,entregueEm);
        console.log("Avaliação de equipe · data anterior recusada e data efetiva da entrega preservada no cadastro e na edição.");
        const tipoComissao=await check("tipos-comissao",{status:"Ativo"});
        const regraEquipe=await check("regras-comissao",{tipoComissao,inicio:"2026-01-01",origem:"Avulsa",percentual:"7.5",status:"Ativo"});
        const commission=await check("comissoes-frota",{regra:regraEquipe,colaborador,referencia:mark,dataAvulsa:data,baseAvulsa:"200"});
        assert.equal(Number((await api(root+"comissoes-frota/"+commission)).fields.valor),15);
        await check("vales-frota",{colaborador,referencia:mark,data,valor:"10"});
        await check("pagamentos-parceiros",{transportadora:carrier,referencia:mark,vencimento:data,valor:"50"});
        const worker=await insert("colaboradores-frota",{...profile,codigo:"Base-"+ref});
        const advance=await insert("vales-frota",{colaborador:worker,data,referencia:mark,valor:"45"});
        await act("vales-frota",advance,"liberar-vale");
        try {
            const settlement=await check("acertos-equipe",{colaborador:worker,inicio:data,fim:data});
            assert.equal(Number((await api(root+"acertos-equipe/"+settlement)).fields.valor),-45);
        } finally { await act("vales-frota",advance,"estornar-vale",{motivo:"Encerramento do teste"}); }
        assert.equal(created.length,38);
        const {verifyFreightCrud}=await import("./local-http-freight-documents.mjs");
        await verifyFreightCrud(session,depositante);
    });
    console.log("Armazém e transporte · "+count+" cadastros editáveis com criação, consulta, edição e exclusão. Transferência de endereço confirmada, protegida e saldo entregue conferido.");
}
