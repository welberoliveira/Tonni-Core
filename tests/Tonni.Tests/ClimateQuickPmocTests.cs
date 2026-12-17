using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateQuickPmocReviewsAndCommitsNewAndExistingSitesAtomically()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var keys = new EphemeralDataProtectionProvider();
        var (wizard, pmocs, plans, clients, assets) = For(admin);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var equipment = new ClimateInitialEquipment(null, "Fabricante PMOC " + marker, "Split", null, "Sala técnica", 12000, null, null, 2);
        var input = new ClimateQuickPmocInput(Guid.NewGuid(), null, "Cliente PMOC " + marker, null, null, "30130010", "Saúde",
            null, [equipment, equipment with { Capacity = null, Quantity = 1 }], "Responsável fictício", "Preposto", null,
            true, admin.User.Id, 3);

        var review = await wizard.PreviewAsync(input, ct);
        Assert.Equal((24000L, 1, 3), (review.KnownCapacity, review.UnknownCapacity, review.PlannedRoutines));
        Assert.Equal(input.ClientName, review.Place);
        Assert.Equal("30130-010", review.PostalCode);
        Assert.Equal(review.StartsOn.AddYears(1), review.ValidUntil);
        Assert.Empty(await clients.ClientsAsync(input.ClientName, 0, 10, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => wizard.SaveAsync(new(input with { PropertyRole = "Locatário" }, review.Confirmation), ct));

        var saved = await wizard.SaveAsync(new(input, review.Confirmation), ct);
        Assert.Equal((input.Operation, 3, 3), (saved.Id, saved.NewEquipment, saved.NewRoutines));
        Assert.Equal(saved, await wizard.SaveAsync(new(input, review.Confirmation), ct));
        var draft = await pmocs.ReadAsync(saved.Id, 1, ct);
        Assert.Equal(ClimateSitePmocs.Draft, draft.Plan.Status);
        Assert.Equal(ClimateQuickPmoc.DefaultEmergency, draft.Data.EmergencyPlan);
        Assert.Equal(3, draft.Data.Equipment!.Length);
        var linkedRoutines = await db.ClimateRoutines.AsNoTracking().Where(row => draft.Data.Equipment.Contains(row.EquipmentId)).ToArrayAsync(ct);
        Assert.Equal(3, linkedRoutines.Length);
        Assert.All(linkedRoutines, row =>
        {
            Assert.Equal(ClimateQuickPmoc.RoutineName, row.Name);
            Assert.Null(row.AutomationOwnerId);
        });
        Assert.Contains((await pmocs.PreviewAsync(saved.Id, ct)).Pending, message => message.Contains("capacidade"));
        var missing = Assert.Single(await pmocs.EquipmentAsync(saved.Client, saved.Place, ct), row => row.Capacity is null);
        var form = (await assets.GetAsync(ClimateAssets.EquipmentPath, missing.Id, ct)).Form;
        await assets.SaveAsync(ClimateAssets.EquipmentPath, missing.Id, form with { Capacity = 18000 }, ct);
        await pmocs.SaveAsync(saved.Id, new(Guid.NewGuid(), draft.Plan.Version, saved.Client, saved.Place, draft.Data with
        {
            TechnicalResponsible = "Profissional fictício", ProfessionalRegistration = "CREA fictício", TechnicalReference = "Documento fictício"
        }), ct);
        var prepared = await pmocs.PreviewAsync(saved.Id, ct);
        Assert.True(prepared.Ready, string.Join(", ", prepared.Pending));
        var edition = await pmocs.IssueAsync(saved.Id, new(Guid.NewGuid(), prepared.Version, prepared.Digest), ct);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString((await pmocs.DownloadAsync(saved.Id, edition, ct)).Content));

        var existing = await PrepareJointVisitAsync(db, product, admin, ct);
        var eligible = (await pmocs.EquipmentAsync(existing.Client, existing.Place, ct)).First();
        await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), eligible.Id, null, admin.User.Id, "Rotina existente " + marker,
            "Conferir registros.", ClimatePortal.Today, 1), ct);
        var next = input with
        {
            Operation = Guid.NewGuid(), Client = existing.Client, ClientName = null, Place = existing.Place, PostalCode = null,
            Equipment = [eligible.Id], NewEquipment = [equipment with { Quantity = 1, Room = eligible.Room }]
        };
        await Assert.ThrowsAsync<InvalidData>(() => wizard.PreviewAsync(next with { Equipment = [existing.Assets[2]] }, ct));
        var nextPreview = await wizard.PreviewAsync(next, ct);
        Assert.Equal(1, nextPreview.PlannedRoutines);
        var reusing = await wizard.SaveAsync(new(next, nextPreview.Confirmation), ct);
        Assert.Equal((existing.Client, existing.Place, 1, 1), (reusing.Client, reusing.Place, reusing.NewEquipment, reusing.NewRoutines));
        var used = (await pmocs.ReadAsync(reusing.Id, 1, ct)).Data.Equipment!;
        Assert.Contains(eligible.Id, used);
        var added = Assert.Single(await pmocs.EquipmentAsync(existing.Client, existing.Place, ct), row => row.Id != eligible.Id && used.Contains(row.Id));
        Assert.Equal(eligible.RoomId, added.RoomId);
        Assert.Single(await db.ClimateRoutines.AsNoTracking().Where(row => row.EquipmentId == eligible.Id).ToArrayAsync(ct));

        await Assert.ThrowsAsync<InvalidData>(() => wizard.PreviewAsync(next with { Operation = Guid.NewGuid() }, ct));
        var occupiedKey = Guid.NewGuid();
        await pmocs.SaveAsync(null, new(occupiedKey, 0, existing.Client, existing.Elsewhere,
            draft.Data with { Equipment = [existing.Assets[2]] }), ct);
        var lateConflict = input with { Operation = occupiedKey, ClientName = "Rollback PMOC " + marker };
        var checkedAgain = await wizard.PreviewAsync(lateConflict, ct);
        await Assert.ThrowsAsync<InvalidData>(() => wizard.SaveAsync(new(lateConflict, checkedAgain.Confirmation), ct));
        Assert.Empty(await clients.ClientsAsync(lateConflict.ClientName, 0, 10, ct));

        var outside = admin.Units.First(row => row.BranchId != admin.BranchId && row.Administrator && row.Can(Permission.Operations));
        var other = For(await SignIn(db, "admin", outside.CompanyId, outside.BranchId)).Wizard;
        await Assert.ThrowsAsync<MissingRecord>(() => other.SaveAsync(new(input, review.Confirmation), ct));
        var technician = For(await SignIn(db, "tecnico")).Wizard;
        await Assert.ThrowsAsync<AccessDenied>(() => technician.PreviewAsync(input, ct));
        await tx.RollbackAsync(ct);

        (ClimateQuickPmoc Wizard, ClimateSitePmocs Pmoc, ClimatePlans Plans, CompanyService Clients, ClimateAssets Assets) For(Access scope)
        {
            var audit = new AccessService(db, scope);
            var company = new CompanyService(db, scope, audit);
            var addresses = new ClientDirectory(db, scope, audit);
            var equipment = new ClimateAssets(db, scope, audit, product);
            var maintenance = new ClimatePlans(db, scope, audit, new(db, scope, audit, product), product);
            var pmoc = new ClimateSitePmocs(db, scope, audit, product);
            var registration = new ClimateClientRegistration(db, scope, audit, company, addresses, equipment, product, keys);
            return (new(db, scope, audit, pmoc, registration, company, addresses, equipment, maintenance, keys),
                pmoc, maintenance, company, equipment);
        }
    }
}
