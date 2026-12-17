namespace Tonni.Modules;

public static class ExpansionProducts
{
    public static IReadOnlyList<Product> All { get; } =
    [
        Product("editais", "Busca de editais", "Licitações, atas e contratos", "#215571", "Pesquisa"),
        Product("logistica", "Logística", "Armazém, transportes e frota", "#175584", "Operação logística"),
        Product("oticas", "Óticas", "Receitas, balcão e laboratório", "#126866", "Ordem de serviço"),
        Product("advocacia", "Advocacia", "Processos, prazos e honorários", "#594972", "Processo"),
        Product("contabilidade", "Contabilidade", "Escrituração, obrigações e relatórios", "#245f57", "Lançamento"),
        Product("recarga", "Recarga de veículos elétricos", "Estações, conectores e sessões", "#11625e", "Sessão de recarga"),
        Product("videoconferencia", "Videoconferência corporativa", "Reuniões, convidados e moderação", "#33558c", "Reunião")
    ];

    public static bool Includes(string? slug) => All.Any(product => product.Slug == slug);
    public static bool Enabled(string? mode) => mode is "homologacao" or "publicado";

    private static Product Product(string slug, string name, string subtitle, string color, string record)
        => new(slug, name, subtitle, color, "#112840", "#edf4f7", "#fa8149", record,
            ["Grupo Horizonte", "Grupo Aurora"], []);
}
