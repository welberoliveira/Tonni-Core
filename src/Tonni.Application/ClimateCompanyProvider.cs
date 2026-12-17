using System.Text.Json;

namespace Tonni.Application;

public sealed record ClimateCompanyProvider(string? Phone = null, string? Email = null, string? PostalCode = null,
    string? Street = null, string? Number = null, string? Complement = null, string? District = null,
    string? City = null, string? State = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static ClimateCompanyProvider? Read(string? stored) =>
        stored is null ? null : JsonSerializer.Deserialize<ClimateCompanyProvider>(stored, Json);

    internal static string? Normalize(ClimateCompanyProvider input)
    {
        var phone = AppearanceService.SingleLine(input.Phone, "Telefone comercial", 25, required: false);
        var dial = phone.StartsWith('+') ? phone[1..] : phone;
        if (phone.Length > 0 && (dial.Count(char.IsAsciiDigit) is < 10 or > 15 ||
            !dial.All(value => char.IsAsciiDigit(value) || value is '(' or ')' or '-' or ' ' or '.')))
            throw new InvalidData("Informe um telefone comercial com DDD.");
        var state = AppearanceService.SingleLine(input.State, "UF", 2, required: false).ToUpperInvariant();
        if (state.Length > 0 && !ClientDirectory.States.Contains(state)) throw new InvalidData("Selecione uma UF válida.");
        var details = new ClimateCompanyProvider(phone, CompanyService.Email(input.Email, required: false),
            ClientDirectory.NormalizePostalCode(input.PostalCode),
            AppearanceService.SingleLine(input.Street, "Logradouro da prestadora", 150, required: false),
            AppearanceService.SingleLine(input.Number, "Número", 20, required: false),
            AppearanceService.SingleLine(input.Complement, "Complemento", 100, required: false),
            AppearanceService.SingleLine(input.District, "Bairro", 100, required: false),
            AppearanceService.SingleLine(input.City, "Cidade", 100, required: false), state);
        return details == new ClimateCompanyProvider("", "", "", "", "", "", "", "", "")
            ? null : JsonSerializer.Serialize(details, Json);
    }

    internal string[] Identification(string legalName, string? document)
    {
        var lines = new List<string> { $"Razão social da prestadora: {legalName}" };
        Add("CPF/CNPJ da prestadora", document);
        var municipality = JoinWith("/", City, State);
        var postalCode = string.IsNullOrEmpty(PostalCode) ? null : $"CEP {PostalCode}";
        Add("Endereço da prestadora", JoinWith(", ", Street, Number, Complement, District, municipality, postalCode));
        Add("Telefone da prestadora", Phone);
        Add("E-mail da prestadora", Email);
        return lines.ToArray();

        void Add(string label, string? value)
        {
            if (!string.IsNullOrEmpty(value)) lines.Add($"{label}: {value}");
        }
    }

    private static string JoinWith(string separator, params string?[] values) =>
        string.Join(separator, values.Where(value => !string.IsNullOrEmpty(value)));
}
