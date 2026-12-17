using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PpeTabletFindsWorkersPrivatelyAndUsesTheDeliveryAndReturnLedger()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var administrator = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var product = Products.Find("sst")!;
        var protection = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, administrator);
        var structure = new SstStructure(db, administrator, audit, product, protection);
        var service = new SstPpe(db, structure, administrator, audit);
        var stamp = "EPI" + Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, administrator, audit).AddClientAsync(new("Empregador EPI " + stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
        { Parent = employer, Name = "Local fictício", Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        const string cpf = "52998224725";
        var input = new SstStructureInput { Parent = site, Role = role, Name = "Pessoa fictícia " + stamp, Code = stamp, Employment = "Próprio", LookupCpf = cpf };
        var worker = await structure.SaveAsync(SstStructure.Workers, null, input, ct);
        var profile = await structure.GetAsync(SstStructure.Workers, worker, ct);
        Assert.True(profile.HasLookupCpf);
        Assert.Null(profile.Form.LookupCpf);
        Assert.Equal(worker, Assert.Single((await service.FindTabletWorkersAsync(stamp, ct)).Workers).Id);
        var found = Assert.Single((await service.FindTabletWorkersAsync("529.982.247-25", ct)).Workers);
        Assert.Equal(worker, found.Id);
        Assert.DoesNotContain(cpf, JsonSerializer.Serialize(found));
        Assert.Empty((await service.FindTabletWorkersAsync("00000000191", ct)).Workers);
        await Assert.ThrowsAsync<InvalidData>(() => service.FindTabletWorkersAsync("529", ct));
        var hash = (await db.SstWorkers.AsNoTracking().SingleAsync(row => row.Id == worker, ct)).CpfHash!;
        Assert.Equal(64, hash.Length);
        Assert.DoesNotContain(hash, JsonSerializer.Serialize(profile));
        var auditDetails = await db.Audit.Where(row => row.EntityId == worker).Select(row => row.Detail).ToArrayAsync(ct);
        Assert.DoesNotContain(auditDetails, detail => detail?.Contains(cpf, StringComparison.Ordinal) == true);

        var lot = await service.SaveLotAsync(null, new("Protetor fictício " + stamp, "100", stamp, SstPpe.Today.AddMonths(1)), ct);
        await service.MoveStockAsync(lot, new(5, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var delivery = new SstPpeDeliveryInput(worker, lot, 2, SstPpe.Today, null, false, null, Operation: Guid.NewGuid());
        var row = await service.SaveDeliveryAsync(null, delivery, ct);
        var pending = Assert.Single((await service.TabletRecordAsync(worker, 1, ct)).Movements);
        Assert.Equal((row, SstPpe.Pending, true, false), (pending.Id, pending.Status, pending.MayEdit, pending.MayReturn));
        await service.SaveDeliveryAsync(row, delivery with { Version = 1, Confirm = true, Receiver = found.Name }, ct);
        Assert.Equal(3, (await service.LotAsync(lot, ct)).Record.Balance);

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var techAudit = new AccessService(db, technician);
        var techStructure = new SstStructure(db, technician, techAudit, product, protection);
        var techService = new SstPpe(db, techStructure, technician, techAudit);
        Assert.Equal(worker, Assert.Single((await techService.FindTabletWorkersAsync(cpf, ct)).Workers).Id);
        Assert.False(Assert.Single((await techService.TabletRecordAsync(worker, 1, ct)).Movements).MayReturn);
        await Assert.ThrowsAsync<AccessDenied>(() => techStructure.SaveAsync(SstStructure.Workers, worker, input with { Version = 1, RemoveLookupCpf = true }, ct));

        var otherUnit = administrator.Units.First(unit => unit.CompanyId == administrator.CompanyId && unit.BranchId != administrator.BranchId);
        var outside = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideService = new SstPpe(db, new(db, outside, outsideAudit, product, protection), outside, outsideAudit);
        Assert.Empty((await outsideService.FindTabletWorkersAsync(cpf, ct)).Workers);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideService.TabletRecordAsync(worker, 1, ct));

        await SignIn(db, "admin", administrator.CompanyId, administrator.BranchId);
        await structure.SaveAsync(SstStructure.Workers, worker, input with { Version = 1, LookupCpf = null }, ct);
        Assert.True((await structure.GetAsync(SstStructure.Workers, worker, ct)).HasLookupCpf);
        await structure.SetActiveAsync(SstStructure.Workers, worker, 2, false, ct);
        var returning = Assert.Single((await service.FindTabletWorkersAsync(cpf, ct)).Workers);
        Assert.False(returning.CanReceive);
        Assert.True(Assert.Single((await service.TabletRecordAsync(worker, 1, ct)).Movements).MayReturn);
        await service.CloseAsync(row, new(2, "Devolução fictícia", true), ct);
        Assert.Equal(5, (await service.LotAsync(lot, ct)).Record.Balance);
        Assert.Equal(SstPpe.Returned, Assert.Single((await service.TabletRecordAsync(worker, 1, ct)).Movements).Status);
        Assert.Empty((await service.FindTabletWorkersAsync(cpf, ct)).Workers);
        await structure.SetActiveAsync(SstStructure.Workers, worker, 3, true, ct);
        await structure.SaveAsync(SstStructure.Workers, worker, input with { Version = 4, RemoveLookupCpf = true, LookupCpf = null }, ct);
        Assert.Empty((await service.FindTabletWorkersAsync(cpf, ct)).Workers);
        Assert.Equal(worker, Assert.Single((await service.FindTabletWorkersAsync(stamp, ct)).Workers).Id);
    }
}
