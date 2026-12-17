using System.Data;
using System.IO.Compression;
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
    public async Task WaterFiscalAccountantPreparesScopedDocumentsAndRevalidatesThePackageBeforeMail()
    {
        const string slug = "agua-e-gas";
        const string email = "contador.ficticio@example.invalid";
        var product = Products.Find(slug)!;
        await using var db = Open(slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var sibling = access.Units.First(row => row.CompanyId == access.CompanyId && row.BranchId != access.BranchId && row.Active);
        var audit = new AccessService(db, access);
        var fiscal = new FiscalDocuments(db, access, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var nfe = new Nfe(db, access, audit, fiscal, new NfeTransport((_, _) => new(null, null, null)));
        var nfse = new Nfse(db, access, audit, fiscal, new NfseTransport((_, _) => new(null, null, null)));
        var accountant = new WaterFiscalAccountant(db, access, audit, fiscal, nfe, nfse, protection);
        var mark = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, access, audit).AddClientAsync(new("Contabilidade fictícia " + mark, "50123456000199",
            "Rua fictícia, 18", "", ""), ct);
        var sale = await CreateNfeOriginAsync(db, access, audit, product, client, "CF-" + mark, false, ct);
        var service = await CreateNfseOriginAsync(db, access, audit, product, client, mark, ct);
        var day = new DateOnly(2001, 7, 11);
        var instant = new DateTimeOffset(2001, 7, 11, 3, 0, 0, TimeSpan.Zero);

        async Task<FiscalDraft> Draft(string kind, string source, string environment, DateTimeOffset created)
        {
            var input = new FiscalInput(Guid.NewGuid(), kind, source, environment);
            var preview = await fiscal.PreviewAsync(null, input, ct);
            var id = await fiscal.SaveAsync(null, input with { Fingerprint = preview.Fingerprint }, ct);
            var row = await db.FiscalDrafts.SingleAsync(row => row.Id == id, ct);
            row.Created = created;
            return row;
        }

        var goods = await Draft(FiscalDocuments.Goods, sale, FiscalDocuments.Sandbox, instant);
        var services = await Draft(FiscalDocuments.Services, service, FiscalDocuments.Sandbox, instant.AddMinutes(5));
        var production = await Draft(FiscalDocuments.Goods, sale, FiscalDocuments.Production, instant);
        await Draft(FiscalDocuments.Services, service, FiscalDocuments.Production, instant.AddSeconds(-1));
        await db.SaveChangesAsync(ct);
        var input = new FiscalAccountantInput(email, FiscalDocuments.Sandbox, WaterFiscalAccountant.Xml, day, day);
        await Assert.ThrowsAsync<InvalidData>(() => accountant.PreviewAsync(input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => accountant.PreviewAsync(input with { Format = WaterFiscalAccountant.Pdf, Recipient = email + ",outro@example.invalid" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => accountant.QueueAsync(null, ct));

        var goodsBytes = Encoding.UTF8.GetBytes("<nfeProc>Retorno fictício NF-e</nfeProc>");
        var servicesBytes = Encoding.UTF8.GetBytes("<NFSe>Retorno fictício NFS-e</NFSe>");
        var goodsKey = new string('0', 44);
        var servicesKey = new string('1', 50);
        var goodsSubmission = new NfeSubmission { CompanyId = access.CompanyId, BranchId = access.BranchId, DraftId = goods.Id,
            ActorId = access.User.Id, JobId = Guid.NewGuid(), Status = Nfe.Authorized, AccessKey = goodsKey,
            SignedXml = "XML de entrada"u8.ToArray(), AuthorizedXml = goodsBytes, Created = instant, Updated = instant };
        db.NfeSubmissions.Add(goodsSubmission);
        db.NfseSubmissions.Add(new() { CompanyId = access.CompanyId, BranchId = access.BranchId, DraftId = services.Id, ActorId = access.User.Id,
            JobId = Guid.NewGuid(), DpsId = "DPS-FICTICIA-" + mark, Status = Nfse.Authorized, Dps = "DPS de entrada"u8.ToArray(),
            AccessKey = servicesKey, Invoice = servicesBytes, Created = instant, Updated = instant });
        await db.SaveChangesAsync(ct);

        var previewXml = await accountant.PreviewAsync(input, ct);
        Assert.Equal(new[] { goods.Id, services.Id }, previewXml.Documents.Select(row => row.Id).ToArray());
        var xmlJobId = await accountant.QueueAsync(previewXml.Confirmation, ct);
        Assert.Equal(xmlJobId, await accountant.QueueAsync(previewXml.Confirmation, ct));
        var xmlJob = await db.Jobs.SingleAsync(row => row.Id == xmlJobId, ct);
        Assert.DoesNotContain(email, xmlJob.Payload);
        Assert.Contains(await accountant.HistoryAsync(ct), row => row.Status == "Na fila" && row.Count == 2 && row.Recipient != email);
        FiscalAccountantOutgoing? outgoing = null;
        Task Capture(FiscalAccountantOutgoing mail, CancellationToken _) { outgoing = mail; return Task.CompletedTask; }
        Assert.Equal(xmlJobId, await accountant.DeliverAsync(xmlJob, Capture, ct));
        Assert.Equal(email, outgoing!.Recipient);
        Assert.Contains(FiscalDocuments.Sandbox, outgoing.Subject);
        var xmlFiles = Unpack(outgoing);
        Assert.Equal(2, xmlFiles.Count);
        Assert.Equal(goodsBytes, xmlFiles[$"nfe-homologacao-{goodsKey}.xml"]);
        Assert.Equal(servicesBytes, xmlFiles[$"nfse-homologacao-{servicesKey}.xml"]);

        var productionInput = input with { Environment = FiscalDocuments.Production, Format = WaterFiscalAccountant.Pdf };
        var productionPreview = await accountant.PreviewAsync(productionInput, ct);
        var entry = Assert.Single(productionPreview.Documents);
        Assert.Equal(production.Id, entry.Id);
        var pdfJobId = await accountant.QueueAsync(productionPreview.Confirmation, ct);
        var pdfJob = await db.Jobs.SingleAsync(row => row.Id == pdfJobId, ct);
        await accountant.DeliverAsync(pdfJob, Capture, ct);
        Assert.Contains("sem valor fiscal", outgoing!.Body);
        var (name, bytes) = Assert.Single(Unpack(outgoing));
        var expected = await fiscal.DocumentAsync(production.Id, null, ct);
        Assert.Equal(expected.Name, name);
        Assert.Equal(expected.Bytes, bytes);
        Assert.Contains("SEM VALOR FISCAL", Encoding.Latin1.GetString(bytes));

        var stale = await accountant.PreviewAsync(productionInput with { Document = production.Id }, ct);
        production.Version++;
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => accountant.QueueAsync(stale.Confirmation, ct));
        var queued = await accountant.QueueAsync((await accountant.PreviewAsync(input, ct)).Confirmation, ct);
        goodsSubmission.Version++;
        await db.SaveChangesAsync(ct);
        outgoing = null;
        var changedJob = await db.Jobs.SingleAsync(row => row.Id == queued, ct);
        await Assert.ThrowsAsync<InvalidData>(() => accountant.DeliverAsync(changedJob, Capture, ct));
        Assert.Null(outgoing);

        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherFiscal = new FiscalDocuments(db, other, otherAudit, product);
        var otherAccountant = new WaterFiscalAccountant(db, other, otherAudit, otherFiscal, nfe, nfse, protection);
        await Assert.ThrowsAsync<MissingRecord>(() => otherAccountant.PreviewAsync(productionInput with { Document = production.Id }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => otherAccountant.QueueAsync(productionPreview.Confirmation, ct));
    }

    private static Dictionary<string, byte[]> Unpack(FiscalAccountantOutgoing outgoing)
    {
        using var stream = new MemoryStream(outgoing.Attachment);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var file = entry.Open();
            using var content = new MemoryStream();
            file.CopyTo(content);
            return content.ToArray();
        });
    }
}
