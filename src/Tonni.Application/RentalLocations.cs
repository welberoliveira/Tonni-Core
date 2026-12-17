using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalLocationInput(string? Name, string? Address, bool Pickup, bool Returns, int Version = 0, Guid Operation = default);
public sealed record RentalLocationRow(Guid Id, string Name, string Address, bool Pickup, bool Returns, bool Active, int Version)
{
    public string Use => Pickup && Returns ? "Retirada e devolução" : Pickup ? "Retirada" : "Devolução";
}
public sealed record RentalLocationPage(IReadOnlyList<RentalLocationRow> Rows, bool HasNext);
public sealed record RentalLocationChoice(Guid Id, string Name, string Address, int Version)
{
    public string Choice => $"{Id:D}/{Version.ToString(CultureInfo.InvariantCulture)}";
}

public sealed class RentalLocations(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/ajustes/locais-e-galpoes";
    public const string Title = "Locais e galpões";
    public const string Selection = "__local_operacional_opcao";
    public const string SiteName = "local_operacional";
    public const string SiteAddress = "endereco_operacional";

    private IQueryable<RentalLocation> Local => Within(db, access.CompanyId, access.BranchId);

    public void Require()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.RequireAdmin();
    }

    public async Task<RentalLocationPage> ListAsync(string? search, bool archived, int page, int size, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 120, false);
        var rows = Local.Where(row => row.Active != archived);
        if (term.Length > 0) rows = rows.Where(row => row.Name.Contains(term) || row.Address.Contains(term));
        size = Math.Clamp(size, 1, 100);
        var found = await Project(rows.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size + 1)).ToArrayAsync(ct);
        return found.Length > size ? new(found[..size], true) : new(found, false);
    }

    public async Task<RentalLocationRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Project(Local.Where(row => row.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalLocationInput input, CancellationToken ct)
    {
        Require();
        var name = CompanyService.Text(input.Name, "Nome do local", 120);
        var address = CompanyService.Text(input.Address, "Endereço operacional", 300);
        if (!input.Pickup && !input.Returns) throw new InvalidData("Habilite o local para retirada, devolução ou ambos.");
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var key = id ?? (input.Operation == Guid.Empty ? Guid.NewGuid() : input.Operation);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (!id.HasValue && row is not null)
        {
            if (row.Name == name && row.Address == address && row.Pickup == input.Pickup && row.Returns == input.Returns) return row.Id;
            throw new ConcurrentEdit("Esta operação já foi usada para outro local.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (await Local.AnyAsync(item => item.Id != key && item.Name == name, ct))
            throw new InvalidData("Já existe um local com esse nome na filial. Consulte também os arquivados.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.RentalLocations.Add(row);
        }
        else row.Version++;
        row.Name = name;
        row.Address = address;
        row.Pickup = input.Pickup;
        row.Returns = input.Returns;
        audit.Log(key, id.HasValue ? "locacao.local_editar" : "locacao.local_criar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active != active)
        {
            row.Active = active;
            row.Version++;
            audit.Log(id, active ? "locacao.local_restaurar" : "locacao.local_arquivar");
            await db.SaveChangesAsync(ct);
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    internal static Task<RentalLocationChoice[]> OptionsAsync(TonniDb db, WorkOrder order, bool returns, CancellationToken ct) =>
        Within(db, order.CompanyId, order.BranchId).AsNoTracking().Where(row => row.Active && (returns ? row.Returns : row.Pickup))
            .OrderBy(row => row.Name).Select(row => new RentalLocationChoice(row.Id, row.Name, row.Address, row.Version)).ToArrayAsync(ct);

    internal static async Task<RentalLocationChoice?> SelectedAsync(TonniDb db, WorkOrder order, string? selection, bool returns, CancellationToken ct)
    {
        var token = CompanyService.Text(selection, "Local operacional", 47, false);
        if (token.Length == 0) return null;
        var parts = token.Split('/');
        if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "D", out var id) || id == Guid.Empty
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new InvalidData("Selecione um local operacional válido da filial.");
        var row = await Within(db, order.CompanyId, order.BranchId).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new InvalidData("Selecione um local operacional válido da filial.");
        var chosen = new RentalLocationChoice(row.Id, row.Name, row.Address, version);
        if (!string.Equals(chosen.Choice, token, StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Selecione um local operacional válido da filial.");
        if (row.Version != version || !row.Active) throw new ConcurrentEdit("O local operacional mudou. Confira o endereço e selecione novamente.");
        if (returns ? !row.Returns : !row.Pickup) throw new InvalidData("O local selecionado não está habilitado para esta etapa.");
        return chosen;
    }

    private static IQueryable<RentalLocation> Within(TonniDb db, Guid company, Guid branch) =>
        db.RentalLocations.Where(row => row.CompanyId == company && row.BranchId == branch);

    private static IQueryable<RentalLocationRow> Project(IQueryable<RentalLocation> rows) => rows.AsNoTracking()
        .Select(row => new RentalLocationRow(row.Id, row.Name, row.Address, row.Pickup, row.Returns, row.Active, row.Version));

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
