export function configureDeliveryTracking({pages,menu}) {
    const field=(id,label,type="text",options={})=>({id,label,type,...options});
    const required=(id,label,type)=>field(id,label,type,{required:true});
    const number=(id,label,min,max,step=1)=>field(id,label,"number",{min,max,step,required:true});
    const flag=(id,label)=>field(id,label,"checkbox");
    const ref=(id,label,source,required=false)=>field(id,label,"reference",{source,required});
    const show=(id,label,source)=>field(id,label,source?"reference":"text",{source,calculated:true});
    const act=(id,name,states,fields=[])=>({id,name,states,fields});
    const name=required("nome","Identificação");
    const status=field("status","Situação","select",{required:true,values:["Ativo","Inativo"]});
    const expiry=required("validade","Válido até","date");
    const accessActions=[act("substituir-acesso","Substituir credencial",["Ativo"]),
        act("revogar-acesso","Revogar acesso",["Ativo"],[required("motivo","Motivo","textarea")])];
    pages["acessos-motorista"]={name:"Aplicativo do motorista",create:true,fields:[
        name,ref("condutor","Motorista","motoristas",true),expiry,status
    ],columns:["condutor","validade","status"],actions:accessActions};
    pages["rastreadores-gps"]={name:"Rastreadores GPS",create:true,fields:[
        name,ref("veiculo","Veículo","frota",true),expiry,status,show("ultimoPing","Último teste de conexão"),
        show("recebido","Última posição recebida"),show("velocidadeGps","Velocidade (km/h)")
    ],columns:["veiculo","validade","recebido","status"],actions:accessActions};
    pages["preferencias-entrega"]={name:"Recursos da transportadora",create:true,fields:[
        name,status,flag("automatico","Encerrar a rota ao confirmar a última entrega"),
        flag("resumo","Preparar resumo da frota toda segunda às 7h"),field("whatsapp","WhatsApp da empresa com DDI"),
        flag("fila","Publicar avisos em segundo plano"),flag("previsaoAvisos","Incluir previsão de chegada nos avisos"),
        number("velocidade","Velocidade média (km/h)",1,160),number("parada","Minutos por parada",0,240),
        number("fator","Fator de percurso em vias",1,5,.01),field("cep","CEP da base"),
        field("latitude","Latitude da base"),field("longitude","Longitude da base"),
        flag("saida","Avisar quando sair para entrega"),field("textoSaida","Mensagem de saída","textarea"),
        flag("proximo","Avisar na aproximação"),number("raio","Raio de aproximação (m)",50,10000),
        field("textoProximo","Mensagem de aproximação","textarea"),
        flag("avaliar","Pedir avaliação após a entrega"),
        flag("insucesso","Avisar em caso de insucesso"),field("textoInsucesso","Mensagem de tentativa sem êxito","textarea")
    ],columns:["status","automatico","previsaoAvisos","fila"],actions:[
        act("pausar-avisos","Desligar todos os avisos ao cliente",["Ativo"])
    ]};
    pages.pedidos.actions.find(a=>a.id==="romaneio").fields.push(
        ref("condutor","Motorista da rota","motoristas"),field("latitude","Latitude do destino"),
        field("longitude","Longitude do destino"),field("destinatario","Nome para os avisos"),
        flag("avisos","Cliente autorizou os avisos desta entrega"));
    pages.entregas.fields.push(show("condutor","Motorista da rota","motoristas"),show("roteiro","Rota de entrega","rotas-entrega"));
    pages["rotas-entrega"]={name:"Rotas de entrega",fields:[
        show("nome","Rota"),show("entrega","Romaneio","entregas"),show("condutor","Motorista","motoristas"),
        show("veiculo","Veículo","frota"),show("data","Data prevista"),show("destino","Destino"),
        show("latitude","Latitude do destino"),show("longitude","Longitude do destino"),show("saidaEm","Saída"),
        show("encerradaEm","Encerramento"),show("tentativas","Tentativas sem êxito"),show("motivo","Última ocorrência"),
        show("avaliacao","Avaliação da entrega"),show("comentario","Comentário do cliente")
    ],columns:["condutor","veiculo","data","destino"],actions:[
        act("falha-entrega","Registrar tentativa sem êxito",["Em rota"],[required("motivo","O que ocorreu?","textarea")]),
        act("retomar-entrega","Programar nova tentativa",["Reagendar"],[required("data","Data da nova tentativa","date")]),
        act("encerrar-rota","Encerrar rota e liberar veículo",["Aguardando encerramento"]),
        act("revogar-avisos","Revogar acesso do cliente",["Em rota","Reagendar","Aguardando encerramento","Encerrada"])
    ]};
    pages["rotas-ao-vivo"]={name:"Rotas ao vivo",fields:[]};
    pages["avisos-entrega"]={name:"Avisos e resumo da frota",fields:[
        show("nome","Aviso"),show("roteiro","Rota","rotas-entrega"),show("tipo","Evento"),
        show("criado","Preparado em"),show("publicado","Publicado em"),show("mensagem","Conteúdo")
    ],columns:["tipo","criado","publicado"]};
    menu.push(["Rastreamento de entregas",["rotas-ao-vivo","rotas-entrega","acessos-motorista",
        "rastreadores-gps","preferencias-entrega","avisos-entrega"]]);
}
