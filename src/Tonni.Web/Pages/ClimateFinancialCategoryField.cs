using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed record ClimateFinancialCategoryField(string? Selection, IReadOnlyList<ClimateFinancialCategoryRow> Choices,
    Guid? PreviousId, string? PreviousKind, string? PreviousLabel)
{
    public const string Keep = "anterior";
    public const string Clear = "sem";

    public string? PreviousValue => !string.IsNullOrWhiteSpace(PreviousLabel) &&
        (!PreviousId.HasValue || Choices.All(row => row.Id != PreviousId)) ? PreviousId?.ToString("D") ?? Keep : null;

    public static string? Selected(Guid? id, string? label) =>
        id?.ToString("D") ?? (string.IsNullOrWhiteSpace(label) ? null : Keep);

    public static Guid? Read(string? value)
    {
        if (value is null or Keep) return null;
        if (value == Clear) return Guid.Empty;
        return Guid.TryParse(value, out var id) && id != Guid.Empty ? id : throw new InvalidData("Selecione uma categoria válida.");
    }
}
