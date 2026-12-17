using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityOrderClientOption(Guid LocalId, string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TradeName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Document,
    IReadOnlyList<SecurityClientCity> Cities);

public sealed record SecurityOrderClientPage(IReadOnlyList<SecurityOrderClientOption> Rows, int Page, bool HasNext);

public sealed partial class CompanyService
{
    public async Task<SecurityOrderClientPage> SearchSecurityOrderClientsAsync(string? q, int page, CancellationToken ct)
    {
        if (db.ProductSlug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Operations);
        const int pageSize = 25;
        page = Math.Clamp(page, 1, 10000);
        var term = Text(q, "Busca de cliente", 100, false);
        var mayReadDocument = access.Unit.Can(Permission.Clients);
        var digits = mayReadDocument && term.All(ch => char.IsAsciiDigit(ch) || ch is '.' or '-' or '/' or ' ')
            ? string.Concat(term.Where(char.IsAsciiDigit)) : "";
        var searchDocument = digits.Length is >= 1 and <= 14;
        var clients = from unit in db.ClientUnits.AsNoTracking()
                      join identity in db.Clients.AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId }
                          equals new { identity.CompanyId, identity.Id }
                      where unit.CompanyId == access.CompanyId && unit.BranchId == access.BranchId && unit.Active
                      select new { LocalId = unit.Id, identity.Name, TradeName = identity.SecurityTradeName,
                          Document = mayReadDocument ? identity.TaxId : null };
        if (term.Length > 0)
        {
            var pattern = "%" + term.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            clients = clients.Where(client => EF.Functions.Like(client.Name, pattern, "!")
                || client.TradeName != null && EF.Functions.Like(client.TradeName, pattern, "!")
                || searchDocument && client.Document != null && client.Document.StartsWith(digits));
        }

        var found = await clients.OrderBy(client => client.Name).ThenBy(client => client.LocalId)
            .Skip((page - 1) * pageSize).Take(pageSize + 1).ToArrayAsync(ct);
        var selected = found.Take(pageSize).ToArray();
        if (selected.Length == 0) return new([], page, false);
        var cities = await SecurityCitiesAsync(selected.Select(client => client.LocalId).ToArray(), ct);
        return new(selected.Select(client => new SecurityOrderClientOption(client.LocalId, client.Name, client.TradeName, client.Document,
            cities.GetValueOrDefault(client.LocalId) ?? [])).ToArray(), page, found.Length > pageSize && page < 10000);
    }
}
