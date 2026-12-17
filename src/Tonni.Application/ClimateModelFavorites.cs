using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateModelQuery(string? Search = null, Guid? Reference = null, Guid? Manufacturer = null, Guid? Type = null,
    bool FavoritesOnly = false, string Status = "Ativos", int? Size = null, int Page = 1);

public sealed partial class ClimateAssets
{
    private IQueryable<ClimateModelFavorite> MyModelFavorites() =>
        Local(db.ClimateModelFavorites).Where(row => row.AccountId == access.User.Id);

    private IQueryable<ClimateRow> ModelRows(IQueryable<ClimateModel> models)
    {
        var favorites = MyModelFavorites();
        return models.Select(model => new ClimateRow
        {
            Id = model.Id, Name = model.Name, Context = model.Manufacturer, Active = model.Active,
            Favorite = favorites.Any(favorite => favorite.ModelId == model.Id),
            Form = new ClimateInput
            {
                Name = model.Name, Manufacturer = model.Manufacturer, ManufacturerId = model.ManufacturerId, EquipmentTypeId = model.EquipmentTypeId,
                Kind = model.Kind, ModelCode = model.ModelCode, Capacity = model.Capacity, Refrigerant = model.Refrigerant, Notes = model.TechnicalNotes, Version = model.Version
            }
        });
    }

    public Task<ClimateAssetPage> ModelsPageAsync(ClimateModelQuery filter, CancellationToken ct, bool clampPage = true)
    {
        Require("modelos-equipamentos");
        var query = Local(db.ClimateModels).AsNoTracking();
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0) query = query.Where(row => row.Name.Contains(term) || row.Manufacturer.Contains(term) || row.Kind.Contains(term)
            || row.ModelCode != null && row.ModelCode.Contains(term));
        if (filter.Reference is Guid reference) query = query.Where(row => row.ManufacturerId == reference || row.EquipmentTypeId == reference);
        if (filter.Manufacturer is Guid manufacturer) query = query.Where(row => row.ManufacturerId == manufacturer);
        if (filter.Type is Guid type) query = query.Where(row => row.EquipmentTypeId == type);
        if (filter.FavoritesOnly)
        {
            var favorites = MyModelFavorites();
            query = query.Where(row => favorites.Any(favorite => favorite.ModelId == row.Id));
        }
        return DirectoryPageAsync(ModelRows(query), filter.Status, filter.Size, filter.Page, ct, clampPage);
    }

    public async Task SetModelFavoriteAsync(Guid id, bool favorite, CancellationToken ct)
    {
        Require("modelos-equipamentos");
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var active = await Local(db.ClimateModels).AsNoTracking().Where(row => row.Id == id).Select(row => (bool?)row.Active)
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var existing = await MyModelFavorites().SingleOrDefaultAsync(row => row.ModelId == id, ct);
        if (favorite && existing is null)
        {
            if (!active) throw new InvalidData("Restaure o modelo para marcá-lo como favorito.");
            db.ClimateModelFavorites.Add(new() { CompanyId = Company, BranchId = Branch, AccountId = access.User.Id, ModelId = id });
        }
        else if (!favorite && existing is not null)
            db.ClimateModelFavorites.Remove(existing);
        else
            return;

        audit.Log(id, favorite ? "clima.modelo_favoritar" : "clima.modelo_remover_favorito");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }
}

