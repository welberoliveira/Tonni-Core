using System.Text.Json;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityCompanyAddress(string? PostalCode = null, string? Street = null, string? Number = null,
    string? District = null, string? City = null, string? State = null);
public sealed record SecurityCompanyProfile(string? TradeName = null, string? Email = null, string? Mobile = null,
    SecurityCompanyAddress? Address = null);
public sealed record SecurityCompanyView(Guid Id, string Name, string? TaxId, int Version, SecurityCompanyProfile? SecurityProfile);

public sealed partial class CompanyService
{
    public async Task<SecurityCompanyView> SecurityCompanyAsync(CancellationToken ct)
    {
        if (db.ProductSlug != "seguranca") throw new MissingRecord();
        var company = await ProfileAsync(ct);
        return new(company.Id, company.Name, company.TaxId, company.Version, ReadSecurityCompanyProfile(company));
    }

    public static SecurityCompanyProfile? ReadSecurityCompanyProfile(Company company) =>
        company.SecurityCompanyProfileJson is { } json ? JsonSerializer.Deserialize<SecurityCompanyProfile>(json) : null;

    private static string NormalizeSecurityCompanyProfile(SecurityCompanyProfile input)
    {
        var email = Email(Text(input.Email, "E-mail comercial", 150));
        var phone = NormalizeClientPhone(input.Mobile, "Celular ou WhatsApp");
        var digits = ClientDirectory.WhatsAppPhone(phone) ?? throw new InvalidData("Informe um celular ou WhatsApp com DDD ou código internacional.");
        var address = NormalizeSecurityCompanyAddress(input.Address);
        return JsonSerializer.Serialize(new SecurityCompanyProfile(NullIfEmpty(Text(input.TradeName, "Nome fantasia", 150, false)),
            email, "+" + digits, address));
    }

    private static SecurityCompanyAddress? NormalizeSecurityCompanyAddress(SecurityCompanyAddress? input)
    {
        if (input is null) return null;
        var state = NullIfEmpty(Text(input.State, "UF", 2, false).ToUpperInvariant());
        if (state is not null && !SecuritySiteLocations.States.Contains(state))
            throw new InvalidData("Selecione uma UF válida.");
        var address = new SecurityCompanyAddress(NullIfEmpty(ClientDirectory.NormalizePostalCode(input.PostalCode)),
            NullIfEmpty(Text(input.Street, "Logradouro", 150, false)), NullIfEmpty(Text(input.Number, "Número", 10, false)),
            NullIfEmpty(Text(input.District, "Bairro", 100, false)), NullIfEmpty(Text(input.City, "Cidade", 100, false)), state);
        return address == new SecurityCompanyAddress() ? null : address;
    }
}
