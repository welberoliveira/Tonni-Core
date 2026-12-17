using System.Data;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateRecordedPreventivesRegisterOneOrderPerAssetAndRollbackALaterFailure()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var visits = new ClimateVisitRegistration(db, admin, audit, product, new(db, admin, audit, product), new FileVerification(null, 0, requireScanner: false));
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(-2);
        var items = fixture.Assets.Take(2).Order().Select((equipment, index) =>
            new ClimatePreventiveAssetInput(equipment, $"Preventiva fictícia {index}", (21 + index).ToString(), "Inspeção visual.")).ToArray();
        var input = new ClimatePreventiveVisitInput(Guid.NewGuid(), fixture.Place, day, new TimeOnly(9, 45),
            technician.User.Id, "Limpeza de teste", items);
        var initial = await db.ClimateRecordedVisitBatches.CountAsync(ct);
        var single = new RecordedVisitInput(Guid.NewGuid(), fixture.Client, items[0].Equipment, day, null, "Corretiva",
            technician.User.Id, null, "Visita fictícia iniciada na ordem.", null, null, null, null, Place: fixture.Place);
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveHistoricalAsync(single with { Place = fixture.Elsewhere }, [], ct));
        Assert.False(await db.ClimateRecordedVisits.AnyAsync(row => row.Id == single.Operation, ct));
        var singleId = await visits.SaveHistoricalAsync(single, [], ct);
        Assert.Equal(fixture.Place, (await visits.DetailAsync(singleId, ct)).Equipment?.PlaceId);
        Assert.Equal(singleId, await visits.SaveHistoricalAsync(single, [], ct));

        await Assert.ThrowsAsync<InvalidData>(() => visits.RegisterPreventivesAsync(input with { Place = fixture.Elsewhere }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => visits.RegisterPreventivesAsync(input with { Items = [items[0], items[0]] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => visits.RegisterPreventivesAsync(input with
        {
            Items = [items[0], items[1] with { Temperature = "não medido" }]
        }, ct));
        Assert.Equal(initial, await db.ClimateRecordedVisitBatches.CountAsync(ct));

        var collision = input with { Operation = Guid.NewGuid() };
        var earlier = await visits.SaveAsync(null, new(Derive(collision.Operation, items[1].Equipment), fixture.Client,
            items[1].Equipment, day, null, "Preventiva", technician.User.Id, null, "Registro anterior na segunda ordem.", null, null, null, null), [], ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => visits.RegisterPreventivesAsync(collision, ct));
        Assert.Equal(initial, await db.ClimateRecordedVisitBatches.CountAsync(ct));
        Assert.False(await db.ClimateRecordedVisits.AnyAsync(row => row.Id == Derive(collision.Operation, items[0].Equipment), ct));
        Assert.True(await db.ClimateRecordedVisits.AnyAsync(row => row.OrderId == earlier, ct));

        var result = await visits.RegisterPreventivesAsync(input, ct);
        Assert.Equal(2, result.Orders.Count);
        Assert.All(result.Orders, order => Assert.True(order.Closed));
        var retry = await visits.RegisterPreventivesAsync(input with { Items = items.Reverse().ToArray() }, ct);
        Assert.Equal(result.Orders.Select(row => row.Id), retry.Orders.Select(row => row.Id));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => visits.RegisterPreventivesAsync(input with { CleaningProduct = "Outro" }, ct));
        foreach (var order in result.Orders)
        {
            var visit = await visits.DetailAsync(order.Id, ct);
            var original = Assert.Single(items, item => item.Equipment == visit.Equipment!.EquipmentId);
            Assert.Equal(original.Service, visit.Visit.Service);
            Assert.Equal(original.Temperature, visit.Visit.Temperature);
            Assert.Equal(day, visit.Visit.Day);
            Assert.Equal(input.Time, visit.Visit.Time);
            Assert.Equal("Preventiva", visit.Visit.Kind);
            Assert.Equal("Limpeza de teste", visit.Visit.CleaningProduct);
            Assert.Equal(technician.User.Id, visit.AssignedId);
        }
        var outside = admin.Units.First(unit => unit.Active && unit.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var outsideAudit = new AccessService(db, outsider);
        var outsideVisits = new ClimateVisitRegistration(db, outsider, outsideAudit, product, new(db, outsider, outsideAudit, product), new FileVerification(null, 0, requireScanner: false));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideVisits.PreventiveResultAsync(input.Operation, ct));
        await Assert.ThrowsAsync<InvalidData>(() => outsideVisits.RegisterPreventivesAsync(input, ct));
        await transaction.RollbackAsync(ct);
    }

    private static Guid Derive(Guid operation, Guid asset)
    {
        var input = new byte[32];
        operation.TryWriteBytes(input.AsSpan(0, 16));
        asset.TryWriteBytes(input.AsSpan(16, 16));
        return new Guid(SHA256.HashData(input).AsSpan(0, 16));
    }

    [Fact]
    public async Task ClimateVisitMaterialSuggestsRecognizedFieldsWithoutGuessingAnAmbiguousDate()
    {
        const string report = """
            Equipamento: EQ023
            Data da visita: 23/01/2024
            Horário: 9:35
            Serviço executado: Limpeza e regulagem.
            Temperatura registrada: -12,5 °C
            Produto de limpeza: Limpador neutro
            Causa: Filtro obstruído
            Observações: Conferir na próxima visita.
            """;
        var media = new ClimateMediaReader(null, "", null, new FileVerification(null, 0, requireScanner: false));
        var material = new ClimateRecordedVisitMaterial(media);
        var found = await material.PrepareAsync(null, report, CancellationToken.None);
        Assert.Equal("EQ023", found.EquipmentCode);
        Assert.Equal(new DateOnly(2024, 1, 23), found.Day);
        Assert.Equal(new TimeOnly(9, 35), found.Time);
        Assert.Equal("Limpeza e regulagem.", found.Service);
        Assert.Equal("-12,5", found.Temperature);
        Assert.Equal("Limpador neutro", found.CleaningProduct);
        Assert.Equal("Filtro obstruído", found.Cause);
        Assert.Equal("Conferir na próxima visita.", found.Note);
        var spoken = await material.PrepareAsync(null, "No dia 3 de abril de 2024 às 09h25 realizei a limpeza do filtro.", CancellationToken.None);
        Assert.Equal(new DateOnly(2024, 4, 3), spoken.Day);
        Assert.Equal(new TimeOnly(9, 25), spoken.Time);
        Assert.Equal("realizei a limpeza do filtro", spoken.Service);
        Assert.Null((await material.PrepareAsync(null, "Operação em 02/04/2024 ou 03/04/2024.", CancellationToken.None)).Day);
        Assert.Null((await material.PrepareAsync(null, "Data: 2024-02-30", CancellationToken.None)).Day);
    }
}
