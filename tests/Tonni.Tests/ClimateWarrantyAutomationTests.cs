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
    public async Task ClimateWarrantyIssuesOnClosureAndWarnsOnlyAboutTheCoveredEquipment()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var aftercare = new ClimateAftercare(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var agenda = new ClimateAgenda(db, admin, audit, work, plans);
        var company = new CompanyService(db, admin, audit);
        var stageDocuments = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var commercial = new ClimateCommercial(db, admin, audit, product, work, plans, company);
        var portal = new ClimatePortal(db, admin, audit, product, company, stageDocuments, commercial);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Cliente fictício " + suffix, null, "Rua fictícia, 1", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local fictício", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + suffix, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await AddEquipment("QA" + suffix);
        var today = ClimatePortal.Today;
        var date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var input = new ClimateWarrantyPolicyInput(Guid.NewGuid(), "Corretiva", 30, "Cobre o reparo executado.", true);
        await Assert.ThrowsAsync<InvalidData>(() => aftercare.SavePolicyAsync(null, input with { Days = 0 }, ct));
        var policy = await aftercare.SavePolicyAsync(null, input, ct);
        Assert.Equal(policy, await aftercare.SavePolicyAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => aftercare.SavePolicyAsync(null, input with { Operation = Guid.NewGuid() }, ct));

        var original = await work.CreateAsync(new("Ordem fictícia em garantia", client, admin.User.Id, today, equipment), ct);
        await agenda.SaveAsync(null, new(Guid.NewGuid(), original, client, equipment, room, admin.User.Id,
            "Corretiva", today, new(23, 0), 15, null), ct);
        await Advance("locais", []);
        await Advance("equipamentos", []);
        await Advance("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" });
        await Advance("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Reparo", ["revisao"] = date });
        await Advance("agenda", []);
        await Advance("ordens", new() { ["servico"] = "Reparo", ["temperatura"] = "21" });
        await Advance("historico", new() { ["conclusao"] = "Reparo concluído" });
        Assert.False(await db.ClimateWarranties.AnyAsync(row => row.OrderId == original, ct));
        var closing = new WorkAction(Guid.NewGuid(), (await work.GetAsync(original, false, ct)).Order.Version,
            "recebimentos", new() { ["valor"] = "100.00", ["vencimento"] = date });
        Assert.True((await work.AdvanceAsync(original, closing, false, ct)).Completed);
        Assert.True((await work.AdvanceAsync(original, closing, false, ct)).Repeated);

        var term = await db.ClimateWarranties.AsNoTracking().SingleAsync(row => row.OrderId == original, ct);
        var document = await aftercare.WarrantyAsync(term.Id, ct);
        var pdf = await aftercare.PdfAsync(term.Id, ct);
        var execution = await db.WorkEvents.AsNoTracking().SingleAsync(row => row.Id == term.EventId, ct);
        var serviceDay = ClimateAgenda.LocalDay(execution.Created);
        Assert.True(document.Automatic);
        Assert.Equal(serviceDay, document.StartsOn);
        Assert.Equal(serviceDay.AddDays(29), document.EndsOn);
        Assert.Equal("ordens", execution.Stage);
        Assert.Contains(document.Number, Encoding.Latin1.GetString(pdf.Content));
        Assert.Contains("Cobre o reparo executado.", Encoding.Latin1.GetString(pdf.Content));
        Assert.Equal(term.Id, (await work.GetAsync(original, false, ct)).ClimateWarranty?.IssuedTerm);
        Assert.Single(await db.Audit.AsNoTracking().Where(row => row.EntityId == term.Id && row.Action == "clima.garantia_automatica").ToArrayAsync(ct));
        Assert.True(await portal.CanShareWarrantyAsync(term.Id, ct));
        Assert.Equal(new ClimatePortalSource(client, place, ClimatePortal.WarrantyOrigin, term.Id),
            await portal.OriginAsync(ClimatePortal.WarrantyOrigin, term.Id, ct));
        var otherPlace = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Outro local", Address = "Rua fictícia, 2" }, ct);
        Assert.Empty(await portal.DocumentsAsync(client, otherPlace, document.Number, null, null, ct));
        var options = await portal.DocumentsAsync(client, place, document.Number, null, null, ct);
        Assert.Equal(term.Id, Assert.Single(options, row => row.Origin == ClimatePortal.WarrantyOrigin).Id);
        var linkInput = new ClimatePortalInput(Guid.NewGuid(), client, place, ClimatePortal.WarrantyOrigin, term.Id, serviceDay.AddDays(15));
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, linkInput with { Place = otherPlace }, ct));
        Assert.Contains(document.Number, (await portal.PreviewAsync(null, linkInput, ct)).Document);
        var link = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null, linkInput, ct));
        Assert.Equal(term.Id, (await portal.ReadAsync(link.Id, ct)).WarrantyId);
        Assert.Equal(pdf.Content, (await portal.DownloadAsync(link.Secret, ct)).Content);
        Assert.Null(await portal.SaveAsync(link.Id, linkInput with { Version = 1, ExpiresOn = serviceDay.AddDays(1) }, ct));
        await aftercare.SavePolicyAsync(policy, input with { Days = 10, Enabled = false, Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => aftercare.SavePolicyAsync(policy, input with { Version = 1 }, ct));
        Assert.Equal(pdf.Content, (await aftercare.PdfAsync(term.Id, ct)).Content);

        var otherEquipment = await AddEquipment("QB" + suffix);
        var unrelated = await work.CreateAsync(new("Outro equipamento", client, technician.User.Id, serviceDay, otherEquipment), ct);
        Assert.Null((await work.GetAsync(unrelated, false, ct)).ClimateWarranty);
        var returned = await work.CreateAsync(new("Retorno fictício", client, technician.User.Id, serviceDay, equipment), ct);
        var notice = Assert.IsType<ClimateWarrantyNotice>((await work.GetAsync(returned, false, ct)).ClimateWarranty?.Prior);
        Assert.Equal(term.Id, notice.Warranty);
        Assert.Equal(serviceDay.AddDays(29), notice.EndsOn);
        var returnVisit = new ClimateVisitInput(Guid.NewGuid(), returned, client, equipment, room, technician.User.Id,
            "Corretiva", serviceDay.AddDays(30), new(23, 0), 15, null);
        await agenda.SaveAsync(null, returnVisit, ct);
        Assert.Null((await work.GetAsync(returned, false, ct)).ClimateWarranty);
        await agenda.SaveAsync(returnVisit.Operation, returnVisit with { Day = serviceDay.AddDays(29), Version = 1 }, ct);
        Assert.NotNull((await work.GetAsync(returned, false, ct)).ClimateWarranty?.Prior);
        await aftercare.ArchiveAsync(term.Id, term.Version, true, "Conferência fictícia", ct);
        Assert.Null((await work.GetAsync(returned, false, ct)).ClimateWarranty);
        Assert.False(await portal.CanShareWarrantyAsync(term.Id, ct));
        Assert.Equal(ClimatePortal.Revoked, (await portal.ReadAsync(link.Id, ct)).Status);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(link.Secret, ct));
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, linkInput with { Operation = Guid.NewGuid() }, ct));
        await aftercare.ArchiveAsync(term.Id, term.Version + 1, false, null, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.AccessAsync(link.Secret, ct));
        var newLink = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null, linkInput with { Operation = Guid.NewGuid() }, ct));
        var orderVersion = (await work.GetAsync(original, false, ct)).Order.Version;
        await work.SetArchivedAsync(original, true, orderVersion, ct);
        Assert.Equal(ClimatePortal.Revoked, (await portal.ReadAsync(newLink.Id, ct)).Status);
        await work.SetArchivedAsync(original, false, orderVersion + 1, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(newLink.Secret, ct));

        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var fieldWork = new WorkService(db, technician, new(db, technician), product);
        var restricted = new ClimateAftercare(db, technician, new(db, technician), product);
        notice = Assert.IsType<ClimateWarrantyNotice>((await fieldWork.GetAsync(returned, false, ct)).ClimateWarranty?.Prior);
        Assert.Equal(serviceDay.AddDays(29), notice.CheckDay);
        Assert.Null(notice.Warranty);
        Assert.Null(notice.Code);
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.WarrantyAsync(term.Id, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.PoliciesAsync(ct));
        var techAudit = new AccessService(db, technician);
        var restrictedPortal = new ClimatePortal(db, technician, techAudit, product, new(db, technician, techAudit), stageDocuments, commercial);
        Assert.False(await restrictedPortal.CanShareWarrantyAsync(term.Id, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedPortal.SaveAsync(null, linkInput with { Operation = Guid.NewGuid() }, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> AddEquipment(string code) => assets.SaveAsync("equipamentos", null, new()
            { ParentId = room, ModelId = model, Code = code, Serial = code, Capacity = 12000 }, ct);

        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(original, false, ct);
            Assert.Equal(stage, current.Next!.Key);
            await work.AdvanceAsync(original, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
    }
}
