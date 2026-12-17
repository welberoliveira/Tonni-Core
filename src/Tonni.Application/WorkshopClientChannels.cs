using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed class WorkshopClientChannels(TonniDb db, Access access)
{
    public async Task<(ExtinguisherAgendaRecipient[] Email, ExtinguisherAgendaRecipient[] Phone)> ListAsync(
        Guid unit, bool includeEmail, CancellationToken ct)
    {
        var emails = new List<ExtinguisherAgendaRecipient>();
        var principal = includeEmail ? await EmailAsync(unit, Guid.Empty, ct) : null;
        if (principal is not null) emails.Add(principal);
        var contacts = await Contacts(unit).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Version, row.Name, row.Email, row.Phone, row.PreferredChannel }).ToArrayAsync(ct);
        if (includeEmail) emails.AddRange(contacts.Where(row => ValidEmail(row.Email)).Select(row => new ExtinguisherAgendaRecipient(row.Id, row.Version, row.Name, row.Email)));
        var phones = contacts.Where(row => row.PreferredChannel == ClientDirectory.WhatsApp)
            .Select(row => (Contact: row, Phone: ClientDirectory.WhatsAppPhone(row.Phone))).Where(row => row.Phone is not null)
            .Select(row => new ExtinguisherAgendaRecipient(row.Contact.Id, row.Contact.Version, row.Contact.Name, "+" + row.Phone)).ToArray();
        return (emails.DistinctBy(row => row.Address, StringComparer.OrdinalIgnoreCase).ToArray(), phones);
    }

    public async Task<ExtinguisherAgendaRecipient?> EmailAsync(Guid unit, Guid recipient, CancellationToken ct)
    {
        var row = recipient == Guid.Empty
            ? await db.ClientUnits.AsNoTracking().Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId
                && item.Id == unit && item.Active)
                .Select(item => new ExtinguisherAgendaRecipient(Guid.Empty, item.Version, "E-mail principal", item.Email)).SingleOrDefaultAsync(ct)
            : await Contacts(unit).Where(item => item.Id == recipient)
                .Select(item => new ExtinguisherAgendaRecipient(item.Id, item.Version, item.Name, item.Email)).SingleOrDefaultAsync(ct);
        return row is not null && ValidEmail(row.Address) ? row : null;
    }

    public async Task<string> ResolveAsync(Guid unit, Guid recipient, int revision, bool email, CancellationToken ct)
    {
        if (revision < 1) throw new InvalidData("Selecione um destinatário cadastrado.");
        if (email)
        {
            var row = await EmailAsync(unit, recipient, ct);
            if (row?.Version == revision) return row.Address;
        }
        else
        {
            var row = await Contacts(unit).Where(item => item.Id == recipient && item.PreferredChannel == ClientDirectory.WhatsApp)
                .Select(item => new { item.Phone, item.Version }).SingleOrDefaultAsync(ct);
            if (row?.Version == revision && ClientDirectory.WhatsAppPhone(row.Phone) is { } phone) return phone;
        }
        throw new ConcurrentEdit("O destinatário mudou. Confira os contatos antes de prosseguir.");
    }

    public async Task RevalidatePermissionAsync(bool email, CancellationToken ct)
    {
        var member = await db.Memberships.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.AccountId == access.User.Id && row.Active).Select(row => new { row.Role, row.Permissions }).SingleOrDefaultAsync(ct);
        if (member is null || member.Role != access.Unit.Role || email && member.Role != Roles.Administrator
            || !member.Permissions.Contains(Permission.Operations) || !member.Permissions.Contains(Permission.Clients)) throw new AccessDenied();
    }

    private IQueryable<ClientContact> Contacts(Guid unit) => db.ClientContacts.AsNoTracking().Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.ClientUnitId == unit && row.Active);

    private static bool ValidEmail(string address) => address.Length is > 0 and <= 254
        && MailAddress.TryCreate(address, out var normalized) && address == normalized.Address;
}
