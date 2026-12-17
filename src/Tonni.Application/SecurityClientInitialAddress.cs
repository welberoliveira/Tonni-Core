using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityClientAddressInput(string? PostalCode = null, string? Street = null, string? Number = null,
    string? Complement = null, string? District = null, string? City = null, string? State = null)
{
    internal bool HasValues => new[] { PostalCode, Street, Number, Complement, District, City, State }.Any(value => !string.IsNullOrWhiteSpace(value));
}

public sealed partial class CompanyService
{
    internal static ClientAddress? PrepareSecurityClientAddress(SecurityClientAddressInput? input)
    {
        if (input is not { HasValues: true }) return null;
        var address = new ClientAddress { Name = "Endereço de referência" };
        ClientDirectory.WriteAddress(address, new(Guid.Empty, address.Name, input.PostalCode, input.Street, input.Number,
            input.District, input.City, input.State, Complement: input.Complement), security: true);
        return address;
    }

    private async Task<bool> CanAddSecurityClientAddressAsync(ClientUnit client, ClientAddress address, CancellationToken ct)
    {
        var matches = await db.ClientAddresses.AsNoTracking().Where(entry => entry.CompanyId == client.CompanyId
            && entry.BranchId == client.BranchId && entry.ClientUnitId == client.Id
            && entry.PostalCode == address.PostalCode && entry.Street == address.Street && entry.Number == address.Number
            && (entry.Complement ?? "") == (address.Complement ?? "") && entry.District == address.District
            && entry.City == address.City && entry.State == address.State)
            .Select(entry => entry.Active).Distinct().ToListAsync(ct);
        if (matches.Contains(true)) return false;
        if (matches.Count > 0) throw new InvalidData("Esse endereço está arquivado. Restaure-o em Endereços da filial.");
        return true;
    }

    private void AttachSecurityClientAddress(ClientUnit client, ClientAddress address)
    {
        address.CompanyId = client.CompanyId;
        address.BranchId = client.BranchId;
        address.ClientUnitId = client.Id;
        db.ClientAddresses.Add(address);
        security.Log(address.Id, "cliente.endereco_criar");
    }
}
