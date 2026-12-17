using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimatePreventiveAssetInput(Guid Equipment, string? Service, string? Temperature, string? Note);
public sealed record ClimatePreventiveVisitInput(Guid Operation, Guid Place, DateOnly Day, TimeOnly? Time,
    Guid? Technician, string? CleaningProduct, ClimatePreventiveAssetInput[]? Items);
public sealed record ClimatePreventiveVisitOrder(Guid Id, ushort Number, bool Closed)
{
    public string Code => RecordCode.Format(Number, RecordCode.OrderPrefix);
}
public sealed record ClimatePreventiveVisitResult(Guid Id, string Client, string Place, IReadOnlyList<ClimatePreventiveVisitOrder> Orders);

public sealed partial class ClimateVisitRegistration
{
    public const string PreventivePath = "/visitas/preventivas/registrar";
    public const int PreventiveLimit = 25;

    public static bool CanRegister(AllowedUnit unit) =>
        ClimatePermissions.CanOrder(unit, ClimatePermissions.OrdersRead)
        && ClimatePermissions.CanOrder(unit, ClimatePermissions.OrdersCreate)
        && ClimatePermissions.CanOrder(unit, ClimatePermissions.OrdersEdit);

    public void RequireRegistration()
    {
        Require();
        if (!CanRegister(access.Unit)) throw new AccessDenied();
    }

    public async Task<ClimatePreventiveVisitResult> RegisterPreventivesAsync(ClimatePreventiveVisitInput input, CancellationToken ct)
    {
        RequireRegistration();
        if (input.Operation == Guid.Empty || input.Place == Guid.Empty || input.Items is not { Length: > 0 and <= PreventiveLimit } items
            || items.Any(item => item is null || item.Equipment == Guid.Empty)
            || items.Select(item => item.Equipment).Distinct().Count() != items.Length)
            throw new InvalidData("Selecione o local e informe de um a 25 equipamentos distintos.");
        var ordered = items.OrderBy(item => item.Equipment).ToArray();
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input with { Items = ordered })));
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var transaction = db.Database.CurrentTransaction!;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var previous = await Local(db.ClimateRecordedVisitBatches).AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (previous is not null)
        {
            if (previous.RecorderId != access.User.Id || previous.Submission != fingerprint)
                throw new ConcurrentEdit("Este envio já foi utilizado para registrar a manutenção.");
            return await PreventiveResultAsync(input.Operation, ct);
        }

        var assets = (await OptionsAsync(ct)).Where(row => row.PlaceId == input.Place).ToDictionary(row => row.Id);
        if (ordered.Any(item => !assets.ContainsKey(item.Equipment)))
            throw new InvalidData("Escolha equipamentos ativos do mesmo local nesta filial.");
        // Valida o conteúdo de todas as linhas antes de abrir a primeira ordem.
        foreach (var item in ordered)
        {
            CompanyService.Text(item.Service, "Serviço executado", 300);
            CompanyService.Text(item.Note, "Observações", 3000, false);
            Temperature(item.Temperature);
        }

        const string savepoint = "clima_registrar_preventivas";
        if (own is null) await transaction.CreateSavepointAsync(savepoint, ct);
        try
        {
            db.ClimateRecordedVisitBatches.Add(new()
            {
                Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId, PlaceId = input.Place,
                RecorderId = access.User.Id, Submission = fingerprint
            });
            var operation = new byte[32];
            input.Operation.TryWriteBytes(operation.AsSpan(0, 16));
            foreach (var item in ordered)
            {
                item.Equipment.TryWriteBytes(operation.AsSpan(16, 16));
                var visitId = new Guid(SHA256.HashData(operation).AsSpan(0, 16));
                var asset = assets[item.Equipment];
                var order = await SaveHistoricalAsync(new(visitId, asset.ClientId, asset.Id, input.Day, input.Time, "Preventiva",
                    input.Technician, null, item.Service ?? "", input.CleaningProduct, null, item.Note, item.Temperature), [], ct);
                db.ClimateRecordedVisitBatchOrders.Add(new()
                {
                    CompanyId = access.CompanyId, BranchId = access.BranchId, BatchId = input.Operation, OrderId = order
                });
            }
            audit.Log(input.Operation, "clima.visita_preventiva_registrar");
            await db.SaveChangesAsync(ct);
            var result = await PreventiveResultAsync(input.Operation, ct);
            if (own is not null) await own.CommitAsync(ct);
            else await transaction.ReleaseSavepointAsync(savepoint, ct);
            return result;
        }
        catch
        {
            if (own is null)
            {
                await transaction.RollbackToSavepointAsync(savepoint, CancellationToken.None);
                await transaction.ReleaseSavepointAsync(savepoint, CancellationToken.None);
            }
            db.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<ClimatePreventiveVisitResult> PreventiveResultAsync(Guid id, CancellationToken ct)
    {
        Require();
        var manager = access.Unit.Administrator;
        var scope = await (from batch in Local(db.ClimateRecordedVisitBatches).AsNoTracking()
                           join place in Local(db.ClimatePlaces).AsNoTracking() on batch.PlaceId equals place.Id
                           join unit in Local(db.ClientUnits).AsNoTracking() on place.ClientUnitId equals unit.Id
                           join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                           where batch.Id == id && (manager || batch.RecorderId == access.User.Id)
                           select new { Client = client.Name, Place = place.Name }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var orders = await (from link in Local(db.ClimateRecordedVisitBatchOrders).AsNoTracking()
                            join order in Orders().AsNoTracking() on link.OrderId equals order.Id
                            where link.BatchId == id
                            orderby order.SequenceNumber
                            select new ClimatePreventiveVisitOrder(order.Id, order.SequenceNumber, order.Closed.HasValue)).ToArrayAsync(ct);
        if (orders.Length == 0) throw new MissingRecord();
        return new(id, scope.Client, scope.Place, orders);
    }
}
