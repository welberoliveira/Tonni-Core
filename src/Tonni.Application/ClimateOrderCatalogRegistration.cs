using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record ClimateDraftServiceRegistration(int Version, ClimateServiceCatalogInput Service);
public sealed record ClimateDraftProductRegistration(int Version, ClimatePartInput Product);

public sealed class ClimateOrderCatalogRegistration(TonniDb db, Access access, ClimateOrderDrafts drafts,
    ClimateServiceCatalog services, ClimateInventory inventory)
{
    public async Task<ClimateOrderDraftData> OpenAsync(Guid id, bool product, CancellationToken ct)
    {
        Require(product);
        return await drafts.ReadAsync(id, ct);
    }

    public Task<Guid> RegisterServiceAsync(Guid id, ClimateDraftServiceRegistration request, CancellationToken ct)
    {
        if (request.Service is not { Active: true } service) throw new InvalidData("Cadastre um serviço ativo para incluí-lo no rascunho.");
        return RegisterAsync(id, request.Version, service.Operation, false, async _ =>
        {
            var saved = await services.SaveAsync(null, service, ct);
            var price = service.DefaultPrice is >= 0 and <= ClimateOpeningItems.MaxUnitPrice
                ? service.DefaultPrice.Value.ToString("0.00", CultureInfo.InvariantCulture) : null;
            return new() { Kind = ClimateOpeningItems.Service, Reference = saved, Quantity = "1", UnitPrice = price };
        }, ct);
    }

    public Task<Guid> RegisterProductAsync(Guid id, ClimateDraftProductRegistration request, CancellationToken ct)
    {
        if (request.Product is not { ProductSource: null, OpeningOrder: null } part)
            throw new InvalidData("Cadastre um produto novo para incluí-lo no rascunho.");
        return RegisterAsync(id, request.Version, part.Operation, true, async draft =>
        {
            if (part.Client is Guid client && client != draft.Client)
                throw new InvalidData("Escolha o estoque geral ou o estoque do cliente indicado no rascunho.");
            if (part.Model is Guid model && !await MatchesEquipmentAsync(draft, model, ct))
                throw new InvalidData("Escolha uso geral ou o modelo do equipamento indicado no rascunho.");
            var saved = await inventory.SaveAsync(null, part, ct);
            if (!(await inventory.GetAsync(saved, ct)).Active)
                throw new InvalidData("Escolha um produto ativo para a ordem.");
            return new() { Kind = ClimateOpeningItems.Product, Reference = saved, Quantity = "1" };
        }, ct);
    }

    private async Task<Guid> RegisterAsync(Guid id, int version, Guid operation, bool product,
        Func<ClimateOrderDraftData, Task<ClimateOpeningItemEditor>> register, CancellationToken ct)
    {
        Require(product);
        if (version < 1 || operation == Guid.Empty) throw new InvalidData("Reabra o cadastro pelo rascunho da ordem.");

        await using var owned = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var transaction = db.Database.CurrentTransaction!;
        const string savepoint = "clima_rascunho_cadastrar_item";
        if (owned is null) await transaction.CreateSavepointAsync(savepoint, ct);
        try
        {
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
            var draft = await drafts.ReadAsync(id, ct);
            var kind = product ? ClimateOpeningItems.Product : ClimateOpeningItems.Service;
            var alreadyAdded = draft.Opening.Items.Any(item => item.Kind == kind && item.Reference == operation);
            if (!alreadyAdded && draft.Opening.DraftVersion != version)
                throw new ConcurrentEdit("O rascunho foi alterado. Retome a ordem para conferir os dados antes de cadastrar o item.");
            if (!alreadyAdded && draft.Opening.Items.Count >= ClimateOpeningItems.Limit)
                throw new InvalidData("Remova uma linha da ordem antes de cadastrar outro item.");

            var item = await register(draft);
            if (!alreadyAdded)
                await drafts.SaveAsync(draft with
                {
                    Opening = draft.Opening with { ItemsSubmitted = true, Items = [.. draft.Opening.Items, item] }
                }, ct);

            if (owned is not null) await owned.CommitAsync(ct);
            else await transaction.ReleaseSavepointAsync(savepoint, ct);
            return item.Reference!.Value;
        }
        catch
        {
            if (owned is null)
            {
                await transaction.RollbackToSavepointAsync(savepoint, CancellationToken.None);
                await transaction.ReleaseSavepointAsync(savepoint, CancellationToken.None);
            }
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task<bool> MatchesEquipmentAsync(ClimateOrderDraftData draft, Guid model, CancellationToken ct)
    {
        if ((draft.SourceEquipment ?? draft.Opening.Equipment) is not Guid equipment) return false;
        var snapshot = await ClimateAssets.FindSnapshotAsync(db, access.CompanyId, access.BranchId, equipment, ct);
        return snapshot.ClientUnitId == draft.Client && (!draft.Opening.Place.HasValue || snapshot.PlaceId == draft.Opening.Place)
            && await db.ClimateEquipment.AsNoTracking().AnyAsync(row => row.Id == equipment && row.CompanyId == access.CompanyId
                && row.BranchId == access.BranchId && row.ModelId == model, ct);
    }

    private void Require(bool product)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersCreate);
        if (!ClimatePermissions.CanManageFinance(access.Unit)) throw new AccessDenied();
        if (product) inventory.Require(true);
        else services.Require(true);
    }
}
