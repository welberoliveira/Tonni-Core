namespace Tonni.Application;

public sealed record RentalDreLine(string Key, string Label);

public static class RentalDreLines
{
    public const string Default = "padrao";
    public const string OperatingRevenue = "receita-operacional";
    public const string Deductions = "deducoes";
    public const string DirectCost = "custo-direto";
    public const string OperatingExpense = "despesa-operacional";
    public const string FinancialIncome = "receita-financeira";
    public const string FinancialExpense = "despesa-financeira";
    public const string ProfitTax = "tributos-lucro";
    public const string Outside = "fora-resultado";
    public const string Unclassified = "a-classificar";
    internal const string Investment = "investimento-acervo";

    public static IReadOnlyList<RentalDreLine> Income { get; } =
        [new(OperatingRevenue, "Receita operacional"), new(FinancialIncome, "Receita financeira"),
         new(Outside, "Fora do resultado")];

    public static IReadOnlyList<RentalDreLine> Expenses { get; } =
        [new(Deductions, "Deduções da receita"), new(DirectCost, "Custo direto"),
         new(OperatingExpense, "Despesa operacional"), new(FinancialExpense, "Despesa financeira"),
         new(ProfitTax, "Tributos sobre o lucro"), new(Outside, "Fora do resultado"), new(Unclassified, "A classificar")];

    public static string? Normalize(string? value, bool income)
    {
        if (string.IsNullOrEmpty(value) || value == Default) return null;
        if (!(income ? Income : Expenses).Any(option => option.Key == value))
            throw new InvalidData("Selecione uma classificação do DRE compatível com o tipo do lançamento.");
        return value;
    }

    public static string Label(string? key) => key switch
    {
        null or Default => "Classificação padrão",
        Investment => "Investimento em acervo",
        _ => Income.Concat(Expenses).FirstOrDefault(item => item.Key == key)?.Label ?? "A classificar"
    };

    internal static string ForManualEntry(string kind, string? category, bool managed) => kind switch
    {
        WorkshopCash.EntryIn => OperatingRevenue,
        _ when managed => Unclassified,
        _ when category is "Manutenção do acervo" or "Frete" => DirectCost,
        _ when category == WorkshopCash.RentalExpense => OperatingExpense,
        _ => Unclassified
    };
}
