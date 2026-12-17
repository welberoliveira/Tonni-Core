export function configureCharging(domain) {
    const f = (id, label, type = "text", extra = {}) => ({id, label, type, ...extra});
    const req = (id, label, type) => f(id,label,type,{required:true});
    const calc = (id, label, type = "text") => f(id,label,type,{calculated:true});
    const ref = (id,label,source,extra = {}) => f(id,label,"reference",{source,...extra});
    const pick = (id,label,values) => f(id,label,"select",{values,required:true});
    const transition = (id,name,states,fields = []) => ({id,name,states,fields});
    const page = (name,fields,columns,extra = {}) => ({name,fields,columns,create:true,...extra});
    const driver = ref("motorista","Motorista","motoristas",{required:true,states:["Ativo"]});
    const card = ref("cartaoRede","Cartão da rede","cartoes-recarga",{depends:"motorista",states:["Ativo"]});
    const status = pick("status","Situação",["Ativo","Inativo"]);
    const reason = req("motivo","Justificativa","textarea");
    const amount = f("valor","Valor (R$)","number",{required:true,min:0.01,step:0.01,max:99999999.99});
    const issuedOn = calc("data","Data","date");
    const readRef = (id,label,source) => ref(id,label,source,{calculated:true});
    const person = readRef("motorista","Motorista","motoristas");
    const networkCard = readRef("cartaoRede","Cartão da rede","cartoes-recarga");
    const notes = f("obs","Observações","textarea");
    const fields = domain.pages;
    fields["modelos-recarga"] = page("Modelos de carregador",[
        req("nome","Modelo"),req("codigo","Código do modelo"),f("fabricante","Fabricante"),status,notes
    ],["nome","codigo","fabricante","status"]);
    fields.estacoes.fields.push(f("codigo","Código da estação"),f("latitude","Latitude","number",{min:-90,max:90,step:0.000001}),
        f("longitude","Longitude","number",{min:-180,max:180,step:0.000001}));
    fields.conectores.fields.push(ref("modeloRede","Modelo cadastrado","modelos-recarga",{states:["Ativo"]}),
        f("equipamento","Código do carregador"),f("corrente","Corrente","select",{values:["CA","CC"]}),
        calc("estadoOcpp","Último estado OCPP"),calc("horarioEstadoOcpp","Estado informado em"));
    fields.sessoes.fields[2].label = "Referência da sessão";
    fields.sessoes.fields.push({...driver, required:false},card,calc("tarifaContratada","Tarifa contratada (R$/kWh)"),
        calc("inicio","Início"),calc("fim","Fim"),calc("duracao","Duração (min)"),calc("medidorInicialWh","Leitura inicial (Wh)"),
        calc("medidorWh","Última leitura (Wh)"),calc("consumo","Consumo (kWh)"),calc("valor","Valor (R$)"),calc("transacaoOcpp","Transação OCPP"));
    fields.sessoes.columns = ["nome","conector","duracao","consumo","valor","status"];
    fields.sessoes.actions = [];
    fields.motoristas.name = "Motoristas";
    fields.motoristas.fields.find(x => x.id === "email").label = "E-mail";
    fields.motoristas.fields.find(x => x.id === "grupo").label = "Grupo anterior ou externo";
    fields.motoristas.fields.push(ref("grupoRede","Grupo da rede","grupos-motoristas",{states:["Ativo"]}),f("apelido","Apelido"));
    fields.motoristas.columns = ["nome","email","grupoRede","telefone","status"];
    fields["grupos-motoristas"] = page("Grupos de motoristas",[req("nome","Grupo"),status,notes],["nome","status"]);
    fields["cartoes-recarga"] = page("Cartões da rede",[req("nome","Código do cartão de recarga"),driver,status,notes],
        ["nome","motorista","status"]);
    fields.carteira = page("Créditos de carteira",[req("nome","Número ou referência do crédito"),driver,card,amount,
        ...fields.carteira.fields.filter(x=>x.id === "tipo"),notes,issuedOn,calc("motivo","Motivo do estorno")],
        ["nome","motorista","tipo","valor","data","status"],{initial:"Rascunho",mutable:["Rascunho"],actions:[
            transition("creditar","Confirmar crédito",["Rascunho"]),transition("reverter-credito","Estornar crédito",["Confirmado"],[reason])
        ]});
    fields.saques = page("Solicitações de saque",[req("nome","Referência da solicitação"),driver,amount,req("destinoSaque","Identificação do favorecido"),
        issuedOn,calc("decisao","Data da decisão","date"),calc("motivo","Justificativa")],["nome","motorista","valor","data","destinoSaque","status"],
        {initial:"Rascunho",mutable:["Rascunho"],actions:[
            transition("reservar","Reservar saldo e enviar para análise",["Rascunho"]),
            transition("aprovar","Aprovar saque interno",["Em análise"],[reason]),transition("rejeitar","Rejeitar e devolver saldo",["Em análise"],[reason])
        ]});
    fields.cupons.fields.push(calc("emitidos","Emissões"));
    fields.cupons.columns.push("emitidos");
    fields.cupons.initial = "Ativo";
    fields.cupons.mutable = ["Ativo"];
    fields.cupons.actions = [transition("emitir","Conceder a um motorista",["Ativo","Em distribuição"],[driver])];
    fields.emissoes = page("Emissões de cupons",[readRef("cupom","Cupom","cupons"),person,issuedOn,calc("validade","Validade","date"),
        calc("valor","Desconto máximo (R$)"),readRef("transacao","Transação","transacoes")],["nome","motorista","valor","validade","status"],{create:false});
    fields["movimentos-carteira"] = page("Extrato da carteira",[person,networkCard,issuedOn,calc("tipo","Movimento"),calc("valor","Movimento (R$)"),
        calc("saldo","Saldo após o movimento (R$)"),calc("motivo","Justificativa")],["nome","motorista","data","valor","saldo","status"],{create:false});
    fields.transacoes = page("Transações e pagamentos",[readRef("sessao","Sessão","sessoes"),person,networkCard,
        calc("consumo","Consumo (kWh)"),calc("valor","Valor bruto (R$)"),calc("meio","Pagamento"),
        readRef("emissao","Cupom aplicado","emissoes"),calc("desconto","Desconto (R$)"),calc("liquido","Recebido (R$)"),
        calc("liquidacao","Data da baixa","date"),calc("estornadoEm","Data do estorno","date"),calc("motivo","Motivo do estorno")],
        ["nome","motorista","consumo","valor","desconto","liquido","status"],{create:false,actions:[
            transition("baixar","Registrar recebimento",["Aguardando pagamento","Estornada"],[
                pick("meio","Meio de recebimento",["Carteira","Registro externo"]),
                ref("emissao","Cupom concedido ao motorista","emissoes",{states:["Disponível"]}),f("comprovante","Referência do pagamento externo")]),
            transition("estornar","Estornar recebimento",["Paga"],[reason])
        ]});
    fields.transacoes.fields.push(calc("comprovante","Referência externa"));
    fields["baixas-recarga"] = page("Recebimentos e estornos",[
        readRef("transacao","Transação","transacoes"),person,issuedOn,calc("meio","Meio"),
        calc("desconto","Desconto (R$)"),calc("liquido","Recebimento (R$)"),
        calc("comprovante","Referência externa"),calc("motivo","Justificativa")
    ],["nome","motorista","data","meio","desconto","liquido","status"],{create:false});
    fields.faturas.initial = "Aberta";
    fields.faturas.mutable = ["Aberta"];
    fields.faturas.fields.push({...driver,required:false},calc("liquidacao","Data da baixa","date"),calc("comprovante","Referência externa"));
    fields.faturas.actions = [transition("liquidar-fatura","Registrar pagamento externo",["Aberta","Ativo"],[req("comprovante","Referência do pagamento")])];
    domain.menu = [
        ["Rede de recarga",["operacao","mapa-rede","estacoes","modelos-recarga","conectores","tarifas","sessoes"]],
        ["Relacionamento",["motoristas","grupos-motoristas","cartoes-recarga","cupons","emissoes","beneficios"]],
        ["Financeiro",["relatorio","transacoes","baixas-recarga","carteira","saques","movimentos-carteira","faturas"]]
    ];
}
