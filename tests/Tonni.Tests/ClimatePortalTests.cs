using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimatePortalSharesOnlyTheSelectedPdfAndRevalidatesEachDownload()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var commercial = new ClimateCommercial(db, admin, audit, product, work, plans, company);
        var stageDocuments = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var portal = new ClimatePortal(db, admin, audit, product, company, stageDocuments, commercial);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Cliente fictício " + stamp, null, "Endereço fictício", "", ""), ct);
        var another = await company.AddClientAsync(new("Outro cliente fictício " + stamp, null, "Endereço fictício", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local de teste", Address = "Rua fictícia, 1" }, ct);
        var secondPlace = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Segundo local", Address = "Rua fictícia, 10" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala fictícia", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + stamp, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + stamp,
            Serial = "Série " + stamp, Capacity = 12000 }, ct);
        var today = ClimatePortal.Today;
        var day = today.AddDays(2);
        var iso = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var orderId = await work.CreateAsync(new("Ordem fictícia de portal", client, admin.User.Id, day, equipment), ct);
        await Advance("locais", []);
        await Advance("equipamentos", []);
        await Advance("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" });
        await Advance("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Limpeza", ["revisao"] = iso });
        var pmoc = await Issue("pmoc", "plano-pmoc");
        await Advance("agenda", new() { ["visita"] = iso, ["janela"] = "Manhã" });
        await Advance("ordens", new() { ["servico"] = "Limpeza", ["temperatura"] = "21" });
        await Advance("historico", new() { ["conclusao"] = "Execução fictícia" });
        var report = await Issue("historico", "relatorio-manutencao");

        var quote = await commercial.SaveQuoteAsync(null, new(Guid.NewGuid(), client, null, equipment, "Cotação " + stamp, "Serviço fictício",
            [new("Serviço", "Limpeza", 1, 100)], 0, 0, day, "Pix", null, "Nota interna reservada", null,
            ClimateCommercial.WorkOrderDestination, null, null, false), ct);
        Assert.DoesNotContain(await portal.DocumentsAsync(client, place, null, null, null, ct), row => row.Id == quote);
        await commercial.DecideAsync(quote, new(1, ClimateCommercial.Presented, null), ct);
        var options = await portal.DocumentsAsync(client, place, null, null, null, ct);
        Assert.Equal(new[] { pmoc, report, quote }.Order(), options.Select(row => row.Id).Order());
        Assert.Equal(new[] { pmoc, report }.Order(), (await portal.EligibleOrderDocumentsAsync(orderId, ct)).Order());
        Assert.Empty(await portal.DocumentsAsync(client, secondPlace, null, null, null, ct));
        Assert.Equal(place, (await portal.OriginAsync(ClimatePortal.StageOrigin, pmoc, ct)).Place);
        Assert.Equal(place, (await portal.OriginAsync(ClimatePortal.QuoteOrigin, quote, ct)).Place);

        var input = new ClimatePortalInput(Guid.NewGuid(), client, place, ClimatePortal.StageOrigin, pmoc, day);
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, input with { ExpiresOn = today.AddDays(-1) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, input with { Place = secondPlace }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, input with { Client = another }, ct));
        Assert.Contains("PMOC", (await portal.PreviewAsync(null, input, ct)).Document);
        var created = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.SaveAsync(null, input, ct));
        var record = await db.ClimatePortalLinks.SingleAsync(row => row.Id == created.Id, ct);
        Assert.NotEqual(created.Secret, record.SecretHash);
        Assert.Equal(64, record.SecretHash.Length);
        Assert.Equal(created.Id, Assert.Single((await portal.ListAsync(null, ClimatePortal.Active, client, place, 1, ct)).Rows).Id);
        var issued = await stageDocuments.DownloadAsync(orderId, pmoc, ct);
        var publicFile = await portal.DownloadAsync(created.Secret, ct);
        Assert.Equal(issued.Content, publicFile.Content);
        Assert.Equal(issued.Name, publicFile.Name);
        Assert.Contains("PMOC", (await portal.AccessAsync(created.Secret, ct)).Document);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(new string('a', 64), ct));
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(created.Id, input with { Document = report, Version = 1 }, ct));
        Assert.Null(await portal.SaveAsync(created.Id, input with { ExpiresOn = day.AddDays(3), Version = 1 }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.RevokeAsync(created.Id, 1, ct));
        var rotated = await portal.RotateAsync(created.Id, 2, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(created.Secret, ct));
        Assert.Equal(day.AddDays(3), (await portal.AccessAsync(rotated.Secret, ct)).ExpiresOn);
        await portal.RevokeAsync(created.Id, 3, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(rotated.Secret, ct));
        var accessLog = await db.Audit.AsNoTracking().Where(row => row.EntityId == created.Id && row.Action == "clima.portal_baixar").ToArrayAsync(ct);
        Assert.Single(accessLog);
        Assert.Equal(Guid.Empty, accessLog[0].ActorId);

        var quoteInput = input with { Operation = Guid.NewGuid(), Origin = ClimatePortal.QuoteOrigin, Document = quote };
        var quoteLink = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null, quoteInput, ct));
        var quoted = await portal.DownloadAsync(quoteLink.Secret, ct);
        var contents = System.Text.Encoding.Latin1.GetString(quoted.Content);
        Assert.Contains("Orçamento de climatização", contents);
        Assert.DoesNotContain("Nota interna reservada", contents);
        var expiration = await db.ClimatePortalLinks.SingleAsync(row => row.Id == quoteLink.Id, ct);
        expiration.ExpiresOn = today.AddDays(-1);
        await db.SaveChangesAsync(ct);
        Assert.Equal(ClimatePortal.Expired, (await portal.ReadAsync(quoteLink.Id, ct)).Status);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(quoteLink.Secret, ct));

        var alternate = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id && row.BranchId != admin.BranchId && row.Active, ct);
        var outside = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsidePortal = new ClimatePortal(db, outside, outsideAudit, product, new(db, outside, outsideAudit), stageDocuments, commercial);
        await Assert.ThrowsAsync<MissingRecord>(() => outsidePortal.ReadAsync(created.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsidePortal.RevokeAsync(created.Id, 4, ct));
        Assert.Empty(await outsidePortal.PlacesAsync(client, ct));
        var technician = await SignIn(db, "tecnico");
        var restricted = new ClimatePortal(db, technician, new(db, technician), product, new(db, technician, new(db, technician)), stageDocuments, commercial);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ListAsync(null, null, null, null, 1, ct));
        await transaction.RollbackAsync(ct);

        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var order = await work.GetAsync(orderId, false, ct);
            Assert.Equal(stage, order.Next!.Key);
            await work.AdvanceAsync(orderId, new(Guid.NewGuid(), order.Order.Version, stage, values), false, ct);
        }
        async Task<Guid> Issue(string stage, string kind)
        {
            var overview = await stageDocuments.ReadAsync(orderId, stage, ct);
            var source = Assert.Single(overview.Options, option => option.Definition.Key == kind).Source;
            return (await stageDocuments.IssueAsync(orderId, new(kind, Assert.IsType<Guid>(source)), ct)).Id;
        }
    }
}
