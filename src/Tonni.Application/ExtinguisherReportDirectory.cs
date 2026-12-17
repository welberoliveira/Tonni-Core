using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed record ExtinguisherClientLocation(IReadOnlyList<string> Phones, string? Address, string? City);

internal static class ExtinguisherReportDirectory
{
    internal static async Task<IReadOnlyDictionary<Guid, ExtinguisherClientLocation>> ReadAsync(
        TonniDb db, AllowedUnit branch, Guid[] clients, CancellationToken ct)
    {
        if (!branch.Can(Permission.Clients) || clients.Length == 0)
            return new Dictionary<Guid, ExtinguisherClientLocation>();

        var contacts = await db.ClientContacts.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId
                && clients.Contains(row.ClientUnitId) && row.Active && row.Phone != "")
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new { row.ClientUnitId, row.Phone }).ToListAsync(ct);
        var phones = contacts.GroupBy(row => row.ClientUnitId)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Phone).Distinct().ToArray());
        var addresses = await db.ClientAddresses.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId
                && clients.Contains(row.ClientUnitId) && row.Active && row.City != "")
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new { row.ClientUnitId, row.Street, row.Number, row.District, row.City })
            .ToListAsync(ct);
        var locations = addresses.GroupBy(row => row.ClientUnitId).ToDictionary(group => group.Key, group => group.First());

        return clients.ToDictionary(id => id, id =>
        {
            var address = locations.GetValueOrDefault(id);
            return new ExtinguisherClientLocation(phones.GetValueOrDefault(id) ?? [],
                address == null ? null : string.Join(", ", new[] { address.Street, address.Number, address.District }.Where(part => part.Length > 0)),
                address?.City);
        });
    }
}
