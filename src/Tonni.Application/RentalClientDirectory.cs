using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalClientFilter(string? Search = null, string? State = null, string? Indicator = null, int? Page = null);
public sealed record RentalClientCounts(int Total, int? Rented, int NoPhone, int ThisMonth);
public sealed record RentalClientDirectoryRow(Guid Id, string Name, string? Document, string? Email, string? Phone, string? CityState,
    DateOnly? RegisteredOn, bool Active, int Version);
public sealed record RentalClientDirectoryPage(RentalClientFilter Filter, IReadOnlyList<RentalClientDirectoryRow> Rows,
    RentalClientCounts Counts, int Total, int Page, int Pages);

public sealed partial class CompanyService
{
    public const string RentalClientsRented = "locacao-ativa";
    public const string RentalClientsNoPhone = "sem-telefone";
    public const string RentalClientsThisMonth = "mes";
    public const int RentalClientsPageSize = 25;
    private const string RentalPhonePattern = "^[+]?[- ().]*([0-9][- ().]*){8,15}$";

    public async Task<RentalClientDirectoryPage> RentalClientsAsync(RentalClientFilter input, CancellationToken ct)
    {
        if (db.ProductSlug != "locacao") throw new MissingRecord();
        access.Require(Permission.Clients);
        var search = Text(input.Search, "Busca", 150, false);
        var indicator = string.IsNullOrEmpty(input.Indicator) ? null : input.Indicator;
        var state = string.IsNullOrEmpty(input.State) ? "ativos" : input.State;
        if (state is not ("ativos" or "arquivados" or "todos")
            || indicator is not (null or RentalClientsRented or RentalClientsNoPhone or RentalClientsThisMonth))
            throw new InvalidData("Selecione uma situação e um indicador válidos da carteira.");
        var canReadRentals = access.Unit.Can(Permission.Operations);
        if (indicator == RentalClientsRented && !canReadRentals) throw new AccessDenied();
        var company = access.CompanyId;
        var branch = access.BranchId;
        var contacts = db.ClientContacts.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.Active);
        var addresses = db.ClientAddresses.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.Active);
        var document = search.All(ch => char.IsAsciiDigit(ch) || ch is '.' or '/' or '-' or ' ')
            ? string.Concat(search.Where(char.IsAsciiDigit)) : "";
        var digits = search.All(ch => char.IsAsciiDigit(ch) || ch is '.' or '-' or '+' or '(' or ')' or ' ')
            ? string.Concat(search.Where(char.IsAsciiDigit)) : "";
        var phoneSearch = digits.Length >= 4 ? digits : "";

        var results = from unit in db.ClientUnits.AsNoTracking()
                      where unit.CompanyId == company && unit.BranchId == branch
                            && (state == "todos" || unit.Active == (state == "ativos"))
                      join client in db.Clients.AsNoTracking().Where(row => row.CompanyId == company) on unit.ClientId equals client.Id
                      where search == "" || client.Name.Contains(search) || unit.Email.Contains(search)
                          || contacts.Any(contact => contact.ClientUnitId == unit.Id && contact.Email.Contains(search))
                          || (document != "" && client.TaxId != null && client.TaxId.Contains(document))
                          || (phoneSearch != "" && ((TonniDb.MatchesPattern(unit.Contact.Trim(), RentalPhonePattern)
                              && TonniDb.ReplacePattern(unit.Contact, "[^0-9]", "").Contains(phoneSearch))
                              || contacts.Any(contact => contact.ClientUnitId == unit.Id && TonniDb.MatchesPattern(contact.Phone, RentalPhonePattern)
                                  && TonniDb.ReplacePattern(contact.Phone, "[^0-9]", "").Contains(phoneSearch))))
                      let directoryPhone = contacts.Where(contact => contact.ClientUnitId == unit.Id
                              && TonniDb.MatchesPattern(contact.Phone, RentalPhonePattern))
                          .OrderBy(contact => contact.Name).ThenBy(contact => contact.Id).Select(contact => contact.Phone).FirstOrDefault()
                      let referencePhone = TonniDb.MatchesPattern(unit.Contact.Trim(), RentalPhonePattern) ? unit.Contact : null
                      select new
                      {
                          unit.Id, client.Name, client.TaxId, unit.Active, unit.Version, unit.RentalRegisteredAt,
                          Phone = directoryPhone ?? referencePhone,
                          Email = unit.Email != "" ? unit.Email : contacts.Where(contact => contact.ClientUnitId == unit.Id && contact.Email != "")
                              .OrderBy(contact => contact.Name).ThenBy(contact => contact.Id).Select(contact => contact.Email).FirstOrDefault(),
                          CityState = addresses.Where(address => address.ClientUnitId == unit.Id && address.City != "")
                              .OrderByDescending(address => address.State != "").ThenBy(address => address.Name).ThenBy(address => address.Id)
                              .Select(address => address.State == "" ? address.City : address.City + "/" + address.State).FirstOrDefault()
                      };

        var today = RentalAvailability.Today;
        var start = new DateTimeOffset(today.Year, today.Month, 1, 0, 0, 0, TimeSpan.FromHours(-3));
        var end = start.AddMonths(1);
        var thisMonth = results.Where(row => row.RentalRegisteredAt >= start && row.RentalRegisteredAt < end);
        var noPhone = results.Where(row => row.Phone == null);
        var activeClients = canReadRentals ? RentalOperationsDirectory.ActiveClientUnits(db, access)
            : db.ClientUnits.Where(_ => false).Select(row => row.Id);
        var rented = results.Where(row => activeClients.Contains(row.Id));
        var counts = new RentalClientCounts(await results.CountAsync(ct), canReadRentals ? await rented.CountAsync(ct) : null,
            await noPhone.CountAsync(ct), await thisMonth.CountAsync(ct));
        var (selected, total) = indicator switch
        {
            RentalClientsRented => (rented, counts.Rented.GetValueOrDefault()),
            RentalClientsNoPhone => (noPhone, counts.NoPhone),
            RentalClientsThisMonth => (thisMonth, counts.ThisMonth),
            _ => (results, counts.Total)
        };
        var pages = Math.Max(1, (int)Math.Ceiling((double)total / RentalClientsPageSize));
        var page = Math.Clamp(input.Page ?? 1, 1, pages);
        var rows = await selected.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Skip((page - 1) * RentalClientsPageSize).Take(RentalClientsPageSize).ToArrayAsync(ct);
        security.Log(branch, "locacao.carteira_clientes_consultar", detail: indicator ?? state);
        await db.SaveChangesAsync(ct);
        return new(new(search, state, indicator, page), rows.Select(row => new RentalClientDirectoryRow(row.Id, row.Name, row.TaxId,
            row.Email, row.Phone, row.CityState, row.RentalRegisteredAt is { } at
                ? DateOnly.FromDateTime(at.ToOffset(start.Offset).DateTime) : null, row.Active, row.Version)).ToArray(), counts, total, page, pages);
    }
}
