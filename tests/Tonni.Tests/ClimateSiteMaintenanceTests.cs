using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateSiteMaintenancePortfolioTracksReplacementAndRevocationWithoutSharingCostsOrFiles()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var service = new ClimateSiteMaintenance(db, admin, audit, new(db, admin, audit, product), product,
            new("https://tonni.example/climatizacao/verificar-plano"));
        var work = new WorkService(db, admin, audit, product);
        var routines = new ClimatePlans(db, admin, audit, work, product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var today = ClimateCosts.Today;
        var source = new ClimateRoutineInput(Guid.NewGuid(), fixture.Assets[0], null, admin.User.Id,
            "Revisão da sala de máquinas", "Conferir o filtro.", today, 1);
        await routines.SaveRoutineAsync(null, source, ct);
        var places = await service.IssuancePlacesAsync(null, 1, ct);
        var site = Assert.Single(places.Rows, row => row.Id == fixture.Place);
        Assert.Contains((await service.IssuancePlacesAsync(site.Name, 1, ct)).Rows, row => row.Id == site.Id);

        var id = await work.CreateAsync(new("Corretiva fictícia da carteira", fixture.Client, technician.User.Id, today, fixture.Assets[0]), ct);
        db.ClimateOrderOpenings.Add(new()
        {
            OrderId = id, OperationId = Guid.NewGuid(), CompanyId = admin.CompanyId, BranchId = admin.BranchId,
            OpenedBy = admin.User.Id, PlaceId = fixture.Place, Place = site.Name, Category = "Corretiva", Priority = "Normal",
            Submission = "{}", Problem = "Teste de indicador"
        });
        await db.SaveChangesAsync(ct);
        await db.Orders.Where(row => row.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Closed, ClimateAgenda.At(today, new TimeOnly(10, 0))), ct);
        var orderNumber = await db.Orders.Where(row => row.Id == id).Select(row => row.SequenceNumber).SingleAsync(ct);
        var plain = new ClimateSiteMaintenanceInput("Predial e comercial", today.AddYears(1));

        async Task<Guid> Issue(ClimateSiteMaintenanceInput input)
        {
            var preview = await service.PreviewAsync(site.Id, input, ct);
            Assert.Contains("Ordens concluídas: 1 · Preventivas: 0 · Corretivas: 1", preview.Lines);
            Assert.Contains(preview.Lines, line => line.StartsWith(RecordCode.Format(orderNumber, RecordCode.OrderPrefix) + " · "));
            var confirmation = new ClimateSiteMaintenanceConfirmation(Guid.NewGuid(), preview.Digest, input, true);
            var edition = await service.IssueAsync(site.Id, confirmation, ct);
            Assert.Equal(edition, await service.IssueAsync(site.Id, confirmation, ct));
            return edition;
        }

        var original = await Issue(plain);
        var originalFile = (await service.DownloadAsync(site.Id, original, ct)).Content;
        var pdfText = Encoding.Latin1.GetString(originalFile);
        var token = System.Text.RegularExpressions.Regex.Match(pdfText, "[0-9a-f]{64}").Value;
        Assert.Equal(64, token.Length);
        Assert.Contains("/Subtype /Image", pdfText);
        Assert.Equal("Vigente", (await service.VerifyAsync(token.ToUpperInvariant(), ct)).Status);
        await Assert.ThrowsAsync<MissingRecord>(() => service.VerifyAsync(new string('0', 64), ct));

        var protectedId = await Issue(plain with { IncludesCost = true });
        Assert.Equal("Vigente", (await service.VerifyAsync(token, ct)).Status);
        var successor = await Issue(plain with { Notes = "Revisão da carteira." });
        var current = await service.PortfolioAsync(site.Name, "Vigente", 1, ct);
        Assert.Equal(new[] { successor, protectedId }, current.Rows.Select(row => row.Edition.Id));
        var replaced = Assert.Single((await service.PortfolioAsync(site.Client, "Substituído", 1, ct)).Rows);
        Assert.Equal(original, replaced.Edition.Id);
        var successorCode = current.Rows[0].Edition.Code;
        Assert.Equal(successorCode, replaced.Edition.ReplacementCode);
        Assert.Equal(original, Assert.Single((await service.PortfolioAsync(replaced.Edition.Code, null, 1, ct)).Rows).Edition.Id);
        var verification = await service.VerifyAsync(token, ct);
        Assert.Equal("Substituído", verification.Status);
        Assert.Equal(successorCode, verification.ReplacementCode);

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, technician);
        var techService = new ClimateSiteMaintenance(db, technician, techAudit, new(db, technician, techAudit, product), product);
        Assert.Equal(successor, Assert.Single((await techService.PortfolioAsync(site.Name, "Vigente", 1, ct)).Rows).Edition.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => techService.IssuancePlacesAsync(null, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => techService.RevokeAsync(site.Id, successor, "Sem permissão", ct));
        await Assert.ThrowsAsync<AccessDenied>(() => techService.DownloadAsync(site.Id, protectedId, ct));

        var outside = admin.Units.First(unit => unit.Active && unit.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var outsideAudit = new AccessService(db, outsider);
        var outsideService = new ClimateSiteMaintenance(db, outsider, outsideAudit, new(db, outsider, outsideAudit, product), product);
        Assert.Empty((await outsideService.PortfolioAsync(site.Name, null, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideService.RevokeAsync(site.Id, original, "Outro escopo", ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<InvalidData>(() => service.RevokeAsync(site.Id, original, "", ct));
        const string reason = "Emissão invalidada pela revisão fictícia.";
        await service.RevokeAsync(site.Id, original, reason, ct);
        await service.RevokeAsync(site.Id, original, reason, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.RevokeAsync(site.Id, original, "Novo motivo", ct));
        Assert.Equal("Revogado", (await service.VerifyAsync(token, ct)).Status);
        Assert.Equal(original, Assert.Single((await service.PortfolioAsync(site.Name, "Revogado", 1, ct)).Rows).Edition.Id);
        Assert.Equal(originalFile, (await service.DownloadAsync(site.Id, original, ct)).Content);
        Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == original && row.Action == "clima.plano_local_revogar", ct));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateSiteMaintenanceIssuesPortfolioWithOptionalCostsAndAnImmutableAuthenticatedSignature()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var pmoc = new ClimateSitePmocs(db, admin, audit, product);
        var service = new ClimateSiteMaintenance(db, admin, audit, pmoc, product);
        var work = new WorkService(db, admin, audit, product);
        var routines = new ClimatePlans(db, admin, audit, work, product);
        var costs = new ClimateCosts(db, admin, audit, product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var today = ClimateCosts.Today;
        var draft = new ClimateSiteMaintenanceInput("Predial e comercial", today.AddYears(1), Notes: "Acompanhar na reunião do local.");

        var initial = await service.PreviewAsync(fixture.Place, draft, ct);
        Assert.Null(initial.Digest);
        Assert.Equal(fixture.Assets.Take(2).Order(), initial.Equipment.Select(item => item.Id).Order());
        Assert.Empty(initial.Activities);
        Assert.Empty((await service.ReadAsync(fixture.Place, 1, ct)).Rows);
        var definition = new ClimateRoutineInput(Guid.NewGuid(), fixture.Assets[0], null, admin.User.Id,
            "Limpeza fictícia mensal", "Conferir o filtro.", today, 1);
        var routine = await routines.SaveRoutineAsync(null, definition, ct);
        await routines.SaveRoutineAsync(null, definition with
        {
            Operation = Guid.NewGuid(), Equipment = fixture.Assets[2], Name = "Rotina de outro local"
        }, ct);
        var unsigned = await service.PreviewAsync(fixture.Place, draft, ct);
        Assert.NotNull(unsigned.Digest);
        Assert.Equal(fixture.Assets[0], Assert.Single(unsigned.Activities).EquipmentId);
        Assert.DoesNotContain(unsigned.Lines, line => line.Contains("Custos registrados"));
        Assert.Contains("Observações da capa", unsigned.Lines);
        Assert.Contains("Sem rotina ativa nesta vigência.", unsigned.Lines);
        Assert.Null((await service.PreviewAsync(fixture.Place, draft with { ValidUntil = today.AddDays(-1) }, ct)).Digest);

        async Task<Guid> CreateOrderWithCost(Guid asset, decimal amount, int monthsAgo)
        {
            var id = await work.CreateAsync(new("Ordem fictícia do plano", fixture.Client, technician.User.Id, today, asset), ct);
            await costs.SaveAsync(null, new(Guid.NewGuid(), id, today, ClimateCosts.Labor, "Custo fictício", null, null, null, null, null, amount), ct);
            var closed = ClimateAgenda.At(today.AddMonths(-monthsAgo), new TimeOnly(10, 0));
            await db.Orders.Where(row => row.Id == id).ExecuteUpdateAsync(change => change.SetProperty(row => row.Closed, closed), ct);
            return id;
        }
        var order = await CreateOrderWithCost(fixture.Assets[0], 83.42m, 1);
        await CreateOrderWithCost(fixture.Assets[0], 170, 13);
        await CreateOrderWithCost(fixture.Assets[2], 500, 1);
        var item = new ClimateInventory(db, admin, audit, product);
        var part = await item.SaveAsync(null, new(Guid.NewGuid(), "Filtro fictício do plano", "A", "un", null, null, null, 10.25m), ct);
        db.ClimateStockMovements.Add(new()
        {
            Id = Guid.NewGuid(), CompanyId = admin.CompanyId, BranchId = admin.BranchId, PartId = part, OrderId = order,
            ActorId = admin.User.Id, Kind = ClimateInventory.Usage, Quantity = -2, UnitCost = 10.25m, Created = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(ct);

        var signed = draft with { IncludesCost = true, Signed = true };
        var preview = await service.PreviewAsync(fixture.Place, signed, ct);
        var total = 103.92m.ToString("C2", CultureInfo.GetCultureInfo("pt-BR"));
        Assert.Contains($"Custos registrados: {total}", preview.Lines);
        Assert.Contains(preview.Lines, line => line.EndsWith("1 OS concluída(s)"));
        Assert.NotNull(preview.Digest);
        var confirmation = new ClimateSiteMaintenanceConfirmation(Guid.NewGuid(), preview.Digest, signed, true);
        await Assert.ThrowsAsync<InvalidData>(() => service.IssueAsync(fixture.Place, confirmation with { Confirmed = false }, ct));
        await routines.SaveRoutineAsync(routine, definition with { Version = 1, Name = "Rotina mensal revisada" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.IssueAsync(fixture.Place, confirmation, ct));

        var current = await service.PreviewAsync(fixture.Place, signed, ct);
        confirmation = confirmation with { Digest = current.Digest };
        var edition = await service.IssueAsync(fixture.Place, confirmation, ct);
        Assert.Equal(edition, await service.IssueAsync(fixture.Place, confirmation, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.IssueAsync(fixture.Place,
            confirmation with { Document = signed with { Notes = "Outro documento" } }, ct));
        var issued = await service.ReadAsync(fixture.Place, 1, ct);
        var row = Assert.Single(issued.Rows);
        Assert.True(row.IncludesCost);
        Assert.True(row.Signed);
        Assert.Equal(signed.Category, issued.LastCategory);
        Assert.Equal(admin.User.Name, row.Author);
        Assert.Empty((await pmoc.LocationStatusesAsync([fixture.Place], ct)));
        var file = await service.DownloadAsync(fixture.Place, edition, ct);
        Assert.Equal(row.Code + ".pdf", file.Name);
        var pdf = Encoding.Latin1.GetString(file.Content);
        Assert.Contains("Acompanhar na reunião do local.", pdf);
        Assert.Contains("Rotina mensal revisada", pdf);
        Assert.Contains("Confirmada por " + admin.User.Name, pdf);
        Assert.Contains("103,92", pdf);
        Assert.DoesNotContain("Rotina de outro local", pdf);
        var plain = draft with { Category = "Alimentos" };
        var later = await service.PreviewAsync(fixture.Place, plain, ct);
        Assert.Contains(later.Lines, line => line.Contains("RDC Anvisa 216/2004"));
        var publicEdition = await service.IssueAsync(fixture.Place, new(Guid.NewGuid(), later.Digest, plain, true), ct);
        Assert.Equal(file.Content, (await service.DownloadAsync(fixture.Place, edition, ct)).Content);
        Assert.DoesNotContain("103,92", Encoding.Latin1.GetString((await service.DownloadAsync(fixture.Place, publicEdition, ct)).Content));
        Assert.True(await db.Audit.AnyAsync(entry => entry.EntityId == edition && entry.Action == "clima.plano_local_exportar", ct));

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, technician);
        var techService = new ClimateSiteMaintenance(db, technician, techAudit, new(db, technician, techAudit, product), product);
        Assert.Equal(publicEdition, Assert.Single((await techService.ReadAsync(fixture.Place, 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<AccessDenied>(() => techService.DownloadAsync(fixture.Place, edition, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => techService.PreviewAsync(fixture.Place, signed, ct));
        var outside = admin.Units.First(unit => unit.Active && unit.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var outsideAudit = new AccessService(db, outsider);
        var outsideService = new ClimateSiteMaintenance(db, outsider, outsideAudit, new(db, outsider, outsideAudit, product), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideService.DownloadAsync(fixture.Place, edition, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => service.DownloadAsync(fixture.Elsewhere, publicEdition, ct));
        await tx.RollbackAsync(ct);
    }
}
