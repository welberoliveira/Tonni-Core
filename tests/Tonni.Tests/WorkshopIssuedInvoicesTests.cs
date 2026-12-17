using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopIssuedServicesKeepTheRecordedAuthorizationDateAndProtectedOriginalXml()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var stamp = "QA-NFS-" + Guid.NewGuid().ToString("N")[..10];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new(stamp, "50123456000199",
            "Rua fictícia", "", ""), ct);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var sale = await counter.SaveAsync(null, new(Guid.NewGuid(), client, stamp, "Pix", "0", [new(null, "Serviço de teste", "1", "67,90")]), ct);
        await counter.PostAsync(sale, 1, ct);
        var input = new FiscalInput(Guid.NewGuid(), FiscalDocuments.Services, $"balcao:{sale:D}", FiscalDocuments.Sandbox);
        var preview = await fiscal.PreviewAsync(null, input, ct);
        var draft = await fiscal.SaveAsync(null, input with { Fingerprint = preview.Fingerprint }, ct);
        Assert.Empty((await fiscal.WorkshopIssuedAsync("nfse", stamp, null, null, 1, ct)).Items);

        var key = Guid.NewGuid().ToString("N").ToUpperInvariant().PadLeft(50, '7');
        var dps = "DPS" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        var xml = Encoding.UTF8.GetBytes($"""
            <NFSe xmlns="http://www.sped.fazenda.gov.br/nfse"><infNFSe Id="NFS{key}"><nNFSe>17</nNFSe>
            <dhProc>2026-01-13T16:26:00-03:00</dhProc><valores><vLiq>65.20</vLiq></valores>
            <DPS><infDPS Id="{dps}"><tpAmb>2</tpAmb></infDPS></DPS></infNFSe></NFSe>
            """);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var submitted = ClimateAgenda.StartOfLocalDay(today.AddDays(1)).AddSeconds(-1);
        var submission = Returned(key, dps, xml);
        var empty = Returned(Guid.NewGuid().ToString("N").ToUpperInvariant().PadLeft(50, '8'),
            "DPS" + Guid.NewGuid().ToString("N").ToUpperInvariant(), []);
        db.NfseSubmissions.AddRange(submission, empty);
        await db.SaveChangesAsync(ct);

        var sameDay = await fiscal.WorkshopIssuedAsync("nfse", stamp, today, today, 9, ct);
        var note = Assert.Single(sameDay.Items);
        Assert.Equal(1, sameDay.Page);
        Assert.Equal(submission.Id, note.Submission);
        Assert.Equal(key, note.Key);
        Assert.Equal("17", note.Number);
        Assert.Equal(65.20m, note.Total);
        Assert.Equal(new DateTimeOffset(2026, 1, 13, 19, 26, 0, TimeSpan.Zero), note.IssuedAt);
        Assert.Equal(preview.Snapshot.Item.SourceCode, note.SourceCode);
        Assert.True(note.Downloadable);
        Assert.Empty((await fiscal.WorkshopIssuedAsync("nfe", stamp, null, null, 1, ct)).Items);
        Assert.Empty((await fiscal.WorkshopIssuedAsync("nfse", key, today.AddDays(1), null, 1, ct)).Items);
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.WorkshopIssuedAsync("nfse", stamp, today, today.AddDays(-1), 1, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => fiscal.WorkshopIssuedAsync("outro", stamp, null, null, 1, ct));
        var transport = new NfseTransport((_, _) => new(null, null, null));
        Assert.Equal(xml, (await new Nfse(db, admin, audit, fiscal, transport).InvoiceAsync(draft, submission.Id, ct)).Content);
        Assert.Empty((await fiscal.WorkshopIssuedAsync("nfse", empty.AccessKey, null, null, 1, ct)).Items);

        var other = admin.Units.First(row => row.Active && row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var sibling = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var otherFiscal = new FiscalDocuments(db, sibling, new(db, sibling), product);
        Assert.Empty((await otherFiscal.WorkshopIssuedAsync("nfse", key, null, null, 1, ct)).Items);
        await Assert.ThrowsAsync<MissingRecord>(() => new Nfse(db, sibling, new(db, sibling), otherFiscal, transport).InvoiceAsync(draft, submission.Id, ct));
        var technician = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new FiscalDocuments(db, technician, new(db, technician), product)
            .WorkshopIssuedAsync("nfse", stamp, null, null, 1, ct));
        await transaction.RollbackAsync(ct);

        NfseSubmission Returned(string accessKey, string dpsId, byte[] invoice) => new()
        {
            Id = Guid.NewGuid(), CompanyId = admin.CompanyId, BranchId = admin.BranchId, DraftId = draft, ActorId = admin.User.Id,
            JobId = Guid.NewGuid(), DpsId = dpsId, Dps = "<DPS />"u8.ToArray(), DraftHash = preview.Fingerprint,
            Status = Nfse.Authorized, Message = "Retorno fictício", AccessKey = accessKey, Invoice = invoice,
            Created = submitted.AddMinutes(-1), Updated = submitted
        };
    }
}
