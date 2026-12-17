using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalAssetCategoryInput(string? Name, string? Description, int Version = 0, Guid Operation = default);
public sealed record RentalAssetCategoryRow(Guid Id, string Name, string Description, bool Active, int Version, int Assets);
public sealed record RentalAssetCategoryPage(IReadOnlyList<RentalAssetCategoryRow> Rows, bool HasNext);

public sealed class RentalAssetCategories(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/ajustes/categorias-acervo";
    public const string Title = "Categorias do acervo";

    private IQueryable<RentalAssetCategory> Local => Within(db, access.CompanyId, access.BranchId);

    public void Require()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.RequireAdmin();
    }

    public async Task<RentalAssetCategoryPage> ListAsync(string? search, bool archived, int page, int size, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 100, false);
        var rows = Local.Where(row => row.Active != archived);
        if (term.Length > 0) rows = rows.Where(row => row.Name.Contains(term) || row.Description.Contains(term));
        size = Math.Clamp(size, 1, 100);
        var subset = rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size + 1);
        var found = await Project(subset).ToArrayAsync(ct);
        return found.Length > size ? new(found[..size], true) : new(found, false);
    }

    public async Task<RentalAssetCategoryRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Project(Local.Where(row => row.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalAssetCategoryInput input, CancellationToken ct)
    {
        Require();
        var name = CompanyService.Text(input.Name, "Nome da categoria", 80);
        var description = CompanyService.Text(input.Description, "Descrição", 300, false);
        await using var owned = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var key = id ?? (input.Operation == Guid.Empty ? Guid.NewGuid() : input.Operation);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (!id.HasValue && row is not null)
        {
            if (row.Name == name && row.Description == description) return row.Id;
            throw new ConcurrentEdit("Esta operação já foi usada para outra categoria.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (await Local.AnyAsync(item => item.Id != key && item.Name == name, ct))
            throw new InvalidData("Já existe uma categoria com esse nome na filial. Consulte também as arquivadas.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.RentalAssetCategories.Add(row);
        }
        else
        {
            if (!string.Equals(row.Name, name, StringComparison.Ordinal))
            {
                var assigned = db.RentalAssetProfiles.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId
                    && item.AssetCategoryId == key).Select(item => item.Id);
                await db.Catalog.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId && assigned.Contains(item.Id))
                    .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Version, item => item.Version + 1), ct);
            }
            row.Version++;
        }
        row.Name = name;
        row.Description = description;
        audit.Log(key, id.HasValue ? "locacao.acervo_categoria_editar" : "locacao.acervo_categoria_criar");
        await db.SaveChangesAsync(ct);
        if (owned is not null) await owned.CommitAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        await using var owned = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active != active)
        {
            row.Active = active;
            row.Version++;
            audit.Log(id, active ? "locacao.acervo_categoria_restaurar" : "locacao.acervo_categoria_arquivar");
            await db.SaveChangesAsync(ct);
        }
        if (owned is not null) await owned.CommitAsync(ct);
    }

    internal static IQueryable<RentalAssetCategory> Within(TonniDb db, Guid company, Guid branch) =>
        db.RentalAssetCategories.Where(row => row.CompanyId == company && row.BranchId == branch);

    private IQueryable<RentalAssetCategoryRow> Project(IQueryable<RentalAssetCategory> source) => source.AsNoTracking().Select(row => new RentalAssetCategoryRow(row.Id, row.Name,
        row.Description, row.Active, row.Version, db.RentalAssetProfiles.Count(profile => profile.CompanyId == row.CompanyId
            && profile.BranchId == row.BranchId && profile.AssetCategoryId == row.Id)));

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
