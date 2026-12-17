namespace Tonni.Modules;

public static class ClimateBillingMode
{
    public const string Field = "forma_cobranca";
    public const string Individual = "Cobrança individual";
    public const string Deferred = "Incluir no fechamento do mês";

    public static Field ConditionalDue(Field field) => field.Key == "vencimento"
        ? field with { Required = false, Requirement = new("Valor igual", Field, "Forma da cobrança", Individual) } : field;
}

public sealed class ClimateClosing : IBranchRecord
{
    public Guid BillId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string Submission { get; set; } = "";
}

public sealed class ClimateClosingOrder : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid BillId { get; set; }
    public Guid OrderId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Title { get; set; } = "";
    public DateTimeOffset Completed { get; set; }
    public decimal OriginalAmount { get; set; }
    public bool Active { get; set; } = true;
}
