using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateClientFilter(string? Search = null, string? Status = null, int? Page = null, int? Size = null, bool OwnAccess = false);
public sealed record ClimateClientProfile(string? PersonType = null, string? Phone = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Notes = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ClimateClientAlarmOrderInput? AlarmOrder = null);
public sealed record ClimateClientCompletion(IReadOnlyList<string> Missing)
{
    public int Total => 7;
    public int Filled => Total - Missing.Count;
}

public sealed record ClimateClientEntry(ClientRow Client, string Type, string City, string Phone);
public sealed record ClimateClientDirectoryPage(ClimateClientFilter Filter, IReadOnlyList<ClimateClientEntry> Rows, int Total,
    int Active, int Inactive, int Filtered, int WithPortalAccess, int AllClients)
{
    public int Pages => Math.Max(1, (int)Math.Ceiling((decimal)Filtered / Filter.Size!.Value));
}
public sealed record ClimateClientStatusTarget(Guid Id, int Version);
public sealed record ClimateClientStatusInput(bool? Active, ClimateClientStatusTarget[]? Selected);

public sealed partial class CompanyService
{
    public static IReadOnlyList<int> ClimateClientPageSizes { get; } = [10, 25, 30, 50, 100];

    public async Task<ClimateClientDirectoryPage> ClimateClientsAsync(ClimateClientFilter input, CancellationToken ct)
    {
        RequireClimateClientDirectory();
        var search = Text(input.Search, "Busca", 150, false);
        var status = input.Status ?? "ativos";
        var size = input.Size ?? 25;
        if (status is not ("todos" or "ativos" or "inativos") || !ClimateClientPageSizes.Contains(size))
            throw new InvalidData("Confira a situação e a quantidade de clientes por página.");

        var matching = ClientRows();
        if (search.Length > 0)
        {
            var document = search.All(ch => char.IsAsciiDigit(ch) || ch is '.' or '-' or '/' or ' ')
                ? new string(search.Where(char.IsAsciiDigit).ToArray()) : search;
            if (document.Length == 0) document = search;
            matching = matching.Where(row => row.Name.Contains(search) || (row.Document != null && row.Document.Contains(document)));
        }

        var accessRows = db.ClimateCustomerAccesses.AsNoTracking().Where(row => row.CompanyId == access.CompanyId &&
            row.BranchId == access.BranchId && row.ActivatedAt != null && row.RevokedAt == null);
        var withAccess = matching.Where(client => accessRows.Any(row => row.ClientUnitId == client.LocalId));
        int? allClients = null;
        if (input.OwnAccess)
        {
            allClients = await matching.CountAsync(ct);
            matching = withAccess;
        }
        var counts = await matching.GroupBy(row => row.Active).Select(group => new { Active = group.Key, Count = group.Count() }).ToArrayAsync(ct);
        var active = counts.SingleOrDefault(row => row.Active)?.Count ?? 0;
        var inactive = counts.SingleOrDefault(row => !row.Active)?.Count ?? 0;
        var total = active + inactive;
        var filtered = status == "todos" ? total : status == "ativos" ? active : inactive;
        var maxPage = Math.Max(1, (int)Math.Ceiling((decimal)filtered / size));
        var page = Math.Clamp(input.Page ?? 1, 1, maxPage);
        if (status != "todos") matching = matching.Where(row => row.Active == (status == "ativos"));
        var clients = await WithClimateProfilesAsync(await PageClientsAsync(matching, (page - 1) * size, size, ct), ct);
        var options = input with { Search = search, Status = status, Page = page, Size = size };
        var withPortalAccess = input.OwnAccess ? total : await withAccess.CountAsync(ct);
        return new(options, await ClimateClientEntriesAsync(clients, ct), total, active, inactive, filtered, withPortalAccess, allClients ?? total);
    }

    private async Task<IReadOnlyList<ClimateClientEntry>> ClimateClientEntriesAsync(IReadOnlyList<ClientRow> clients, CancellationToken ct)
    {
        if (clients.Count == 0) return [];
        var ids = clients.Select(row => row.LocalId).ToArray();
        var addresses = await db.ClientAddresses.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId &&
                row.Active && ids.Contains(row.ClientUnitId))
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.ClientUnitId, row.PostalCode, row.Street, row.Number, row.City, row.State }).ToArrayAsync(ct);
        var sites = await db.ClimatePlaces.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId &&
                row.Active && row.City != null && row.City != "" && ids.Contains(row.ClientUnitId))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new { row.ClientUnitId, row.City, row.State }).ToArrayAsync(ct);
        var cities = addresses.Where(row => !string.IsNullOrWhiteSpace(row.City))
            .Select(row => (row.ClientUnitId, Location: CityLabel(row.City, row.State)))
            .Concat(sites.Select(row => (row.ClientUnitId, Location: CityLabel(row.City!, row.State))))
            .GroupBy(row => row.ClientUnitId).ToDictionary(group => group.Key, group => string.Join(" · ", group.Select(row => row.Location).Distinct()));

        var contacts = await db.ClientContacts.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId &&
                row.Active && ids.Contains(row.ClientUnitId))
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.ClientUnitId, row.Phone, row.Email }).ToArrayAsync(ct);
        var localContacts = contacts.ToLookup(row => row.ClientUnitId);
        var bestAddresses = addresses.GroupBy(row => row.ClientUnitId).ToDictionary(group => group.Key, group =>
            group.Select(row => new ClimateAddressFields(Filled(row.PostalCode), Filled(row.Street), Filled(row.Number),
                    Filled(row.City) && Filled(row.State)))
                .MaxBy(row => row.Count));

        return clients.Select(row =>
        {
            var related = localContacts[row.LocalId];
            var phone = row.ClimateProfile?.Phone ?? related.FirstOrDefault(contact => IsClientPhone(contact.Phone))?.Phone
                ?? (IsClientPhone(row.Contact) ? row.Contact : null);
            var address = bestAddresses.GetValueOrDefault(row.LocalId);
            var missing = new (string Label, bool Filled)[]
            {
                ("CPF ou CNPJ", Filled(row.Document)),
                ("Telefone", Filled(phone)),
                ("E-mail", Filled(row.Email) || related.Any(contact => Filled(contact.Email))),
                ("CEP", address.PostalCode),
                ("Logradouro", address.Street),
                ("Número", address.Number),
                ("Cidade e UF", address.CityAndState)
            }.Where(field => !field.Filled).Select(field => field.Label).ToArray();
            return new ClimateClientEntry(row with { ClimateCompletion = new(missing) },
                SecurityClientTypes.Label(row.ClimateProfile?.PersonType, row.Document), cities.GetValueOrDefault(row.LocalId, "—"), phone ?? "—");
        }).ToArray();
    }

    private readonly record struct ClimateAddressFields(bool PostalCode, bool Street, bool Number, bool CityAndState)
    {
        public int Count => (PostalCode ? 1 : 0) + (Street ? 1 : 0) + (Number ? 1 : 0) + (CityAndState ? 1 : 0);
    }

    private static bool Filled(string? value) => !string.IsNullOrWhiteSpace(value);

    private async Task<ClientRow[]> WithClimateProfilesAsync(IReadOnlyList<ClientRow> clients, CancellationToken ct)
    {
        if (clients.Count == 0) return [];
        var ids = clients.Select(client => client.LocalId).ToArray();
        var profiles = await (from link in db.ClientUnits.AsNoTracking()
            join account in db.Clients.AsNoTracking() on new { link.CompanyId, Id = link.ClientId } equals new { account.CompanyId, account.Id }
            where link.CompanyId == access.CompanyId && link.BranchId == access.BranchId && ids.Contains(link.Id)
            select new { link.Id, account.ClimatePersonType, link.ClimatePhone, link.ClimateNotes, link.ClimateAlarmAutomaticOrder, link.ClimateAlarmOrderAssigneeId })
            .ToDictionaryAsync(link => link.Id, link => new ClimateClientProfile(link.ClimatePersonType, link.ClimatePhone, link.ClimateNotes,
                link.ClimateAlarmAutomaticOrder.HasValue
                    ? new(ClimateAlarmOrderPolicy.Mode(link.ClimateAlarmAutomaticOrder), link.ClimateAlarmOrderAssigneeId) : null), ct);
        return clients.Select(client => client with { ClimateProfile = profiles.GetValueOrDefault(client.LocalId) }).ToArray();
    }

    internal static ClimateClientProfile? NormalizeClimateProfile(ClimateClientProfile? input, string? document)
    {
        if (input is null) return null;
        var type = input.PersonType is null ? null : input.PersonType.Trim().ToLowerInvariant();
        if (type is not (null or SecurityClientTypes.Individual or SecurityClientTypes.Business))
            throw new InvalidData("Selecione Pessoa física ou Pessoa jurídica.");
        RequireMatchingSecurityDocument(type, document);
        var notes = input.Notes is null ? null : Text(input.Notes, "Observações", 2000, false);
        return new(type, NormalizeClientPhone(input.Phone, "Telefone"), notes, ClimateAlarmOrderPolicy.Normalize(input.AlarmOrder));
    }

    private static string CityLabel(string city, string? state) => string.IsNullOrWhiteSpace(state) ? city : $"{city}/{state}";
    private static bool IsClientPhone(string value) =>
        value.Count(char.IsAsciiDigit) is >= 8 and <= 15 &&
        value.All(ch => char.IsAsciiDigit(ch) || ch is '+' or '(' or ')' or ' ' or '-' or '.');

    public async Task<int> SetClimateClientStatusesAsync(ClimateClientStatusInput input, CancellationToken ct)
    {
        RequireClimateClientDirectory(manage: true);
        if (input.Active is not bool active) throw new InvalidData("Escolha arquivar ou restaurar os clientes selecionados.");
        if (input.Selected is not { Length: >= 1 and <= 100 } selected ||
            selected.Any(row => row is null || row.Id == Guid.Empty || row.Version < 1) ||
            selected.Select(row => row.Id).Distinct().Count() != selected.Length)
            throw new InvalidData("Selecione de 1 a 100 clientes da página.");

        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var versions = selected.ToDictionary(row => row.Id, row => row.Version);
        var ids = versions.Keys.ToArray();
        var rows = await db.ClientUnits.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId &&
            ids.Contains(row.Id)).ToArrayAsync(ct);
        if (rows.Length != selected.Length) throw new MissingRecord();
        if (rows.Any(row => row.Version != versions[row.Id])) throw new ConcurrentEdit("A lista mudou. Confira os clientes antes de continuar.");

        var changed = rows.Where(row => row.Active != active).ToArray();
        if (!active) await RequireClimateClientsWithoutActiveSitesAsync(changed.Select(row => row.Id).ToArray(), ct);
        foreach (var row in changed) ApplyClientStatus(row, active);
        await db.SaveChangesAsync(ct);
        return changed.Length;
    }

    private async Task RequireClimateClientsWithoutActiveSitesAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length > 0 && await db.ClimatePlaces.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId &&
                ids.Contains(row.ClientUnitId) && row.Active, ct))
            throw new InvalidData("Arquive os locais ativos antes de arquivar os clientes correspondentes.");
    }

    private void RequireClimateClientDirectory(bool manage = false)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        access.RequireClients(db.ProductSlug, manage);
    }
}
