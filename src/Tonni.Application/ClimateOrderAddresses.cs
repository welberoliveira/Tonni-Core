using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderAddressInput(string? Source = null, Guid? RegistryId = null, string? PostalCode = null,
    string? Street = null, string? Number = null, string? Complement = null, string? District = null, string? City = null, string? State = null,
    bool Refresh = false)
{
    public bool FitsDraft() => Source is not { Length: > 20 } && PostalCode is not { Length: > 12 }
        && Street is not { Length: > 160 } && Number is not { Length: > 20 } && Complement is not { Length: > 100 }
        && District is not { Length: > 100 } && City is not { Length: > 100 } && State is not { Length: > 2 };
}

public sealed record ClimateOrderAddress(string Source, Guid? RegistryId, string Text, string? PostalCode = null,
    string? Street = null, string? Number = null, string? Complement = null, string? District = null, string? City = null, string? State = null)
{
    public ClimateOrderAddressInput ToInput() => new(Source, RegistryId, PostalCode, Street, Number, Complement, District, City, State);
    [JsonIgnore]
    public string MapUrl => SearchUrl(Text);

    public static string SearchUrl(string address) =>
        "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(address);
}

public sealed record ClimateAddressChoice(Guid Id, string Name, string Text);
public sealed record ClimateOrderAddressOptions(string Primary, string? Site, IReadOnlyList<ClimateAddressChoice> Addresses);

internal static class ClimateOrderAddresses
{
    internal const string Site = "local";
    internal const string Registry = "cadastro";
    internal const string Manual = "manual";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static ClimateOrderAddress? Read(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<ClimateOrderAddress>(json, Json);

    internal static async Task<ClimateOrderAddressOptions> OptionsAsync(TonniDb db, AllowedUnit unit, Guid client, Guid? site, CancellationToken ct)
    {
        var principal = await PrimaryAsync(db, unit, client, ct);
        var addresses = await Registered(db, unit, client).OrderBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
        var place = site.HasValue ? await ForClient(db, unit, client).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == site, ct) : null;
        return new(principal, place is null ? null : Describe(place).Text,
            addresses.Select(row => new ClimateAddressChoice(row.Id, row.Name, Describe(row).Text)).ToArray());
    }

    internal static async Task<string?> PrepareAsync(TonniDb db, AllowedUnit unit, Guid client, ClimatePlace place,
        ClimateOrderAddressInput? input, string? current, CancellationToken ct)
    {
        var source = input?.Source ?? Site;
        var previous = Read(current);
        if (input is { Refresh: false } && previous?.Source == source && previous.RegistryId == input.RegistryId && source != Manual)
            return current;

        var address = source switch
        {
            Site when input?.RegistryId is null => Describe(place),
            Registry when input?.RegistryId is Guid id => Describe(await Registered(db, unit, client)
                .SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new InvalidData("Selecione um endereço ativo deste cliente.")),
            Registry => new ClimateOrderAddress(Registry, null, await PrimaryAsync(db, unit, client, ct)),
            Manual when input is { RegistryId: null } => DescribeManual(input),
            _ => throw new InvalidData("Escolha a origem do endereço de atendimento.")
        };

        if (source != Site && string.IsNullOrWhiteSpace(address.Text))
            throw new InvalidData("Preencha o endereço do atendimento ou selecione o endereço do local.");
        return string.IsNullOrWhiteSpace(address.Text) ? null : JsonSerializer.Serialize(address, Json);
    }

    internal static ClimateOrderAddress Describe(ClimatePlace row) =>
        new(Site, null, Format(row.Street, row.Number, row.Complement, row.District, row.City, row.State, row.PostalCode, row.Address),
            row.PostalCode, row.Street, row.Number, row.Complement, row.District, row.City, row.State);

    private static ClimateOrderAddress Describe(ClientAddress row) =>
        new(Registry, row.Id, Format(row.Street, row.Number, row.Complement, row.District, row.City, row.State, row.PostalCode),
            row.PostalCode, row.Street, row.Number, row.Complement, row.District, row.City, row.State);

    private static ClimateOrderAddress DescribeManual(ClimateOrderAddressInput input)
    {
        if (!input.FitsDraft()) throw new InvalidData("Confira os limites dos campos do endereço.");
        var postalCode = ClientDirectory.NormalizePostalCode(input.PostalCode);
        var street = CompanyService.Text(input.Street, "Rua ou avenida", 160);
        var number = CompanyService.Text(input.Number, "Número", 20);
        var complement = CompanyService.Text(input.Complement, "Complemento", 100, false);
        var district = CompanyService.Text(input.District, "Bairro", 100, false);
        var city = CompanyService.Text(input.City, "Cidade", 100);
        var state = input.State?.Trim().ToUpperInvariant();
        if (state is null || !ClientDirectory.States.Contains(state)) throw new InvalidData("Selecione uma UF válida.");
        return new(Manual, null, Format(street, number, complement, district, city, state, postalCode),
            postalCode, street, number, complement, district, city, state);
    }

    private static string Format(string? street, string? number, string? complement, string? district, string? city,
        string? state, string? postalCode, string fallback = "") =>
        string.IsNullOrWhiteSpace(street) ? fallback : string.Join(", ",
            new[] { street, number, complement, district, city, state, postalCode }.Where(value => !string.IsNullOrWhiteSpace(value)));

    internal static IQueryable<ClimatePlace> ForClient(TonniDb db, AllowedUnit unit, Guid client) =>
        db.ClimatePlaces.Where(row => row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId && row.ClientUnitId == client);

    private static IQueryable<ClientAddress> Registered(TonniDb db, AllowedUnit unit, Guid client) =>
        db.ClientAddresses.AsNoTracking().Where(row => row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId
            && row.ClientUnitId == client && row.Active);

    private static async Task<string> PrimaryAsync(TonniDb db, AllowedUnit unit, Guid client, CancellationToken ct) =>
        await db.ClientUnits.AsNoTracking().Where(row => row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId
            && row.Id == client && row.Active).Select(row => row.Address).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
}
