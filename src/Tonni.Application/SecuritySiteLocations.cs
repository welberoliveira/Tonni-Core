using System.Text.RegularExpressions;
using Tonni.Modules;

namespace Tonni.Application;

public static class SecuritySiteLocations
{
    public static IReadOnlyList<string> States { get; } =
        ["AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA", "PB",
         "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO"];

    internal static SecuritySiteAddress? Normalize(SecuritySiteAddress input, bool copiedFromClient = false)
    {
        if (new[] { input.PostalCode, input.Street, input.Number, input.Complement, input.District, input.City, input.State }
            .All(string.IsNullOrWhiteSpace)) return null;
        var postalCode = input.PostalCode?.Trim() ?? "";
        if (!(copiedFromClient && postalCode.Length == 0) && !Regex.IsMatch(postalCode, @"\A[0-9]{5}-?[0-9]{3}\z"))
            throw new InvalidData("Informe um CEP com oito dígitos.");
        if (postalCode.Length == 8) postalCode = postalCode.Insert(5, "-");
        var state = Optional(input.State, "UF", 2)?.ToUpperInvariant();
        if (state is not null && !States.Contains(state, StringComparer.Ordinal))
            throw new InvalidData("Selecione uma UF válida.");
        return new(postalCode, Optional(input.Street, "Logradouro", 150), CompanyService.Text(input.Number, "Número", copiedFromClient ? 20 : 10),
            Optional(input.Complement, "Complemento", 100), Optional(input.District, "Bairro", 100), Optional(input.City, "Cidade", 100), state);
    }

    internal static string Format(SecuritySiteAddress address)
    {
        var street = address.Street is null ? address.Number : address.Street + ", " + address.Number;
        var city = string.Join("/", new[] { address.City, address.State }.OfType<string>());
        return string.Join(" · ", new[] { street, address.Complement, address.District, city, address.PostalCode }
            .Where(value => !string.IsNullOrEmpty(value)));
    }

    private static string? Optional(string? value, string field, int length) =>
        CompanyService.Text(value, field, length, false) is { Length: > 0 } text ? text : null;
}
