using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record ClimateAssetPage(IReadOnlyList<ClimateRow> Rows, int Active, int Inactive, int Index, int Pages);

public sealed record ClimatePlaceProfile
{
    public string? PostalCode { get; init; }
    public string? Street { get; init; }
    public string? Number { get; init; }
    public string? Complement { get; init; }
    public string? District { get; init; }
    public string? Phone { get; init; }
    public string? PreventiveMode { get; init; }
    public string? Observation { get; init; }

    [JsonIgnore]
    public bool HasAddress => !string.IsNullOrWhiteSpace(PostalCode) || !string.IsNullOrWhiteSpace(Street) ||
        !string.IsNullOrWhiteSpace(Number) || !string.IsNullOrWhiteSpace(Complement) || !string.IsNullOrWhiteSpace(District);

    public string AddressText(string? city, string? state)
    {
        var parts = new[] { Street, Number, Complement, District, city, state, PostalCode };
        var address = string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
        return address.Length <= 300 ? address : address[..299].TrimEnd() + "…";
    }

    internal static ClimatePlaceProfile Normalize(ClimatePlaceProfile input)
    {
        return new()
        {
            PostalCode = ClimateAssets.EmptyToNull(ClientDirectory.NormalizePostalCode(input.PostalCode)),
            Street = ClimateAssets.EmptyToNull(CompanyService.Text(input.Street, "Logradouro", 150, false)),
            Number = ClimateAssets.EmptyToNull(CompanyService.Text(input.Number, "Número", 20, false)),
            Complement = ClimateAssets.EmptyToNull(CompanyService.Text(input.Complement, "Complemento", 100, false)),
            District = ClimateAssets.EmptyToNull(CompanyService.Text(input.District, "Bairro", 100, false)),
            Phone = ClimateAssets.EmptyToNull(CompanyService.NormalizeClientPhone(input.Phone, "Telefone")),
            PreventiveMode = ClimatePreventiveModes.Validate(input.PreventiveMode, allowCompanyDefault: true),
            Observation = ClimateAssets.EmptyToNull(CompanyService.Text(input.Observation, "Observação", 1000, false))
        };
    }
}

public static class ClimatePreventiveModes
{
    public const string Grouped = "visita-local";
    public const string PerEquipment = "ordem-equipamento";

    public static string Label(string? mode) => mode switch
    {
        Grouped => "Uma visita por local",
        PerEquipment => "Uma OS por equipamento",
        _ => "Seguir o padrão da empresa"
    };

    internal static string? Validate(string? mode, bool allowCompanyDefault)
    {
        if (mode is Grouped or PerEquipment) return mode;
        if (allowCompanyDefault && string.IsNullOrWhiteSpace(mode)) return null;
        throw new InvalidData("Selecione como emitir as preventivas.");
    }
}

public sealed partial class ClimateAssets
{
    public const int CityLimit = 120;

    internal static string? EmptyToNull(string? value) => value is { Length: > 0 } ? value : null;

    private async Task RequirePlaceCanArchiveAsync(Guid id, CancellationToken ct)
    {
        if (await Local(db.ClimateRooms).AnyAsync(row => row.PlaceId == id && row.Active, ct))
            throw new InvalidData("Arquive os ambientes ativos deste local primeiro.");
        if (await Local(db.ClimateServiceVisits).AnyAsync(row => row.PlaceId == id && row.Cancelled == null && row.Closed == null, ct))
            throw new InvalidData("Conclua ou cancele as visitas conjuntas abertas deste local.");
    }

    public Task<ClimateAssetPage> LocationPageAsync(string? search, Guid? client, string status, int? pageSize,
        int page, CancellationToken ct, bool clampPage = true)
    {
        Require("locais");
        var rows = Rows("locais");
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (client.HasValue) rows = rows.Where(row => row.Form.ParentId == client);
        if (term.Length > 0)
            rows = rows.Where(row => row.Name.Contains(term) || row.Context.Contains(term) || row.Form.Address!.Contains(term)
                || row.Form.City != null && row.Form.City.Contains(term) || row.Form.State == term.ToUpperInvariant());
        return DirectoryPageAsync(rows, status, pageSize, page, ct, clampPage);
    }

    private static async Task<ClimateAssetPage> DirectoryPageAsync(IQueryable<ClimateRow> rows, string status, int? pageSize,
        int page, CancellationToken ct, bool clampPage)
    {
        var size = pageSize ?? 25;
        if (!ReferencePageSizes.Contains(size) || status is not ("Todos" or "Ativos" or "Inativos" or "Arquivados"))
            throw new InvalidData("Confira a situação e a quantidade de registros por página.");
        var counts = await rows.GroupBy(row => row.Active).Select(group => new { Active = group.Key, Count = group.Count() }).ToListAsync(ct);
        var active = counts.SingleOrDefault(count => count.Active)?.Count ?? 0;
        var inactive = counts.SingleOrDefault(count => !count.Active)?.Count ?? 0;
        var total = status switch { "Todos" => active + inactive, "Ativos" => active, _ => inactive };
        var pages = Math.Clamp((total + size - 1) / size, 1, 10000);
        var index = Math.Clamp(page, 1, clampPage ? pages : 10000);
        if (status != "Todos")
        {
            var onlyActive = status == "Ativos";
            rows = rows.Where(row => row.Active == onlyActive);
        }
        var results = await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((index - 1) * size).Take(size).ToListAsync(ct);
        return new(results, active, inactive, index, pages);
    }

    public async Task<IReadOnlyList<ClimateChoice>> LocationClientsAsync(CancellationToken ct, bool activeOnly = false)
    {
        Require("locais");
        return await (from link in Local(db.ClientUnits).AsNoTracking()
                      join client in db.Clients.AsNoTracking() on link.ClientId equals client.Id
                      where !activeOnly || link.Active
                      orderby client.Name, link.Id
                      select new ClimateChoice(link.Id, client.Name, null, null)).ToListAsync(ct);
    }
}
