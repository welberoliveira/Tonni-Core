namespace Tonni.Modules;

public sealed class FiscalIssuer : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string Cnpj { get; set; } = "";
    public string MunicipalRegistration { get; set; } = "";
    public string Municipality { get; set; } = "";
    public string Address { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class NfseSubmission : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid DraftId { get; set; }
    public Guid ActorId { get; set; }
    public Guid JobId { get; set; }
    public string DpsId { get; set; } = "";
    public byte[] Dps { get; set; } = [];
    public string DraftHash { get; set; } = "";
    public string Status { get; set; } = "";
    public string Message { get; set; } = "";
    public string? AccessKey { get; set; }
    public byte[]? Invoice { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateTimeOffset? InvoiceIssuedAt { get; set; }
    public decimal? InvoiceNetTotal { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Updated { get; set; }
}
