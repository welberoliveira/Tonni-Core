namespace Tonni.Modules;

public sealed class ClimateCompanyProfile : ICompanyRecord
{
    public Guid CompanyId { get; set; }
    public string DocumentContact { get; set; } = "";
    public string? ProviderDetails { get; set; }
    public string TechnicalResponsible { get; set; } = "";
    public string ProfessionalRegistration { get; set; } = "";
    public string? QuoteStyle { get; set; }
    public string? OrderReportPolicy { get; set; }
    public string? PreventiveMode { get; set; }
    public bool RequireAttendancePhoto { get; set; }
    public bool RequireCustomerSignature { get; set; }
    public string? DeadlineRules { get; set; }
    public bool ShowCustomerMaintenanceSpending { get; set; }
    public bool AcceptQrServiceRequests { get; set; } = true;
    public bool? UseSensorAutomaticOrders { get; set; }
    public string? AlarmOrderOptions { get; set; }
    public int Version { get; set; } = 1;
}
