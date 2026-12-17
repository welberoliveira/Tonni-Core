using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCountInputLine(string? Code, decimal Counted, int? Version = null);
public sealed record WorkshopCountInput(Guid Operation, string? Reason, IReadOnlyList<WorkshopCountInputLine>? Items,
    string? Category = null, string? Brand = null);
public sealed record WorkshopCountLine(string Code, string Material, string Batch, string Unit, decimal Expected, decimal Counted, int Version,
    string? Brand = null)
{
    public decimal Difference => Counted - Expected;
}
public sealed record WorkshopCountHeader(Guid Id, string Number, DateTimeOffset Created, string Actor, string Reason, int Items, int Adjusted,
    string? Category = null, string? Brand = null);
public sealed record WorkshopCountDetail(WorkshopCountHeader Header, IReadOnlyList<WorkshopCountLine> Lines);
public sealed record WorkshopCountResult(Guid Id, bool Repeated);

public sealed class WorkshopCounting(TonniDb db, Access access, AccessService audit, WorkshopInventory stock)
{
    public const string Prefix = "IC";
    public const string MovementKind = "Ajuste de inventário";
    public const int MaximumLots = 40;

    private IQueryable<WorkshopCount> Counts => db.WorkshopCounts.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<IReadOnlyList<WorkshopCountHeader>> ListAsync(string? search, int page, int size, CancellationToken ct)
    {
        stock.Require();
        var rows = Counts;
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == sequence || row.Reason.Contains(term));
        }
        var limit = Math.Clamp(size, 1, 100);
        return await Headers(rows).Skip((Math.Clamp(page, 1, 10000) - 1) * limit).Take(limit).ToListAsync(ct);
    }

    public async Task<WorkshopCountDetail> GetAsync(Guid id, CancellationToken ct)
    {
        stock.Require();
        var header = await Headers(Counts.Where(row => row.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var lines = await (from item in db.WorkshopCountItems.AsNoTracking()
            join row in db.WorkshopMaterials.AsNoTracking() on item.MaterialId equals row.Id
            where item.CompanyId == access.CompanyId && item.BranchId == access.BranchId && item.InventoryId == id
            orderby row.Code
            select new WorkshopCountLine(row.Code, item.MaterialName, row.Batch, row.Unit, item.Expected, item.Counted, item.ExpectedVersion, item.Brand)).ToListAsync(ct);
        return new(header, lines);
    }

    public async Task<string> CandidateCodeAsync(Guid material, string? category, string? brand, CancellationToken ct)
    {
        stock.Require(manage: true);
        return await stock.ScopedMaterials(false, WorkshopInventory.ReadScope(category, brand))
            .Where(row => row.Id == material).Select(row => row.Code).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Selecione um lote ativo no recorte da contagem.");
    }

    public async Task<IReadOnlyList<WorkshopCountLine>> PreviewAsync(IReadOnlyList<WorkshopCountInputLine>? values, CancellationToken ct,
        string? category = null, string? brand = null)
    {
        stock.Require(manage: true);
        var lines = Normalize(values);
        var codes = lines.Select(row => row.Code).ToArray();
        var scope = WorkshopInventory.ReadScope(category, brand);
        var lots = await stock.ScopedMaterials(false, scope).Where(row => codes.Contains(row.Code)).ToDictionaryAsync(row => row.Code, ct);
        return lines.Select(line => ToLine(lots.GetValueOrDefault(line.Code!), line)).ToArray();
    }

    public async Task<WorkshopCountResult> CommitAsync(WorkshopCountInput input, CancellationToken ct)
    {
        stock.Require(manage: true);
        var lines = Normalize(input.Items);
        var reason = CompanyService.Text(input.Reason, "Motivo da contagem", 350);
        if (input.Operation == Guid.Empty || lines.Any(row => !row.Version.HasValue || row.Version < 1))
            throw new InvalidData("Confira a prévia da contagem antes de confirmar.");

        var scope = WorkshopInventory.ReadScope(input.Category, input.Brand);
        var fingerprint = Fingerprint(reason, lines, scope);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        if (await DbScope.WorkshopCountForShareAsync(db, access.CompanyId, access.BranchId, input.Operation, ct) is { } replay)
        {
            if (replay.ActorId != access.User.Id || replay.Fingerprint != fingerprint)
                throw new ConcurrentEdit("Identificador de contagem já utilizado.");
            return new(replay.Id, true);
        }

        var targets = new List<(WorkshopMaterial Lot, WorkshopCountLine Count)>();
        foreach (var line in lines)
        {
            var lot = await DbScope.WorkshopMaterialForUpdateAsync(db, access.CompanyId, access.BranchId, null, line.Code, ct);
            var preview = ToLine(lot, line);
            if (preview.Version != line.Version)
                throw new ConcurrentEdit($"O lote {line.Code} foi alterado. Confira a prévia com o saldo atual antes de confirmar.");
            targets.Add((lot!, preview));
        }
        if (scope.Category is not null || scope.Brand is not null)
        {
            var codes = lines.Select(row => row.Code).ToArray();
            if (await stock.ScopedMaterials(false, scope).CountAsync(row => codes.Contains(row.Code), ct) != lines.Length)
                throw new InvalidData("Confira os lotes que pertencem à categoria e à marca selecionadas.");
        }

        var count = new WorkshopCount { Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId,
            ActorId = access.User.Id, Created = DateTimeOffset.UtcNow, Reason = reason, Fingerprint = fingerprint,
            CategoryFilter = scope.Category, BrandFilter = scope.Brand };
        db.WorkshopCounts.Add(count);
        foreach (var (lot, line) in targets)
        {
            db.WorkshopCountItems.Add(new WorkshopCountItem { CompanyId = count.CompanyId, BranchId = count.BranchId, InventoryId = count.Id,
                MaterialId = lot.Id, MaterialName = lot.Name, Expected = line.Expected, Counted = line.Counted, ExpectedVersion = line.Version, Brand = line.Brand });
            if (line.Difference == 0) continue;
            var movement = WorkshopInventory.RecordMovement(lot, Guid.NewGuid(), count.ActorId, MovementKind, line.Difference, reason);
            movement.InventoryId = count.Id;
            db.WorkshopMaterialMovements.Add(movement);
        }
        audit.Log(count.Id, "oficina.inventario_confirmar");
        await db.SaveChangesAsync(ct);
        return new(count.Id, false);
    }

    private IQueryable<WorkshopCountHeader> Headers(IQueryable<WorkshopCount> rows) => from count in rows
        join actor in db.Accounts.AsNoTracking() on count.ActorId equals actor.Id
        orderby count.Created descending, count.SequenceNumber descending
        select new WorkshopCountHeader(count.Id, RecordCode.Format(count.SequenceNumber, Prefix), count.Created, actor.Name, count.Reason,
            db.WorkshopCountItems.Count(row => row.CompanyId == count.CompanyId && row.BranchId == count.BranchId && row.InventoryId == count.Id),
            db.WorkshopCountItems.Count(row => row.CompanyId == count.CompanyId && row.BranchId == count.BranchId && row.InventoryId == count.Id
                && row.Expected != row.Counted), count.CategoryFilter, count.BrandFilter);

    private static WorkshopCountInputLine[] Normalize(IReadOnlyList<WorkshopCountInputLine>? values)
    {
        if (values is null || values.Count is < 1 or > MaximumLots || values.Any(line => line is null))
            throw new InvalidData($"Informe de 1 a {MaximumLots} lotes na contagem.");
        var lines = values.Select(line => line with { Code = WorkshopInventory.Code(line.Code) }).OrderBy(row => row.Code, StringComparer.Ordinal).ToArray();
        if (lines.Select(row => row.Code).Distinct(StringComparer.Ordinal).Count() != lines.Length)
            throw new InvalidData("Informe cada lote uma única vez na contagem.");
        foreach (var line in lines) WorkshopInventory.ValidQuantity(line.Counted, 0, $"Contagem do lote {line.Code}");
        return lines;
    }

    private static WorkshopCountLine ToLine(WorkshopMaterial? lot, WorkshopCountInputLine input)
    {
        if (lot is not { Active: true })
            throw new InvalidData($"Lote {input.Code}. Use um material ativo no recorte desta filial.");
        if (lot.Category == "Selo" && input.Counted != decimal.Truncate(input.Counted))
            throw new InvalidData($"Lote {input.Code}. Conte os selos em unidades inteiras.");
        return new(lot.Code, lot.Name, lot.Batch, lot.Unit, lot.Balance, input.Counted, lot.Version, lot.Brand);
    }

    private static string Fingerprint(string reason, WorkshopCountInputLine[] lines, (string? Category, string? Brand) scope)
    {
        var items = lines.Select(row => new { row.Code, counted = row.Counted.ToString("0.###", CultureInfo.InvariantCulture), row.Version });
        var data = scope == (null, null) ? JsonSerializer.Serialize(new { reason, items })
            : JsonSerializer.Serialize(new { reason, items, category = scope.Category, brand = scope.Brand });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
    }
}
