using System.Text.Json;

namespace Tonni.Modules;

public sealed record ExpansionOption(string Value, string Label);

public sealed record ExpansionField(string Key, string Label, string Kind, bool Required, string? Source,
    decimal? Min, decimal? Max, decimal? Step, bool Calculated, string? Group, string? HideIf,
    string? Depends, string[]? Requirements, ExpansionOption[]? Options);

public sealed record ExpansionAction(string Key, string Label, string[]? States, ExpansionField[] Fields);

public sealed record ExpansionGrid(string Key, string Label, int? Limit, ExpansionField[] Fields);

public sealed record ExpansionResource(string Key, string Kind, string Label, bool Create, bool PublicReference,
    ExpansionField[] Fields, string[]? Columns, string[]? Mutable, string? Initial, ExpansionAction[]? Actions,
    ExpansionGrid[]? Groups)
{
    public static bool FreightResource(string key) => key is "conhecimentos" or "manifestos" or "faixas-cte"
        or "perfil-cte" or "perfil-mdfe" or "painel-cte" or "painel-mdfe";
    public static bool TeamResource(string key) => key is "colaboradores-frota" or "avaliacoes-equipe" or "tipos-comissao"
        or "regras-comissao" or "comissoes-frota" or "vales-frota" or "acertos-equipe" or "pagamentos-parceiros"
        or "painel-equipe" or "painel-comissoes" or "extrato-equipe";

    public string RequiredPermission(string slug) => Key switch
    {
        _ when slug=="logistica" && (TeamResource(Key) || FreightResource(Key)) => Permission.Finance,
        "receitas" or "exames" or "livro-receitas" or "receitas-vencidas" when slug == "oticas" => Permission.Clinical,
        "regua-pix" when slug == "oticas" => Permission.Finance,
        "aniversarios" when slug == "oticas" => Permission.Clients,
        "carteira-clientes" when slug == "advocacia" => Permission.Clients,
        "depositantes" or "clientes" => Permission.Clients,
        "caixa-frota" or "resultado-frota" or "metas-frota" or "faturas-transporte" or "regras-armazenagem"
            or "conciliacao-armazenagem" when slug == "logistica" => Permission.Finance,
        "fornecedores" or "cobrancas" or "custo-hora" or "contas-escritorio" or "config-fechamento"
            or "fechamento-escritorio" or "planilhas-escritorio" when slug == "advocacia" => Permission.Finance,
        "central-emissao" or "emitentes-notas" or "notas-escritorio" => Permission.Finance,
        "notas-diario" or "saude-fiscal" or "prontidao-fiscal" when slug == "contabilidade" => Permission.Finance,
        "central-escritorio" or "convites-contabeis" or "importar-carteira" or "mensagens-contabeis" or "preferencias-contabeis"
            or "copias-contabeis" or "catalogo-contabil" or "encontros" when slug == "contabilidade" => Permission.Finance,
        "terceiros" or "contas-bancarias" or "importacoes" or "provisoes" or "impostos" or "balanco" or "painel-contabil"
            or "encerramento" or "relatorio-impostos" or "relatorios-contabeis" when slug == "contabilidade" => Permission.Finance,
        "meios-rede" or "saques" or "movimentos-carteira" or "baixas-recarga" or "emissoes" or "cupons" when slug == "recarga" => Permission.Finance,
        "honorarios" or "faturamento" or "financeiro" or "conciliacao" or "caixa" or "sessoes-caixa" or "receber" or "pagar"
            or "contas" or "cartoes" or "antecipacoes" or "cheques" or "formas-pagamento" or "remessas" or "retornos-bancarios"
            or "cobrancas-bancarias" or "renegociacoes" or "extrato-financeiro" or "fluxo-financeiro" or "resultado" or "faturas"
            or "transacoes" or "fechamentos" or "fiscal" or "config-fiscal" or "regras-fiscais" or "carteira"
            or "lancamentos" or "razao" or "balancete" or "dre" or "diario" or "patrimonio" or "folha" or "obrigacoes" or "sped"
            or "relatorio-pagar" or "relatorio-receber" or "relatorio-vendas" or "relatorio-caixas" or "relatorio-comissoes"
            => Permission.Finance,
        "relatorio" or "relatorios" => Permission.Reports,
        _ when Key.StartsWith("relatorio-", StringComparison.Ordinal) => Permission.Reports,
        _ => Permission.Operations,
    };

    public bool AdministrationOnly => FreightResource(Key) || Key is "central-emissao" or "emitentes-notas" or "notas-escritorio" or "regua-pix" or "menu-loja" or "email-proprio" or "importacoes-nfe" or "convites-contabeis" or "importar-carteira" or "mensagens-contabeis"
        or "preferencias-contabeis" or "copias-contabeis" or "acessos-motorista" or "rastreadores-gps" or "preferencias-entrega" or "avisos-entrega"
        or "portal-depositante" or "preferencias-frota" or "cadastro-fiscal"
        or "arquivos-logistica" or "auditoria-logistica" or "parametros-rede" or "configuracoes-rede" or "dicionarios-rede" or "menu-rede"
        or "config-escritorio" or "menu-escritorio" or "variaveis-escritorio"
        or "dados-sensiveis" or "aprovacoes" or "equipe" or "usuarios" or "lojas" or "integracoes" or "modelos-permissoes"
        or "grupos-permissoes" or "assinaturas" or "config-fiscal" or "regras-fiscais" or "historico-arquivos";
}

public sealed record ExpansionGroup(string Label, string[] Keys);

public sealed record ExpansionModule(string Slug, ExpansionGroup[] Groups, ExpansionResource[] Resources)
{
    public ExpansionResource? Resource(string key) => Resources.FirstOrDefault(resource => resource.Key == key);
    public ExpansionResource? Source(string key) => Resource(key) ?? Resources.FirstOrDefault(resource => resource.Kind == key);
}

public static class ExpansionCatalog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static IReadOnlyList<ExpansionModule> All { get; } = Read();
    public static ExpansionModule? For(string slug) => All.FirstOrDefault(module => module.Slug == slug);

    private static ExpansionModule[] Read()
    {
        using var stream = typeof(ExpansionCatalog).Assembly.GetManifestResourceStream("Tonni.Modules.ExpansionCatalog.json")
            ?? throw new InvalidOperationException("Catálogo dos novos produtos indisponível.");
        return JsonSerializer.Deserialize<ExpansionModule[]>(stream, Json)
            ?? throw new InvalidOperationException("Catálogo dos novos produtos inválido.");
    }
}
