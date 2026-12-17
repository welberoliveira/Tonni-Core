// Serviços de oficina e de transporte compartilham a composição de preço e a cobrança.
export function configureWorkOrders({pages,menu}) {
    const text=(id,label,required=false,type="text")=>({id,label,type,required});
    const note=(id,label,required=false)=>text(id,label,required,"textarea");
    const pick=(id,label,values,required=true)=>({...text(id,label,required,"select"),values});
    const ref=(id,label,source,required=false)=>({...text(id,label,required,"reference"),source});
    const date=(id,label,required=false)=>text(id,label,required,"date");
    const time=(id,label,required=false)=>text(id,label,required,"datetime-local");
    const number=(id,label,required=false,min=0,max=999999999,step=1)=>({...text(id,label,required,"number"),min,max,step});
    const money=(id,label,required=false)=>number(id,label+" (R$)",required,0,999999999,0.01);
    const calculated=(...fields)=>fields.map(field=>({...field,calculated:true}));
    const state=pick("status","Situação",["Ativo","Inativo"]);
    const code=text("codigo","Código",true);
    const name=text("nome","Nome",true);
    const obs=note("obs","Observações");
    const simple=(name,fields,columns)=>({name,fields,columns,create:true,initial:"Ativo"});
    pages["locais-frota"]=simple("Locais da frota",[name,text("endereco","Endereço",true),state,obs],["nome","endereco","status"]);
    pages["motivos-frota"]=simple("Motivos de viagem",[name,state,obs],["nome","status"]);
    for(const key of ["modelos-rota","viagens"]){
        const fields=pages[key].fields;
        for(const [id,label] of [["origem","Origem"],["destino","Destino"],["motivo","Motivo"]]){
            const i=fields.findIndex(field=>field.id===id);
            if(i<0) throw new Error("Campo de roteiro ausente "+key+"/"+id);
            fields.splice(i,0,ref(id+"Id",label+" do cadastro",id==="motivo"?"motivos-frota":"locais-frota"));
        }
    }
    const scope=["Oficina","Transporte"];
    pages["servicos-oficina"]=simple("Catálogo de serviços",[name,code,pick("area","Aplicação",[...scope,"Ambas"]),
        pick("categoria","Categoria",["Mecânica","Elétrica","Diagnóstico","Transporte","Outros"],false),
        money("promocao","Preço promocional"),date("ate","Promoção até"),pick("unidade","Unidade",["Serviço","Hora","Km","Diária","Volume"]),money("preco","Preço unitário",true),
        money("custo","Custo unitário"),number("minutos","Tempo previsto (min)"),number("garantia","Garantia (dias)"),
        state,note("descricao","Descrição")],["nome","codigo","area","unidade","preco","status"]);
    const quantity=number("quantidade","Quantidade",true,0.001,999999,0.001);
    const discount=money("desconto","Desconto da linha");
    const grids=[
        {id:"servicosOS",title:"Serviços do catálogo",limit:50,fields:[ref("servico","Serviço","servicos-oficina",true),quantity,discount,obs]},
        {id:"produtosOS",title:"Peças, produtos e materiais",limit:50,fields:[pick("tipo","Tipo",["Peça","Produto","Material"]),
            text("item","Descrição",true),text("codigo","Referência"),quantity,money("preco","Preço unitário",true),money("custo","Custo unitário"),discount]},
        {id:"checagemOS",title:"Checklist e acessórios",limit:40,fields:[pick("tipo","Grupo",["Checklist","Acessório"]),
            text("item","Item",true),pick("resultado","Resultado",["Conforme","Com ressalva","Ausente","Não se aplica"]),obs]}];
    const fuel=["Reserva (0)","1/4","1/2","3/4","Cheio"];
    const indication=["Particular","Garantia","Seguro","Frota","Cortesia","Revenda"];
    const reason=note("motivo","Justificativa",true);
    const action=(id,name,states,fields=[])=>({id,name,states,fields});
    const pending=["Em andamento","Aguardando peças"];
    const controls=[
        action("enviar-os","Solicitar aprovação",["Orçamento"]),
        action("autorizar-os","Aprovar orçamento",["Aguardando aprovação"],[text("autorizacao","Responsável ou referência da aprovação",true)]),
        action("recusar-os","Registrar recusa",["Aguardando aprovação"],[reason]),
        action("revisar-os","Reabrir orçamento",["Reprovada","Aguardando aprovação","Aprovada"],[reason]),
        action("iniciar-os","Iniciar execução",["Aprovada"]),
        action("aguardar-os","Aguardar peças",["Em andamento"],[reason]),
        action("retomar-os","Retomar execução",["Aguardando peças"]),
        action("finalizar-os","Concluir execução",["Em andamento"],[note("executado","Serviços executados",true),
            note("laudo","Laudo ou comprovante da execução"),number("kmSaida","Km de saída"),pick("combustivelSaida","Combustível de saída",fuel,false)]),
        action("entregar-os","Registrar entrega",["Terminada"],[time("entrega","Entrega efetiva",true),text("recebidoPor","Recebido por",true)]),
        action("cancelar-os","Cancelar ordem",["Orçamento","Aguardando aprovação","Aprovada","Reprovada",...pending,"Terminada"],[reason])];
    for(const key of ["ordens-oficina","ordens-transporte"]){
        const shop=key==="ordens-oficina";
        const fields=[
            text("nome","Referência da OS",true),text("comanda","Nº da comanda · automático se vazio"),time("entrada","Data e hora de entrada",true),
            ref("depositante","Cliente ou tomador","depositantes"),text("consumidor","Consumidor final",false,"checkbox"),
            text("contato","Contato do solicitante"),text("aguardando","Cliente aguardando no local",false,"checkbox"),
            ...(shop?[ref("veiculo","Veículo da frota","frota"),text("placa","Placa avulsa"),text("marca","Marca e modelo"),
                number("kmEntrada","Km de entrada"),pick("combustivelEntrada","Combustível de entrada",fuel,false),
                number("proxima","Próxima revisão (km)"),date("revisaoData","Data da próxima revisão"),
                pick("box","Box ou elevador",["Box 1","Box 2","Elevador 1","Elevador 2"],false)]:
                [ref("viagem","Viagem vinculada","viagens"),text("origem","Origem",true),text("destino","Destino",true),
                 text("carga","Carga"),text("documento","Documento de transporte"),number("volumes","Volumes")]),
            pick("tipo","Tipo de serviço",indication),pick("prioridade","Prioridade",["Baixa","Normal","Alta","Urgente"]),
            pick("operacao","Operação",shop?["Serviço","Orçamento de peças"]:["Serviço","Transporte de carga"]),
            ref("tecnico","Responsável","colaboradores-frota"),ref("consultor","Consultor","colaboradores-frota"),
            time("previsao","Previsão de entrega"),pick("pagamento","Condição de pagamento",["Fatura mensal","À vista","Sem cobrança"]),
            text("forma","Forma de pagamento"),note("lembrete","Lembrete sobre o pagamento"),note("defeito",shop?"Defeito apresentado":"Solicitação"),
            note("clienteObs","Observações do cliente"),note("internas","Observações internas"),note("pecas","Peças utilizadas"),
            note("ferramentas","Ferramentas especiais"),number("garantiaServico","Garantia do serviço (dias)"),
            number("garantiaPecas","Garantia das peças (dias)"),money("terceiros","Custo de terceiros"),money("acrescimo","Acréscimo"),
            money("desconto","Desconto geral"),number("taxaComissao","Comissão prevista (%)",false,0,100,0.01),
            text("arquivo","Foto ou documento",false,"file"),text("fotoSaida","Foto de saída",false,"file"),
            ...calculated(money("servicos","Serviços"),money("produtos","Produtos e materiais"),money("custo","Custo total"),
                money("comissao","Comissão prevista"),money("margem","Resultado previsto"),money("valor","Total a cobrar"),
                text("autorizacao","Aprovação"),note("executado","Serviços executados"),note("laudo","Laudo ou comprovante"),
                number("kmSaida","Km de saída"),text("combustivelSaida","Combustível de saída"),time("entrega","Entrega efetiva"),
                text("recebidoPor","Recebido por"),note("motivo","Justificativa da última decisão"))];
        pages[key]={name:shop?"Ordens de oficina":"Ordens de transporte",create:true,initial:"Orçamento",mutable:["Orçamento"],
            columns:["nome","comanda","depositante","prioridade","previsao","valor","status"],fields,grids,actions:controls};
    }
    pages["painel-ordens"]={name:"Painel de ordens",fields:[]};
    pages["faturas-transporte"].fields.push(...calculated(money("ordens","Ordens de serviço")));
    menu.splice(3,0,["Oficina e serviços",["painel-ordens","ordens-oficina","ordens-transporte","servicos-oficina","locais-frota","motivos-frota"]]);
}
