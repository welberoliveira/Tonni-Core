using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstTrainingPortalAcceptsOneRequestAndKeepsItWhenTheSameTrainingIsScheduled()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var protector = new EphemeralDataProtectionProvider();
        var verifier = new FileVerification(null, 0, false);
        var storage = new ArchiveTestStore();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var training = new SstTrainings(db, structure, admin, audit, storage, verifier, new(db, structure, admin, audit, storage, verifier));
        var portal = new SstTrainingRequestPortal(db, admin, audit, structure, training, protector, product);
        var marker = "Solicitação fictícia " + Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new(marker, null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = client, Name = marker, Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Técnico fictício", Sector = "Operação" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = "Participante fictício", Code = marker[^8..], Employment = "Próprio" }, ct);
        var initial = await training.TotalsAsync(new(site, null, null, null, null, null, true), ct);

        var newPass = new SstTrainingPassInput(site, 5, Operation: Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, newPass with { Days = 31 }, ct));
        var issued = await portal.SaveAsync(null, newPass, ct);
        Assert.Equal(48, issued.Code!.Length);
        Assert.Equal(new SstTrainingPassSaved(issued.Id, null), await portal.SaveAsync(null, newPass, ct));
        var row = Assert.Single(await portal.ListAsync(site, 1, ct));
        Assert.Equal((issued.Id, marker, 1, "Disponível"), (row.Id, row.Establishment, row.Version, row.Status));
        await portal.SaveAsync(issued.Id, new(site, 10, row.Version), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.SaveAsync(issued.Id, new(site, 11, row.Version), ct));
        Assert.True((await portal.DetailAsync(issued.Id, ct)).Expires > row.Expires);
        Assert.DoesNotContain(issued.Code, (await db.SstTrainingRequestPasses.SingleAsync(item => item.Id == issued.Id, ct)).CodeHash);

        var form = await portal.OpenAsync(issued.Code.ToLowerInvariant(), ct);
        Assert.Equal(marker, form.Establishment);
        var desired = SstTrainings.Today.AddDays(8);
        var input = new SstTrainingPublicInput("Solicitante fictícia", "Treinamento solicitado", desired, "Motivo fictício preservado");
        await Assert.ThrowsAsync<InvalidData>(() => portal.SubmitAsync(form.Ticket, input with { Day = SstTrainings.Today.AddDays(-1) }, ct));
        Assert.Equal(form, await portal.ResumeAsync(form.Ticket, ct));
        var protocol = await portal.SubmitAsync(form.Ticket, input, ct);
        Assert.Matches("^TR[0-9]{3,}$", protocol);
        Assert.Equal(protocol, await portal.SubmitAsync(form.Ticket, input with { Title = "Reenvio diferente" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => portal.OpenAsync(issued.Code, ct));
        var used = await portal.DetailAsync(issued.Id, ct);
        Assert.Equal("Usado", used.Status);
        var received = await training.ReadAsync(used.TrainingId!.Value, ct);
        Assert.True(received.FromPortal);
        Assert.Equal((input.Title, input.Name, desired, input.Note), (received.Record.RequestTitle, received.Record.RequestedBy,
            received.Record.RequestedFor, received.Record.RequestNote));
        Assert.Equal(initial.Requested + 1, (await training.TotalsAsync(new(site, null, null, null, null, null, true), ct)).Requested);
        var scheduled = await training.SaveAsync(received.Record.Id, SstTrainingMode.Schedule, received.ToInput() with
        {
            Title = "Turma programada", Day = desired.AddDays(1), Hours = 4, Instructor = "Instrutora fictícia", Workers = [worker]
        }, null, ct);
        Assert.Equal(received.Record.Id, scheduled);
        var updated = await training.ReadAsync(scheduled, ct);
        Assert.Equal((SstTrainings.Planned, input.Title, input.Note, true),
            (updated.Record.Status, updated.Record.RequestTitle, updated.Record.RequestNote, updated.FromPortal));

        var revoke = await portal.SaveAsync(null, new(site), ct);
        var pending = await portal.OpenAsync(revoke.Code, ct);
        await portal.RevokeAsync(revoke.Id, 1, ct);
        await Assert.ThrowsAsync<InvalidData>(() => portal.SubmitAsync(pending.Ticket, input, ct));
        var expire = await portal.SaveAsync(null, new(site), ct);
        var expiring = await db.SstTrainingRequestPasses.SingleAsync(item => item.Id == expire.Id, ct);
        expiring.Expires = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => portal.OpenAsync(expire.Code, ct));

        var revokedIssuer = await portal.SaveAsync(null, new(site), ct);
        var openBeforeRevoke = await portal.OpenAsync(revokedIssuer.Code, ct);
        var issuerMembership = await db.Memberships.SingleAsync(item => item.AccountId == admin.User.Id && item.BranchId == admin.BranchId, ct);
        var original = issuerMembership.Permissions;
        issuerMembership.Permissions = original.Where(permission => permission != Permission.Operations).ToArray();
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => portal.SubmitAsync(openBeforeRevoke.Ticket, input, ct));
        issuerMembership.Permissions = original;
        await db.SaveChangesAsync(ct);

        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => For(tech).ListAsync(site, 1, ct));
        var other = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.Active && unit.Administrator);
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        await Assert.ThrowsAsync<MissingRecord>(() => For(outside).DetailAsync(issued.Id, ct));
        Assert.Empty(await For(outside).ListAsync(site, 1, ct));

        SstTrainingRequestPortal For(Access actor)
        {
            var scopedAudit = new AccessService(db, actor);
            var scoped = new SstStructure(db, actor, scopedAudit, product);
            return new(db, actor, scopedAudit, scoped,
                new(db, scoped, actor, scopedAudit, storage, verifier, new(db, scoped, actor, scopedAudit, storage, verifier)), protector, product);
        }
    }
}
