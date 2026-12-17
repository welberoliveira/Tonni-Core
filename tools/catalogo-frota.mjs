export function configureFleet({pages,menu}) {
    const field = (id,label,type="text",required=false) => ({id,label,type,required});
    const text = (id,label,required) => field(id,label,"text",required);
    const date = (id,label,required=true) => field(id,label,"date",required);
    const time = (id,label) => field(id,label,"time",true);
    const flag = (id,label) => field(id,label,"checkbox");
    const pick = (id,label,values,required=true) => ({...field(id,label,"select",required),values});
    const value = (id,label,required=false,min=0,step=0.01,max=999999999) =>
        ({...field(id,label,"number",required),min,step,max});
    const integer = (id,label,required=false,max=999999999) => value(id,label,required,0,1,max);
    const ref = (id,label,source,required=true) => ({...field(id,label,"reference",required),source});
    const computed = f => ({...f,required:false,calculated:true});
    const action = (id,name,state,fields=[]) => ({id,name,states:[state],fields});
    const page = (name,fields,columns,extra={}) => ({name,fields,columns,create:true,...extra});
    const draft = (id,label) => ({initial:"Rascunho",mutable:["Rascunho"],actions:[action(id,label,"Rascunho")]});
    const name = text("nome","Identificação",true);
    const vehicle = ref("veiculo","Veículo","frota");
    const driver = ref("condutor","Motorista","motoristas");
    const optionalDriver = {...driver,required:false};
    const day = date("data","Data");
    const hour = time("hora","Hora");
    const km = integer("km","Odômetro (km)",true);
    const amount = value("valor","Valor (R$)",true,0.01);
    const notes = field("obs","Observações","textarea");
    const file = field("arquivo","Anexo","file");
    const payment = text("pagamento","Forma de pagamento");
    const cancel = state => action("cancelar-agenda","Cancelar programação",state,[text("justificativa","Motivo do cancelamento",true)]);
    const cancelled = computed(text("justificativa","Motivo do cancelamento"));
    const address = [text("cep","CEP"),text("logradouro","Logradouro"),text("numero","Número"),
        text("complemento","Complemento"),text("bairro","Bairro"),text("cidade","Cidade"),text("uf","UF")];
    const vehiclePage = pages.frota;
    vehiclePage.name = "Veículos da frota";
    vehiclePage.fields.find(f=>f.id==="status").values=["Disponível","Em manutenção","Inativo"];
    vehiclePage.fields.find(f=>f.id==="km").min=0;
    vehiclePage.fields.push(text("tipo","Tipo do veículo"),text("anterior","Placa anterior"),text("marca","Marca"),
        text("modelo","Modelo"),text("cor","Cor"),integer("fabricacao","Ano de fabricação",false,9999),
        integer("ano","Ano do modelo",false,9999),integer("inicial","KM inicial"),text("chassi","Chassi"),
        text("renavam","RENAVAM"),text("motor","Nº do motor"),text("crv","CRV"),text("crlv","CRLV"),
        text("combustivel","Combustível"),value("tanque","Capacidade do tanque (L)"),value("meta","Meta de consumo (km/L)"),
        integer("portas","Portas"),integer("passageiros","Passageiros"),value("carga","Carga máxima (kg)"),
        text("potencia","Potência do motor"),value("compra","Valor de compra (R$)"),date("adquirido","Data de compra",false),
        text("fornecedor","Fornecedor"),value("ipva","IPVA anual (R$)"),value("premio","Seguro anual (R$)"),
        integer("revisao","Próxima revisão (km)"),flag("rastreador","Possui rastreador"),text("propriedade","Propriedade"),
        text("centro","Centro de custo"),file,notes,computed(text("marco","Última leitura confirmada")));
    pages.motoristas = page("Motoristas",[
        text("nome","Nome completo",true),text("cpf","CPF"),text("rg","RG"),date("nascimento","Nascimento",false),text("sexo","Sexo"),
        text("telefone","Telefone"),text("celular","Celular"),field("email","E-mail","email"),text("cnh","Número da CNH",true),
        text("categoria","Categoria da CNH",true),date("validade","Validade da CNH"),date("primeira","Primeira habilitação",false),
        integer("pontos","Pontos na CNH"),...address,pick("status","Situação",["Ativo","Inativo"]),
        text("tipo","Tipo de motorista"),date("admissao","Admissão",false),date("demissao","Demissão",false),
        {...vehicle,required:false},date("exame","Validade do exame toxicológico",false),
        value("jornada","Jornada máxima (h)"),value("descanso","Descanso diário (h)"),integer("direcao","Direção contínua (min)"),
        integer("intervalo","Intervalo mínimo (min)"),value("semanal","Descanso semanal (h)"),flag("passageiros","Transporte de passageiros"),
        flag("consentimento","Consentimento registrado"),text("finalidade","Finalidade do tratamento"),notes,field("arquivo","Foto","file")
    ],["nome","categoria","validade","status"]);
    const schedule = [vehicle,driver,date("data","Data de início"),time("hora","Hora de início"),
        date("fim","Data de término"),time("ate","Hora de término"),text("destino","Destino",true)];
    pages["reservas-frota"] = page("Reservas de veículos",[name,text("solicitante","Solicitante",true),
        ...schedule,text("motivo","Motivo",true),notes,cancelled],["nome","veiculo","condutor","data","hora","fim","ate","destino"],{
        initial:"Reservada",mutable:["Reservada"],actions:[cancel("Reservada")]
    });
    const depart = [date("saida","Data de saída"),time("horaSaida","Hora de saída"),integer("kmSaida","KM de saída",true),text("notaSaida","Observações da saída")];
    const arrive = [date("retorno","Data de retorno"),time("horaRetorno","Hora de retorno"),integer("kmRetorno","KM de retorno",true),text("notaRetorno","Observações do retorno")];
    pages.viagens = page("Viagens, saídas e retornos",[
        text("nome","Número ou identificação",true),ref("reserva","Reserva de origem","reservas-frota",false),...schedule,
        text("origem","Origem",true),text("motivo","Finalidade"),text("cliente","Cliente"),value("estimativa","Distância prevista (km)"),
        integer("passageiros","Passageiros"),value("carga","Carga (kg)"),text("descricao","Descrição da carga"),
        value("pedagios","Pedágios (R$)"),value("hospedagem","Hospedagem (R$)"),value("alimentacao","Alimentação (R$)"),
        value("outros","Outros custos (R$)"),value("tarifa","Receita por km (R$)"),notes,
        ...[...depart,...arrive,integer("distancia","Distância percorrida (km)"),value("custo","Custos de viagem (R$)"),value("receita","Receita do percurso (R$)")].map(computed),cancelled
    ],["nome","veiculo","condutor","data","destino","distancia"],{
        initial:"Programada",mutable:["Programada"],actions:[
            action("sair","Registrar saída","Programada",depart),cancel("Programada"),
            action("retornar","Registrar retorno","Em viagem",arrive)]
    });
    pages["tipos-checklist"] = page("Tipos de checklist",[name,pick("tipo","Momento",["Saída","Retorno","Avulso"]),
        integer("ordem","Ordem de exibição"),text("descricao","Instruções",true),flag("obrigatorio","Obrigatório para a viagem")],
        ["nome","tipo","ordem","descricao","obrigatorio"]);
    pages.checklists = page("Checklists realizados",[name,vehicle,driver,ref("viagem","Viagem","viagens",false),
        ref("modelo","Tipo de checklist","tipos-checklist"),day,hour,km,pick("resultado","Resultado",["Aprovado","Reprovado"]),
        notes,file],["nome","veiculo","condutor","data","resultado"],draft("validar-checklist","Concluir checklist"));
    pages.postos = page("Postos de combustível",[text("nome","Posto ou fornecedor",true),...address,
        flag("convenio","Convênio com a empresa"),value("percentual","Desconto (%)",false,0,0.01,100),
        value("fechamento","Dia de fechamento",false,1,1,31),notes],["nome","cidade","percentual","fechamento"]);
    pages.combustiveis = page("Combustíveis",[name,text("descricao","Descrição")],["nome","descricao"]);
    pages.abastecimentos = page("Abastecimentos",[name,vehicle,optionalDriver,day,hour,km,ref("posto","Posto","postos"),
        ref("combustivel","Tipo de combustível","combustiveis"),value("litros","Litros",true,0.001,0.001,99999),
        value("preco","Preço por litro (R$)",true,0.001,0.001,99999),value("desconto","Desconto adicional (R$)"),
        computed(value("convenio","Desconto do convênio (R$)")),computed(value("valor","Total líquido (R$)")),
        payment,text("cupom","Cupom fiscal"),flag("cheio","Tanque completado"),text("motivo","Motivo"),notes,file,
        computed(value("consumo","Consumo (km/L)")),computed(value("cicloKm","Distância entre tanques cheios (km)")),
        computed(value("cicloLitros","Litros no intervalo")),computed(text("alerta","Alerta de consumo"))
    ],["nome","veiculo","data","km","litros","valor","consumo"],draft("abastecer","Confirmar abastecimento"));
    pages.leituras = page("Leituras do odômetro",[name,vehicle,optionalDriver,day,hour,km,notes,file],
        ["nome","veiculo","data","hora","km"],draft("ler-km","Confirmar leitura"));
    pages["categorias-frota"] = page("Tipos de serviço, despesa e receita",[name,pick("tipo","Uso",["Serviço","Despesa","Receita"]),notes],["nome","tipo"]);
    pages["caixa-frota"] = page("Despesas e receitas da frota",[name,vehicle,optionalDriver,day,hour,{...km,required:false},
        ref("categoria","Categoria de despesa ou receita","categorias-frota"),amount,value("desconto","Desconto (R$)"),
        integer("parcelas","Número de parcelas"),payment,text("motivo","Motivo"),notes,file,
        computed(text("tipo","Natureza")),computed(value("liquido","Total líquido (R$)"))],
        ["nome","veiculo","data","tipo","liquido"],draft("lancar-frota","Confirmar lançamento"));
    pages.manutencoes.fields.push(ref("categoria","Tipo de serviço","categorias-frota",false),
        {...hour,required:false},{...km,required:false},integer("proxima","Próxima revisão (km)"),text("oficina","Fornecedor ou oficina"),
        text("ordem","Ordem de serviço"),text("descricao","Descrição dos serviços"),flag("garantia","Possui garantia"),file);
    const removal = [date("remocao","Data da remoção"),integer("kmFinal","KM na remoção",true),value("sulcoFinal","Sulco final (mm)",true),
        text("motivo","Motivo da remoção",true)];
    pages.pneus = page("Pneus",[name,vehicle,text("fornecedor","Fornecedor"),text("serie","Número de série",true),
        text("marca","Marca"),text("modelo","Modelo"),text("medida","Medida"),text("posicao","Posição no veículo",true),
        date("data","Instalação"),km,value("sulco","Sulco inicial (mm)",true,0.01),value("valor","Compra (R$)"),
        notes,...removal.map(computed),computed(integer("rodagem","Rodagem (km)"))],["nome","veiculo","posicao","data","rodagem"],{
        initial:"Rascunho",mutable:["Rascunho"],actions:[action("instalar","Instalar pneu","Rascunho"),action("remover","Remover pneu","Instalado",removal)]
    });
    const due = date("vencimento","Vencimento");
    const paid = [date("liquidacao","Data do pagamento"),text("conta","Conta ou comprovante",true)];
    const pay = {initial:"Em aberto",mutable:["Em aberto"],actions:[action("pagar-frota","Registrar pagamento","Em aberto",paid)]};
    pages.multas = page("Multas e recursos",[name,vehicle,optionalDriver,text("ait","Auto de infração"),day,{...hour,required:false},
        text("local","Local da infração"),text("codigo","Código CTB"),text("gravidade","Gravidade"),integer("pontos","Pontos"),
        text("descricao","Descrição"),amount,value("comDesconto","Valor com desconto (R$)"),payment,due,
        text("responsavel","Responsabilidade"),value("percentual","Parte do motorista (%)",false,0,0.01,100),
        text("protocolo","Protocolo de recurso"),date("recurso","Data do recurso",false),text("resultado","Resultado do recurso"),
        date("notificacao","Notificação",false),date("prazo","Prazo para indicação",false),date("indicacao","Indicação do condutor",false),
        ...paid.map(computed),computed(value("liquido","Valor a pagar (R$)")),computed(value("parte","Parte do motorista (R$)")),notes,file],
        ["nome","veiculo","condutor","data","vencimento","liquido"],pay);
    pages["documentos-frota"] = page("Documentos dos veículos",[name,vehicle,text("tipo","Tipo de documento",true),
        text("numero","Número do documento"),value("ano","Ano de referência",true,1900,1,9999),text("exercicio","Exercício IPVA"),
        date("data","Emissão",false),due,amount,value("multa","Multa (R$)"),value("juros","Juros (R$)"),
        value("desconto","Desconto (R$)"),computed(value("liquido","Total a pagar (R$)")),...paid.map(computed),notes,file],
        ["nome","veiculo","tipo","vencimento","liquido"],pay);
    pages.seguros = page("Seguros e apólices",[name,vehicle,text("seguradora","Seguradora",true),text("apolice","Número da apólice",true),
        date("data","Início da vigência"),date("vencimento","Fim da vigência"),{...amount,label:"Prêmio (R$)"},
        value("franquia","Franquia (R$)"),value("materiais","Danos materiais (R$)"),value("corporais","Danos corporais (R$)"),
        flag("passageiros","Passageiros"),flag("reservaAuto","Carro reserva"),flag("vidros","Vidros"),flag("assistencia","Assistência 24h"),
        text("corretor","Corretor"),text("telefone","Telefone do corretor"),text("sinistro","Telefone de sinistro"),
        text("suporte","Telefone da assistência"),notes,file],["nome","veiculo","apolice","data","vencimento"]);
    pages.sinistros = page("Acidentes e sinistros",[name,vehicle,optionalDriver,ref("seguro","Apólice","seguros",false),day,hour,
        text("tipo","Tipo"),text("local","Local do sinistro"),field("descricao","Descrição detalhada","textarea"),text("danos","Danos ao veículo"),
        flag("terceiros","Envolveu terceiros"),text("bo","Número do BO"),text("protocolo","Protocolo na seguradora"),
        value("prejuizo","Prejuízo (R$)"),value("franquia","Franquia paga (R$)"),value("indenizacao","Indenização recebida (R$)"),
        notes,file],["nome","veiculo","data","tipo","protocolo"],{
        initial:"Em análise",mutable:["Em análise"],actions:[action("encerrar-sinistro","Encerrar sinistro","Em análise")]
    });
    pages["lembretes-frota"] = page("Lembretes da frota",[name,vehicle,due,integer("km","Avisar a partir de (km)"),notes],
        ["nome","veiculo","vencimento","km"],{initial:"Pendente",mutable:["Pendente"],actions:[action("cumprir","Marcar como realizado","Pendente")]});
    pages["historico-frota"] = {name:"Histórico por veículo",fields:[]};
    pages["vencimentos-frota"] = {name:"Vencimentos e revisões",fields:[]};
    pages["consumo-frota"] = {name:"Consumo e alertas",fields:[]};
    pages["resultado-frota"] = {name:"Resultado da frota",fields:[]};
    menu.find(([,keys])=>keys.includes("frota"))[1].push("motoristas","reservas-frota","viagens","tipos-checklist","checklists");
    const other = menu.find(([,keys])=>keys.includes("manutencoes"))[1];
    other.splice(other.indexOf("manutencoes"),1);
    menu.splice(2,0,["Uso e manutenção",["historico-frota","leituras","combustiveis","postos","abastecimentos","consumo-frota",
        "categorias-frota","manutencoes","pneus","caixa-frota","resultado-frota"]],
        ["Controle da frota",["vencimentos-frota","lembretes-frota","documentos-frota","multas","seguros","sinistros"]]);
}
