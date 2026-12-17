using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherReadyContact(Guid Id, int Version, string Name, string Phone);
public sealed record ExtinguisherReadyNotice(Guid Order, string Number, string Title, string Client, string Message,
    IReadOnlyList<ExtinguisherReadyContact> Contacts, Guid? PreferredContactId = null);
public sealed record ExtinguisherReadyNoticeInput(Guid Contact, int Version);
public sealed record ExtinguisherReadyNoticeLink(string Url);

public sealed class ExtinguisherReadyNotices(TonniDb db, Access access, AccessService audit, ExtinguisherBoard board)
{
    public const string Suffix = "/aviso-pronto";

    public static bool CanUse(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Clients);

    public async Task<ExtinguisherReadyNotice> PreviewAsync(Guid id, CancellationToken ct)
    {
        Require();
        var order = await ReadyAsync(id, ct);
        var contacts = await Contacts(order.ClientUnit).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Version, row.Name, row.Phone }).ToArrayAsync(ct);
        var recipients = contacts.Select(row => (row, Number: ClientDirectory.WhatsAppPhone(row.Phone)))
            .Where(item => item.Number is not null)
            .Select(item => new ExtinguisherReadyContact(item.row.Id, item.row.Version, item.row.Name, "+" + item.Number)).ToArray();
        var preferred = await db.ExtinguisherOrderOpenings.AsNoTracking()
            .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.OrderId == id && row.ClientUnitId == order.ClientUnit).Select(row => row.ContactId).SingleOrDefaultAsync(ct);
        audit.Log(id, "oficina.aviso_pronto_previa");
        await db.SaveChangesAsync(ct);
        return new(id, order.Code, order.Title, order.Client, Message(order.Code), recipients,
            recipients.Any(contact => contact.Id == preferred) ? preferred : null);
    }

    public async Task<ExtinguisherReadyNoticeLink> PrepareLinkAsync(Guid id, ExtinguisherReadyNoticeInput input, CancellationToken ct)
    {
        Require();
        if (input.Contact == Guid.Empty || input.Version < 1) throw new InvalidData("Selecione um contato da lista.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared: true)) throw new MissingRecord();
        var order = await ReadyAsync(id, ct);
        var contact = await Contacts(order.ClientUnit).SingleOrDefaultAsync(row => row.Id == input.Contact, ct);
        if (contact is null || contact.Version != input.Version || ClientDirectory.WhatsAppPhone(contact.Phone) is not { } number)
            throw new ConcurrentEdit("O contato mudou. Confira a lista antes de abrir o WhatsApp.");
        var url = $"https://wa.me/{number}?text={Uri.EscapeDataString(Message(order.Code))}";
        audit.Log(id, "oficina.aviso_pronto_link");
        await db.SaveChangesAsync(ct);
        return new(url);
    }

    private void Require()
    {
        board.Require();
        access.RequireClients(db.ProductSlug);
    }

    private async Task<ReadyOrder> ReadyAsync(Guid id, CancellationToken ct)
    {
        var row = await (from order in board.ReadyOrders()
                         join local in db.ClientUnits.AsNoTracking() on new { order.CompanyId, order.BranchId, Id = order.ClientUnitId }
                             equals new { local.CompanyId, local.BranchId, local.Id }
                         join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                         where order.Id == id && local.Active
                         select new { order.SequenceNumber, order.Title, Client = client.Name, ClientUnit = local.Id }).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        return new(RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix), row.Title, row.Client, row.ClientUnit);
    }

    private IQueryable<ClientContact> Contacts(Guid client) => db.ClientContacts.AsNoTracking().Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.ClientUnitId == client && row.Active
        && row.PreferredChannel == ClientDirectory.WhatsApp);

    private string Message(string code) => $"Olá! A ordem {code} de {access.Unit.Company}, filial {access.Unit.Branch}, está pronta. Responda para combinar a retirada ou a entrega.";

    private sealed record ReadyOrder(string Code, string Title, string Client, Guid ClientUnit);
}
