using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCustomerWithdrawalOptions(string Client, IReadOnlyList<ClimatePartView> Parts);
public sealed record ClimateCustomerWithdrawalInput(Guid Operation, Guid Part, string? Location, decimal Quantity,
    decimal? UnitCost, string? Note, int Version);

public sealed partial class ClimateInventory
{
    public async Task<IReadOnlyList<ClimateChoice>> WithdrawalClientsAsync(CancellationToken ct)
    {
        RequireWithdrawal();
        var inventory = Local(db.ClimateParts).AsNoTracking().Where(row => row.ClientUnitId != null && row.Active);
        return await (from unit in Local(db.ClientUnits).AsNoTracking()
                      join customer in db.Clients.AsNoTracking() on unit.ClientId equals customer.Id
                      where unit.Active && customer.CompanyId == Company && inventory.Any(part => part.ClientUnitId == unit.Id)
                      orderby customer.Name, unit.Id
                      select new ClimateChoice(unit.Id, customer.Name)).ToArrayAsync(ct);
    }

    public async Task<ClimateCustomerWithdrawalOptions> WithdrawalOptionsAsync(Guid client, CancellationToken ct)
    {
        RequireWithdrawal();
        var name = await (from unit in Local(db.ClientUnits).AsNoTracking()
                          join customer in db.Clients.AsNoTracking() on unit.ClientId equals customer.Id
                          where unit.Id == client && customer.CompanyId == Company
                          select customer.Name).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var rows = await Parts(Local(db.ClimateParts).Where(row => row.ClientUnitId == client && row.Active))
            .OrderBy(row => row.Part.Name).ThenBy(row => row.Part.Location).ThenBy(row => row.Part.SequenceNumber).ToArrayAsync(ct);
        return new(name, rows.Select(View).ToArray());
    }

    public Task<Guid> WithdrawAsync(Guid client, ClimateCustomerWithdrawalInput input, CancellationToken ct)
    {
        RequireWithdrawal();
        if (client == Guid.Empty || input.Part == Guid.Empty || input.Quantity <= 0 || input.Version < 1)
            throw new InvalidData("Confira o produto, a versão e a quantidade da baixa.");
        ValidateUnitCost(input.UnitCost);
        var location = CompanyService.Text(input.Location, "Local de armazenamento", 150);
        var note = CompanyService.Text(input.Note, "Observação", 350, false);
        var signature = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Schema = 1, Client = client, input.Part, Location = location,
            Quantity = input.Quantity.ToString("G29", CultureInfo.InvariantCulture),
            Cost = input.UnitCost?.ToString("0.00", CultureInfo.InvariantCulture), Note = note
        })));
        return MoveAsync(input.Part, new(input.Operation, ManualWithdrawal, input.Quantity, note, input.Version),
            new(client, location, input.UnitCost, signature), ct);
    }

    private void ValidateUnitCost(decimal? value)
    {
        if (value.HasValue && !Finance) throw new AccessDenied();
        if (value is decimal cost && (cost is < 0 or > 9999999999.99m || cost != decimal.Round(cost, 2)))
            throw new InvalidData("Informe um custo unitário a partir de zero, com até duas casas decimais.");
    }

    private sealed record CustomerWithdrawal(Guid Client, string Location, decimal? UnitCost, string Hash);
}