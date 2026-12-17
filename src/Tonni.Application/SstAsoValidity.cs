using System.Globalization;
using Tonni.Modules;

namespace Tonni.Application;

internal static class SstAsoValidity
{
    public static void Validate(IReadOnlyDictionary<string, string> fields)
    {
        if (!fields.ContainsKey(StageDocumentCatalog.AsoValidityField)) return;
        if (!TryDate(fields.GetValueOrDefault("emissao"), out var issuedOn) || Recorded(fields, issuedOn) is null)
            throw new InvalidData("O vencimento do ASO deve ser igual ou posterior à data de emissão.");
    }

    public static DateOnly? Recorded(IReadOnlyDictionary<string, string>? fields, DateOnly issuedOn) =>
        TryDate(fields?.GetValueOrDefault(StageDocumentCatalog.AsoValidityField), out var validUntil) && validUntil >= issuedOn
            ? validUntil : null;

    private static bool TryDate(string? input, out DateOnly value) =>
        DateOnly.TryParseExact(input, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
}
