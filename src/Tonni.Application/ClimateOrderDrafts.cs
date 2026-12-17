using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderDraftData(string? Title, Guid? Client, Guid? Assigned, string? Due, Guid? Procedure,
    Guid? SourceEquipment, ClimateIntakeForm Opening);
public sealed record ClimateOrderDraftSummary(Guid Id, string Title, DateTimeOffset UpdatedAt, int Version);
public sealed record ClimateOrderDraftPage(IReadOnlyList<ClimateOrderDraftSummary> Rows, int Page, int Pages);

public sealed class ClimateOrderDrafts(TonniDb db, Access access, AccessService audit)
{
    public const string Path = "/ordens/rascunhos";
    private const int PageSize = 25;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private IQueryable<ClimateOrderDraft> Local => db.ClimateOrderDrafts
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<ClimateOrderDraft> Own => Local.Where(row => row.AuthorId == access.User.Id);

    private void Require()
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersCreate);
    }

    public async Task<ClimateOrderDraftPage> ListAsync(int page, CancellationToken ct)
    {
        Require();
        var pages = Math.Max(1, (int)Math.Ceiling(await Own.CountAsync(ct) / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        var rows = await Own.AsNoTracking().OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.Id)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(row => new ClimateOrderDraftSummary(row.Id, row.Title, row.UpdatedAt, row.Version)).ToArrayAsync(ct);
        return new(rows, page, pages);
    }

    public async Task<ClimateOrderDraftData> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Own.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var data = Read(row);
        var mayEditItems = ClimatePermissions.CanManageFinance(access.Unit);
        return data with
        {
            Opening = data.Opening with { DraftVersion = row.Version, ItemsSubmitted = mayEditItems && data.Opening.ItemsSubmitted,
                Items = mayEditItems ? data.Opening.Items : [] }
        };
    }

    public async Task SaveAsync(ClimateOrderDraftData data, CancellationToken ct)
    {
        Require();
        if (data.Opening is not { } entry || entry.Operation == Guid.Empty || entry.DraftVersion < 0
            || data.Title is { Length: > 180 } || data.Due is { Length: > 10 } || entry.Category is { Length: > 20 }
            || entry.Priority is { Length: > 20 } || entry.Problem is { Length: > 1500 } || entry.Notes is { Length: > 1500 }
            || entry.CustomerNotes is { Length: > 1500 } || entry.Service is { Length: > 300 } || !entry.ValidItemDraft()
            || entry.ServiceAddress is null || !entry.ServiceAddress.FitsDraft())
            throw new InvalidData("Confira os campos do rascunho.");
        var mayEditItems = ClimatePermissions.CanManageFinance(access.Unit);
        if (!mayEditItems && (entry.ItemsSubmitted || entry.Items.Count > 0)) throw new AccessDenied();
        if (data.SourceEquipment is Guid equipment) await ClimateAssets.FindSnapshotAsync(db, access.CompanyId, access.BranchId, equipment, ct);

        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var row = await Local.SingleOrDefaultAsync(row => row.Id == entry.Operation, ct);
        if (row is null)
        {
            if (entry.DraftVersion > 0) throw new MissingRecord();
            if (await db.ClimateOrderOpenings.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.OperationId == entry.Operation, ct)) throw new ConcurrentEdit("Esta ordem já foi criada.");
            row = new ClimateOrderDraft { Id = entry.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId, AuthorId = access.User.Id };
            db.ClimateOrderDrafts.Add(row);
        }
        else
        {
            if (row.AuthorId != access.User.Id) throw new MissingRecord();
            if (row.Version != entry.DraftVersion) throw new ConcurrentEdit();
            var previous = Read(row).Opening;
            if (!entry.ItemsSubmitted) data = data with { Opening = entry with { Items = previous.Items, ItemsSubmitted = previous.ItemsSubmitted } };
            row.Version++;
        }

        row.Title = CompanyService.Text(data.Title, "Título", 180, false);
        row.UpdatedAt = DateTimeOffset.UtcNow;
        row.FormData = JsonSerializer.Serialize(data, Json);
        if (row.FormData.Length > 48_000) throw new InvalidData("Reduza o volume de dados do rascunho.");
        audit.Log(row.Id, "clima.ordem_rascunho_salvar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    public async Task DiscardAsync(Guid id, int version, CancellationToken ct)
    {
        Require();
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var row = await Own.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        db.ClimateOrderDrafts.Remove(row);
        audit.Log(id, "clima.ordem_rascunho_descartar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    internal async Task<ClimateOrderDraft?> ForConversionAsync(Guid operation, int? version, CancellationToken ct)
    {
        var row = await Local.SingleOrDefaultAsync(row => row.Id == operation, ct);
        if (row is null)
        {
            if (version.HasValue) throw new MissingRecord();
            return null;
        }
        if (row.AuthorId != access.User.Id) throw new MissingRecord();
        if (version != row.Version) throw new ConcurrentEdit("Reabra o rascunho para usar sua versão mais recente.");
        if (!ClimatePermissions.CanManageFinance(access.Unit) && Read(row).Opening.Items.Count > 0)
            throw new AccessDenied();
        return row;
    }

    private static ClimateOrderDraftData Read(ClimateOrderDraft draft) =>
        JsonSerializer.Deserialize<ClimateOrderDraftData>(draft.FormData, Json) ?? throw new MissingRecord();
}
