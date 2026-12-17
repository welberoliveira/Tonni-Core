using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityClientFilter(string? Search = null, string? Name = null, string? Cpf = null, string? Cnpj = null, bool Archived = false);

public sealed record SecurityClientProfile(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TradeName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Phone = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WhatsApp = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PersonType = null);

public static class SecurityClientTypes
{
    public const string Individual = "fisica";
    public const string Business = "juridica";

    public static string? Infer(string? document) => document?.Length switch { 11 => Individual, 14 => Business, _ => null };

    public static string Label(string? selected, string? document) => (selected ?? Infer(document)) switch
    {
        Individual => "Pessoa física",
        Business => "Pessoa jurídica",
        _ => "Não informado"
    };

    public static string DocumentLabel(string? selected) => selected switch
    {
        Individual => "CPF",
        Business => "CNPJ",
        _ => "CPF ou CNPJ"
    };
}

public sealed record SecurityClientCity(string City, string State)
{
    [JsonIgnore] public string Label => State.Length > 0 ? $"{City}/{State}" : City;
}

public sealed partial class CompanyService
{
    private static readonly StringComparer SecurityCityComparer =
        CultureInfo.GetCultureInfo("pt-BR").CompareInfo.GetStringComparer(CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    public async Task<IReadOnlyList<ClientRow>> SecurityClientsAsync(SecurityClientFilter filter, int offset, int count, CancellationToken ct)
    {
        if (db.ProductSlug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Clients);
        var name = Text(filter.Name, "Nome, razão social ou nome fantasia", 150, false);
        var cpf = DocumentPrefix(filter.Cpf, "CPF", 11, 14);
        var cnpj = DocumentPrefix(filter.Cnpj, "CNPJ", 14, 18);
        if (cpf is not null && cnpj is not null) throw new InvalidData("Informe apenas o CPF ou o CNPJ na mesma busca.");

        var clients = FilterClients(filter.Search, filter.Archived);
        var accounts = db.Clients.AsNoTracking().Where(account => account.CompanyId == access.CompanyId);
        if (name.Length > 0)
            clients = clients.Where(client => client.Name.Contains(name) || accounts.Any(account => account.Id == client.Id
                && account.SecurityTradeName != null && account.SecurityTradeName.Contains(name)));
        var prefix = cpf ?? cnpj;
        if (prefix is not null)
        {
            var length = cpf is null ? 14 : 11;
            clients = clients.Where(client => client.Document != null && client.Document.Length == length && client.Document.StartsWith(prefix));
        }
        var page = await PageClientsAsync(clients, offset, count, ct);
        if (page.Count == 0) return page;
        var ids = page.Select(client => client.Id).ToArray();
        var profiles = await accounts.Where(account => ids.Contains(account.Id)
                && (account.SecurityTradeName != null || account.SecurityPersonType != null))
            .Select(account => new { account.Id, account.SecurityTradeName, account.SecurityPersonType })
            .ToDictionaryAsync(account => account.Id, ct);
        return await WithSecurityCitiesAsync(page.Select(client => profiles.TryGetValue(client.Id, out var profile)
            ? client with { SecurityProfile = new(TradeName: profile.SecurityTradeName, PersonType: profile.SecurityPersonType) } : client).ToArray(), ct);
    }

    public async Task<ClientRow> SecurityClientAsync(Guid id, CancellationToken ct)
    {
        if (db.ProductSlug != "seguranca") throw new MissingRecord();
        var client = await ClientAsync(id, ct);
        var profile = await (from unit in db.ClientUnits.AsNoTracking()
            join account in db.Clients.AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId } equals new { account.CompanyId, account.Id }
            where unit.Id == id && unit.CompanyId == access.CompanyId && unit.BranchId == access.BranchId
            select new SecurityClientProfile(account.SecurityTradeName, unit.SecurityPhone, unit.SecurityWhatsapp, unit.SecurityNotes,
                account.SecurityPersonType))
            .SingleAsync(ct);
        return (await WithSecurityCitiesAsync([client with { SecurityProfile = profile }], ct)).Single();
    }

    private async Task<ClientRow[]> WithSecurityCitiesAsync(IReadOnlyList<ClientRow> clients, CancellationToken ct)
    {
        if (clients.Count == 0) return [];
        var cities = await SecurityCitiesAsync(clients.Select(client => client.LocalId).ToArray(), ct);
        return clients.Select(client => client with { Cities = cities.GetValueOrDefault(client.LocalId) ?? [] }).ToArray();
    }

    private async Task<Dictionary<Guid, SecurityClientCity[]>> SecurityCitiesAsync(Guid[] ids, CancellationToken ct)
    {
        var addresses = await db.ClientAddresses.AsNoTracking()
            .Where(address => address.CompanyId == access.CompanyId && address.BranchId == access.BranchId &&
                address.Active && address.City != "" && ids.Contains(address.ClientUnitId))
            .Select(address => new { address.ClientUnitId, address.City, address.State }).ToListAsync(ct);
        return addresses.GroupBy(address => address.ClientUnitId).ToDictionary(group => group.Key, group => group
            .Select(address => new SecurityClientCity(address.City.Trim(), address.State.Trim().ToUpperInvariant()))
            .Where(city => city.City.Length > 0).OrderBy(city => city.City, SecurityCityComparer).ThenBy(city => city.State, StringComparer.Ordinal)
            .ThenBy(city => city.City, StringComparer.Ordinal).DistinctBy(city => city.Label, SecurityCityComparer).ToArray());
    }

    private static SecurityClientProfile? NormalizeSecurityProfile(SecurityClientProfile? input)
    {
        if (input is null) return null;
        var whatsapp = NormalizeClientPhone(input.WhatsApp, "WhatsApp");
        if (whatsapp is { Length: > 0 })
            whatsapp = ClientDirectory.WhatsAppPhone(whatsapp) ?? throw new InvalidData("Informe um número de WhatsApp com DDD ou código internacional.");
        return new(
            input.TradeName is null ? null : Text(input.TradeName, "Nome fantasia", 150, false),
            NormalizeClientPhone(input.Phone, "Telefone"),
            whatsapp,
            input.Notes is null ? null : Text(input.Notes, "Observações", 2000, false),
            NormalizeSecurityPersonType(input.PersonType));
    }

    private static string? NormalizeSecurityPersonType(string? value)
    {
        if (value is null) return null;
        var type = Text(value, "Tipo de cliente", 12, false).ToLowerInvariant();
        if (type is not ("" or SecurityClientTypes.Individual or SecurityClientTypes.Business))
            throw new InvalidData("Selecione Pessoa física, Pessoa jurídica ou Pelo documento.");
        return type;
    }

    private static void RequireMatchingSecurityDocument(string? type, string? document)
    {
        var inferred = SecurityClientTypes.Infer(document);
        if (type is not null && inferred is not null && type != inferred)
            throw new InvalidData($"Informe um {SecurityClientTypes.DocumentLabel(type)} para o tipo de cliente selecionado.");
    }

    internal static string? NormalizeClientPhone(string? input, string label)
    {
        if (input is null) return null;
        var value = Text(input, label, 30, false);
        if (value.Length == 0) return value;
        if (value.Count(char.IsAsciiDigit) is < 8 or > 15 ||
            value.Skip(value.StartsWith('+') ? 1 : 0).Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '(' or ')' or '-' or '.')))
            throw new InvalidData($"{label}: informe um número válido com 8 a 15 dígitos.");
        return value;
    }

    private static string? NullIfEmpty(string? value) => value is { Length: > 0 } ? value : null;

    private static string? DocumentPrefix(string? input, string label, int digits, int maximumLength)
    {
        var term = Text(input, label, maximumLength, false);
        if (term.Length == 0) return null;
        var prefix = string.Concat(term.Where(char.IsAsciiDigit));
        if (prefix.Length == 0 || prefix.Length > digits ||
            term.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('.' or '-' or '/' or ' ')))
            throw new InvalidData($"{label}: informe de 1 a {digits} dígitos, com ou sem máscara.");
        return prefix;
    }
}
