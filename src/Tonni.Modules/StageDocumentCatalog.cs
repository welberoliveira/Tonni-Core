namespace Tonni.Modules;

public sealed record DocumentSource(string Stage, params string[] Fields);
public sealed record StageDocumentDefinition(string Key, string Title, string Kind, string Stage, bool Finance,
    params DocumentSource[] Sources);

public static class StageDocumentCatalog
{
    public const string AsoValidityField = "validade_aso";
    private static readonly IReadOnlyDictionary<string, StageDocumentDefinition[]> Catalog = new Dictionary<string, StageDocumentDefinition[]>
    {
        ["extintores"] =
        [
            new("certificado-manutencao", "Certificado de manutenção", "Certificado", "certificados", false,
                new("recebimentos", "extintor", "equipamentos", "ponto", "data"), new("lotes", "lote"), new("inspecoes", "resultado", "pressao"),
                new("recargas", "servico", "agente", "massa"), new("selos", "selo"), new("certificados", "responsavel", "validade")),
            new("comprovante-entrega", "Comprovante de entrega", "Comprovante", "expedicao", false,
                new("recebimentos", "extintor", "equipamentos", "ponto"), new("selos", "selo"), new("expedicao", "recebedor", "data"))
        ],
        ["sst"] =
        [
            new("aso", "ASO para revisão e assinatura", "Atestado", "aso", false,
                new("empregadores", "trabalhador", "matricula", "funcao"), new("exames", "tipo", "data"),
                new("clinica", "profissional"), new("aso", "resultado", "registro", "emissao", AsoValidityField))
        ],
        ["climatizacao"] =
        [
            new("plano-pmoc", "Plano de manutenção (PMOC)", "Relatório", "pmoc", false,
                new("locais", "local", "ambiente"), new("equipamentos", "equipamento", "capacidade"), new("contratos", "contrato", "frequencia"),
                new("pmoc", "responsavel", "atividade", "revisao")),
            new("relatorio-manutencao", "Relatório de manutenção", "Relatório", "historico", false,
                new("locais", "local", "ambiente"), new("equipamentos", "equipamento"), new("pmoc", "responsavel", "atividade"),
                new("ordens", "servico", "temperatura", "pecas_estoque"), new("historico", "conclusao"))
        ],
        ["seguranca"] =
        [
            new("relatorio-visita", "Relatório técnico de visita", "Relatório", "relatorio-visita", false,
                new("unidades", "local", "ponto"), new("ordens", "prioridade"), new("checklists", "diagnostico", "teste", "conforme", "execucao_minutos", "deslocamento_minutos"), new("relatorio-visita", "conclusao"))
        ],
        ["dedetizacao"] =
        [
            new("contrato-servico", "Contrato de serviço para assinatura", "Contrato", "contratos", true,
                new("oportunidades", "local", "alvo"), new("orcamentos", "valor"), new("contratos", "contrato", "frequencia", "periodicidade", "servicos")),
            new("certificado-servico", "Certificado de serviço", "Certificado", "certificados", false,
                new("oportunidades", "local", "alvo"), new("ordens", "area", "metodo"),
                new("aplicacoes", "produto", "lote", "lote_fornecedor", "quantidade", "unidade", "data_aplicacao", "area_aplicacao", "tecnico_aplicacao"),
                new("certificados", "responsavel", "validade"))
        ],
        ["agua-e-gas"] =
        [
            new("comprovante-entrega", "Comprovante de entrega e troca", "Comprovante", "entregas", false,
                new("rotas", "endereco"), new("entregas", "entregue", "cascos", "recebedor")),
            new("relatorio-fechamento", "Relatório de fechamento do pedido", "Relatório", "fechamento", true,
                new("produtos", "produto", "preco"), new("pedidos", "quantidade", "taxa"), new("entregas", "entregue", "cascos"),
                new("receber", "valor", "meio", "vencimento"), new("fechamento", "saldo", "conferido"))
        ],
        ["energia-solar"] =
        [
            new("proposta-solar", "Proposta fotovoltaica", "Proposta", "propostas", true,
                new("oportunidades", "unidade", "distribuidora"), new("consumo", "consumo", "tarifa"), new("dimensionamento", "potencia", "geracao", "fonte"),
                new("propostas", "valor", "revisao", "validade")),
            new("termo-entrega", "Termo de entrega técnica", "Termo", "entrega", false,
                new("oportunidades", "unidade", "distribuidora"), new("projetos", "responsavel", "referencia"), new("instalacao", "servico"),
                new("homologacao", "protocolo", "resultado"), new("entrega", "data", "recebedor"))
        ],
        ["locacao"] =
        [
            new("contrato-locacao", "Contrato de locação para assinatura", "Contrato", "contratos", true,
                new("acervo", "equipamento", "condicao"), new("orcamentos", "valor"), new("reservas", "inicio", "fim", "quantidade"), new("contratos", "contrato", "responsavel")),
            new("comprovante-saida-locacao", "Comprovante de retirada ou entrega", "Comprovante", "saidas", false,
                new("contratos", "contrato"), new("saidas", "tipo", "data", "recebedor", "equipamentos", "quantidade", "endereco_entrega", "horario_programado", "local_operacional", "endereco_operacional")),
            new("recibo-devolucao", "Recibo de devolução", "Comprovante", "devolucoes", false,
                new("acervo", "equipamento"), new("contratos", "contrato"),
                new("saidas", "tipo", "data", "recebedor", "equipamentos", "endereco_entrega"),
                new("devolucoes", "data", "quantidade", "equipamentos_devolvidos", "tipo_devolucao", "observacao", "local_operacional", "endereco_operacional")),
            new("termo-vistoria-locacao", "Termo de vistoria do equipamento", "Relatório", "vistorias", false,
                new("contratos", "contrato"), new("devolucoes", "data", "tipo_devolucao"),
                new("vistorias", "equipamento", "estado", "destino", "dias_atraso", "dias_antecipacao", "limpeza_necessaria", "observacoes"))
        ]
    };

    public static IReadOnlyList<StageDocumentDefinition> For(Product product) => Catalog.GetValueOrDefault(product.Slug) ?? [];
}
