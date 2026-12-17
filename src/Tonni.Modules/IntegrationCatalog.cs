namespace Tonni.Modules;

public sealed record IntegrationConnector(string Key, string Name, string Purpose, string? Path = null);

public static class IntegrationCatalog
{
    public const string Identity = "identidade";
    public const string Files = "arquivos";
    public const string Esocial = "esocial";
    public const string Maps = "mapas";
    public const string Solar = "pvgis";
    public const string Demo = "Demonstração";
    public const string Testing = "Homologação";
    public const string Production = "Produção";
    public const string JobKind = "integracao.verificar";
    public const string Queued = "Na fila";
    public const string Retry = "Retentativa agendada";
    public const string Simulated = "Demonstração concluída";
    public const string Connected = "Conexão verificada";
    public const string Prerequisites = "Pré-requisitos verificados";
    public const string Missing = "Aguardando configuração";
    public const string PendingAdapter = "Conector pendente";
    public const string Restricted = "Ambiente indisponível";
    public const string Failed = "Falha na verificação";
    public const string Replaced = "Configuração substituída";
    public const string Revoked = "Acesso revogado";

    public static IReadOnlyList<string> Environments { get; } = [Demo, Testing, Production];
    private static IReadOnlyList<IntegrationConnector> Shared { get; } =
    [
        new(Identity, "Identidade e convites", "Verifica a proteção da fila de identidade e os parâmetros do serviço de e-mail."),
        new(Files, "Relatórios e arquivos", "Verifica a geração de PDF e o armazenamento privado de um arquivo sintético.")
    ];

    public static IReadOnlyList<IntegrationConnector> For(Product product)
    {
        IntegrationConnector[] segment = product.Slug switch
        {
            "extintores" => [new("fiscal", "Documentos fiscais", "Preparação de NF-e e NFS-e com simulação local.", "/fiscal")],
            "sst" => [new(Esocial, "eSocial", "Consulta a conferência do certificado e do esquema de envio por empregador.", "/config-esocial")],
            "climatizacao" => [new("sensores", "Sensores de temperatura", "Entrada de medições com credencial por sensor e histórico no painel.", "/sensores"),
                new("fiscal", "Nota fiscal de serviço", "Preparação fiscal de ordens e mensalidades da filial.", "/fiscal")],
            "seguranca" => [new("central", "Central de monitoramento", "Recepção de eventos. A entrada de teste está disponível no segmento.", "/integracao-central")],
            "dedetizacao" => [new("whatsapp", "Comunicação por WhatsApp", "Canal previsto para comunicação de atendimento.")],
            "agua-e-gas" => [new(Maps, "Mapas e roteamento", "Confere geocodificação e sequência das paradas.", "/ferramentas"),
                new("fiscal", "Documentos fiscais", "Emissão fiscal prevista para pedidos e vendas.")],
            "energia-solar" => [new(Solar, "Fonte de irradiância · PVGIS", "Consulta uma estimativa para um ponto de referência.", "/ferramentas")],
            _ => []
        };
        return [.. Shared, .. segment];
    }

    public static bool CanRetry(string result) => result is Missing or Failed or Restricted;
}
