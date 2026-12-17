namespace Tonni.Modules;

public sealed record CatalogDefinition(string Title, string CodeLabel, string NameLabel, string DetailLabel, string Stage, string Field)
{
    public bool Stock => Stage == "produtos";

    public static CatalogDefinition For(Product product) => product.Slug switch
    {
        "extintores" => new("Extintores cadastrados", "Número de série", "Descrição", "Ponto de instalação", "recebimentos", "extintor"),
        "sst" => new("Trabalhadores", "Matrícula ou referência", "Nome do trabalhador", "Função", "empregadores", "matricula"),
        "climatizacao" => new("Equipamentos de climatização", "Código do equipamento", "Descrição", "Local de instalação", "equipamentos", "equipamento"),
        "seguranca" => new("Equipamentos monitorados", "Código do equipamento", "Descrição", "Tipo de equipamento", "equipamentos", "equipamento"),
        "dedetizacao" => new("Produtos de aplicação", "Código do produto", "Nome do produto", "Fabricante ou referência", "aplicacoes", "produto"),
        "agua-e-gas" => new("Produtos e estoque", "Código do produto", "Nome do produto", "", "produtos", "produto"),
        "energia-solar" => new("Unidades consumidoras", "Identificação da unidade", "Nome da unidade", "Distribuidora", "oportunidades", "unidade"),
        "locacao" => new("Acervo de equipamentos", "Código do equipamento", "Nome do equipamento", "Condição ou descrição", "acervo", "equipamento"),
        _ => throw new InvalidOperationException("Segmento sem cadastro operacional.")
    };
}
