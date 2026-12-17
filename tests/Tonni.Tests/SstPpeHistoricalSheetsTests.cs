using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstPpeSheetSelectsAuthorizedHistoricalRevisionsAndEmbedsTheirOriginalBytes()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var ordinaryPermissions = admin.Unit.Permissions.Where(permission => permission != Permission.Clinical).ToArray();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var storage = new ArchiveTestStore();
        var archive = new SstArchive(db, admin, audit, structure, storage, new(null, 0, false));
        var ppe = new SstPpe(db, structure, admin, audit);
        var protection = new EphemeralDataProtectionProvider();
        var signatures = new SstPpeSignatures(db, admin, audit, new(db, admin, audit, protection, product), protection, product);
        var reports = new SstPpeSheets(ppe, archive, signatures);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var today = SstPpe.Today;
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + stamp, null, "Rua fictícia, 1", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var worker = await AddWorker("Trabalhador fictício A", "A");
        var onlyHistorical = await AddWorker("Trabalhador fictício B", "B");
        var lot = await ppe.SaveLotAsync(null, new("Luva fictícia " + stamp, "34567", stamp, today.AddMonths(2)), ct);
        await ppe.MoveStockAsync(lot, new(10, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var delivery = await ppe.SaveDeliveryAsync(null, new(worker, lot, 2, today.AddDays(-4), null, true, "Recebedor fictício"), ct);
        var input = Input(worker, "Ficha histórica A", today.AddDays(-12), today.AddDays(-3));
        var firstBytes = PdfReport.Create("Ficha inicial " + stamp, ["Documento fictício para teste."]);
        var currentBytes = PdfReport.Create("Ficha revisada " + stamp, ["Original fictício da segunda revisão."]);
        await Assert.ThrowsAsync<InvalidData>(() => Save(null, input with { Worker = null }, firstBytes));
        await Assert.ThrowsAsync<InvalidData>(() => Save(null, input with { StartsOn = today.AddDays(1), EndsOn = null }, firstBytes));
        await Assert.ThrowsAsync<InvalidData>(() => Save(null, input, "texto de teste"u8.ToArray(), "ficha.txt"));
        var document = await Save(null, input, firstBytes);
        Assert.Equal(document, await Save(null, input, firstBytes));
        await Save(document, input with { Operation = Guid.NewGuid(), Version = 1 }, currentBytes);
        var scope = new SstPpeSheet(site, [worker], false, default, today.AddDays(-4), today);
        Assert.Empty((await reports.PreviewAsync(scope, false, ct)).Historical);
        Assert.Equal(delivery, Assert.Single((await reports.PreviewAsync(scope, true, ct)).Deliveries).Id);
        var historical = Assert.Single((await reports.PreviewAsync(scope, true, ct)).Historical);
        Assert.Equal((document, 2, today.AddDays(-12), today.AddDays(-3)), (historical.Id, historical.Revision, historical.From, historical.To));
        foreach (var material in new[] { SstPpe.PpeMaterials, SstPpe.OtherMaterials })
        {
            var filtered = scope with { Material = material };
            Assert.Empty((await reports.PreviewAsync(filtered, true, ct)).Historical);
            Assert.True((await reports.PdfAsync(filtered, true, ct)).Content.AsSpan().IndexOf(currentBytes) < 0);
        }
        Assert.Empty((await reports.PreviewAsync(scope with { From = today.AddDays(-2) }, true, ct)).Historical);
        Assert.Empty((await reports.PreviewAsync(scope with { Establishment = Guid.NewGuid() }, true, ct)).Historical);

        var output = await reports.PdfAsync(scope, true, ct);
        Assert.Equal("fichas-epi-com-anexos.pdf", output.Name);
        Assert.Contains("/EmbeddedFiles", Encoding.Latin1.GetString(output.Content));
        Assert.Contains(historical.FileName, Encoding.Latin1.GetString(output.Content));
        Assert.True(output.Content.AsSpan().IndexOf(currentBytes) >= 0);
        Assert.True(output.Content.AsSpan().IndexOf(firstBytes) < 0);
        Assert.Equal(currentBytes, (await archive.FileAsync(document, 2, false, ct)).Bytes);
        Assert.DoesNotContain("/EmbeddedFiles", Encoding.Latin1.GetString((await reports.PdfAsync(scope, false, ct)).Content));
        var key = await db.SstArchiveRevisions.Where(row => row.DocumentId == document && row.Number == 2).Select(row => row.ObjectKey).SingleAsync(ct);
        storage.Files[key] = firstBytes;
        await Assert.ThrowsAsync<ExternalUnavailable>(() => reports.PdfAsync(scope, true, ct));
        storage.Files[key] = currentBytes;
        await archive.SetActiveAsync(document, 2, false, ct);
        Assert.Empty((await reports.PreviewAsync(scope, true, ct)).Historical);
        await archive.SetActiveAsync(document, 3, true, ct);

        var inactive = await structure.GetAsync(SstStructure.Workers, onlyHistorical, ct);
        await structure.SetActiveAsync(SstStructure.Workers, onlyHistorical, inactive.Form.Version, false, ct);
        var solo = await Save(null, Input(onlyHistorical, "Ficha histórica B", today.AddDays(-3), null), firstBytes);
        Assert.DoesNotContain(await reports.WorkersAsync(default, true, ct), row => row.Id == onlyHistorical);
        Assert.DoesNotContain(await reports.WorkersAsync(new(true, true), false, ct), row => row.Id == onlyHistorical);
        Assert.Contains(await reports.WorkersAsync(new(true, true), true, ct), row => row.Id == onlyHistorical);
        var workersOnly = new SstPpeInactivity(EmployersAndSites: false, Workers: true);
        var sitesOnly = new SstPpeInactivity(EmployersAndSites: true, Workers: false);
        Assert.Contains(await reports.WorkersAsync(workersOnly, true, ct), row => row.Id == onlyHistorical);
        Assert.DoesNotContain(await reports.WorkersAsync(sitesOnly, true, ct), row => row.Id == onlyHistorical);
        var everyone = scope with { All = true };
        Assert.Equal(document, Assert.Single((await reports.PreviewAsync(everyone with { Inactivity = sitesOnly }, true, ct)).Historical).Id);
        var all = await reports.PreviewAsync(scope with { All = true, Inactivity = new(true, true) }, true, ct);
        Assert.Contains(all.Historical, row => row.Id == solo && row.From == row.To);
        var combined = await reports.PdfAsync(scope with { All = true, Inactivity = new(true, true) }, true, ct);
        Assert.True(combined.Content.AsSpan().IndexOf(firstBytes) >= 0);
        Assert.True(combined.Content.AsSpan().IndexOf(currentBytes) >= 0);
        var inactiveOnly = await reports.PreviewAsync(scope with { Workers = [onlyHistorical], Inactivity = new(false, true) }, true, ct);
        Assert.Empty(inactiveOnly.Deliveries);
        Assert.Equal(solo, Assert.Single(inactiveOnly.Historical).Id);
        Assert.Equal(SstArchive.Current, (await archive.DetailAsync(solo, ct)).Record.Status);

        await TestWithClinicalGrant(db, admin);
        await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        var clinical = await Save(null, Input(worker, "Ficha de teste com acesso clínico", today.AddDays(-3), null) with { Clinical = true }, firstBytes);
        Assert.Contains((await reports.PreviewAsync(scope, true, ct)).Historical, row => row.Id == clinical);
        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        member.Permissions = ordinaryPermissions;
        await db.SaveChangesAsync(ct);
        await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        Assert.DoesNotContain((await reports.PreviewAsync(scope, true, ct)).Historical, row => row.Id == clinical);
        await Assert.ThrowsAsync<MissingRecord>(() => archive.FileAsync(clinical, 1, false, ct));
        var branch = await db.Branches.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId)
            .Select(row => row.Id).FirstAsync(ct);
        var outside = await SignIn(db, "admin", admin.CompanyId, branch);
        var outsideAudit = new AccessService(db, outside);
        var outsideStructure = new SstStructure(db, outside, outsideAudit, product);
        var outsideArchive = new SstArchive(db, outside, outsideAudit, outsideStructure, storage, new(null, 0, false));
        var outsideSignatures = new SstPpeSignatures(db, outside, outsideAudit, new(db, outside, outsideAudit, protection, product), protection, product);
        var outsideReports = new SstPpeSheets(new(db, outsideStructure, outside, outsideAudit), outsideArchive, outsideSignatures);
        Assert.Empty((await outsideReports.PreviewAsync(scope, true, ct)).Historical);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideArchive.PpeTargetAsync(worker, ct));
        var archivedWorker = await structure.GetAsync(SstStructure.Workers, worker, ct);
        await structure.SetActiveAsync(SstStructure.Workers, worker, archivedWorker.Form.Version, false, ct);
        var archivedFunction = await structure.GetAsync(SstStructure.Roles, role, ct);
        await structure.SetActiveAsync(SstStructure.Roles, role, archivedFunction.Form.Version, false, ct);
        var archivedSite = await structure.GetAsync(SstStructure.Establishments, site, ct);
        await structure.SetActiveAsync(SstStructure.Establishments, site, archivedSite.Form.Version, false, ct);
        var employerVersion = await db.ClientUnits.Where(row => row.Id == employer).Select(row => row.Version).SingleAsync(ct);
        await new CompanyService(db, admin, audit).SetClientActiveAsync(employer, false, employerVersion, ct);

        Assert.DoesNotContain(await reports.WorkersAsync(workersOnly, true, ct, site: site), row => row.Id == worker);
        Assert.DoesNotContain(await reports.WorkersAsync(sitesOnly, true, ct, site: site), row => row.Id == worker);
        Assert.Contains(await reports.WorkersAsync(new(true, true), true, ct, site: site), row => row.Id == worker);
        foreach (var filters in new[] { default(SstPpeInactivity), workersOnly, sitesOnly })
        {
            var excluded = await reports.PreviewAsync(everyone with { Inactivity = filters }, true, ct);
            Assert.Empty(excluded.Deliveries);
            Assert.Empty(excluded.Historical);
        }

        var included = await reports.PreviewAsync(everyone with { Inactivity = new(true, true) }, true, ct);
        Assert.Equal(delivery, Assert.Single(included.Deliveries).Id);
        Assert.Equal(new[] { document, solo }.Order(), included.Historical.Select(item => item.Id).Order());
        var includedPdf = await reports.PdfAsync(everyone with { Inactivity = new(true, true) }, true, ct);
        Assert.True(includedPdf.Content.AsSpan().IndexOf(currentBytes) >= 0);
        await transaction.RollbackAsync(ct);

        Task<Guid> AddWorker(string name, string code) => structure.SaveAsync(SstStructure.Workers, null, new()
        { Parent = site, Role = role, Name = name, Code = code + stamp, Employment = SstStructure.DirectEmployment }, ct);
        SstArchiveInput Input(Guid person, string title, DateOnly from, DateOnly? to) =>
            new(Guid.NewGuid(), employer, site, person, title, SstArchive.HistoricalPpe, from, to);
        async Task<Guid> Save(Guid? existing, SstArchiveInput values, byte[] bytes, string name = "ficha.pdf")
        {
            using var file = new MemoryStream(bytes);
            return await archive.SaveAsync(existing, values, new Upload(name, file, bytes.Length), ct);
        }
    }
}
