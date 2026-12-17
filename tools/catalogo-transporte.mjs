// Formulários de transporte que usam o mesmo catálogo de cadastros, ações e referências do Core.
export function configureTransport({pages,menu}) {
    const field=(id,label,type="text",required=false)=>({id,label,type,required});
    const required=(id,label,type)=>field(id,label,type,true);
    const ref=(id,label,source,required=true)=>({...field(id,label,"reference",required),source});
    const date=(id,label,must=true)=>field(id,label,"date",must);
    const num=(id,label,min=0,must=false,max=999999999,step=0.01)=>({...field(id,label,"number",must),min,max,step});
    const money=(id,label,min=0,must=false)=>num(id,label+" (R$)",min,must);
    const calc=(...fields)=>fields.map(f=>({...f,required:false,calculated:true}));
    const action=(id,name,states,fields=[])=>({id,name,states,fields});
    const page=(name,fields,columns,extra={})=>({name,create:true,fields,columns,initial:"Ativo",...extra});
    const name=required("nome","Identificação");
    const status={...required("status","Situação","select"),values:["Ativo","Inativo"]};
    const notes=field("obs","Observações","textarea");
    const customer=ref("depositante","Cliente","depositantes");
    const customerOption={...customer,required:false,label:"Cliente (opcional)"};
    const period=required("competencia","Competência","month");
    const start=date("inicio","Início da vigência"),end=date("fim","Fim da vigência",false);
    const reason=required("motivo","Justificativa","textarea");
    const expected=date("previsao","Previsão de entrega",false);
    const score=num("nota","Nota do destinatário (0 a 10)",0,false,10,1);
    pages.pedidos.actions.find(a=>a.id==="romaneio").fields.push(expected);
    pages.entregas.actions.find(a=>a.id==="entregar").fields.push(score);
    pages.entregas.fields.push(...calc(date("expedidoEm","Expedição"),expected,date("entregueEm","Entrega"),score));
    const stops={id:"paradas",title:"Paradas em ordem de visita",limit:30,fields:[
        required("local","Local ou endereço"),field("cliente","Destinatário"),field("obs","Instruções")]};
    pages["modelos-rota"]=page("Modelos de rota",[name,required("origem","Origem"),required("destino","Destino"),
        num("estimativa","Distância prevista (km)",0.01,true),required("hora","Saída habitual","time"),
        num("duracao","Duração em minutos",1,true,43200,1),field("cliente","Cliente"),field("motivo","Finalidade"),
        num("carga","Carga (kg)"),field("descricao","Descrição da carga"),money("tarifa","Receita por km"),status,notes],
        ["nome","origem","destino","hora","estimativa","status"],{grids:[stops],actions:[
            action("programar-rota","Criar viagem a partir do modelo",["Ativo"],[date("data","Data da rota"),field("hora","Outra hora de saída","time"),
                ref("veiculo","Veículo","frota"),ref("condutor","Motorista","motoristas"),field("nome","Identificação da viagem")]) ]});
    pages.viagens.grids=[stops];
    pages.viagens.fields.push(...calc(ref("modeloRota","Modelo original","modelos-rota"),field("nomeModelo","Modelo na programação")));
    const area=[field("uf","UF de destino"),field("ibge","IBGE do destino"),field("regiao","Região de destino")];
    pages["tabelas-frete"]=page("Tabelas de frete",[name,customerOption,start,end,field("origem","Origem"),field("destino","Cidade de destino"),...area,
        money("base","Valor fixo"),money("tarifa","Preço por km"),money("porKg","Preço por kg"),
        num("fator","Fator de cubagem (kg/m³)",0,false,100000),num("seguro","Percentual sobre mercadoria (%)",0,false,100),
        money("minimo","Frete mínimo"),status,notes],["nome","origem","destino","inicio","fim","status"]);
    const quote=pages.cotacoes;
    const manual=quote.fields.find(f=>f.id==="tarifa");
    Object.assign(manual,{required:false,label:"Tarifa avulsa por km (R$)"});
    quote.fields.splice(1,0,date("data","Data da cotação",false),customerOption,ref("tabela","Tabela de frete","tabelas-frete",false));
    quote.fields.push(...area,num("cubagem","Cubagem (m³)"),money("mercadoria","Valor da mercadoria"),notes,
        ...calc(field("nomeTabela","Tabela aplicada"),num("pesoCobravel","Peso cobrável (kg)"),money("fixo","Valor fixo"),
            money("quilometragem","Percurso"),money("carga","Peso ou cubagem"),money("adicional","Seguro"),
            money("complemento","Complemento de mínimo"),money("valor","Frete calculado"),period));
    const release=label=>({initial:"Rascunho",mutable:["Rascunho","Ativo"],actions:[
        action("aprovar-servico",label,["Rascunho"]),action("reabrir-servico","Reabrir para revisão",["Aprovado"],[reason])]});
    Object.assign(quote,release("Aprovar frete para faturamento"));
    pages["regras-armazenagem"]=page("Regras de armazenagem",[name,customer,
        {...required("modo","Modo de cobrança","select"),values:["Diária","Serviço","Movimentação"]},
        money("custo","Valor por dia ou unidade",0.01,true),start,end,num("franquia","Franquia de unidades",0,false,999999,1),
        money("minimo","Cobrança mínima"),status,notes],["nome","depositante","modo","inicio","fim","status"]);
    const storage=pages.faturamento;
    Object.assign(storage,release("Aprovar serviço para faturamento"));
    Object.assign(storage.fields.find(f=>f.id==="custo"),{required:false,label:"Preço avulso por unidade (R$)"});
    storage.fields.push(ref("regra","Regra de preço","regras-armazenagem",false),date("data","Data de referência",false),
        ref("armazem","Armazém","armazens",false),notes,...calc(field("modo","Cobrança"),num("isentas","Unidades isentas"),
            money("unitario","Preço aplicado"),money("valor","Total do serviço")));
    const issued=["Em aberto","Parcial"];
    pages["faturas-transporte"]=page("Faturas mensais por cliente",[name,customer,period,date("vencimento","Vencimento"),notes,
        ...calc(date("emissao","Emissão"),money("fretes","Fretes"),money("armazenagem","Armazenagem"),money("valor","Total"),
            money("recebido","Recebido"),money("saldo","Saldo"),field("cancelamento","Motivo do cancelamento"))],
        ["nome","depositante","competencia","vencimento","valor","saldo","status"],{initial:"Rascunho",mutable:["Rascunho"],actions:[
            action("emitir-fatura","Confirmar fatura",["Rascunho"]),
            action("receber-fatura","Registrar recebimento",issued,[date("data","Data do recebimento"),money("valor","Valor recebido",0.01,true),required("referencia","Referência do pagamento")]),
            action("estornar-recebimento","Estornar último recebimento",["Parcial","Quitada"],[reason]),
            action("cancelar-fatura","Cancelar fatura",["Em aberto"],[reason])]});
    pages["metas-frota"]=page("Metas mensais da frota",[name,period,money("valor","Limite mensal de custo",0.01,true),notes],
        ["nome","competencia","valor"]);
    pages["painel-transporte"]={name:"Painel da transportadora",fields:[]};
    pages["conciliacao-armazenagem"]={name:"Conciliação de serviços e fretes",fields:[]};
    const transport=menu.find(([,keys])=>keys.includes("viagens"))[1];
    transport.splice(transport.indexOf("viagens"),0,"modelos-rota");
    for(const [,keys] of menu) for(const key of ["cotacoes","faturamento"]) if(keys.includes(key)) keys.splice(keys.indexOf(key),1);
    menu.splice(2,0,["Fretes e cobranças",["painel-transporte","tabelas-frete","cotacoes","regras-armazenagem","faturamento",
        "conciliacao-armazenagem","faturas-transporte","metas-frota"]]);
}
