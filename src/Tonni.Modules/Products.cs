namespace Tonni.Modules;

public sealed record Field(string Key, string Label, string Kind = "text", bool Required = true,
    string[]? Options = null, FieldRequirement? Requirement = null, string? Group = null, bool Calculated = false, bool ImageOnly = false)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayLabel => Group is null ? Label : $"{Group} · {Label}";
}
public sealed record FieldRequirement(string Condition, string Field, string Label, string? Value);
public sealed record Stage(string Key, string Title, Field[] Fields, bool FieldWork = false, bool Clinical = false,
    bool PhotoRequired = false, bool SignatureRequired = false, string? AlternateDestination = null, bool Financial = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool PhotoLocationEnabled = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool SignatureSignerRequired = false);
public sealed record Product(string Slug, string Name, string Title, string Color, string Dark, string Light,
    string Accent, string CaseName, string[] Companies, Stage[] Stages)
{
    public string Prefix => "/" + Slug;
    public string TablePrefix => Slug.Replace('-', '_') + "_";
    public Stage? StageOf(string key) => Stages.FirstOrDefault(stage => stage.Key == key);
}

public static class Products
{
    private static Field F(string key, string label, string kind = "text", bool required = true) => new(key, label, kind, required);
    private static Stage S(string key, string title, params Field[] fields) => new(key, title, fields);
    private static Stage FieldWork(string key, string title, params Field[] fields) => new(key, title, fields, FieldWork: true);
    public static IReadOnlyList<Product> All { get; } =
    [
        new("extintores","Extintores","Inspeção, recarga e entrega","#194979","#102f56","#e9f1fc","#fa8149","Ordem de manutenção",
            ["Escudo Engenharia de Incêndio","Vértice Proteção Contra Incêndio"],
        [
            S("recebimentos","Recebimento e coleta",F("extintor","Primeiro número de série"),F("ponto","Local de coleta ou instalação"),F("data","Data de recebimento","date"),
                new("origem","Origem da entrada","select",false,["Coleta externa","Balcão"]),F("responsavel_entrada","Responsável pelo recebimento",required:false),
                F("equipamentos","Números de série recebidos","textarea",false),F("observacoes_entrada","Observações do recebimento","textarea",false)),
            S("lotes","Lote",F("lote","Número do lote"),F("quantidade","Quantidade no lote","integer"),
                F("entrada_lote","Data de entrada no lote","date",false),F("responsavel_lote","Responsável na oficina",required:false)),
            FieldWork("inspecoes","Inspeção",F("resultado","Resultado da inspeção"),F("pressao","Pressão medida","decimal")),
            S("orcamentos","Orçamento",F("valor","Valor do serviço","money"),F("aceito","Aceite do cliente","check")),
            FieldWork("recargas","Manutenção e recarga",F("servico","Serviço executado"),F("agente","Agente extintor"),F("massa","Massa registrada em kg","decimal")),
            S("selos","Selo e rastreabilidade",F("selo","Identificação do selo")),
            S("certificados","Certificado",F("responsavel","Responsável técnico"),F("validade","Próxima inspeção","date")),
            S("expedicao","Entrega",F("recebedor","Recebedor"),F("data","Data da entrega","date")),
            S("cobranca","Cobrança",F("valor","Valor faturado","money"),F("vencimento","Vencimento","date"),F("meio","Forma de pagamento prevista","text",false))
        ]),
        new("sst","Medicina e SST","Prevenção, saúde e obrigações","#176489","#10354f","#e6f4fa","#fa9257","Atendimento ocupacional",
            ["Vitalis Saúde Ocupacional","Nexo Ocupacional"],
        [
            S("empregadores","Empregador e trabalhador",F("trabalhador","Nome do trabalhador"),F("matricula","Matrícula"),F("funcao","Função")),
            S("ghe","Grupo de exposição",F("grupo","Grupo de exposição"),F("ambiente","Ambiente de trabalho")),
            S("inventario-riscos","Inventário de riscos",F("risco","Fator de risco"),F("controle","Medida de controle","textarea"),
                new Field("risco_origem", "Avaliação do inventário", Required: false, Calculated: true)),
            FieldWork("acoes","Ação preventiva",F("acao","Ação executada"),F("prazo","Prazo registrado","date")),
            S("exames","Exame ocupacional",F("tipo","Tipo de exame"),F("data","Data do exame","date")),
            new("clinica","Atendimento clínico e prontuário",[F("registro","Registro clínico","textarea"),F("profissional","Profissional responsável")], Clinical: true),
            new("aso","ASO",[F("resultado","Conclusão de aptidão"),F("registro","Registro do profissional"),F("emissao","Data de emissão","date"),
                F(StageDocumentCatalog.AsoValidityField,"Vencimento do ASO","date",false)], Clinical: true),
            S("eventos-esocial","eSocial",F("evento","Tipo de evento","event"),F("protocolo","Protocolo externo"),F("resultado","Retorno do eSocial"))
        ]),
        new("climatizacao","Climatização","Equipamentos, PMOC e manutenção","#216db0","#153966","#e9f3ff","#ff9353","Ordem de manutenção",
            ["Brisa Engenharia Térmica","Termovale Serviços Técnicos"],
        [
            S("locais","Local e ambiente",F("local","Local atendido"),F("ambiente","Ambiente climatizado")),
            S("equipamentos","Equipamento",F("equipamento","Código do equipamento"),F("capacidade","Capacidade em BTU/h","integer")),
            S("contratos","Contrato e rotina",F("contrato","Identificação do contrato"),F("frequencia","Intervalo da rotina (dias ou horas)","integer")),
            S("pmoc","Plano de manutenção (PMOC)",F("responsavel","Responsável técnico"),F("atividade","Atividade prevista","textarea"),F("revisao","Data de revisão","date")) with { AlternateDestination = "ordens" },
            S("agenda","Agenda",F("visita","Data da visita","date"),F("janela","Janela de atendimento")),
            FieldWork("ordens","Execução da manutenção",F("servico","Serviço executado"),F("temperatura","Temperatura registrada em °C","decimal"),
                F("pecas_estoque","Peças do estoque (código: quantidade)","textarea",false)),
            S("historico","Relatório de manutenção",F("conclusao","Conclusão técnica","textarea")),
            S("recebimentos","Cobrança",F("valor","Valor faturado","money"),
                new(ClimateBillingMode.Field, "Forma da cobrança", "select", Required: false,
                    Options: [ClimateBillingMode.Individual, ClimateBillingMode.Deferred]),
                F("vencimento","Vencimento da cobrança individual","date"))
        ]),
        new("seguranca","Segurança eletrônica","Centrais, ocorrências e atendimento","#254ea6","#172e67","#edf1ff","#ff884a","Ordem de atendimento",
            ["Órbita Segurança Eletrônica","VigiaSul Monitoramento"],
        [
            S("unidades","Unidade monitorada",F("local","Unidade monitorada"),F("ponto","Ponto de atendimento")),
            S("equipamentos","Central ou equipamento",F("equipamento","Código do equipamento"),F("tipo","Tipo de equipamento")) with { AlternateDestination = "ordens" },
            S("ocorrencias","Ocorrência",F("classe","Classificação"),F("descricao","Descrição","textarea")),
            S("ordens","Ordem atribuída",F("prioridade","Prioridade"),F("janela","Prazo de atendimento","date")),
            FieldWork("checklists","Visita e lista de verificação",F("diagnostico","Diagnóstico","textarea"),F("teste","Teste executado"),F("conforme","Teste de funcionamento aprovado","flag")),
            S("relatorio-visita","Relatório e encerramento",F("conclusao","Conclusão técnica","textarea"))
        ]),
        new("dedetizacao","Dedetização","Visitas, manejo e certificados","#216b88","#123d57","#e9f5f9","#f88a40","Ordem de atendimento",
            ["Raiz Controle Ambiental","Vereda Manejo Integrado"],
        [
            S("oportunidades","Oportunidade e local",F("local","Local atendido"),F("alvo","Praga-alvo")),
            S("orcamentos","Orçamento",F("valor","Valor proposto","money"),F("aceito","Aceite do cliente","check")),
            S("contratos","Contrato e recorrência",F("contrato","Número do contrato"),F("frequencia","Intervalo em dias","integer",false),
                F("periodicidade","Periodicidade","text",false),F("servicos","Serviços incluídos","textarea",false)),
            S("visitas","Agenda e rota",F("visita","Data da visita","date"),F("parada","Sequência de parada","integer")),
            S("ordens","Ordem atribuída",F("area","Área de aplicação"),F("metodo","Método do serviço")),
            FieldWork("aplicacoes","Aplicação e evidências",F("produto","Produto usado"),F("lote","Lote"),F("quantidade","Quantidade aplicada","decimal"),F("unidade","Unidade de medida")),
            S("certificados","Certificado de serviço",F("responsavel","Responsável técnico"),F("validade","Validade","date")) with { AlternateDestination = "recebiveis" },
            S("retornos","Retorno",F("data","Data do retorno","date")),
            S("recebiveis","Cobrança",F("valor","Valor faturado","money"),F("vencimento","Vencimento","date"),F("meio","Forma de pagamento prevista","text",false))
        ]),
        new("agua-e-gas","Água e Gás","Pedidos, rotas e vasilhames","#1679ad","#133b5d","#e5f5fd","#ff8c48","Pedido de entrega",
            ["Águas do Bosque Distribuição","Ponto Serra Água e Gás"],
        [
            S("produtos","Produto, preço e estoque",F("produto","Código do produto"),F("preco","Preço unitário","money"),F("disponivel","Estoque disponível","integer"),
                new Field("tipo_vasilhame", "Tipo de vasilhame", Required: false, Calculated: true)),
            S("pedidos","Pedido",WaterOrderFields.Order),
            S("separacao","Separação",F("quantidade","Quantidade separada","integer"),F("separador","Responsável pela separação")),
            S("rotas","Rota",F("parada","Sequência da parada","integer"),F("endereco","Endereço de entrega")),
            FieldWork("entregas","Entrega e troca",F("entregue","Quantidade entregue","integer"),F("cascos","Vasilhames recebidos","integer"),F("recebedor","Recebedor")),
            S("receber","Recebimento",F("valor","Valor recebido agora","money"),F("meio","Meio de pagamento","select") with { Options = WaterOrderFields.Payments },
                F("vencimento","Vencimento do saldo","date",false)),
            S("fechamento","Fechamento",F("saldo","Observação de fechamento"),F("conferido","Entrega e recebimento conferidos","check"))
        ]),
        new("energia-solar","Energia Solar","Do dimensionamento à homologação","#205d9e","#183461","#e9f1fd","#ff9a49","Projeto fotovoltaico",
            ["Horizonte Engenharia Solar","Prisma Fotovoltaica"],
        [
            S("oportunidades","Potencial cliente e unidade consumidora",F("unidade","Unidade consumidora"),F("distribuidora","Distribuidora")),
            S("consumo","Consumo e tarifa",F("consumo","Consumo mensal em kWh","decimal"),F("tarifa","Tarifa por kWh","decimal")),
            S("dimensionamento","Dimensionamento",F("potencia","Potência em kWp","decimal"),F("geracao","Geração anual estimada em kWh","decimal"),F("fonte","Fonte e premissas")),
            S("propostas","Proposta",F("valor","Valor da proposta","money"),F("revisao","Revisão da proposta","integer"),F("validade","Validade","date")),
            S("aceite","Aceite",F("aceito","Aceite do cliente","check"),F("data","Data de aceite","date")),
            S("projetos","Projeto técnico",F("responsavel","Responsável técnico"),F("referencia","Referência do projeto")),
            FieldWork("instalacao","Instalação e evidências",F("servico","Instalação realizada","textarea")),
            S("homologacao","Homologação",F("protocolo","Protocolo da distribuidora"),F("resultado","Resultado")),
            S("entrega","Entrega técnica",F("data","Data da entrega","date"),F("recebedor","Responsável pelo aceite"))
        ]),
        new("locacao","Locação de equipamentos","Reservas, entregas e devoluções","#365f98","#1c365e","#eef3fc","#f88740","Contrato de locação",
            ["Marco Locações","Eixo Equipamentos"],
        [
            S("acervo","Acervo e disponibilidade",F("equipamento","Código individual do equipamento"),F("condicao","Condição inicial")),
            S("orcamentos","Orçamento",F("valor","Valor da locação","money"),F("aceito","Aceite do cliente","check")),
            S("reservas","Reserva",F("inicio","Início","date"),F("fim","Fim","date"),F("quantidade","Quantidade","integer")),
            S("contratos","Contrato",F("contrato","Número do contrato"),F("responsavel","Responsável pelo contrato")),
            FieldWork("saidas","Retiradas e saídas",
                new("tipo","Tipo de saída","select",false,["Retirada em loja","Entrega na obra"]),
                F("data","Data da saída","date"),F("recebedor","Responsável pelo recebimento"),
                new("equipamentos","Equipamentos entregues","textarea",false,Calculated:true),
                new("quantidade","Quantidade entregue","integer",false,Calculated:true),
                new("endereco_entrega","Endereço da entrega","text",false,Calculated:true),
                new("horario_programado","Horário programado","text",false,Calculated:true),
                new("local_operacional","Local de retirada","text",false,Calculated:true),
                new("endereco_operacional","Endereço do local de retirada","text",false,Calculated:true),
                new("foto_retirada","Foto da saída","file",false,ImageOnly:true),
                F("comprovante_entrega","Comprovante de entrega","file",false)),
            FieldWork("devolucoes","Devoluções de equipamentos",F("data","Data de devolução","date"),F("quantidade","Quantidade devolvida","integer"),
                F("equipamentos_devolvidos","Equipamentos devolvidos","textarea",false), F("observacao","Observação","textarea",false),
                new("local_operacional","Local de devolução","text",false,Calculated:true),
                new("endereco_operacional","Endereço do local de devolução","text",false,Calculated:true),
                new("tipo_devolucao","Tipo de devolução","select",false,["Parcial","Total","Antecipada"],Calculated:true)),
            FieldWork("vistorias","Vistorias, avarias e atraso",
                F("equipamento","Equipamento vistoriado","text",false), new("devolucao","Devolução de origem","text",false,Calculated:true),
                F("__devolucao_origem","Identificador da devolução","text",false),
                new("estado","Condição","select",false,["Adequada","Avariada"]),
                new("destino","Destino","select",false,["Acervo disponível","Manutenção"]),
                new("dias_atraso","Dias de atraso","integer",false,Calculated:true),
                new("dias_antecipacao","Dias de antecipação","integer",false,Calculated:true),
                new("foto_vistoria","Foto da vistoria","file",false,ImageOnly:true), F("observacoes","Observações","textarea",false),
                F("limpeza_necessaria","Limpeza adicional necessária","flag",false),
                F("condicao","Condição na devolução","text",false), F("manutencao","Códigos destinados à manutenção","text",false),
                F("liberado","Confirmar destinação dos equipamentos","check",false)),
            S("receber","Acerto financeiro",F("valor","Valor da locação (R$)","money"),F("acrescimo","Acréscimo por prorrogação","money",false),
                F("ajuste_devolucao","Ajuste de devolução (R$)","decimal",false), F("motivo_ajuste","Motivo do ajuste","textarea",false),
                F("vencimento","Vencimento da cobrança","date",false), F("confirmar_indenizacoes","Confirmar as indenizações da vistoria","flag",false),
                new("meio","Forma prevista","select",false,["Pix","Dinheiro","Cartão","Boleto","Transferência","Outro"]),
                new("indenizacao_avaria","Indenização por avaria (R$)","money",false,Calculated:true),
                new("indenizacao_limpeza","Indenização por limpeza (R$)","money",false,Calculated:true),
                new("total_acerto","Total do acerto (R$)","money",false,Calculated:true))
        ])
    ];

    public static Product? Find(string? slug) => All.Concat(ExpansionProducts.All).FirstOrDefault(item => item.Slug == slug);
}
