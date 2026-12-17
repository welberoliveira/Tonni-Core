using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherOrderInput(string? Description, TimeOnly? PromisedAt, Guid? AddressId = null, Guid? ContactId = null,
    decimal? EstimatedAmount = null, bool UpdateLinks = false, bool UpdateEstimate = false);

public sealed record ExtinguisherOrderSummary(string Description, TimeOnly? PromisedAt, Guid? AddressId, Guid? ContactId,
    string Address, decimal? EstimatedAmount);

public sealed record ExtinguisherOrderContact(Guid Id, string Name, string Phone);
public sealed record ExtinguisherOrderAddress(Guid Id, string Name, string Address);
public sealed record ExtinguisherOrderClientOptions(string Address, IReadOnlyList<ExtinguisherOrderAddress> Addresses,
    IReadOnlyList<ExtinguisherOrderContact> Contacts);

public sealed partial class WorkService
{
    private IQueryable<ExtinguisherOrderOpening> OpeningRecords => db.ExtinguisherOrderOpenings.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public static bool CanSetExtinguisherEstimate(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Finance);

    public async Task<ExtinguisherOrderClientOptions> ExtinguisherOrderOptionsAsync(Guid client, CancellationToken ct)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.RequireClients(product.Slug);
        var address = await ExtinguisherClientAddressAsync(client, ct) ?? throw new MissingRecord();
        var addresses = await ExtinguisherAddresses(client).AsNoTracking().OrderBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
        var contacts = await ExtinguisherContacts(client).AsNoTracking().OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Name, row.Phone }).ToArrayAsync(ct);
        security.Log(client, "oficina.abertura_cliente_consultar");
        await db.SaveChangesAsync(ct);
        return new(address, addresses.Select(row => new ExtinguisherOrderAddress(row.Id, row.Name, FormatExtinguisherAddress(row))).ToArray(),
            contacts.Select(row => (Item: row, Phone: ClientDirectory.WhatsAppPhone(row.Phone))).Where(item => item.Phone is not null)
                .Select(item => new ExtinguisherOrderContact(item.Item.Id, item.Item.Name, "+" + item.Phone)).ToArray());
    }

    private async Task<ExtinguisherOrderSummary?> DescribeExtinguisherOpeningAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "extintores") return null;
        var row = await OpeningRecords.AsNoTracking().SingleOrDefaultAsync(item => item.OrderId == id, ct);
        if (row is null) return null;
        var mayReadClient = access.Unit.Can(Permission.Clients);
        return new(row.Description, row.PromisedMinute is int minute ? new TimeOnly(minute / 60, minute % 60) : null,
            mayReadClient ? row.AddressId : null, mayReadClient ? row.ContactId : null, row.Address,
            access.Unit.Can(Permission.Finance) ? row.EstimatedAmount : null);
    }

    private async Task SetExtinguisherOpeningAsync(WorkOrder order, ExtinguisherOrderInput? input, bool clientChanged, CancellationToken ct)
    {
        if (product.Slug != "extintores")
        {
            if (input is not null) throw new MissingRecord();
            return;
        }
        if (input is null && !clientChanged) return;
        var existing = await OpeningRecords.SingleOrDefaultAsync(item => item.OrderId == order.Id, ct);
        if (input is null && existing is null) return;

        var changeLinks = input?.UpdateLinks == true || input?.AddressId != null || input?.ContactId != null;
        if (changeLinks) access.RequireClients(product.Slug);
        var priorAddress = clientChanged ? null : existing?.AddressId;
        var priorContact = clientChanged ? null : existing?.ContactId;
        var addressId = changeLinks ? input!.AddressId : priorAddress;
        var contactId = changeLinks ? input!.ContactId : priorContact;
        if (contactId is Guid contact && contact != priorContact)
        {
            var phone = await ExtinguisherContacts(order.ClientUnitId).AsNoTracking().Where(row => row.Id == contact)
                .Select(row => row.Phone).SingleOrDefaultAsync(ct);
            if (phone is null || ClientDirectory.WhatsAppPhone(phone) is null)
                throw new InvalidData("Selecione um contato ativo deste cliente com WhatsApp.");
        }

        var resolveAddress = existing is null || clientChanged || addressId != priorAddress;
        var address = existing?.Address ?? "";
        if (resolveAddress)
        {
            var stop = await ActiveExtinguisherStopAsync(order, false, ct);
            if (stop is { } active)
            {
                if (existing is not null || addressId.HasValue || clientChanged)
                    throw new InvalidData("Retire a ordem da rota antes de alterar o endereço de atendimento.");
                address = active.Stop.Address;
            }
            else if (addressId is Guid selected)
            {
                var saved = await ExtinguisherAddresses(order.ClientUnitId).AsNoTracking().SingleOrDefaultAsync(row => row.Id == selected, ct)
                    ?? throw new InvalidData("Selecione um endereço ativo deste cliente na filial.");
                address = FormatExtinguisherAddress(saved);
            }
            else address = await ExtinguisherClientAddressAsync(order.ClientUnitId, ct, activeOnly: false) ?? throw new MissingRecord();
        }

        var changeEstimate = input?.UpdateEstimate == true || input?.EstimatedAmount is not null;
        var estimate = existing?.EstimatedAmount;
        if (changeEstimate)
        {
            if (!CanSetExtinguisherEstimate(access.Unit)) throw new AccessDenied();
            estimate = input!.EstimatedAmount;
            if (estimate is decimal amount && (amount < 0 || amount > 99999999999999.99m || amount != decimal.Round(amount, 2)))
                throw new InvalidData("Informe um valor previsto não negativo com até duas casas decimais.");
        }
        var description = input is null ? existing?.Description ?? "" : CompanyService.Text(input.Description, "Detalhes do serviço", 2000, false);
        var promised = input is null ? existing?.PromisedMinute
            : input.PromisedAt is TimeOnly time ? time.Hour * 60 + time.Minute : (int?)null;
        var row = existing ?? new ExtinguisherOrderOpening
        {
            CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id
        };
        row.ClientUnitId = order.ClientUnitId;
        row.Description = description;
        row.PromisedMinute = promised;
        row.AddressId = addressId;
        row.ContactId = contactId;
        row.Address = address;
        row.EstimatedAmount = estimate;
        if (existing is null) db.ExtinguisherOrderOpenings.Add(row);
        security.Log(order.Id, "oficina.abertura_registrar");
    }

    private Task<string?> ExtinguisherClientAddressAsync(Guid client, CancellationToken ct, bool activeOnly = true) =>
        db.ClientUnits.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.Id == client && (!activeOnly || row.Active))
            .Select(row => row.Address).SingleOrDefaultAsync(ct);

    private IQueryable<ClientAddress> ExtinguisherAddresses(Guid client) => db.ClientAddresses.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.ClientUnitId == client && row.Active);

    private IQueryable<ClientContact> ExtinguisherContacts(Guid client) => db.ClientContacts.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.ClientUnitId == client && row.Active
        && row.PreferredChannel == ClientDirectory.WhatsApp);

    private static string FormatExtinguisherAddress(ClientAddress row) => string.Join(", ", new[]
    {
        row.Street, row.Number, row.Complement, row.District, row.City, row.State, row.PostalCode
    }.Where(value => !string.IsNullOrWhiteSpace(value)));
}
