namespace Tonni.Modules;

public sealed class WaterPrice : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProductId { get; set; }
    public string District { get; set; } = "";
    public string DistrictKey { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public decimal Exchange { get; set; }
    public decimal WithoutExchange { get; set; }
    public decimal SingleSale { get; set; }
    public decimal DeliveryFee { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public static class WaterOrderFields
{
    public const string Exchange = "Com troca";
    public const string WithoutExchange = "Sem troca";
    public const string SingleSale = "Venda avulsa";
    public static string[] Modes => [Exchange, WithoutExchange, SingleSale];
    public static string[] Channels => ["Balcão", "Telefone", "Link de pedido"];
    public static string[] Payments => ["Pix", "Dinheiro", "Cartão", "A prazo"];

    public static Field[] Order =>
    [
        new("quantidade", "Quantidade pedida", "integer"),
        new("taxa", "Taxa de entrega", "money"),
        new("endereco_pedido", "Endereço selecionado", Required: false),
        new("modalidade", "Modalidade", "select", Required: false, Options: Modes),
        new("canal", "Canal", "select", Required: false, Options: Channels),
        new("pagamento_previsto", "Pagamento previsto", "select", Required: false, Options: Payments),
        new("bairro_pedido", "Bairro da entrega", Required: false, Calculated: true),
        new("destino_pedido", "Endereço de entrega", Required: false, Calculated: true),
        new("preco_unitario", "Preço unitário aplicado", "money", Required: false, Calculated: true),
        new("subtotal_pedido", "Subtotal previsto", "money", Required: false, Calculated: true),
        new("total_pedido", "Total previsto", "money", Required: false, Calculated: true),
        new("vigencia_preco", "Início da vigência aplicada", "date", Required: false, Calculated: true),
        new("revisao_preco", "Revisão do preço aplicado", "integer", Required: false, Calculated: true)
    ];
}
