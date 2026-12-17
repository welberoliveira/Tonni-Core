using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecuritySubscriptionCommercialTerms(string? Name, int IncludedTechnicians, int MaximumExtraTechnicians,
    decimal MonthlyPrice, decimal MonthlyExtraPrice, decimal AnnualPrice, decimal AnnualExtraPrice);

public sealed record SecuritySubscriptionConfiguration(DateOnly? TrialStartsOn, DateOnly? TrialEndsOn,
    SecuritySubscriptionCommercialTerms? Offer, int Version);

public sealed record SecuritySubscriptionInput(string? Period, int ExtraTechnicians, int TermsVersion, Guid OperationId);
public sealed record SecuritySubscriptionQuote(string Name, string Period, int IncludedTechnicians, int ExtraTechnicians,
    decimal Amount, int TermsVersion);
public sealed record SecuritySubscriptionTrial(DateOnly StartsOn, DateOnly EndsOn, string Status, int? DaysRemaining);
public sealed record SecuritySubscriptionItem(Guid Id, string Code, string Status, SecuritySubscriptionQuote Quote,
    DateTimeOffset RequestedAt, DateOnly? StartsOn, DateOnly? EndsOn, DateTimeOffset? ReviewedAt,
    string ReviewReason, DateTimeOffset? CancelledAt, int Version);
public sealed record SecuritySubscriptionPage(SecuritySubscriptionTrial? Trial, SecuritySubscriptionItem? Active,
    SecuritySubscriptionItem? Scheduled, SecuritySubscriptionItem? Pending, SecuritySubscriptionCommercialTerms? Offer,
    int TermsVersion, IReadOnlyList<SecuritySubscriptionItem> Rows, int Page, bool More);
public sealed record SecuritySubscriptionDecision(string? Action, int Version, DateOnly? StartsOn, string? Reason);

public static class SecuritySubscriptionRules
{
    public const string Monthly = "mensal";
    public const string Annual = "anual";
    public const string Pending = "pendente";
    public const string Approved = "aprovada";
    public const string Declined = "recusada";
    public const string Cancelled = "cancelada";

    public static DateOnly Today => SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
    public static DateTime LocalTime(DateTimeOffset value) => SecurityScheduling.LocalDateTime(value);

    public static string StatusLabel(string status) => status switch
    {
        Pending => "Aguardando análise",
        Approved => "Aprovada",
        Declined => "Recusada",
        Cancelled => "Cancelada",
        _ => status
    };

    public static string PeriodLabel(string period) => period == Annual ? "Anual" : "Mensal";

    internal static IQueryable<SecuritySubscriptionRequest> ActiveOn(IQueryable<SecuritySubscriptionRequest> requests, DateOnly day) =>
        requests.Where(row => row.Status == Approved && row.StartsOn <= day && row.EndsOn >= day);

    internal static SecuritySubscriptionCommercialTerms? Offer(SecuritySubscriptionTerms? terms) =>
        terms is null || terms.MonthlyPrice == 0 ? null : new(terms.Name, terms.IncludedTechnicians, terms.MaximumExtraTechnicians,
            terms.MonthlyPrice, terms.MonthlyExtraPrice, terms.AnnualPrice, terms.AnnualExtraPrice);

    internal static SecuritySubscriptionQuote Quote(SecuritySubscriptionTerms? terms, SecuritySubscriptionInput input)
    {
        if (terms is null || Offer(terms) is not { } prices) throw new InvalidData("A Tonni ainda não disponibilizou valores para esta empresa.");
        if (terms.Version != input.TermsVersion)
            throw new ConcurrentEdit("As condições do plano mudaram. Confira os valores atualizados.");
        if (input.ExtraTechnicians < 0 || input.ExtraTechnicians > prices.MaximumExtraTechnicians)
            throw new InvalidData($"Informe de zero a {prices.MaximumExtraTechnicians} técnicos adicionais.");
        var amount = input.Period switch
        {
            Monthly => prices.MonthlyPrice + prices.MonthlyExtraPrice * input.ExtraTechnicians,
            Annual => prices.AnnualPrice + prices.AnnualExtraPrice * input.ExtraTechnicians,
            _ => throw new InvalidData("Selecione a modalidade mensal ou anual.")
        };
        return new(terms.Name, input.Period, prices.IncludedTechnicians, input.ExtraTechnicians, amount, terms.Version);
    }

    internal static SecuritySubscriptionItem Describe(SecuritySubscriptionRequest row) => new(
        row.Id, RecordCode.Format(row.Number, "PL"), row.Status,
        new(row.Name, row.Period, row.IncludedTechnicians, row.ExtraTechnicians, row.Amount, row.TermsVersion),
        row.RequestedAt, row.StartsOn, row.EndsOn, row.ReviewedAt, row.ReviewReason, row.CancelledAt, row.Version);

    internal static SecuritySubscriptionTrial? Trial(SecuritySubscriptionTerms? terms, DateOnly today, bool converted)
    {
        if (terms?.TrialStartsOn is not DateOnly start || terms.TrialEndsOn is not DateOnly end) return null;
        if (converted) return new(start, end, "Convertido em plano", null);
        if (today < start) return new(start, end, "Programado", null);
        if (today > end) return new(start, end, "Encerrado", null);
        return new(start, end, "Em teste", end.DayNumber - today.DayNumber + 1);
    }
}
