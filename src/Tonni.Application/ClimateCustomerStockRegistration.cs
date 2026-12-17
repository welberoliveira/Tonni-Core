using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCustomerStockRegistrationOptions(IReadOnlyList<ClimatePartView> Products, IReadOnlyList<string> Locations);

public sealed partial class ClimateInventory
{
    private const string DefaultOpeningNote = "Abertura de estoque";

    public async Task<ClimateCustomerStockRegistrationOptions> RegistrationOptionsAsync(Guid client, CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.ActiveClientAsync(db, Company, Branch, client, ct)) throw new MissingRecord();
        var stock = Local(db.ClimateParts);
        var rows = await Parts(stock.Where(row => row.Active && (row.ClientUnitId == null || row.ClientUnitId == client)))
            .OrderBy(row => row.Part.Name).ThenBy(row => row.Part.SequenceNumber).ToArrayAsync(ct);
        var locations = await stock.Where(row => row.ClientUnitId == client).Select(row => row.Location)
            .Union(Local(db.ClimatePlaces).Where(row => row.ClientUnitId == client && row.Active).Select(row => row.Name))
            .Where(name => name != "").OrderBy(name => name).ToArrayAsync(ct);
        return new(rows.Select(View).ToArray(), locations);
    }

    private async Task<Guid> SaveCustomerProductAsync(Guid sourceId, ClimatePartInput input, CancellationToken ct)
    {
        if (input.Client is not Guid client || sourceId == Guid.Empty || input.SourceVersion is not > 0 || input.Opening is not > 0)
            throw new InvalidData("Selecione o cliente e o produto e informe uma quantidade de entrada maior que zero.");

        var location = CompanyService.Text(input.Location, "Local de armazenamento", 150);
        var quantity = input.Opening.Value;
        var note = OpeningNote(input.OpeningNote, quantity);
        var signature = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Schema = 1, Source = sourceId, input.SourceVersion, Client = client, Location = location,
            Quantity = quantity.ToString("G29", CultureInfo.InvariantCulture),
            Cost = input.UnitCost?.ToString("0.00", CultureInfo.InvariantCulture), Note = note, Order = input.OpeningOrder
        })));

        await LockAsync(ct);
        var previous = await Local(db.ClimateStockMovements).AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (previous is not null)
        {
            if (previous.ActorId == access.User.Id && previous.RegistrationRequestHash == signature) return previous.PartId;
            throw new ConcurrentEdit("O identificador já foi utilizado em outra movimentação.");
        }

        if (!await DbScope.ActiveClientAsync(db, Company, Branch, client, ct)) throw new MissingRecord();
        var stock = Local(db.ClimateParts);
        if (await stock.AnyAsync(row => row.Id == input.Operation, ct))
            throw new ConcurrentEdit("O identificador já foi utilizado em outro cadastro.");
        var source = await stock.AsNoTracking().SingleOrDefaultAsync(row => row.Id == sourceId &&
            (row.ClientUnitId == null || row.ClientUnitId == client), ct) ?? throw new MissingRecord();
        Check(source, input.SourceVersion.Value);
        ValidateQuantity(quantity, source.Unit, 0);

        var root = source.ProductSourceId ?? source.Id;
        var position = await CustomerPositions(root, client, location).SingleOrDefaultAsync(ct);
        var isNew = position is null;
        position ??= new ClimatePart
        {
            Id = Guid.NewGuid(), CompanyId = Company, BranchId = Branch, ClientUnitId = client, ProductSourceId = root,
            Name = source.Name, Unit = source.Unit, Supplier = source.Supplier, ModelId = source.ModelId,
            Location = location, Balance = quantity, UnitCost = input.UnitCost ?? source.UnitCost
        };
        if (input.OpeningOrder is Guid orderId)
        {
            var order = await OrderAsync(orderId, ct);
            EnsureCompatible(position, order.ClientUnitId, await ModelForOrderAsync(db, order, ct));
        }

        if (isNew) db.ClimateParts.Add(position);
        else
        {
            Check(position, position.Version);
            Balance(position, quantity);
        }
        var entry = Entry(position, input.Operation, access.User.Id, isNew ? "Saldo inicial" : "Entrada", quantity, note, input.OpeningOrder);
        entry.RegistrationRequestHash = signature;
        entry.UnitCost = input.UnitCost ?? position.UnitCost;
        db.ClimateStockMovements.Add(entry);
        audit.Log(position.Id, isNew ? "clima.peca_criar" : "clima.peca_movimentar");
        await db.SaveChangesAsync(ct);
        return position.Id;
    }

    private IQueryable<ClimatePart> CustomerPositions(Guid productId, Guid client, string location) =>
        Local(db.ClimateParts).Where(row => (row.Id == productId || row.ProductSourceId == productId) &&
            row.ClientUnitId == client && row.Location == location);

    private static string OpeningNote(string? value, decimal quantity)
    {
        var note = CompanyService.Text(value, "Observação da entrada", 350, false);
        if (note.Length == 0) return DefaultOpeningNote;
        if (quantity <= 0) throw new InvalidData("Informe uma quantidade para registrar a observação na entrada.");
        return note;
    }
}
