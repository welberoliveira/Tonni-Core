using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestClientReportFilter(DateOnly? From, DateOnly? To, bool All, string? Name, string? Type, string? City, string? State);
public sealed record PestClientLocation(string City, string State)
{
    public string Label => State.Length == 0 ? City : $"{City}/{State}";
}
public sealed record PestClientReportRow(Guid Id, DateOnly? RegisteredOn, string Name, string Type, string Contact,
    IReadOnlyList<PestClientLocation> Locations, bool Active);
public sealed record PestClientReport(string Company, string Branch, PestClientReportFilter Filter, IReadOnlyList<PestReportMetric> Metrics,
    IReadOnlyList<PestReportGroup> Cities, IReadOnlyList<PestReportGroup> Types, IReadOnlyList<PestClientReportRow> Rows,
    int Count, int Page, bool HasNext);

public sealed partial class PestReports
{
    public const string ClientPath = "/relatorios/clientes";
    public const string ClientTitle = "Relatório de clientes";
    public const string Individual = "Pessoa física";
    public const string Business = "Pessoa jurídica";
    public const string Undocumented = "Sem documento";
    public static IReadOnlyList<string> ClientTypes { get; } = [Individual, Business, Undocumented];
    private const string NoCity = "Sem cidade cadastrada";
    private static readonly StringComparer LocationComparer = StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), Comparison);

    public static bool CanReadClients(AllowedUnit unit) => unit.Can(Permission.Reports) && unit.Can(Permission.Clients);
    public bool MayReadClients => product.Slug == "dedetizacao" && CanReadClients(access.Unit);

    public async Task<PestClientReport> ReadClientsAsync(PestClientReportFilter input, int? page, bool export, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Clients);
        var filter = NormalizeClientFilter(input);
        var source = from unit in Local(db.ClientUnits)
            join client in db.Clients.AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId } equals new { client.CompanyId, client.Id }
            select new { unit.Id, unit.PestRegisteredAt, unit.Active, client.Name, client.TaxId, unit.Contact, unit.Email };
        if (!filter.All)
        {
            var start = ClimateAgenda.At(filter.From!.Value, TimeOnly.MinValue);
            var limit = ClimateAgenda.At(filter.To!.Value.AddDays(1), TimeOnly.MinValue);
            source = source.Where(row => row.PestRegisteredAt >= start && row.PestRegisteredAt < limit);
        }
        var candidates = await ReadRowsAsync(source.OrderByDescending(row => row.PestRegisteredAt).ThenBy(row => row.Name).ThenBy(row => row.Id), ct);
        var matches = candidates.Where(row => Matches(row.Name, filter.Name) && Same(ClientType(row.TaxId), filter.Type)).ToArray();
        var ids = matches.Select(row => row.Id).ToArray();
        var addresses = ids.Length == 0 ? [] : await Local(db.ClientAddresses)
            .Where(row => ids.Contains(row.ClientUnitId) && row.Active && row.City != "")
            .Select(row => new { row.ClientUnitId, row.City, row.State }).Distinct().ToArrayAsync(ct);
        var locations = addresses.ToLookup(row => row.ClientUnitId, row => new PestClientLocation(row.City, row.State));
        var rows = matches.Select(row => new PestClientReportRow(row.Id,
                row.PestRegisteredAt is { } registered ? ClimateAgenda.LocalDay(registered) : null,
                row.Name, ClientType(row.TaxId), string.Join(" · ", new[] { row.Contact, row.Email }.Where(value => value.Length > 0)),
                locations[row.Id].Where(location => Same(location.City, filter.City) && Same(location.State, filter.State))
                    .DistinctBy(location => location.Label, LocationComparer).OrderBy(location => location.Label, LocationComparer).ToArray(),
                row.Active))
            .Where(row => (string.IsNullOrEmpty(filter.City) && filter.State is null) || row.Locations.Count > 0).ToArray();
        var cities = rows.SelectMany(row => row.Locations.Select(location => location.Label)).GroupBy(label => label, LocationComparer)
            .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, LocationComparer)
            .Select(group => new PestReportGroup("Clientes por cidade", group.Key, group.Count())).ToList();
        var cityCount = cities.Count;
        var withoutCity = rows.Count(row => row.Locations.Count == 0);
        if (withoutCity > 0) cities.Add(new("Clientes por cidade", NoCity, withoutCity));
        var byType = rows.ToLookup(row => row.Type);
        var types = ClientTypes.Select(type => new PestReportGroup("Resumo por tipo", type, byType[type].Count())).ToArray();
        var metrics = new List<PestReportMetric>
        {
            new(filter.All ? "Clientes no recorte" : "Novos clientes no período", rows.Length), new(Individual, byType[Individual].Count()),
            new(Business, byType[Business].Count()), new("Total de cidades", cityCount)
        };
        var withoutDate = rows.Count(row => !row.RegisteredOn.HasValue);
        if (withoutDate > 0) metrics.Add(new("Sem data de vínculo", withoutDate));

        var index = Math.Clamp(page ?? 1, 1, 10000);
        audit.Log(Guid.Empty, export ? "dedet.clientes_relatorio_exportar" : "dedet.clientes_relatorio_consultar");
        await db.SaveChangesAsync(ct);
        return new(access.Unit.Company, access.Unit.Branch, filter, metrics, cities, types,
            export ? rows : rows.Skip((index - 1) * PageSize).Take(PageSize).ToArray(),
            rows.Length, index, !export && rows.Length > index * PageSize);
    }

    private static PestClientReportFilter NormalizeClientFilter(PestClientReportFilter input)
    {
        var to = input.To ?? PestMonitoring.Today;
        var from = input.From ?? new DateOnly(to.Year, to.Month, 1);
        if (!input.All && (from.Year < 2000 || to.Year > 2100 || to < from || to.DayNumber - from.DayNumber > 365))
            throw new InvalidData("Escolha um período válido de até 366 dias entre 2000 e 2100.");
        var type = CompanyService.Text(input.Type, "Tipo de cliente", 30, false);
        if (type.Length > 0 && !ClientTypes.Contains(type)) throw new InvalidData("Selecione um tipo de cliente válido.");
        return new(input.All ? null : from, input.All ? null : to, input.All,
            CompanyService.Text(input.Name, "Nome", 150, false), type,
            CompanyService.Text(input.City, "Cidade", 100, false), StateFilter(input.State));
    }

    private static string ClientType(string? taxId) => taxId?.Length switch
    {
        11 => Individual, 14 => Business, _ => Undocumented
    };
}
