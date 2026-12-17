using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderClientOption(Guid LocalId, string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Document);
public sealed record ClimateOrderClientPage(IReadOnlyList<ClimateOrderClientOption> Rows, int Page, bool HasNext);

public sealed partial class CompanyService
{
    public async Task<ClimateOrderClientPage> SearchClimateOrderClientsAsync(string? q, int page, CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        if (!ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate))
            ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);

        const int pageSize = 25;
        page = Math.Clamp(page, 1, 10000);
        var term = Text(q, "Busca de cliente", 100, false);
        var clients = from unit in db.ClientUnits.AsNoTracking()
                      join identity in db.Clients.AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId }
                          equals new { identity.CompanyId, identity.Id }
                      where unit.CompanyId == access.CompanyId && unit.BranchId == access.BranchId && unit.Active
                      select new { unit.Id, identity.Name, Document = identity.TaxId, unit.Email, unit.ClimatePhone, unit.Contact };

        var mayConsult = access.CanAccessClients(db.ProductSlug);
        if (term.Length > 0)
        {
            var pattern = "%" + term.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            if (!mayConsult)
            {
                clients = clients.Where(row => EF.Functions.Like(row.Name, pattern, "!"));
            }
            else
            {
                var digits = term.All(ch => char.IsAsciiDigit(ch) || ch is '+' or '(' or ')' or ' ' or '-' or '.' or '/')
                    ? string.Concat(term.Where(char.IsAsciiDigit)) : "";
                var document = digits.Length is >= 3 and <= 14;
                var phone = digits.Length is >= 3 and <= 15;
                var contacts = db.ClientContacts.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
                    && row.BranchId == access.BranchId && row.Active);
                clients = clients.Where(row => EF.Functions.Like(row.Name, pattern, "!")
                    || document && row.Document != null && row.Document.StartsWith(digits)
                    || EF.Functions.Like(row.Email, pattern, "!")
                    || phone && row.ClimatePhone != null
                        && row.ClimatePhone.Replace("+", "").Replace("(", "").Replace(")", "").Replace(" ", "").Replace("-", "").Replace(".", "").Contains(digits)
                    || phone && row.Contact.Replace("+", "").Replace("(", "").Replace(")", "").Replace(" ", "").Replace("-", "").Replace(".", "").Contains(digits)
                    || contacts.Any(contact => contact.ClientUnitId == row.Id
                        && (EF.Functions.Like(contact.Email, pattern, "!")
                            || phone && contact.Phone.Replace("+", "").Replace("(", "").Replace(")", "").Replace(" ", "").Replace("-", "").Replace(".", "").Contains(digits))));
            }
        }

        var found = await clients.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((page - 1) * pageSize).Take(pageSize + 1)
            .Select(row => new ClimateOrderClientOption(row.Id, row.Name, mayConsult ? row.Document : null)).ToArrayAsync(ct);
        if (mayConsult && term.Length > 0)
        {
            security.Log(access.BranchId, "clima.ordem_cliente_buscar");
            await db.SaveChangesAsync(ct);
        }
        return new(found.Take(pageSize).ToArray(), page, found.Length > pageSize && page < 10000);
    }
}
