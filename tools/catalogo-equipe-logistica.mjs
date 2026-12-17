// Equipe da transportadora. A ficha operacional não cria acesso ao sistema.
export function configureLogisticsTeam({pages,menu}) {
    const text=(id,label,required=false,type="text")=>({id,label,type,required});
    const pick=(id,label,values,required=true)=>({...text(id,label,required,"select"),values});
    const ref=(id,label,source,required=true,states)=>({...text(id,label,required,"reference"),source,states});
    const date=(id,label,required=true)=>text(id,label,required,"date");
    const num=(id,label,min=0.01,max=999999999,step=0.01,required=true)=>({...text(id,label,required,"number"),min,max,step});
    const money=(id,label,must=true)=>num(id,label+" (R$)",0.01,999999999,0.01,must);
    const calc=(...fields)=>fields.map(f=>({...f,required:false,calculated:true}));
    const act=(id,name,states,fields=[])=>({id,name,states,fields});
    const page=(name,fields,columns,initial,actions=[])=>({name,create:true,fields,columns,initial,actions,
        mutable:actions.length?[initial]:undefined});
    const label=text("nome","Identificação",true);
    const active=pick("status","Situação",["Ativo","Inativo"]);
    const notes=text("obs","Observações",false,"textarea");
    const reason=text("motivo","Justificativa",true,"textarea");
    const log=calc(text("motivo","Justificativa"),date("estornadoEm","Estorno"));
    const roles=["Motorista","Técnico","Vendedor","Consultor","Parceiro","Operador","Administrativo"];
    const person=ref("colaborador","Colaborador","colaboradores-frota");
    const refCode=text("referencia","Referência",true);
    const payment=[date("pagamento","Data da baixa"),text("comprovante","Referência da baixa",true)];
    const amount=money("valor","Valor");
    const transfer=calc(...payment);
    const summary=calc(text("acertoNome","Acerto"),text("situacaoAcerto","Situação do acerto"));
    pages["colaboradores-frota"]=page("Colaboradores",[
        text("nome","Nome completo",true),text("codigo","Matrícula",true),pick("papel","Papel",roles),text("cargo","Cargo"),
        text("documento","CPF ou CNPJ"),text("telefone","Telefone"),text("email","E-mail",false,"email"),date("nascimento","Nascimento",false),
        date("admissao","Ingresso"),date("validade","Vencimento de documento",false),ref("condutor","Motorista vinculado","motoristas",false),
        pick("status","Situação",["Ativo","Férias","Afastado","Inativo"]),notes
    ],["nome","codigo","papel","admissao","status"],"Ativo");
    pages["avaliacoes-equipe"]=page("Avaliações da equipe",[label,person,date("data","Avaliação"),
        num("nota","Probabilidade de recomendação (0 a 10)",0,10,1),ref("entrega","Entrega avaliada","entregas",false,["Entregue"]),notes],
        ["nome","colaborador","data","nota","entrega"],"Registrada");
    pages["tipos-comissao"]=page("Tipos de comissão",[text("nome","Tipo de comissão",true),text("descricao","Descrição"),active],
        ["nome","descricao","status"],"Ativo");
    pages["regras-comissao"]=page("Regras de comissão",[label,ref("tipoComissao","Tipo","tipos-comissao",true,["Ativo"]),
        pick("origem","Origem",["Emissão","Recebimento","Avulsa"]),pick("papel","Restringir ao papel",roles,false),
        date("inicio","Início"),date("fim","Fim da vigência",false),
        num("percentual","Percentual (%)",0.01,100,0.01,false),money("fixo","Valor fixo",false),active,notes],
        ["nome","tipoComissao","origem","percentual","fixo","status"],"Ativo");
    pages["comissoes-frota"]=page("Comissões",[label,person,ref("regra","Regra aplicável","regras-comissao",true,["Ativo"]),
        ref("fatura","Fatura emitida","faturas-transporte",false,["Em aberto","Parcial","Quitada"]),
        text("referencia","Referência do recebimento ou do lançamento avulso"),date("dataAvulsa","Data do lançamento avulso",false),
        money("baseAvulsa","Base do lançamento avulso",false),notes,
        ...calc(text("origem","Origem"),text("pessoa","Colaborador na apuração"),text("papel","Papel na apuração"),
            text("tipoNome","Tipo aplicado"),date("data","Referência"),money("base","Base de cálculo"),
            text("calculo","Regra aplicada"),money("valor","Comissão"),date("aprovacao","Aprovação")),
        ...summary,...transfer,...log],
        ["nome","pessoa","tipoNome","data","valor","status"],"Pendente",[
            act("aprovar-comissao","Aprovar comissão",["Pendente"]),
            act("cancelar-comissao","Cancelar comissão",["Pendente","Aprovada"],[reason])
        ]);
    pages["vales-frota"]=page("Vales e adiantamentos",[label,person,date("data","Data do vale"),refCode,amount,notes,...summary,...log],
        ["nome","colaborador","data","referencia","valor","status"],"Rascunho",[
            act("liberar-vale","Confirmar adiantamento",["Rascunho"]),
            act("estornar-vale","Estornar adiantamento",["Liberado"],[reason])
        ]);
    pages["acertos-equipe"]=page("Acertos e fechamento",[label,person,date("inicio","Do dia"),date("fim","Até o dia"),notes,
        ...calc(money("bruto","Comissões aprovadas"),money("vales","Adiantamentos"),money("valor","Saldo do acerto"),
            text("sentido","Movimento"),date("fechamento","Fechamento")),...transfer,...log],
        ["nome","colaborador","inicio","fim","valor","status"],"Rascunho",[
            act("fechar-acerto","Fechar período",["Rascunho"]),
            act("pagar-acerto","Registrar baixa do saldo",["Fechado"],payment),
            act("reabrir-acerto","Desfazer fechamento",["Fechado"],[reason]),
            act("estornar-acerto","Estornar baixa e liberar itens",["Pago"],[reason])
        ]);
    pages["pagamentos-parceiros"]=page("Pagamentos a parceiros",[label,ref("transportadora","Transportadora","transportadoras"),
        ref("viagem","Viagem","viagens",false),refCode,date("vencimento","Vencimento"),amount,notes,...transfer,...log],
        ["nome","transportadora","vencimento","referencia","valor","status"],"Pendente",[
            act("pagar-parceiro","Registrar pagamento",["Pendente"],payment),
            act("cancelar-parceiro","Cancelar previsão",["Pendente"],[reason]),
            act("estornar-parceiro","Estornar pagamento",["Pago"],[reason])
        ]);
    pages["painel-equipe"]={name:"Equipe e qualidade",fields:[]};
    pages["painel-comissoes"]={name:"Painel de comissões",fields:[]};
    pages["extrato-equipe"]={name:"Extrato de pagamentos",fields:[]};
    menu.splice(3,0,["Equipe e pagamentos",["painel-equipe","colaboradores-frota","avaliacoes-equipe","painel-comissoes",
        "tipos-comissao","regras-comissao","comissoes-frota","vales-frota","acertos-equipe","pagamentos-parceiros","extrato-equipe"]]);
}
